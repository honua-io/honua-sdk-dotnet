#!/usr/bin/env python3
"""Start a migrated, seeded honua-server for the live suites, or save its logs and stop it."""
from __future__ import annotations

import argparse
import base64
import hashlib
import http.client
import json
import os
import re
import secrets
import shutil
import stat
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import xml.etree.ElementTree as ElementTree
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PINS = ROOT / "certification" / "candidate-pins.json"
SERVER_REPOSITORY = "ghcr.io/honua-io/honua-server"
SOURCE_ARCHIVE = "https://raw.githubusercontent.com/honua-io/honua-server"
DATABASE_IMAGE = "pgrouting/pgrouting:17-3.5-3.7.3@sha256:5e6767abbd1fd9ead84c9988aa31bac71ca292ef8a1fc2e4a5ee2b613ac6a7bb"
DATABASE = "honua_test"
DATABASE_ROLE = "honua"
NETWORK = "honua-test"
DATABASE_CONTAINER = "honua-test-database"
SERVER_CONTAINER = "honua-test-server"
BASE_SEED = "tests/seed/base-schema.sql"
LOCAL_SEEDS = ROOT / "tests" / "Honua.Sdk.ProtocolIntegration.Tests" / "Seed"
READ_ONLY_SEED = LOCAL_SEEDS / "read-only-service.sql"
OFFLINE_SYNC_SEED = LOCAL_SEEDS / "offline-sync.sql"
READ_ONLY_ROWS = ("SELECT jsonb_agg((attributes || jsonb_build_object('objectid', objectid)) ORDER BY objectid) "
                  "FROM honua.features WHERE layer_id = 2")
OVERLAY_MANIFEST = "tests/seed/sdk-protocol-v1/manifest.json"
OVERLAY_SEEDER = "scripts/certification/seed-sdk-protocol-fixture.py"
OVERLAY_VERIFIER = "scripts/certification/verify-sdk-protocol-fixture.py"
READY_TIMEOUT_SECONDS = 180
COMMIT = re.compile(r"[0-9a-f]{40}")


class StartError(RuntimeError):
    """The test server could not be started."""


@dataclass(frozen=True)
class ServerSelection:
    image: str
    seed_ref: str
    fixture_revision: str


@dataclass(frozen=True)
class Endpoints:
    http_port: int
    grpc_port: int

    @property
    def http(self) -> str:
        return f"http://localhost:{self.http_port}"

    @property
    def grpc(self) -> str:
        return f"http://localhost:{self.grpc_port}"


def run(*command: str, **options) -> str:
    completed = subprocess.run(command, text=True, stdout=subprocess.PIPE, **options)
    if completed.returncode != 0:
        raise StartError(f"{' '.join(command[:2])} exited with {completed.returncode}")
    return completed.stdout.strip()


def docker(*arguments: str) -> str:
    return run("docker", *arguments)


def select_server(image: str, seed_ref: str, fixture_revision: str) -> ServerSelection:
    """Use the pinned server unless the caller names another image."""
    if image:
        return ServerSelection(image, seed_ref, fixture_revision)
    if seed_ref or fixture_revision:
        raise StartError("a seed ref or fixture revision needs the server image it belongs to")
    pins = json.loads(PINS.read_text(encoding="utf-8"))
    return ServerSelection(
        f"{SERVER_REPOSITORY}@{pins['serverImageDigest']}", pins["serverSourceSha"], pins["fixtureRevision"])


def pull(selection: ServerSelection) -> ServerSelection:
    """Pull the image and resolve its digest reference and, when not given, its source commit."""
    docker("pull", "--quiet", selection.image)
    details = json.loads(docker("image", "inspect", selection.image))[0]
    labels = details["Config"].get("Labels") or {}
    seed_ref = selection.seed_ref or labels.get("org.opencontainers.image.revision", "")
    if COMMIT.fullmatch(seed_ref) is None:
        raise StartError(f"the seed ref must be a full commit, not '{seed_ref}'")
    digests = [selection.image] if "@" in selection.image else details.get("RepoDigests")
    if not digests:
        raise StartError(f"{selection.image} has no registry digest")
    return ServerSelection(digests[0], seed_ref, selection.fixture_revision)


TRANSIENT_HTTP_STATUSES = frozenset({429, 500, 502, 503, 504})
FETCH_RETRY_DELAYS_SECONDS = (2, 4)


def fetch_source(seed_ref: str, path: str, destination: Path) -> bytes:
    url = f"{SOURCE_ARCHIVE}/{seed_ref}/{path}"
    content = _download_with_retry(url)
    target = destination / path
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_bytes(content)
    return content


def _download_with_retry(url: str) -> bytes:
    for attempt in range(len(FETCH_RETRY_DELAYS_SECONDS) + 1):
        try:
            with urllib.request.urlopen(url, timeout=60) as response:
                return response.read()
        except urllib.error.HTTPError as error:
            if error.code not in TRANSIENT_HTTP_STATUSES or attempt == len(FETCH_RETRY_DELAYS_SECONDS):
                raise
        except urllib.error.URLError:
            if attempt == len(FETCH_RETRY_DELAYS_SECONDS):
                raise
        time.sleep(FETCH_RETRY_DELAYS_SECONDS[attempt])
    raise AssertionError("unreachable")


def fetch_fixture(selection: ServerSelection, destination: Path) -> str:
    """Download the seed and its overlay; return the seed's digest."""
    seed = fetch_source(selection.seed_ref, BASE_SEED, destination)
    fixture_revision = f"sha256:{hashlib.sha256(seed).hexdigest()}"
    if selection.fixture_revision and fixture_revision != selection.fixture_revision:
        raise StartError("the seed digest does not match the pinned fixture revision")
    manifest = json.loads(fetch_source(selection.seed_ref, OVERLAY_MANIFEST, destination))
    overlay_inputs = [entry["path"] for entry in (manifest["coreFixture"], *manifest["inputs"])]
    for path in (OVERLAY_SEEDER, OVERLAY_VERIFIER, *overlay_inputs):
        fetch_source(selection.seed_ref, path, destination)
    return fixture_revision


def overlay_values(source: Path, selection: str) -> dict[str, str]:
    return json.loads(run(sys.executable, str(source / OVERLAY_VERIFIER), selection))


def wait_until(ready, description: str, container: str) -> None:
    deadline = time.monotonic() + READY_TIMEOUT_SECONDS
    while time.monotonic() < deadline:
        if ready():
            return
        if docker("inspect", "--format", "{{.State.Running}}", container) != "true":
            raise StartError(f"{container} exited before {description}")
        time.sleep(1)
    raise StartError(f"{container} was still not ready for {description} after {READY_TIMEOUT_SECONDS} seconds")


def start_database(source: Path) -> None:
    docker("run", "--detach", "--name", DATABASE_CONTAINER, "--network", NETWORK,
           "--volume", f"{source}:{source}:ro",
           "--env", f"POSTGRES_USER={DATABASE_ROLE}", "--env", "POSTGRES_HOST_AUTH_METHOD=trust",
           "--env", f"POSTGRES_DB={DATABASE}", "--env", "POSTGIS_GDAL_ENABLED_DRIVERS=ENABLE_ALL",
           DATABASE_IMAGE)
    probe = ["docker", "exec", DATABASE_CONTAINER, "pg_isready", "--quiet",
             "--host", "127.0.0.1", "--username", DATABASE_ROLE, "--dbname", DATABASE]
    wait_until(lambda: subprocess.run(probe).returncode == 0, "connections", DATABASE_CONTAINER)


def psql(*arguments: str) -> str:
    return docker("exec", "--env", "PGOPTIONS=--client-min-messages=warning", DATABASE_CONTAINER, "psql", "--quiet", "--username", DATABASE_ROLE,
                  "--dbname", DATABASE, "--set", "ON_ERROR_STOP=1", *arguments)


def run_local_seed(seed: Path, source: Path) -> None:
    """Run a seed of this repository from the directory that the database container can read."""
    copy = source / seed.name
    shutil.copyfile(seed, copy)
    psql("--file", str(copy))


def seed_read_only_service(source: Path) -> str:
    """Add the query-only service and return its rows as the database holds them."""
    run_local_seed(READ_ONLY_SEED, source)
    return psql("--tuples-only", "--no-align", "--command", READ_ONLY_ROWS)


def server_configuration(endpoints: Endpoints, licensing_mode: str, fixture: dict[str, str]) -> dict[str, str]:
    return {
        "ASPNETCORE_ENVIRONMENT": "Development",
        "Licensing__Mode": licensing_mode,
        "ConnectionStrings__DefaultConnection":
            f"Host={DATABASE_CONTAINER};Database={DATABASE};Username={DATABASE_ROLE};Password=unused",
        "Security__ConnectionEncryption__MasterKey": base64.b64encode(secrets.token_bytes(32)).decode(),
        "Security__ConnectionEncryption__Salt": base64.b64encode(secrets.token_bytes(16)).decode(),
        "HONUA_ADMIN_PASSWORD": secrets.token_urlsafe(24),
        "Public__BaseUrl": endpoints.http,
        # Plaintext gRPC needs an HTTP/2-only endpoint, because HTTP/2 negotiation requires TLS.
        "Kestrel__Endpoints__Http__Url": "http://+:8080",
        "Kestrel__Endpoints__Http__Protocols": "Http1",
        "Kestrel__Endpoints__Grpc__Url": "http://+:8081",
        "Kestrel__Endpoints__Grpc__Protocols": "Http2",
        "Geocoding__Providers__Nominatim__Enabled": "false",
        "Capabilities__Experimental__realtime.feature-streams__Enabled": "true",
        "Capabilities__Experimental__versioning.branch__Enabled": "true",
        "Capabilities__Experimental__sync.offline__Enabled": "true",
        **fixture,
    }


def answers_ready(url: str) -> bool:
    try:
        with urllib.request.urlopen(f"{url}/healthz/ready", timeout=5) as response:
            return response.status == 200
    except (http.client.HTTPException, OSError):
        return False


def start_server(image: str, endpoints: Endpoints, configuration: dict[str, str]) -> None:
    # Passing names only keeps the generated secrets out of the process list.
    names = [argument for name in configuration for argument in ("--env", name)]
    run("docker", "run", "--detach", "--name", SERVER_CONTAINER, "--network", NETWORK,
        "--publish", f"127.0.0.1:{endpoints.http_port}:8080",
        "--publish", f"127.0.0.1:{endpoints.grpc_port}:8081",
        # The suites use the local geocoder only, so the public one must be unreachable.
        "--add-host", "nominatim.openstreetmap.org:127.0.0.1",
        *names, image, env={**os.environ, **configuration})
    wait_until(lambda: answers_ready(endpoints.http), "requests", SERVER_CONTAINER)


def install_psql(directory: Path) -> None:
    """Provide the psql command the overlay seeder calls, backed by the database container."""
    directory.mkdir(parents=True, exist_ok=True)
    command = directory / "psql"
    command.write_text(
        "#!/bin/sh\n"
        f'exec docker exec {DATABASE_CONTAINER} psql --username {DATABASE_ROLE} --dbname {DATABASE} "$@"\n',
        encoding="utf-8")
    command.chmod(command.stat().st_mode | stat.S_IXUSR)


def seed_overlay(source: Path, endpoints: Endpoints, api_key: str) -> None:
    receipt = source / "overlay-receipt.json"
    install_psql(source / "bin")
    run(sys.executable, str(source / OVERLAY_SEEDER), "--apply",
        "--base-url", endpoints.http, "--receipt", str(receipt),
        env={**os.environ, "PATH": f"{source / 'bin'}{os.pathsep}{os.environ['PATH']}",
             "HONUA_PROTOCOL_FIXTURE_TARGET": "ephemeral", "HONUA_ADMIN_PASSWORD": api_key,
             "PGHOST": DATABASE_CONTAINER, "PGUSER": DATABASE_ROLE, "PGDATABASE": DATABASE, "PGPASSWORD": "unused"})


def advertised_wfs_type(capabilities: bytes) -> str:
    """Read the first feature type name from a WFS capabilities document."""
    name = ElementTree.fromstring(capabilities).find(".//{*}FeatureTypeList/{*}FeatureType/{*}Name")
    if name is None or not (name.text or "").strip():
        raise StartError("the WFS capabilities document advertises no feature type")
    return name.text.strip()


def read_wfs_type(endpoints: Endpoints) -> str:
    query = urllib.parse.urlencode({"SERVICE": "WFS", "VERSION": "2.0.0", "REQUEST": "GetCapabilities"})
    with urllib.request.urlopen(f"{endpoints.http}/wfs?{query}", timeout=30) as response:
        return advertised_wfs_type(response.read())


def client_environment(endpoints: Endpoints, source: Path, api_key: str) -> dict[str, str]:
    return {
        **overlay_values(source, "--client-env"),
        "HONUA_PROTOCOL_EXTERNAL_BASE_URL": endpoints.http,
        "HONUA_PROTOCOL_GRPC_BASE_URL": endpoints.grpc,
        "HONUA_PROTOCOL_API_KEY": api_key,
        "HONUA_PROTOCOL_LAYER_ID": "0",
        "HONUA_PROTOCOL_OGC_COLLECTION_ID": "0",
        "HONUA_PROTOCOL_WFS_TYPENAME": read_wfs_type(endpoints),
        "HONUA_PROTOCOL_GEOCODE_LOCATOR": overlay_values(source, "--server-env")["Geocoding__LocatorName"],
        "HONUA_PROTOCOL_FEATURESERVER_EDITS_SUPPORTED": "true",
        "HONUA_PROTOCOL_FEATURESERVER_EDIT_ADD_ATTRIBUTES_JSON": '{"name":"sdk-live-add"}',
        "HONUA_PROTOCOL_FEATURESERVER_EDIT_UPDATE_ATTRIBUTES_JSON": '{"name":"sdk-live-update"}',
    }


def append_values(path: Path | None, values: dict[str, str]) -> None:
    for name, value in values.items():
        if any(character in value for character in "\r\n"):
            raise StartError(f"the value of {name} has more than one line")
    if path is not None:
        with path.open("a", encoding="utf-8") as stream:
            stream.writelines(f"{name}={value}\n" for name, value in values.items())


def start(args: argparse.Namespace) -> None:
    endpoints = Endpoints(args.http_port, args.grpc_port)
    selection = pull(select_server(args.image, args.seed_ref, args.fixture_revision))
    source = args.work_dir.resolve()
    fixture_revision = fetch_fixture(selection, source)
    configuration = server_configuration(endpoints, args.licensing_mode, overlay_values(source, "--server-env"))
    api_key = configuration["HONUA_ADMIN_PASSWORD"]
    if os.environ.get("GITHUB_ACTIONS") == "true":
        print(f"::add-mask::{api_key}", flush=True)

    docker("network", "create", NETWORK)
    start_database(source)
    psql("--command", "CREATE EXTENSION IF NOT EXISTS postgis; CREATE EXTENSION IF NOT EXISTS postgis_raster;")
    start_server(selection.image, endpoints, configuration)
    psql("--file", str(source / BASE_SEED))
    run_local_seed(OFFLINE_SYNC_SEED, source)
    read_only_rows = seed_read_only_service(source)
    seed_overlay(source, endpoints, api_key)

    append_values(args.env_file, {
        **client_environment(endpoints, source, api_key), "HONUA_PROTOCOL_READ_ONLY_ROWS_JSON": read_only_rows})
    append_values(args.output_file, {
        "server-image": selection.image, "seed-ref": selection.seed_ref, "fixture-revision": fixture_revision})
    print(f"honua-server {selection.image} is ready with seed {selection.seed_ref}")


def stop(args: argparse.Namespace) -> None:
    args.log_dir.mkdir(parents=True, exist_ok=True)
    for container in (SERVER_CONTAINER, DATABASE_CONTAINER):
        with (args.log_dir / f"{container}.log").open("wb") as log:
            subprocess.run(["docker", "logs", container], stdout=log, stderr=subprocess.STDOUT)
        subprocess.run(["docker", "rm", "--force", "--volumes", container], stdout=subprocess.DEVNULL)
    subprocess.run(["docker", "network", "rm", NETWORK], stdout=subprocess.DEVNULL)


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    start_command = commands.add_parser("start")
    start_command.add_argument("--image", default="", help="Server image; the pinned image when empty.")
    start_command.add_argument("--seed-ref", default="", help="honua-server commit of the seed; the image's commit when empty.")
    start_command.add_argument("--fixture-revision", default="", help="Expected sha256 of the seed.")
    start_command.add_argument("--licensing-mode", default="Disabled", choices=("Disabled", "Enabled"))
    start_command.add_argument("--work-dir", type=Path, required=True)
    start_command.add_argument("--http-port", type=int, default=8080)
    start_command.add_argument("--grpc-port", type=int, default=8081)
    start_command.add_argument("--env-file", type=Path, help="Receives the HONUA_PROTOCOL_* client settings.")
    start_command.add_argument("--output-file", type=Path, help="Receives the image, seed ref and seed digest.")
    stop_command = commands.add_parser("stop")
    stop_command.add_argument("--log-dir", type=Path, required=True)
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    try:
        {"start": start, "stop": stop}[args.command](args)
    except (StartError, OSError, KeyError, ValueError, ElementTree.ParseError) as error:
        print(f"::error::honua-server test setup failed: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

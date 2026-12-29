from __future__ import annotations

import hashlib
import http.client
import importlib.util
import json
import sys
import tempfile
import unittest
import urllib.error
from argparse import Namespace
from pathlib import Path
from types import SimpleNamespace
from unittest import mock


ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("honua_test_server", ROOT / "scripts/honua_test_server.py")
assert SPEC and SPEC.loader
MODULE = importlib.util.module_from_spec(SPEC)
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)

PINS = json.loads((ROOT / "certification/candidate-pins.json").read_text(encoding="utf-8"))
PINNED_IMAGE = "ghcr.io/honua-io/honua-server@" + PINS["serverImageDigest"]
OTHER_IMAGE = "ghcr.io/honua-io/honua-server@sha256:" + "a" * 64
OTHER_COMMIT = "b" * 40
SEED = b"SELECT 1;\n"
SEED_DIGEST = "sha256:" + hashlib.sha256(SEED).hexdigest()
MANIFEST = {"coreFixture": {"path": "core.json"}, "inputs": [{"path": "routing.sql"}]}
CAPABILITIES = b"""<wfs:WFS_Capabilities xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:ows="http://www.opengis.net/ows/1.1">
  <ows:ServiceIdentification><ows:Name>not a feature type</ows:Name></ows:ServiceIdentification>
  <wfs:FeatureTypeList><wfs:FeatureType><wfs:Name>honua:first</wfs:Name></wfs:FeatureType>
  <wfs:FeatureType><wfs:Name>honua:second</wfs:Name></wfs:FeatureType></wfs:FeatureTypeList>
</wfs:WFS_Capabilities>"""


class FakeHost:
    """Records every external effect of a start, in order."""

    def __init__(self, ready: bool = True, failing: str = "", revision: str = OTHER_COMMIT):
        self.events: list[str] = []
        self.commands: list[tuple[str, ...]] = []
        self.ready = ready
        self.failing = failing
        self.revision = revision

    def run(self, *command: str, **_options) -> str:
        event = self.name(command)
        self.events.append(event)
        self.commands.append(command)
        if event == self.failing:
            raise MODULE.StartError(f"{event} failed")
        if event == "inspect-image":
            return json.dumps([{"Config": {"Labels": {"org.opencontainers.image.revision": self.revision}},
                                "RepoDigests": [OTHER_IMAGE]}])
        if event == "overlay-values":
            return json.dumps({"Geocoding__LocatorName": "Streets", "HONUA_PROTOCOL_SERVICE_NAME": "test_service"})
        return "true"

    @staticmethod
    def name(command: tuple[str, ...]) -> str:
        text = " ".join(command)
        for marker, event in (("docker pull", "pull"), ("image inspect", "inspect-image"),
                              ("network create", "network"), (MODULE.DATABASE_IMAGE, "database"),
                              ("CREATE EXTENSION IF NOT EXISTS postgis; CREATE EXTENSION IF NOT EXISTS postgis_raster;", "extensions"), (f"--name {MODULE.SERVER_CONTAINER}", "server"),
                              ("--apply", "overlay"), ("-env", "overlay-values"), ("base-schema.sql", "seed")):
            if marker in text and (event != "overlay-values" or MODULE.OVERLAY_VERIFIER in text):
                return event
        return "container-state"

    def fetch(self, _seed_ref: str, path: str, _destination: Path) -> bytes:
        self.events.append("fetch")
        return SEED if path == MODULE.BASE_SEED else json.dumps(MANIFEST).encode()

    def answers_ready(self, _url: str) -> bool:
        self.events.append("ready" if self.ready else "not-ready")
        return self.ready


class ReadinessTests(unittest.TestCase):
    def test_only_an_ok_answer_from_the_ready_check_counts(self):
        for status, expected in ((200, True), (204, False), (503, False)):
            with self.subTest(status), mock.patch.object(MODULE.urllib.request, "urlopen") as urlopen:
                urlopen.return_value.__enter__.return_value.status = status
                self.assertEqual(expected, MODULE.answers_ready("http://localhost:8080"))
                self.assertEqual("http://localhost:8080/healthz/ready", urlopen.call_args.args[0])

    def test_a_refused_connection_or_a_broken_reply_is_not_ready(self):
        for error in (ConnectionRefusedError(), http.client.BadStatusLine("")):
            with self.subTest(error), mock.patch.object(MODULE.urllib.request, "urlopen", side_effect=error):
                self.assertFalse(MODULE.answers_ready("http://localhost:8080"))


class PublishedValueTests(unittest.TestCase):
    def test_a_value_with_a_line_break_is_refused(self):
        with tempfile.TemporaryDirectory() as directory:
            target = Path(directory) / "env"
            with self.assertRaises(MODULE.StartError):
                MODULE.append_values(target, {"TYPE": "first\nOTHER=second"})
            self.assertFalse(target.exists())


class StartTests(unittest.TestCase):
    def start(self, host: FakeHost, **overrides):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        root = Path(directory.name)
        args = Namespace(**{
            "image": OTHER_IMAGE, "seed_ref": OTHER_COMMIT, "fixture_revision": SEED_DIGEST,
            "licensing_mode": "Disabled", "work_dir": root, "http_port": 8080, "grpc_port": 8081,
            "env_file": root / "client.env", "output_file": root / "outputs", **overrides})
        clock = iter(range(0, 10_000, 10))
        with mock.patch.multiple(
                MODULE, run=host.run, fetch_source=host.fetch, answers_ready=host.answers_ready,
                read_wfs_type=lambda _endpoints: "honua:first",
                time=SimpleNamespace(monotonic=lambda: next(clock), sleep=lambda _seconds: None)), \
                mock.patch.object(MODULE.subprocess, "run", return_value=SimpleNamespace(returncode=0)):
            try:
                MODULE.start(args)
            except MODULE.StartError as error:
                return error, args
        return None, args

    def assert_nothing_published(self, args):
        self.assertFalse(args.env_file.exists())
        self.assertFalse(args.output_file.exists())

    def test_extensions_then_server_then_readiness_then_seed_then_overlay(self):
        host = FakeHost()
        error, args = self.start(host)
        self.assertIsNone(error)
        order = [event for event in host.events
                 if event in {"extensions", "server", "ready", "seed", "overlay"}]
        self.assertEqual(["extensions", "server", "ready", "seed", "overlay"], order)
        published = dict(line.split("=", 1) for line in args.output_file.read_text().splitlines())
        self.assertEqual({"server-image": OTHER_IMAGE, "seed-ref": OTHER_COMMIT,
                          "fixture-revision": SEED_DIGEST}, published)

    def test_fetch_source_retries_transient_503_before_succeeding(self):
        attempts = 0
        response = mock.MagicMock()
        response.__enter__.return_value.read.return_value = b"ok"

        def fake_urlopen(_url, timeout=60):
            nonlocal attempts
            attempts += 1
            if attempts == 1:
                raise urllib.error.HTTPError(_url, 503, "Backend.max_conn reached", None, None)
            return response

        with tempfile.TemporaryDirectory() as tmp, \
                mock.patch.object(MODULE.urllib.request, "urlopen", side_effect=fake_urlopen), \
                mock.patch.object(MODULE.time, "sleep") as sleep:
            data = MODULE.fetch_source(OTHER_COMMIT, "tests/seed/base-schema.sql", Path(tmp))

        self.assertEqual(b"ok", data)
        self.assertEqual(2, attempts)
        sleep.assert_called_once_with(MODULE.FETCH_RETRY_DELAYS_SECONDS[0])

    def test_fetch_source_does_not_retry_permanent_404(self):
        attempts = 0

        def fake_urlopen(_url, timeout=60):
            nonlocal attempts
            attempts += 1
            raise urllib.error.HTTPError(_url, 404, "Not Found", None, None)

        with tempfile.TemporaryDirectory() as tmp, \
                mock.patch.object(MODULE.urllib.request, "urlopen", side_effect=fake_urlopen), \
                mock.patch.object(MODULE.time, "sleep") as sleep:
            with self.assertRaises(urllib.error.HTTPError):
                MODULE.fetch_source(OTHER_COMMIT, "tests/seed/missing.sql", Path(tmp))

        self.assertEqual(1, attempts)
        sleep.assert_not_called()

    def test_the_test_service_allows_replicas_before_clients_start(self):
        host = FakeHost()
        _, args = self.start(host)
        seeds = [command[-1] for command in host.commands if "--file" in command]
        copied = next((seed for seed in seeds if seed.endswith("offline-sync.sql")), None)
        self.assertIsNotNone(copied)
        self.assertIn("ARRAY['Sync']", Path(copied).read_text())

    def test_clients_receive_the_address_credentials_and_fixture_identifiers(self):
        host = FakeHost()
        _, args = self.start(host)
        client = dict(line.split("=", 1) for line in args.env_file.read_text().splitlines())
        self.assertEqual("http://localhost:8080", client["HONUA_PROTOCOL_EXTERNAL_BASE_URL"])
        self.assertEqual("http://localhost:8081", client["HONUA_PROTOCOL_GRPC_BASE_URL"])
        self.assertEqual("honua:first", client["HONUA_PROTOCOL_WFS_TYPENAME"])
        self.assertEqual("test_service", client["HONUA_PROTOCOL_SERVICE_NAME"])
        self.assertEqual("Streets", client["HONUA_PROTOCOL_GEOCODE_LOCATOR"])
        self.assertTrue(client["HONUA_PROTOCOL_API_KEY"])
        for command in host.commands:
            self.assertNotIn(client["HONUA_PROTOCOL_API_KEY"], " ".join(command))

    def test_wrong_seed_bytes_refuse_before_any_container_starts(self):
        host = FakeHost()
        error, args = self.start(host, fixture_revision="sha256:" + "0" * 64)
        self.assertIn("seed digest does not match", str(error))
        self.assertFalse({"network", "database", "server"} & set(host.events))
        self.assert_nothing_published(args)

    def test_unready_server_is_never_seeded(self):
        host = FakeHost(ready=False)
        error, args = self.start(host)
        self.assertIn("still not ready", str(error))
        self.assertIn("not-ready", host.events)
        self.assertNotIn("seed", host.events)
        self.assert_nothing_published(args)

    def test_failed_seed_or_overlay_publishes_nothing(self):
        for step in ("seed", "overlay"):
            with self.subTest(step):
                error, args = self.start(FakeHost(failing=step))
                self.assertIn(step, str(error))
                self.assert_nothing_published(args)

    def test_the_public_geocoder_is_unreachable_and_licensing_is_as_requested(self):
        host = FakeHost()
        self.start(host)
        server = next(command for command in host.commands if FakeHost.name(command) == "server")
        self.assertIn("nominatim.openstreetmap.org:127.0.0.1", server)
        configuration = MODULE.server_configuration(MODULE.Endpoints(1, 2), "Enabled", {"Routing__Provider": "local"})
        self.assertEqual("Enabled", configuration["Licensing__Mode"])
        self.assertEqual("false", configuration["Geocoding__Providers__Nominatim__Enabled"])
        self.assertEqual("true", configuration["Capabilities__Experimental__realtime.feature-streams__Enabled"])
        self.assertEqual("true", configuration["Capabilities__Experimental__versioning.branch__Enabled"])
        self.assertEqual("true", configuration["Capabilities__Experimental__sync.offline__Enabled"])
        self.assertEqual("local", configuration["Routing__Provider"])


class SelectionTests(unittest.TestCase):
    def test_default_is_the_one_pinned_server_and_its_seed(self):
        self.assertEqual(
            MODULE.ServerSelection(PINNED_IMAGE, PINS["serverSourceSha"], PINS["fixtureRevision"]),
            MODULE.select_server("", "", ""))

    def test_seed_without_its_image_is_refused(self):
        for seed_ref, fixture_revision in ((OTHER_COMMIT, ""), ("", SEED_DIGEST)):
            with self.subTest(seed_ref=seed_ref), self.assertRaises(MODULE.StartError):
                MODULE.select_server("", seed_ref, fixture_revision)

    def pull(self, image: str, seed_ref: str, revision: str = OTHER_COMMIT):
        with mock.patch.object(MODULE, "run", FakeHost(revision=revision).run):
            return MODULE.pull(MODULE.ServerSelection(image, seed_ref, ""))

    def test_tag_resolves_to_its_digest_and_recorded_commit(self):
        resolved = self.pull("ghcr.io/honua-io/honua-server:nightly", "")
        self.assertEqual((OTHER_IMAGE, OTHER_COMMIT), (resolved.image, resolved.seed_ref))

    def test_explicit_seed_ref_wins_and_a_missing_commit_is_refused(self):
        self.assertEqual("c" * 40, self.pull(OTHER_IMAGE, "c" * 40).seed_ref)
        with self.assertRaises(MODULE.StartError):
            self.pull(OTHER_IMAGE, "", revision="")


class CapabilitiesTests(unittest.TestCase):
    def test_first_feature_type_is_read_from_the_document(self):
        self.assertEqual("honua:first", MODULE.advertised_wfs_type(CAPABILITIES))

    def test_document_without_a_feature_type_is_refused(self):
        with self.assertRaises(MODULE.StartError):
            MODULE.advertised_wfs_type(b"<Capabilities><FeatureTypeList /></Capabilities>")


if __name__ == "__main__":
    unittest.main()

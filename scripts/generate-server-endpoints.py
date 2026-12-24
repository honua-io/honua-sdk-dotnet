#!/usr/bin/env python3
"""Write the route list of one honua-server commit to contracts/fixtures/server-endpoints.v1.json.

Usage: generate-server-endpoints.py --server-repository PATH [--revision SHA] [--output PATH]

The admin routes come from the server's admin OpenAPI document, with their query names and request
bodies: the endpoint registry also lists admin routes that only refuse a verb. All other routes come
from the registry, and a few request bodies from their source types. The revision defaults to the
server pinned in certification/candidate-pins.json.
"""

from __future__ import annotations

import argparse
import functools
import json
import re
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PINS = ROOT / "certification" / "candidate-pins.json"
OUTPUT = ROOT / "contracts" / "fixtures" / "server-endpoints.v1.json"

ADMIN_PREFIX = "/api/v1/admin"
ADMIN_DOCUMENT = "docs/developer/api-specs/admin-api.json"
UNDOCUMENTED_ADMIN_ROUTES = "docs/developer/api-specs/admin-api.undocumented.json"
CONSOLE_MODELS = "src/Honua.Server/Features/Console/Models"
SHARE = "/api/v1/console/content/{id}/share"
# Bodies that the OpenAPI document leaves out, or describes with members missing.
SOURCE_REQUESTS = {
    ("PUT", f"{SHARE}/access"): (CONSOLE_MODELS, "UpdateShareAccessRequest"),
    ("POST", f"{SHARE}/link"): (CONSOLE_MODELS, "MintPublicLinkRequest"),
    ("PUT", f"{SHARE}/embed"): (CONSOLE_MODELS, "SetEmbedRequest"),
    ("POST", f"{SHARE}/embed"): (CONSOLE_MODELS, "MintEmbedTokenRequest"),
    ("PUT", "/api/v1/console/content/{id}/open-data"): (CONSOLE_MODELS, "UpdateOpenDataPageRequest"),
    ("POST", f"{ADMIN_PREFIX}/import/upload-url"): ("src/Honua.Import/Features/FileImport", "ImportUrlImportRequest"),
}

ROUTE = re.compile(r'new\("(?P<method>[A-Z]+)",\s*"(?P<path>/[^"]*)"\)')
PROPERTY = re.compile(
    r"(?P<attributes>(?:\[[^\n]*\]\s*)*)public (?P<required>required )?[\w<>\[\]?., ]+? (?P<name>\w+) \{ get; init; \}")
WIRE_NAME = re.compile(r'JsonPropertyName\("([^"]+)"\)')


class ServerSource:
    def __init__(self, repository: Path, revision: str) -> None:
        self._git = ["git", "-C", str(repository)]
        self.revision = self._run("rev-parse", f"{revision}^{{commit}}").strip()

    def read(self, path: str) -> str:
        return self._run("show", f"{self.revision}:{path}")

    def files(self, folder: str) -> list[str]:
        return self._run("ls-tree", "-r", "--name-only", self.revision, folder).splitlines()

    def _run(self, *arguments: str) -> str:
        return subprocess.run([*self._git, *arguments], check=True, capture_output=True, text=True).stdout


def resolve(document: dict, node: dict) -> dict:
    while "$ref" in node:
        node = functools.reduce(dict.__getitem__, node["$ref"].removeprefix("#/").split("/"), document)
    return node


def json_body(document: dict, operation: dict) -> dict | None:
    content = resolve(document, operation.get("requestBody", {})).get("content", {})
    schema = resolve(document, content.get("application/json", {}).get("schema", {}))
    if "properties" not in schema or schema.get("additionalProperties") not in (None, False):
        return None
    return {"properties": sorted(schema["properties"]), "required": sorted(schema.get("required", []))}


def admin_endpoints(server: ServerSource) -> list[dict]:
    document = json.loads(server.read(ADMIN_DOCUMENT))
    endpoints = []
    for path, item in document["paths"].items():
        shared = item.get("parameters", [])
        for method, operation in item.items():
            if method not in ("get", "post", "put", "patch", "delete", "head"):
                continue
            parameters = [resolve(document, entry) for entry in [*shared, *operation.get("parameters", [])]]
            endpoint = {
                "method": method.upper(),
                "path": ADMIN_PREFIX + path,
                "query": sorted({entry["name"] for entry in parameters if entry["in"] == "query"}),
            }
            if body := json_body(document, operation):
                endpoint["body"] = body
            endpoints.append(endpoint)
    undocumented = json.loads(server.read(UNDOCUMENTED_ADMIN_ROUTES))["routes"]
    return endpoints + [
        {"method": route["method"], "path": route["path"]}
        for route in undocumented
        if route["reason"] == "private-interactive-approval"
    ]


def source_body(server: ServerSource, folder: str, type_name: str) -> dict:
    declaration = re.compile(rf"(?:class|record) {type_name}\s*\{{(?P<members>.*?)\n\}}", re.DOTALL)
    for path in server.files(folder):
        if found := declaration.search(server.read(path)):
            break
    else:
        raise SystemExit(f"{type_name} is not in {folder} of {server.revision}.")
    properties, required = [], []
    for member in PROPERTY.finditer(found["members"]):
        wire = WIRE_NAME.search(member["attributes"])
        name = wire[1] if wire else member["name"][0].lower() + member["name"][1:]
        properties.append(name)
        if member["required"]:
            required.append(name)
    return {"properties": sorted(properties), "required": sorted(required)}


def registered_routes(server: ServerSource) -> set[tuple[str, str]]:
    registries = [path for path in server.files("src/Honua.Server/") if "/EndpointRegistry" in path]
    return {(found["method"], found["path"]) for path in registries for found in ROUTE.finditer(server.read(path))}


def endpoints_of(server: ServerSource) -> list[dict]:
    endpoints = admin_endpoints(server)
    for method, path in registered_routes(server):
        if path.startswith(ADMIN_PREFIX + "/"):
            continue
        endpoints.append({"method": method, "path": path})
    for endpoint in endpoints:
        if source := SOURCE_REQUESTS.get((endpoint["method"], endpoint["path"])):
            endpoint["body"] = source_body(server, *source)
    return sorted(endpoints, key=lambda endpoint: (endpoint["path"], endpoint["method"]))


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--server-repository", type=Path, required=True)
    parser.add_argument("--revision", default=json.loads(PINS.read_text())["serverSourceSha"])
    parser.add_argument("--output", type=Path, default=OUTPUT)
    options = parser.parse_args()

    server = ServerSource(options.server_repository, options.revision)
    lines = ",\n".join("    " + json.dumps(endpoint) for endpoint in endpoints_of(server))
    options.output.write_text(
        '{\n  "schemaVersion": "1.0.0",\n  "sourceRepository": "honua-io/honua-server",\n'
        f'  "sourceRevision": "{server.revision}",\n  "endpoints": [\n{lines}\n  ]\n}}\n')


if __name__ == "__main__":
    main()

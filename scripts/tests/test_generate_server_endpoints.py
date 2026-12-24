from __future__ import annotations

import importlib.util
import json
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("generate_server_endpoints", ROOT / "scripts/generate-server-endpoints.py")
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)

LINK = """
internal sealed record MintPublicLinkRequest
{
    [JsonPropertyName("expires")]
    public DateTimeOffset? ExpiresAt { get; init; }
    public required string Name { get; init; }
}
"""


class FakeServer:
    revision = "0" * 40

    def __init__(self, files: dict[str, str]) -> None:
        self._files = files

    def read(self, path: str) -> str:
        return self._files[path]

    def files(self, folder: str) -> list[str]:
        return [path for path in self._files if path.startswith(folder)]


class ServerEndpointTests(unittest.TestCase):
    def endpoints(self) -> dict[tuple[str, str], dict]:
        document = {
            "components": {"schemas": {"Scan": {"properties": {"b": {}, "a": {}}, "required": ["b"]}}},
            "paths": {"/scan": {
                "parameters": [{"in": "query", "name": "page"}, {"in": "header", "name": "etag"}],
                "post": {"requestBody": {"content": {"application/json": {"schema": {"$ref": "#/components/schemas/Scan"}}}}},
            }},
        }
        undocumented = {"routes": [
            {"method": "POST", "path": "/api/v1/admin/approve", "reason": "private-interactive-approval"},
            {"method": "GET", "path": "/api/v1/admin/refused", "reason": "retired"},
        ]}
        registry = '''new("POST", "/api/v1/console/content/{id}/share/link"), new("GET", "/api/v1/admin/refused")'''
        server = FakeServer({
            MODULE.ADMIN_DOCUMENT: json.dumps(document),
            MODULE.UNDOCUMENTED_ADMIN_ROUTES: json.dumps(undocumented),
            "src/Honua.Server/EndpointRegistry.cs": registry,
            f"{MODULE.CONSOLE_MODELS}/Link.cs": LINK,
        })
        return {(entry["method"], entry["path"]): entry for entry in MODULE.endpoints_of(server)}

    def test_admin_routes_come_from_the_document_and_others_from_the_registry(self) -> None:
        self.assertEqual({
            ("POST", "/api/v1/admin/approve"),
            ("POST", "/api/v1/admin/scan"),
            ("POST", "/api/v1/console/content/{id}/share/link"),
        }, set(self.endpoints()))

    def test_query_names_and_bodies_are_listed(self) -> None:
        endpoints = self.endpoints()
        scan = endpoints["POST", "/api/v1/admin/scan"]
        self.assertEqual((["page"], {"properties": ["a", "b"], "required": ["b"]}), (scan["query"], scan["body"]))
        self.assertEqual({"properties": ["expires", "name"], "required": ["name"]},
                         endpoints["POST", "/api/v1/console/content/{id}/share/link"]["body"])

    def test_a_request_type_that_the_server_lost_stops_the_script(self) -> None:
        with self.assertRaises(SystemExit):
            MODULE.source_body(FakeServer({}), MODULE.CONSOLE_MODELS, "MintPublicLinkRequest")


if __name__ == "__main__":
    unittest.main()

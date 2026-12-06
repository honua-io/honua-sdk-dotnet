from __future__ import annotations

from pathlib import Path
import re
import unittest


ROOT = Path(__file__).resolve().parents[2]
QUICKSTART_DOCS = (ROOT / "README.md", ROOT / "docs" / "quickstart.md")

# The server quickstart (honua-server scripts/docker/compose_quickstart.py) serves HTTP and gRPC
# on these loopback ports and writes the admin password to this file.
SERVER_QUICKSTART_HTTP = "http://localhost:18080"
SERVER_QUICKSTART_GRPC = "http://localhost:18081"
SERVER_QUICKSTART_ADMIN_PASSWORD = "secrets/honua_admin_password"

EXPORT = re.compile(r'^export (HONUA_URL|HONUA_GRPC_URL)="(http://localhost:\d+)"', re.MULTILINE)


class QuickstartServerDefaultsTests(unittest.TestCase):
    def test_sample_addresses_match_the_server_quickstart(self) -> None:
        for doc in QUICKSTART_DOCS:
            exports = dict(EXPORT.findall(doc.read_text(encoding="utf-8")))
            with self.subTest(doc=doc.name):
                self.assertEqual(SERVER_QUICKSTART_HTTP, exports.get("HONUA_URL"))
                self.assertEqual(SERVER_QUICKSTART_GRPC, exports.get("HONUA_GRPC_URL"))

    def test_quickstart_names_the_server_quickstart_admin_password_file(self) -> None:
        text = (ROOT / "docs" / "quickstart.md").read_text(encoding="utf-8")
        self.assertIn(SERVER_QUICKSTART_ADMIN_PASSWORD, text)

    def test_samples_do_not_use_the_storage_id_as_a_layer_index(self) -> None:
        for doc in QUICKSTART_DOCS:
            with self.subTest(doc=doc.name):
                self.assertNotIn("HONUA_LAYER_ID", doc.read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()

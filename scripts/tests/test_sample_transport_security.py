from __future__ import annotations

import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
CERTIFICATE_BYPASS = re.compile(r"ServerCertificateCustomValidationCallback|DangerousAccept|RemoteCertificateValidationCallback|AcceptInvalidCert")
HANDLER = re.compile(r"new (?:HttpClientHandler|SocketsHttpHandler)\b(?P<rest>.{0,120})", re.DOTALL)


def sample_files() -> list[Path]:
    candidates = [ROOT / "README.md"]
    for folder in ("docs", "examples", "src"):
        patterns = ("*.md",) if folder == "src" else ("*.md", "*.cs", "*.json")
        for pattern in patterns:
            candidates.extend((ROOT / folder).rglob(pattern))
    return [path for path in candidates if not {"obj", "bin"} & set(path.relative_to(ROOT).parts)]


class SampleTransportSecurityTests(unittest.TestCase):
    def test_no_sample_disables_certificate_checks(self) -> None:
        found = [str(path.relative_to(ROOT)) for path in sample_files() if CERTIFICATE_BYPASS.search(path.read_text(encoding="utf-8"))]
        self.assertEqual([], found)

    def test_every_sample_handler_leaves_redirects_off(self) -> None:
        found = [
            str(path.relative_to(ROOT))
            for path in [*sample_files(), *(ROOT / "certification").rglob("*.cs")]
            for match in HANDLER.finditer(path.read_text(encoding="utf-8"))
            if "AllowAutoRedirect = false" not in match["rest"]
        ]
        self.assertEqual([], found)


if __name__ == "__main__":
    unittest.main()

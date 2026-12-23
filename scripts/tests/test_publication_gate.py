from __future__ import annotations

import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "ci"))

import publication_gate  # noqa: E402


def jobs_of(workflow: str) -> dict:
    return yaml.safe_load((ROOT / ".github/workflows" / workflow).read_text(encoding="utf-8"))["jobs"]


class PublicationWiringTests(unittest.TestCase):
    def test_publishing_needs_the_publication_gate_and_a_dry_run_shows_it(self) -> None:
        jobs = jobs_of("publish-dotnet-sdk.yml")
        gate = jobs["publication-gate"]
        self.assertNotIn("if", gate)
        self.assertIn('publication_gate.py --commit "${GITHUB_SHA}"', gate["steps"][-1]["run"])
        self.assertIn("publication-gate", jobs["publish-dotnet-packages"]["needs"])
        self.assertIn("needs.publication-gate.result == 'success' &&", jobs["publish-dotnet-packages"]["if"])

    def test_no_release_tag_is_made_before_the_gate(self) -> None:
        jobs = jobs_of("release-please.yml")
        self.assertIn("publication_gate.py --untagged-release", jobs["release-gate"]["steps"][-1]["run"])
        self.assertEqual("release-gate", jobs["release-please"]["needs"])
        self.assertNotIn("if", jobs["release-please"])
        self.assertEqual("release-please", jobs["publish"]["needs"])


class UntaggedReleaseTests(unittest.TestCase):
    def setUp(self) -> None:
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)
        self.git("init", "-q", "-b", "trunk")
        self.release = self.commit_version("8.0.0")

    def git(self, *arguments: str) -> str:
        return subprocess.check_output(
            ["git", "-c", "user.name=Test", "-c", "user.email=test@example.com", *arguments],
            cwd=self.root, text=True).strip()

    def commit_version(self, version: str) -> str:
        (self.root / publication_gate.MANIFEST).write_text(json.dumps({".": version}), encoding="utf-8")
        self.git("add", "-A")
        self.git("commit", "-qm", version)
        return self.git("rev-parse", "HEAD")

    def test_the_release_commit_is_checked_until_its_tag_exists(self) -> None:
        self.assertEqual(self.release, publication_gate.untagged_release_commit(self.root))
        self.git("commit", "--allow-empty", "-qm", "later work")
        self.assertEqual(self.release, publication_gate.untagged_release_commit(self.root))
        self.git("tag", "dotnet-sdk-v8.0.0", self.release)
        self.assertIsNone(publication_gate.untagged_release_commit(self.root))
        self.assertEqual(self.commit_version("8.0.1"), publication_gate.untagged_release_commit(self.root))


if __name__ == "__main__":
    unittest.main()

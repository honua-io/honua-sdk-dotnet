from __future__ import annotations

import unittest
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[2]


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

    def test_a_release_is_not_dispatched_before_the_gate(self) -> None:
        jobs = jobs_of("release-please.yml")
        gate = jobs["release-gate"]
        self.assertIn('publication_gate.py --commit "${GITHUB_SHA}"', gate["steps"][-1]["run"])
        self.assertEqual(jobs["publish"]["if"], gate["if"])
        self.assertIn("release-gate", jobs["publish"]["needs"])


if __name__ == "__main__":
    unittest.main()

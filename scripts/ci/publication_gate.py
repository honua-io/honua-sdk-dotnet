#!/usr/bin/env python3
"""Refuse to publish a commit that did not pass every gate."""
from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path

import nightly_health
from required_jobs import Commit, wait_for_failures
from workflow_runs import WorkflowRuns

ROOT = Path(__file__).resolve().parents[2]
MANIFEST = ".release-please-manifest.json"
MERGE_GATE = {"ci.yml": ["Merge Gate"]}


def untagged_release_commit(root: Path = ROOT) -> str | None:
    """The trunk commit that set the current version, while that version has no tag."""
    def git(*arguments: str) -> str:
        return subprocess.check_output(["git", *arguments], cwd=root, text=True).strip()

    version = json.loads((root / MANIFEST).read_text(encoding="utf-8"))["."]
    if git("tag", "--list", f"dotnet-sdk-v{version}"):
        return None
    return git("log", "-1", "--first-parent", "--format=%H", "--", MANIFEST)


def refusals(runs: WorkflowRuns, sha: str) -> list[str]:
    nightly = nightly_health.publication_refusal(nightly_health.pinned_runs(runs), datetime.now(timezone.utc))
    if nightly:
        return [nightly]
    return wait_for_failures(runs, MERGE_GATE, Commit(sha, "push"))


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repository", default=os.environ.get("GITHUB_REPOSITORY"))
    target = parser.add_mutually_exclusive_group(required=True)
    target.add_argument("--commit")
    target.add_argument("--untagged-release", action="store_true", help="Check the merged release that has no tag yet.")
    arguments = parser.parse_args(argv)

    sha = untagged_release_commit() if arguments.untagged_release else arguments.commit
    if sha is None:
        print("No release is waiting for its tag.")
        return 0
    failures = refusals(WorkflowRuns(arguments.repository), sha)
    for failure in failures:
        print(f"::error::Refusing to publish {sha}: {failure}")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())

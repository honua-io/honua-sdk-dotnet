#!/usr/bin/env python3
"""Refuse to publish a commit that did not pass every gate."""
from __future__ import annotations

import argparse
import os
import sys
from datetime import datetime, timezone

import nightly_health
from required_jobs import Commit, wait_for_failures
from workflow_runs import WorkflowRuns

MERGE_GATE = {"ci.yml": ["Merge Gate"]}


def refusals(runs: WorkflowRuns, sha: str) -> list[str]:
    nightly = nightly_health.publication_refusal(nightly_health.pinned_runs(runs), datetime.now(timezone.utc))
    if nightly:
        return [nightly]
    return wait_for_failures(runs, MERGE_GATE, Commit(sha, "push"))


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repository", default=os.environ.get("GITHUB_REPOSITORY"))
    parser.add_argument("--commit", required=True)
    arguments = parser.parse_args(argv)

    failures = refusals(WorkflowRuns(arguments.repository), arguments.commit)
    for failure in failures:
        print(f"::error::Refusing to publish {arguments.commit}: {failure}")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())

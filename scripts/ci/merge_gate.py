#!/usr/bin/env python3
"""The one check that a pull request must pass."""
from __future__ import annotations

import argparse
import json
import os
import sys
from datetime import datetime, timezone
from pathlib import Path

import nightly_health
from required_jobs import Commit, failed_needs, wait_for_failures
from workflow_runs import WorkflowRuns

GATE = Path(__file__).resolve().parents[2] / ".github/merge-gate.v1.json"


def job_failures(arguments: argparse.Namespace, runs: WorkflowRuns) -> list[str]:
    failures = failed_needs(json.loads(os.environ["NEEDS"]))
    if failures:
        return failures
    required = json.loads(GATE.read_text(encoding="utf-8"))["gatingJobs"]
    return wait_for_failures(runs, required, Commit(arguments.commit, arguments.event))


def nightly_failures(arguments: argparse.Namespace, runs: WorkflowRuns) -> list[str]:
    refusal = nightly_health.merge_refusal(
        nightly_health.pinned_runs(runs),
        datetime.now(timezone.utc),
        lambda: nightly_health.closes_open_issue(arguments.repository, arguments.pull_request),
    )
    return [refusal] if refusal else []


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repository", default=os.environ.get("GITHUB_REPOSITORY"))
    checks = parser.add_subparsers(required=True)
    jobs = checks.add_parser("jobs", help="Every gating job passed on the commit. Reads the needs context from NEEDS.")
    jobs.add_argument("--commit", required=True)
    jobs.add_argument("--event", required=True)
    jobs.set_defaults(failures=job_failures)
    nightly = checks.add_parser("nightly", help="The nightly run is healthy, or this pull request repairs it.")
    nightly.add_argument("--pull-request", type=int, required=True)
    nightly.set_defaults(failures=nightly_failures)
    arguments = parser.parse_args(argv)

    failures = arguments.failures(arguments, WorkflowRuns(arguments.repository))
    for failure in failures:
        print(f"::error::{failure}")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())

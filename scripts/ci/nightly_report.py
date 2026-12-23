#!/usr/bin/env python3
"""Report a nightly live run: evidence for the artifact, and one issue while it fails."""
from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
from dataclasses import asdict, dataclass
from pathlib import Path

from nightly_health import ISSUE_TITLE, open_issue

HARNESS_SURFACES = ("pins", "fixtures", "setup", "build", "server-start")
CONTRACT_SURFACES = ("schema", "live", "protocols")
PIN_ROWS = (("Fixtures", "fixture-version"), ("Server image", "server-image"), ("Seed commit", "server-seed-ref"))
SHARED_SCENARIOS = "Shared scenarios"
SOURCE_JOBS = {"Live tests": "LIVE_RESULT", "Offline sync histories": "HISTORIES_RESULT",
               SHARED_SCENARIOS: "SCENARIOS_RESULT"}
LABELS = ("bug", "area/infrastructure", "test")


@dataclass(frozen=True)
class ServerRun:
    name: str
    problem: str
    outputs: dict[str, str]

    @property
    def passed(self) -> bool:
        return not self.problem


def _failed(outputs: dict[str, str], surfaces: tuple[str, ...]) -> list[str]:
    states = {surface: outputs.get(f"{surface}-outcome") or "not run" for surface in surfaces}
    return [f"{surface} ({state})" for surface, state in states.items() if state != "success"]


def server_run(name: str, result: str, evidence: str) -> ServerRun:
    outputs = json.loads(evidence or "{}") or {}
    published = outputs.get("fixture-package-published")
    if outputs.get("verdict") == "clean" and result == "success":
        if published in ("true", "not-checked"):
            return ServerRun(name, "", outputs)
        problem = f"the Geospatial.Grpc package that matches the fixtures is not confirmed as published ({published})"
    elif not outputs.get("verdict"):
        problem = f"no verdict; the job ended as {result}"
    elif harness := _failed(outputs, HARNESS_SURFACES):
        problem = f"the harness failed before the SDK was judged: {', '.join(harness)}"
    else:
        problem = f"failing surfaces: {', '.join(_failed(outputs, CONTRACT_SURFACES)) or result}"
    return ServerRun(name, problem, outputs)


def report(runs: list[ServerRun], source_jobs: dict[str, str], run_url: str) -> str:
    lines = [f"- {run.name} server: {'passed' if run.passed else 'failed, ' + run.problem}" for run in runs]
    lines += [f"- {name}: {'passed' if result == 'success' else result or 'did not run'}" for name, result in source_jobs.items()]
    header = " | ".join(run.name for run in runs)
    pins = [
        f"| {label} | " + " | ".join(f"`{run.outputs.get(key) or 'unknown'}`" for run in runs) + " |"
        for label, key in PIN_ROWS
    ]
    return "\n".join([
        "## Nightly live suite", "", *lines, "",
        f"| Pin | {header} |", "| --- |" + " --- |" * len(runs), *pins, "",
        f"Run: {run_url}", "",
        "While the pinned server, the live tests or the histories fail, packages cannot be published. After 24 hours, "
        "only a pull request that closes this issue can merge. After the fix merges, run the suite again: "
        "`gh workflow run nightly.yml --ref trunk`.", "",
        "The newest server is an early warning, and the shared scenarios still have open issues. "
        "Neither blocks anything.", "",
    ])


def write(directory: Path) -> None:
    runs = [server_run(name, os.environ[f"{name.upper()}_RESULT"], os.environ[f"{name.upper()}_EVIDENCE"])
            for name in ("Pinned", "Newest")]
    source_jobs = {name: os.environ[variable] for name, variable in SOURCE_JOBS.items()}
    run_url = os.environ["RUN_URL"]
    directory.mkdir(parents=True, exist_ok=True)
    passed = all(run.passed for run in runs) and all(
        result == "success" for name, result in source_jobs.items() if name != SHARED_SCENARIOS)
    evidence = {"passed": passed, "runUrl": run_url, "servers": [asdict(run) for run in runs], "sourceJobs": source_jobs}
    (directory / "evidence.json").write_text(json.dumps(evidence, indent=2) + "\n", encoding="utf-8")
    (directory / "report.md").write_text(report(runs, source_jobs, run_url), encoding="utf-8")


def publish(directory: Path) -> None:
    """Keep exactly one open issue while a nightly run fails, and close it when one passes."""
    repository = os.environ["GITHUB_REPOSITORY"]
    passed = json.loads((directory / "evidence.json").read_text(encoding="utf-8"))["passed"]
    issue = open_issue(repository)
    body = ["--repo", repository, "--body-file", str(directory / "report.md")]
    if issue is None and passed:
        return
    if issue is None:
        labels = [argument for label in LABELS for argument in ("--label", label)]
        _gh("issue", "create", "--title", ISSUE_TITLE, *labels, *body)
        return
    _gh("issue", "comment", str(issue), *body)
    if passed:
        _gh("issue", "close", str(issue), "--repo", repository)


def _gh(*arguments: str) -> None:
    subprocess.run(["gh", *arguments], check=True)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("write", "publish"))
    parser.add_argument("--directory", type=Path, required=True)
    arguments = parser.parse_args(argv)
    {"write": write, "publish": publish}[arguments.action](arguments.directory)
    return 0


if __name__ == "__main__":
    sys.exit(main())

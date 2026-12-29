"""Decide whether the jobs that a commit must pass have passed."""
from __future__ import annotations

import time
from dataclasses import dataclass, field
from typing import Any, Callable

from workflow_runs import WorkflowRuns

POLL_SECONDS = 60
RUN_CREATION_SECONDS = 300
WAIT_SECONDS = 120 * 60


@dataclass(frozen=True)
class Commit:
    sha: str
    event: str


@dataclass
class Verdict:
    failed: list[str] = field(default_factory=list)
    unfinished: list[str] = field(default_factory=list)
    without_run: list[str] = field(default_factory=list)


@dataclass(frozen=True)
class Clock:
    now: Callable[[], float] = time.monotonic
    sleep: Callable[[float], None] = time.sleep


def failed_needs(needs: dict[str, Any]) -> list[str]:
    """Every needed job that did not succeed. A skipped or cancelled job did not succeed."""
    if not needs:
        return ["the gate needs no job"]
    return [f"{job}: {need['result']}" for job, need in sorted(needs.items()) if need["result"] != "success"]


def judge(runs: WorkflowRuns, required: dict[str, list[str]], commit: Commit) -> Verdict:
    verdict = Verdict()
    for workflow, names in sorted(required.items()):
        found = runs.newest_first(workflow, head_sha=commit.sha, event=commit.event)
        if not found:
            verdict.without_run.append(workflow)
            continue
        jobs = runs.jobs(found[0]["id"])
        for name in names:
            _judge_job(verdict, f"{workflow} / {name}", jobs.get(name), found[0])
    return verdict


def _judge_job(verdict: Verdict, label: str, job: dict[str, Any] | None, run: dict[str, Any]) -> None:
    if job is not None and job["status"] == "completed":
        if job["conclusion"] != "success":
            verdict.failed.append(f"{label}: {job['conclusion']}")
    elif run["status"] == "completed":
        verdict.failed.append(f"{label}: did not run")
    else:
        verdict.unfinished.append(label)


def wait_for_failures(
    runs: WorkflowRuns, required: dict[str, list[str]], commit: Commit, clock: Clock = Clock()
) -> list[str]:
    """Wait until every required job passed or one failed, and return what went wrong."""
    started = clock.now()
    while True:
        verdict = judge(runs, required, commit)
        waited = clock.now() - started
        if verdict.failed:
            return verdict.failed
        if verdict.without_run and waited >= RUN_CREATION_SECONDS:
            return [f"{workflow}: no {commit.event} run for {commit.sha}" for workflow in verdict.without_run]
        waiting = verdict.unfinished + verdict.without_run
        if not waiting:
            return []
        if waited >= WAIT_SECONDS:
            return [f"{label}: not finished" for label in waiting]
        print(f"Waiting for {', '.join(waiting)}", flush=True)
        clock.sleep(POLL_SECONDS)

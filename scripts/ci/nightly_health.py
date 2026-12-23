"""Decide what the nightly live suite allows, from its runs against the pinned server."""
from __future__ import annotations

from dataclasses import dataclass
from datetime import datetime, timedelta
from typing import Any, Callable, Iterable, Iterator

from workflow_runs import WorkflowRuns, gh_json

WORKFLOW = "nightly.yml"
PINNED_JOB = "Pinned server / Contract Conformance (pinned)"
# Runs from before one of these jobs existed do not have it. Such a run is judged by its other jobs.
SOURCE_JOBS = ("Shared scenarios / Live Reads, Writes and Offline Sync", "Offline Sync Histories")
ISSUE_TITLE = "Nightly live suite is failing"
ISSUE_AUTHOR = "github-actions%5Bbot%5D"
PUBLICATION_MAXIMUM_AGE = timedelta(hours=36)
MERGE_GRACE = timedelta(hours=24)
RERUN = f"Run it with: gh workflow run {WORKFLOW} --ref trunk"
CLOSING_ISSUES = """
query($owner: String!, $name: String!, $number: Int!) {
  repository(owner: $owner, name: $name) {
    pullRequest(number: $number) {
      closingIssuesReferences(first: 100) { nodes { number repository { nameWithOwner } } }
    }
  }
}
"""


@dataclass(frozen=True)
class PinnedRun:
    created_at: datetime
    passed: bool
    url: str


def pinned_runs(runs: WorkflowRuns) -> Iterator[PinnedRun]:
    """Completed nightly runs on trunk, newest first."""
    for run in runs.newest_first(WORKFLOW, branch="trunk", status="completed"):
        jobs = runs.jobs(run["id"])
        decisive = [jobs.get(PINNED_JOB), *(jobs[name] for name in SOURCE_JOBS if name in jobs)]
        yield PinnedRun(
            created_at=datetime.fromisoformat(run["created_at"].replace("Z", "+00:00")),
            passed=all(job is not None and job["conclusion"] == "success" for job in decisive),
            url=run["html_url"],
        )


def publication_refusal(history: Iterable[PinnedRun], now: datetime) -> str | None:
    latest = next(iter(history), None)
    if latest is None:
        return f"The nightly live suite has never run on trunk. {RERUN}"
    if not latest.passed:
        return f"The last nightly live suite failed: {latest.url}"
    if now - latest.created_at > PUBLICATION_MAXIMUM_AGE:
        hours = PUBLICATION_MAXIMUM_AGE // timedelta(hours=1)
        return f"The last nightly live suite is older than {hours} hours: {latest.url}. {RERUN}"
    return None


def red_since(history: Iterable[PinnedRun]) -> datetime | None:
    """Start of the first failing run after the last passing one."""
    first_failure = None
    for run in history:
        if run.passed:
            break
        first_failure = run.created_at
    return first_failure


def merge_refusal(history: Iterable[PinnedRun], now: datetime, is_the_fix: Callable[[], bool]) -> str | None:
    since = red_since(history)
    if since is None or now - since <= MERGE_GRACE or is_the_fix():
        return None
    return (
        f"The nightly live suite has failed since {since:%Y-%m-%d %H:%M} UTC. "
        f"Until it passes, only a pull request that closes the open issue '{ISSUE_TITLE}' can merge. {RERUN}"
    )


def open_issue(repository: str, api: Callable[..., Any] = gh_json) -> int | None:
    page = api(f"repos/{repository}/issues?state=open&creator={ISSUE_AUTHOR}&per_page=100")
    return next((issue["number"] for issue in page if issue["title"] == ISSUE_TITLE), None)


def closes_open_issue(repository: str, pull_request: int, api: Callable[..., Any] = gh_json) -> bool:
    issue = open_issue(repository, api)
    if issue is None:
        return False
    owner, name = repository.split("/")
    answer = api("graphql", "-f", f"query={CLOSING_ISSUES}", "-f", f"owner={owner}", "-f", f"name={name}",
                 "-F", f"number={pull_request}")
    closing = answer["data"]["repository"]["pullRequest"]["closingIssuesReferences"]["nodes"]
    return any(node["number"] == issue and node["repository"]["nameWithOwner"] == repository for node in closing)

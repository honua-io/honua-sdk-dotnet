"""Read workflow runs and their jobs through the GitHub CLI."""
from __future__ import annotations

import json
import subprocess
import time
from typing import Any, Callable
from urllib.parse import urlencode

ATTEMPTS = 4
RETRY_DELAY_SECONDS = 15


class NotFound(Exception):
    """GitHub has no such resource."""


def gh_json(*arguments: str) -> Any:
    for attempt in range(1, ATTEMPTS + 1):
        completed = subprocess.run(["gh", "api", *arguments], capture_output=True, text=True, check=False)
        if completed.returncode == 0:
            return json.loads(completed.stdout)
        if "HTTP 404" in completed.stderr:
            raise NotFound(arguments[0])
        if attempt < ATTEMPTS:
            time.sleep(RETRY_DELAY_SECONDS)
    raise RuntimeError(f"gh api {arguments[0]} failed: {completed.stderr.strip()}")


class WorkflowRuns:
    def __init__(self, repository: str, api: Callable[..., Any] = gh_json) -> None:
        self._repository = repository
        self._api = api

    def newest_first(self, workflow: str, **filters: str) -> list[dict[str, Any]]:
        """Runs of a workflow file. A file that trunk does not have yet has no runs."""
        query = urlencode({"per_page": 50, **filters})
        try:
            page = self._api(f"repos/{self._repository}/actions/workflows/{workflow}/runs?{query}")
        except NotFound:
            return []
        return sorted(page["workflow_runs"], key=lambda run: run["id"], reverse=True)

    def jobs(self, run_id: int) -> dict[str, dict[str, Any]]:
        """Jobs of the latest attempt of a run, by name."""
        page = self._api(f"repos/{self._repository}/actions/runs/{run_id}/jobs?per_page=100")
        return {job["name"]: job for job in page["jobs"]}

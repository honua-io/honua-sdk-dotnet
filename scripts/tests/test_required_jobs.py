from __future__ import annotations

import contextlib
import io
import json
import os
import sys
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "ci"))

import merge_gate  # noqa: E402
import required_jobs  # noqa: E402
from required_jobs import Clock, Commit  # noqa: E402
from workflow_runs import NotFound, WorkflowRuns  # noqa: E402

COMMIT = Commit("a" * 40, "pull_request")
REQUIRED = {"native-aot.yml": ["Native"], "docs.yml": ["Docs"]}


def job(status: str = "completed", conclusion: str | None = "success") -> dict:
    return {"status": status, "conclusion": conclusion}


class FakeRuns:
    """Workflow runs by file. Each entry is (run status, jobs by name), newest first."""

    def __init__(self, **runs: list[tuple[str, dict]]) -> None:
        self._runs = {f"{name.replace('_', '-')}.yml": entries for name, entries in runs.items()}
        self.filters: list[dict] = []

    def newest_first(self, workflow: str, **filters: str) -> list[dict]:
        self.filters.append(filters)
        return [{"id": (workflow, index), "status": status}
                for index, (status, _) in enumerate(self._runs.get(workflow, []))]

    def jobs(self, run_id: tuple[str, int]) -> dict:
        workflow, index = run_id
        return self._runs[workflow][index][1]


class FakeClock:
    def __init__(self, on_sleep=lambda: None) -> None:
        self.elapsed = 0.0
        self._on_sleep = on_sleep

    def clock(self) -> Clock:
        return Clock(now=lambda: self.elapsed, sleep=self._sleep)

    def _sleep(self, seconds: float) -> None:
        self.elapsed += seconds
        self._on_sleep()


def failures(runs: FakeRuns, clock: FakeClock | None = None) -> list[str]:
    with contextlib.redirect_stdout(io.StringIO()):
        return required_jobs.wait_for_failures(runs, REQUIRED, COMMIT, (clock or FakeClock()).clock())


class NeededJobTests(unittest.TestCase):
    def test_only_success_is_accepted(self) -> None:
        self.assertEqual([], required_jobs.failed_needs({"docs": {"result": "success"}}))
        for result in ("failure", "cancelled", "skipped"):
            with self.subTest(result):
                self.assertEqual([f"ai: {result}"], required_jobs.failed_needs(
                    {"docs": {"result": "success"}, "ai": {"result": result}}))

    def test_a_gate_without_jobs_fails(self) -> None:
        self.assertTrue(required_jobs.failed_needs({}))


class OtherWorkflowTests(unittest.TestCase):
    GREEN = ("completed", {"Native": job()})

    def test_every_job_passed(self) -> None:
        runs = FakeRuns(native_aot=[self.GREEN], docs=[("completed", {"Docs": job()})])
        self.assertEqual([], failures(runs))
        self.assertEqual({"head_sha": COMMIT.sha, "event": "pull_request"}, runs.filters[0])

    def test_a_failed_skipped_cancelled_or_absent_job_fails(self) -> None:
        cases = {"failure": {"Docs": job(conclusion="failure")}, "skipped": {"Docs": job(conclusion="skipped")},
                 "cancelled": {"Docs": job(conclusion="cancelled")}, "did not run": {}}
        for expected, jobs in cases.items():
            with self.subTest(expected):
                runs = FakeRuns(native_aot=[self.GREEN], docs=[("completed", jobs)])
                self.assertEqual([f"docs.yml / Docs: {expected}"], failures(runs))

    def test_the_newest_run_decides(self) -> None:
        passed, failed = ("completed", {"Docs": job()}), ("completed", {"Docs": job(conclusion="failure")})
        self.assertEqual([], failures(FakeRuns(native_aot=[self.GREEN], docs=[passed, failed])))
        self.assertTrue(failures(FakeRuns(native_aot=[self.GREEN], docs=[failed, passed])))

    def test_it_waits_for_a_running_job(self) -> None:
        jobs = {"Docs": job(status="in_progress", conclusion=None)}
        clock = FakeClock(on_sleep=lambda: jobs.update(Docs=job(conclusion="failure")))
        self.assertEqual(["docs.yml / Docs: failure"],
                         failures(FakeRuns(native_aot=[self.GREEN], docs=[("in_progress", jobs)]), clock))
        self.assertEqual(required_jobs.POLL_SECONDS, clock.elapsed)

    def test_a_job_that_never_finishes_fails(self) -> None:
        self.assertEqual(["docs.yml / Docs: not finished"],
                         failures(FakeRuns(native_aot=[self.GREEN], docs=[("queued", {})])))

    def test_a_workflow_that_never_started_fails_soon(self) -> None:
        clock = FakeClock()
        self.assertEqual([f"docs.yml: no pull_request run for {COMMIT.sha}"],
                         failures(FakeRuns(native_aot=[self.GREEN]), clock))
        self.assertEqual(required_jobs.RUN_CREATION_SECONDS, clock.elapsed)


class WorkflowRunsTests(unittest.TestCase):
    def test_runs_are_newest_first_and_an_unknown_workflow_has_none(self) -> None:
        runs = WorkflowRuns("owner/name", lambda _: {"workflow_runs": [{"id": 1}, {"id": 3}, {"id": 2}]})
        self.assertEqual([3, 2, 1], [run["id"] for run in runs.newest_first("ci.yml", event="push")])
        missing = WorkflowRuns("owner/name", mock.Mock(side_effect=NotFound))
        self.assertEqual([], missing.newest_first("nightly.yml"))


class MergeGateCommandTests(unittest.TestCase):
    ARGUMENTS = ["--repository", "owner/name", "jobs", "--commit", COMMIT.sha, "--event", COMMIT.event]

    def run_gate(self, needs: dict, runs: FakeRuns) -> tuple[int, str]:
        output = io.StringIO()
        with mock.patch.dict(os.environ, NEEDS=json.dumps(needs)), contextlib.redirect_stdout(output), \
                mock.patch.object(merge_gate, "WorkflowRuns", return_value=runs):
            return merge_gate.main(self.ARGUMENTS), output.getvalue()

    def green_runs(self, **changed) -> FakeRuns:
        gating = json.loads(merge_gate.GATE.read_text(encoding="utf-8"))["gatingJobs"]
        runs = {workflow.removesuffix(".yml").replace("-", "_"): [("completed", {name: job() for name in names})]
                for workflow, names in gating.items()}
        return FakeRuns(**{**runs, **changed})

    def test_a_failing_native_docs_or_package_test_cannot_merge(self) -> None:
        green = {"dotnet-sdk": {"result": "success"}}
        self.assertEqual((0, ""), self.run_gate(green, self.green_runs()))
        code, output = self.run_gate({"dotnet-sdk": {"result": "failure"}}, self.green_runs())
        self.assertEqual((1, "::error::dotnet-sdk: failure\n"), (code, output))
        for workflow, name in (("native_aot", "NativeAOT Publish & Smoke Run"), ("docs", "Build DocFX site")):
            with self.subTest(workflow):
                runs = self.green_runs(**{workflow: [("completed", {name: job(conclusion="failure")})]})
                code, output = self.run_gate(green, runs)
                self.assertEqual(1, code)
                self.assertIn(f"{name}: failure", output)


if __name__ == "__main__":
    unittest.main()

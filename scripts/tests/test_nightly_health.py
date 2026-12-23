from __future__ import annotations

import contextlib
import io
import json
import os
import sys
import tempfile
import unittest
from datetime import datetime, timedelta, timezone
from pathlib import Path
from unittest import mock

import yaml

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "ci"))

import merge_gate  # noqa: E402
import nightly_health  # noqa: E402
import nightly_report  # noqa: E402
import publication_gate  # noqa: E402

REPOSITORY = "owner/name"
ISSUE = 41


class FakeGitHub:
    """Nightly runs given as (age in hours, pinned job conclusion), newest first."""

    def __init__(self, *runs: tuple[int, str | None], issue_open: bool = True, closes: int = ISSUE) -> None:
        self._runs = runs
        self._issue_open = issue_open
        self._closes = closes

    def __call__(self, path: str, *_: str):
        if path == "graphql":
            nodes = [{"number": self._closes, "repository": {"nameWithOwner": REPOSITORY}}]
            return {"data": {"repository": {"pullRequest": {"closingIssuesReferences": {"nodes": nodes}}}}}
        if "/issues?" in path:
            return [{"number": ISSUE, "title": nightly_health.ISSUE_TITLE}] if self._issue_open else []
        if "/workflows/ci.yml/" in path:
            return {"workflow_runs": [{"id": 900, "status": "completed"}]}
        if "/runs/900/" in path:
            return {"jobs": [{"name": "Merge Gate", "status": "completed", "conclusion": "success"}]}
        if "/workflows/nightly.yml/" in path:
            return {"workflow_runs": [self._run(index, age) for index, (age, _) in enumerate(self._runs)]}
        conclusion = self._runs[-int(path.split("/runs/")[1].split("/")[0])][1]
        jobs = [{"name": "Newest server / Contract Conformance (moving canary)", "conclusion": "success"}]
        if conclusion is not None:
            jobs.append({"name": nightly_health.PINNED_JOB, "conclusion": conclusion})
        return {"jobs": jobs}

    def _run(self, index: int, age: int) -> dict:
        created = datetime.now(timezone.utc) - timedelta(hours=age)
        return {"id": len(self._runs) - index, "created_at": created.strftime("%Y-%m-%dT%H:%M:%SZ"),
                "html_url": f"https://example.test/{index}"}


def run(main, arguments: list[str], github: FakeGitHub) -> tuple[int, str]:
    output = io.StringIO()
    defaults = (github,)
    with contextlib.redirect_stdout(output), \
            mock.patch.object(nightly_health.WorkflowRuns.__init__, "__defaults__", defaults), \
            mock.patch.object(nightly_health.closes_open_issue, "__defaults__", defaults):
        return main(["--repository", REPOSITORY, *arguments]), output.getvalue()


class MergeTests(unittest.TestCase):
    def merge(self, github: FakeGitHub) -> tuple[int, str]:
        return run(merge_gate.main, ["nightly", "--pull-request", "7"], github)

    def test_an_ordinary_pull_request_is_blocked_after_a_day_and_the_fix_is_not(self) -> None:
        red = ((2, "failure"), (26, "failure"), (50, "success"))
        code, output = self.merge(FakeGitHub(*red, closes=ISSUE + 1))
        self.assertEqual(1, code)
        self.assertIn(nightly_health.ISSUE_TITLE, output)
        self.assertEqual((0, ""), self.merge(FakeGitHub(*red)))

    def test_nothing_is_a_fix_when_no_issue_is_open(self) -> None:
        self.assertEqual(1, self.merge(FakeGitHub((26, "failure"), issue_open=False))[0])

    def test_one_failure_leaves_a_day_to_fix_it(self) -> None:
        for runs in (((2, "failure"), (26, "success")), ((2, "failure"), (23, "failure"), (47, "success"))):
            with self.subTest(runs):
                self.assertEqual(0, self.merge(FakeGitHub(*runs, closes=0))[0])

    def test_a_passing_run_or_no_run_blocks_nothing(self) -> None:
        for runs in ((), ((2, "success"), (26, "failure"), (50, "failure"))):
            with self.subTest(runs):
                self.assertEqual(0, self.merge(FakeGitHub(*runs, closes=0))[0])

    def test_a_run_without_a_pinned_result_is_not_a_pass(self) -> None:
        for conclusion in (None, "cancelled", "skipped"):
            with self.subTest(conclusion):
                self.assertEqual(1, self.merge(FakeGitHub((26, conclusion), closes=0))[0])


class PublicationTests(unittest.TestCase):
    def publish(self, *runs: tuple[int, str | None]) -> tuple[int, str]:
        return run(publication_gate.main, ["--commit", "a" * 40], FakeGitHub(*runs))

    def test_a_fresh_green_run_is_required(self) -> None:
        self.assertEqual((0, ""), self.publish((35, "success"), (59, "failure")))
        refused = {"failed": ((2, "failure"), (26, "success")), "older than 36 hours": ((37, "success"),),
                   "never run": ()}
        for reason, runs in refused.items():
            with self.subTest(reason):
                code, output = self.publish(*runs)
                self.assertEqual(1, code)
                self.assertIn(reason, output)

    def test_a_red_commit_is_refused_when_the_nightly_run_is_green(self) -> None:
        with mock.patch.object(publication_gate, "wait_for_failures", return_value=["ci.yml / Merge Gate: failure"]):
            code, output = self.publish((2, "success"))
        self.assertEqual(1, code)
        self.assertIn("Merge Gate: failure", output)


class NightlyWorkflowTests(unittest.TestCase):
    NIGHTLY = yaml.safe_load((ROOT / ".github/workflows" / nightly_health.WORKFLOW).read_text(encoding="utf-8"))
    CONFORMANCE = yaml.safe_load((ROOT / ".github/workflows/conformance.yml").read_text(encoding="utf-8"))

    def test_both_servers_run_the_suite_that_pull_requests_run(self) -> None:
        jobs = self.NIGHTLY["jobs"]
        modes = {name: jobs[name]["with"]["mode"] for name in ("pinned", "newest")}
        self.assertEqual({"pinned": "pinned", "newest": "moving"}, modes)
        self.assertEqual({"./.github/workflows/conformance.yml"}, {jobs[name]["uses"] for name in modes})
        self.assertIn("schedule", self.NIGHTLY[True])
        self.assertNotIn("schedule", self.CONFORMANCE[True])

    def test_the_pinned_job_has_the_name_that_the_gates_read(self) -> None:
        called = self.CONFORMANCE["jobs"]["conformance"]["name"]
        self.assertTrue(called.startswith("Contract Conformance (${{ inputs.mode == 'moving' &&"), called)
        self.assertEqual(f"{self.NIGHTLY['jobs']['pinned']['name']} / Contract Conformance (pinned)",
                         nightly_health.PINNED_JOB)

    def test_the_evidence_names_the_server_that_ran(self) -> None:
        outputs = self.CONFORMANCE["jobs"]["conformance"]["outputs"]
        for output, started in (("server-image", "server-image"), ("server-seed-ref", "seed-ref")):
            with self.subTest(output):
                self.assertIn(f"steps.start-server.outputs.{started} ||", outputs[output])

    def test_the_report_always_runs_and_changes_the_issue_only_for_trunk(self) -> None:
        report = self.NIGHTLY["jobs"]["report"]
        self.assertEqual("${{ always() }}", report["if"])
        issue = next(step for step in report["steps"] if "publish" in step.get("run", ""))
        self.assertEqual("${{ github.ref == 'refs/heads/trunk' }}", issue["if"])


CLEAN = {"verdict": "clean", "fixture-package-published": "true", "server-image": "image@sha256:1",
         **{f"{surface}-outcome": "success"
            for surface in nightly_report.HARNESS_SURFACES + nightly_report.CONTRACT_SURFACES}}


class NightlyReportTests(unittest.TestCase):
    def test_what_failed_is_named(self) -> None:
        cases = {
            "": ("success", CLEAN),
            "failing surfaces: protocols (failure)":
                ("failure", {**CLEAN, "verdict": "drift", "protocols-outcome": "failure"}),
            "harness failed before the SDK was judged: server-start (failure)":
                ("failure", {**CLEAN, "verdict": "drift", "server-start-outcome": "failure", "live-outcome": "skipped"}),
            "no verdict; the job ended as cancelled": ("cancelled", {}),
            "not confirmed as published (false)": ("success", {**CLEAN, "fixture-package-published": "false"}),
        }
        for problem, (result, outputs) in cases.items():
            with self.subTest(problem):
                judged = nightly_report.server_run("Newest", result, json.dumps(outputs))
                self.assertEqual(problem == "", judged.passed)
                self.assertIn(problem, judged.problem)

    def test_a_missing_evidence_value_is_a_failure(self) -> None:
        for evidence in ("", "null", "{}"):
            with self.subTest(evidence):
                self.assertFalse(nightly_report.server_run("Pinned", "failure", evidence).passed)

    def report(self, pinned: str, issue: int | None, live: str = "success",
               scenarios: str = "success") -> list[list[str]]:
        outputs = CLEAN if pinned == "success" else {**CLEAN, "verdict": "drift", "live-outcome": "failure"}
        environment = {"GITHUB_REPOSITORY": REPOSITORY, "RUN_URL": "https://example.test/run",
                       "PINNED_RESULT": pinned, "PINNED_EVIDENCE": json.dumps(outputs),
                       "NEWEST_RESULT": "success", "NEWEST_EVIDENCE": json.dumps(CLEAN),
                       "LIVE_RESULT": live, "SCENARIOS_RESULT": scenarios, "HISTORIES_RESULT": "success"}
        with tempfile.TemporaryDirectory() as directory, mock.patch.dict(os.environ, environment), \
                mock.patch.object(nightly_report, "open_issue", return_value=issue), \
                mock.patch.object(nightly_report, "_gh") as gh:
            nightly_report.main(["write", "--directory", directory])
            nightly_report.main(["publish", "--directory", directory])
            text = (Path(directory) / "report.md").read_text(encoding="utf-8")
        self.assertIn("| Server image | `image@sha256:1` | `image@sha256:1` |", text)
        return [list(call.args[:3]) for call in gh.call_args_list]

    def test_one_issue_is_opened_then_updated_then_closed(self) -> None:
        self.assertEqual([["issue", "create", "--title"]], self.report("failure", None))
        self.assertEqual([["issue", "comment", str(ISSUE)]], self.report("failure", ISSUE))
        self.assertEqual([["issue", "comment", str(ISSUE)], ["issue", "close", str(ISSUE)]],
                         self.report("success", ISSUE))
        self.assertEqual([], self.report("success", None))

    def test_failed_live_tests_keep_the_issue_open_and_failed_scenarios_do_not(self) -> None:
        self.assertEqual([["issue", "comment", str(ISSUE)]], self.report("success", ISSUE, live="failure"))
        self.assertEqual([["issue", "comment", str(ISSUE)]], self.report("success", ISSUE, live=""))
        self.assertEqual([], self.report("success", None, scenarios="failure"))


class SourceJobTests(unittest.TestCase):
    NIGHTLY = yaml.safe_load((ROOT / ".github/workflows/nightly.yml").read_text(encoding="utf-8"))["jobs"]
    SHARED = yaml.safe_load((ROOT / ".github/workflows/sdk-conformance.yml").read_text(encoding="utf-8"))["jobs"]

    def passed(self, **conclusions: str) -> bool:
        names = dict(zip(("live", "histories"), nightly_health.SOURCE_JOBS))
        jobs = {nightly_health.PINNED_JOB: {"conclusion": "success"},
                **{names[key]: {"conclusion": value} for key, value in conclusions.items()}}
        runs = mock.Mock(jobs=lambda _: jobs, newest_first=lambda *_, **__: [
            {"id": 1, "created_at": "2026-01-01T00:00:00Z", "html_url": "https://example.test/1"}])
        return next(nightly_health.pinned_runs(runs)).passed

    def test_the_live_tests_and_the_histories_decide_too(self) -> None:
        self.assertTrue(self.passed(live="success", histories="success"))
        self.assertFalse(self.passed(live="failure", histories="success"))
        self.assertFalse(self.passed(live="success", histories="skipped"))

    def test_a_run_from_before_these_jobs_is_judged_without_them(self) -> None:
        self.assertTrue(self.passed())

    def test_the_names_are_those_of_the_nightly_jobs(self) -> None:
        live = f"{self.NIGHTLY['shared-scenarios']['name']} / {self.SHARED['live']['name']}"
        self.assertEqual((live, self.NIGHTLY["offline-histories"]["name"]), nightly_health.SOURCE_JOBS)


if __name__ == "__main__":
    unittest.main()

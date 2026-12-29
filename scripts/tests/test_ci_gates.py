from __future__ import annotations

import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import unittest

import yaml


ROOT = Path(__file__).resolve().parents[2]
WORKFLOWS = ROOT / ".github" / "workflows"
COVERAGE_GATE = ROOT / "scripts" / "enforce-coverage.py"


class CoverageGateTests(unittest.TestCase):
    def run_gate(
        self,
        line_rate: str,
        branch_rate: str,
        *,
        line_floor: str = "75",
        branch_floor: str = "60",
    ) -> subprocess.CompletedProcess[str]:
        with tempfile.TemporaryDirectory() as temp_dir:
            report = Path(temp_dir) / "Cobertura.xml"
            report.write_text(
                f'<coverage line-rate="{line_rate}" branch-rate="{branch_rate}" />',
                encoding="utf-8",
            )
            return subprocess.run(
                [
                    sys.executable,
                    str(COVERAGE_GATE),
                    "--report",
                    str(report),
                    "--line-floor",
                    line_floor,
                    "--branch-floor",
                    branch_floor,
                ],
                check=False,
                capture_output=True,
                text=True,
            )

    def test_line_floor_boundaries_are_not_rounded(self) -> None:
        self.assertNotEqual(0, self.run_gate("0.74999", "0.60").returncode)
        self.assertEqual(0, self.run_gate("0.75", "0.60").returncode)
        self.assertEqual(0, self.run_gate("0.75001", "0.60").returncode)

    def test_branch_floor_boundaries_are_not_rounded(self) -> None:
        self.assertNotEqual(0, self.run_gate("0.75", "0.59999").returncode)
        self.assertEqual(0, self.run_gate("0.75", "0.60").returncode)
        self.assertEqual(0, self.run_gate("0.75", "0.60001").returncode)

    def test_missing_report_fails_closed(self) -> None:
        result = subprocess.run(
            [
                sys.executable,
                str(COVERAGE_GATE),
                "--report",
                "/definitely/missing/Cobertura.xml",
                "--line-floor",
                "75",
                "--branch-floor",
                "60",
            ],
            check=False,
            capture_output=True,
            text=True,
        )
        self.assertNotEqual(0, result.returncode)
        self.assertIn("was not found", result.stdout)

    def test_unparsable_report_fails_closed(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            report = Path(temp_dir) / "Cobertura.xml"
            report.write_text("not xml", encoding="utf-8")
            result = subprocess.run(
                [
                    sys.executable,
                    str(COVERAGE_GATE),
                    "--report",
                    str(report),
                    "--line-floor",
                    "75",
                    "--branch-floor",
                    "60",
                ],
                check=False,
                capture_output=True,
                text=True,
            )
        self.assertNotEqual(0, result.returncode)
        self.assertIn("::error::", result.stdout)

    def test_non_finite_report_rate_fails_closed(self) -> None:
        result = self.run_gate("NaN", "0.60")
        self.assertNotEqual(0, result.returncode)
        self.assertIn("must be between 0 and 1", result.stdout)

    def test_non_finite_floor_fails_closed(self) -> None:
        result = self.run_gate("0.75", "0.60", line_floor="Infinity")
        self.assertNotEqual(0, result.returncode)
        self.assertIn("must be between 0 and 100", result.stdout)

    def test_output_preserves_exact_values_and_floors(self) -> None:
        result = self.run_gate("0.75001", "0.60001")
        self.assertIn("Line coverage: 75.001% (floor 75%)", result.stdout)
        self.assertIn("Branch coverage: 60.001% (floor 60%)", result.stdout)


def load(name: str) -> dict:
    # YAML 1.1 reads the key `on` as true.
    workflow = yaml.safe_load((WORKFLOWS / name).read_text(encoding="utf-8"))
    return {("on" if key is True else key): value for key, value in workflow.items()}


class MergeGateTests(unittest.TestCase):
    GATE = json.loads((ROOT / ".github/merge-gate.v1.json").read_text(encoding="utf-8"))
    CI = load("ci.yml")

    def test_the_gate_needs_every_other_ci_job(self) -> None:
        jobs = self.CI["jobs"]
        self.assertEqual(set(jobs) - {"merge-gate"}, set(jobs["merge-gate"]["needs"]))

    def test_the_gate_runs_whatever_happened_before_it(self) -> None:
        gate = self.CI["jobs"]["merge-gate"]
        self.assertEqual("Merge Gate", gate["name"])
        self.assertEqual("${{ always() }}", gate["if"])
        steps = {step.get("name"): step for step in gate["steps"]}
        self.assertEqual("${{ toJSON(needs) }}", steps["Require every gating job"]["env"]["NEEDS"])
        self.assertNotIn("if", steps["Require every gating job"])

    def test_every_pull_request_workflow_is_gating_or_has_a_reason(self) -> None:
        on_pull_request = {path.name for path in WORKFLOWS.glob("*.yml")
                           if {"pull_request", "pull_request_target"} & set(load(path.name)["on"])}
        gating, other = set(self.GATE["gatingJobs"]), set(self.GATE["otherWorkflows"])
        self.assertEqual(on_pull_request - {"ci.yml"}, gating | other)
        self.assertFalse(gating & other)

    def test_every_job_of_a_gating_workflow_is_gating_or_has_a_reason(self) -> None:
        for name, gating in self.GATE["gatingJobs"].items():
            with self.subTest(name):
                titles = {re.sub(r"\$\{\{.*\}\}", "pinned", job["name"]) for job in load(name)["jobs"].values()}
                self.assertEqual(titles, set(gating) | set(self.GATE["otherJobs"].get(name, {})))

    def test_gating_workflows_run_for_every_pull_request_and_trunk_commit(self) -> None:
        for name in ("ci.yml", *self.GATE["gatingJobs"]):
            triggers = load(name)["on"]
            with self.subTest(name):
                self.assertEqual({"branches": ["trunk"]}, triggers["push"])
                self.assertEqual({"branches", "types"}, set(triggers["pull_request"]))
                self.assertIn("workflow_dispatch", triggers)

    def test_a_waiting_run_is_not_cancelled_by_another_pull_request_or_commit(self) -> None:
        for name in ("ci.yml", *self.GATE["gatingJobs"]):
            with self.subTest(name):
                self.assertIn("github.event.pull_request.number || github.run_id", load(name)["concurrency"]["group"])

    def test_every_test_command_requires_an_executed_test(self) -> None:
        own_check = {"sdk-certification.yml", "sdk-conformance.yml"}
        for path in WORKFLOWS.glob("*.yml"):
            if path.name in own_check:
                continue
            for job in load(path.name)["jobs"].values():
                for step in job.get("steps", []):
                    if "dotnet test " in step.get("run", ""):
                        with self.subTest(f"{path.name}: {step['name']}"):
                            self.assertIn("scripts/check-executed-tests.py", step["run"])


class BrowserSmokeTests(unittest.TestCase):
    PROJECT = "tests/Honua.Sdk.BrowserSmoke.Tests"

    def test_the_browser_smoke_test_cannot_skip_itself(self) -> None:
        for source in (ROOT / self.PROJECT).rglob("*.cs"):
            with self.subTest(source.name):
                self.assertNotRegex(source.read_text(encoding="utf-8"), r"\bSkip(Unless|When)?\b")

    def test_only_the_browser_lanes_run_it(self) -> None:
        runs = {(path.name, step["name"]): step["run"] for path in WORKFLOWS.glob("*.yml")
                for job in load(path.name)["jobs"].values() for step in job.get("steps", [])
                if "dotnet test Honua.Sdk.sln" in step.get("run", "") or "run-tests.sh " + self.PROJECT in step.get("run", "")}
        whole_solution = {name for name, run in runs.items() if '--filter "Category!=BrowserRuntime"' in run}
        self.assertEqual({("ci.yml", "Run unit tests with coverage")}, whole_solution)
        smoke_test = (ROOT / self.PROJECT / "BrowserRuntimeValidationTests.cs").read_text(encoding="utf-8")
        self.assertIn('[Trait("Category", "BrowserRuntime")]', smoke_test)
        self.assertEqual(
            {("ci.yml", "Run browser runtime validation"), ("browser-trim.yml", "Validate trimmed browser runtime")},
            set(runs) - whole_solution)


class PinFollowTests(unittest.TestCase):
    JOB = load("certification-pin-follow.yml")["jobs"]["follow"]
    APP_TOKEN = "${{ steps.app-token.outputs.token }}"

    def test_the_pin_branch_is_pushed_with_a_token_that_starts_checks(self) -> None:
        # GitHub starts no workflow for a push made with GITHUB_TOKEN.
        mint, checkout = (next(step for step in self.JOB["steps"] if step.get("uses", "").startswith(action))
                          for action in ("actions/create-github-app-token@", "actions/checkout@"))
        self.assertEqual("app-token", mint["id"])
        self.assertEqual("write", mint["with"]["permission-contents"])
        self.assertLess(self.JOB["steps"].index(mint), self.JOB["steps"].index(checkout))
        self.assertEqual(self.APP_TOKEN, checkout["with"].get("token"))

    def test_the_default_token_cannot_push(self) -> None:
        self.assertEqual({"contents": "read"}, self.JOB["permissions"])


class CloseExternalPullRequestsTests(unittest.TestCase):
    WORKFLOW = load("close-external-prs.yml")

    def test_it_uses_events_that_can_start_it(self) -> None:
        # GitHub refuses to start pull_request_target workflows of a public repository.
        self.assertEqual({"schedule", "workflow_dispatch"}, set(self.WORKFLOW["on"]))

    def test_it_closes_only_pull_requests_from_outside(self) -> None:
        def pull(number: int, association: str, head: str | None, user: str = "User") -> dict:
            return {"number": number, "author_association": association, "user": {"type": user},
                    "head": {"repo": head and {"full_name": head}}}

        self.assertEqual([2, 3, 4], self.closed([
            pull(1, "MEMBER", "honua-io/sdk"),
            pull(2, "NONE", "outsider/sdk"),
            pull(3, "CONTRIBUTOR", "outsider/sdk"),
            pull(4, "NONE", None),
            pull(5, "CONTRIBUTOR", "honua-io/sdk"),
            pull(6, "COLLABORATOR", "collaborator/sdk"),
            pull(7, "CONTRIBUTOR", "automation/sdk", user="Bot"),
        ]))
        self.assertEqual([], self.closed([]))

    def test_one_failure_does_not_keep_the_others_open(self) -> None:
        outside = [{"number": number, "author_association": "NONE", "user": {"type": "User"}, "head": {"repo": None}}
                   for number in (2, 3)]
        self.assertEqual([2, 3], self.closed(outside, refused=2))

    def closed(self, pulls: list[dict], refused: int | None = None) -> list[int]:
        step = self.WORKFLOW["jobs"]["close"]["steps"][0]
        with tempfile.TemporaryDirectory() as directory:
            calls, gh = Path(directory) / "calls", Path(directory) / "gh"
            gh.write_text(
                "#!/usr/bin/env bash\n"
                "if [[ \"$1\" == api ]]; then printf '%s' \"$PULLS\"; else echo \"$2 $3\" >> \"$CALLS\"; [[ \"$3\" != \"$REFUSED\" ]]; fi\n",
                encoding="utf-8")
            gh.chmod(0o755)
            calls.touch()
            run = subprocess.run(
                ["bash", "-eo", "pipefail", "-c", step["run"]], check=False, capture_output=True, text=True,
                env={"PATH": f"{directory}{os.pathsep}{os.environ['PATH']}", "REFUSED": str(refused), "REPO": "honua-io/sdk",
                     "PULLS": json.dumps(pulls), "CALLS": str(calls)})
            lines = calls.read_text(encoding="utf-8").splitlines()
        self.assertEqual(refused is not None, run.returncode != 0, run.stderr)
        return [int(line.removeprefix("close ")) for line in lines]


class RunTestsScriptTests(unittest.TestCase):
    def run_with(self, executed: int, exit_code: int) -> subprocess.CompletedProcess[str]:
        with tempfile.TemporaryDirectory() as directory:
            dotnet = Path(directory) / "dotnet"
            dotnet.write_text(
                "#!/usr/bin/env bash\n"
                'results="${@: -1}"\n'
                f"echo '<TestRun><ResultSummary><Counters executed=\"{executed}\" /></ResultSummary></TestRun>' "
                '> "${results}/results.trx"\n'
                f"exit {exit_code}\n", encoding="utf-8")
            dotnet.chmod(0o755)
            return subprocess.run(
                [str(ROOT / "scripts/run-tests.sh"), "tests/Fixture.csproj", "--configuration", "Release"],
                env={"PATH": f"{directory}:/usr/bin:/bin"}, check=False, capture_output=True, text=True)

    def test_a_project_without_an_executed_test_fails(self) -> None:
        self.assertEqual(0, self.run_with(executed=3, exit_code=0).returncode)
        self.assertNotEqual(0, self.run_with(executed=0, exit_code=0).returncode)
        self.assertNotEqual(0, self.run_with(executed=3, exit_code=1).returncode)


if __name__ == "__main__":
    unittest.main()

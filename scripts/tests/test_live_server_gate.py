from __future__ import annotations

import importlib.util
import json
import re
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
WORKFLOWS = ROOT / ".github/workflows"
START_ACTION = "uses: ./.github/actions/start-honua-server"
PINS = json.loads((ROOT / "certification/candidate-pins.json").read_text(encoding="utf-8"))
SPEC = importlib.util.spec_from_file_location("check_executed_tests", ROOT / "scripts/check-executed-tests.py")
assert SPEC and SPEC.loader
EXECUTED_TESTS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(EXECUTED_TESTS)


def step(workflow: str, name: str) -> str:
    return workflow.split(f"      - name: {name}\n", 1)[1].split("\n      - ", 1)[0]


class SharedScenarioWorkflowTests(unittest.TestCase):
    WORKFLOW = (WORKFLOWS / "sdk-conformance.yml").read_text(encoding="utf-8")
    ACTIONS = re.findall(r"uses: honua-io/honua-server/\.github/actions/(\S+)@(\S+)", WORKFLOW)

    def test_suite_and_checker_come_from_one_commit(self):
        self.assertEqual(
            ["sdk-conformance", "sdk-conformance", "sdk-conformance/verify"], [action for action, _ in self.ACTIONS])
        self.assertEqual(1, len({commit for _, commit in self.ACTIONS}))
        self.assertRegex(self.ACTIONS[0][1], r"^[0-9a-f]{40}$")

    def test_the_checker_runs_last_and_always_for_every_pull_request(self):
        verify = self.WORKFLOW.split("      - name: Verify the results\n", 1)[1]
        self.assertNotIn("\n      - ", verify)
        self.assertIn("if: ${{ always() }}", verify)
        self.assertNotIn("continue-on-error", self.WORKFLOW)
        self.assertNotIn("paths", self.WORKFLOW.split("  pull_request:\n", 1)[1].split("\npermissions:", 1)[0])

    def test_live_tests_fail_without_a_server_instead_of_being_skipped(self):
        live = step(self.WORKFLOW, "Run the live tests")
        self.assertIn('SDK_CONFORMANCE_REQUIRED: "true"', live)
        self.assertIn('--filter "Category=Live"', live)
        self.assertNotIn("continue-on-error", self.WORKFLOW)

    def test_writes_need_no_switch(self):
        for path in (*WORKFLOWS.glob("*.yml"), *(ROOT / "tests").rglob("*.cs"), *(ROOT / "docs").rglob("*.md")):
            self.assertNotIn("PROTOCOL_DESTRUCTIVE", path.read_text(encoding="utf-8"), str(path))

    def test_no_scenario_is_named_in_product_code(self):
        for path in (ROOT / "src").rglob("*.cs"):
            self.assertNotRegex(path.read_text(encoding="utf-8"), r'"[RW](?:0[1-9]|1[0-7])"', str(path))


class SharedServerTests(unittest.TestCase):
    CONFORMANCE = (WORKFLOWS / "conformance.yml").read_text(encoding="utf-8")

    def test_every_live_workflow_uses_the_one_start_action(self):
        for name in ("conformance.yml", "sdk-certification.yml", "staging-integration.yml"):
            with self.subTest(name):
                workflow = (WORKFLOWS / name).read_text(encoding="utf-8")
                self.assertEqual(1, workflow.count(START_ACTION))
                self.assertEqual(1, workflow.count("uses: ./.github/actions/stop-honua-server"))
                self.assertNotIn("\n    services:\n", workflow)

    def test_no_workflow_or_action_starts_a_server_or_names_a_pin_itself(self):
        for path in sorted((ROOT / ".github").rglob("*.yml")):
            text = path.read_text(encoding="utf-8")
            with self.subTest(path.name):
                self.assertNotIn("Kestrel__Endpoints", text)
                self.assertNotRegex(text, r"honua-server@sha256:[0-9a-f]{64}")
                self.assertNotIn(PINS["serverSourceSha"], text)
                self.assertNotRegex(text, r"WFS_TYPENAME: *[\"']?[A-Za-z]")

    def test_pin_documentation_names_the_pinned_server(self):
        documentation = (ROOT / "conformance/PINS.md").read_text(encoding="utf-8")
        self.assertIn(PINS["serverImageDigest"], documentation)
        self.assertIn(PINS["serverSourceSha"], documentation)
        self.assertEqual({PINS["serverImageDigest"]}, set(re.findall(r"sha256:[0-9a-f]{64}", documentation)))

    def test_every_pull_request_runs_both_live_suites_from_source_on_one_server(self):
        trigger = self.CONFORMANCE.split("  pull_request:\n", 1)[1].split("\nenv:", 1)[0]
        self.assertNotIn("paths", trigger)
        self.assertIn("for suite in Conformance ProtocolIntegration", step(self.CONFORMANCE, "Build live suites from source"))
        order = [self.CONFORMANCE.index(f"- name: {name}\n") for name in (
            "Start honua-server", "Run live conformance", "Run protocol integration",
            "Enforce conformance outcomes", "Stop honua-server")]
        self.assertEqual(sorted(order), order)

    def test_protocol_step_runs_the_whole_category_and_requires_at_least_43_tests(self):
        protocols = step(self.CONFORMANCE, "Run protocol integration")
        self.assertIn('--filter "Category=ProtocolIntegration" \\', protocols)
        self.assertIn('--minimum "${MINIMUM_PROTOCOL_TESTS}"', protocols)
        minimum = re.search(r'MINIMUM_PROTOCOL_TESTS: "(\d+)"', self.CONFORMANCE)
        self.assertGreaterEqual(int(minimum.group(1)), 43)

    def test_staging_verifies_the_image_source_before_starting_it(self):
        staging = (WORKFLOWS / "staging-integration.yml").read_text(encoding="utf-8")
        verify = step(staging, "Verify the pinned image and retain its identity")
        self.assertIn('gh attestation verify "oci://${PINNED_SERVER_IMAGE}"', verify)
        self.assertIn('--source-digest "${PINNED_SERVER_SOURCE_SHA}"', verify)
        self.assertIn("--deny-self-hosted-runners", verify)
        self.assertLess(staging.index("Verify the pinned image and retain its identity"), staging.index(START_ACTION))

    def test_the_actions_start_and_stop_the_server_and_keep_its_logs(self):
        actions = {name: (ROOT / f".github/actions/{name}-honua-server/action.yml").read_text(encoding="utf-8")
                   for name in ("start", "stop")}
        self.assertIn("python3 scripts/honua_test_server.py start ", actions["start"])
        self.assertIn("python3 scripts/honua_test_server.py stop --log-dir ", actions["stop"])
        self.assertIn("uses: actions/upload-artifact@", actions["stop"])

    def test_staging_suite_uses_the_server_it_started(self):
        staging = (WORKFLOWS / "staging-integration.yml").read_text(encoding="utf-8")
        target = step(staging, "Point the staging suite at the ephemeral server")
        for value in ("HONUA_STAGING_BASE_URL=${HONUA_PROTOCOL_EXTERNAL_BASE_URL}",
                      "HONUA_STAGING_GRPC_BASE_URL=${HONUA_PROTOCOL_GRPC_BASE_URL}",
                      "HONUA_STAGING_API_KEY=${HONUA_PROTOCOL_API_KEY}",
                      "HONUA_STAGING_SERVER_COMMIT=${SEED_REF}",
                      "HONUA_STAGING_SERVER_IMAGE=${SERVER_IMAGE}",
                      "HONUA_STAGING_SEED_PROFILE=base-schema@${SEED_REF};${FIXTURE_REVISION}"):
            self.assertIn(f'echo "{value}"', target)
        self.assertIn("base-schema.sql artifacts/evidence/staging-inputs/base-schema.sql", target.replace('"', ""))

    def test_a_missing_pin_or_server_leaves_the_steps_after_it_out(self):
        for name, needed in (("Start honua-server", "resolve-pins"), ("Run live conformance", "start-server"),
                             ("Run protocol integration", "start-server")):
            with self.subTest(name):
                self.assertIn(f"if: steps.{needed}.outcome == 'success'\n", step(self.CONFORMANCE, name))

    def test_every_live_outcome_decides_the_job(self):
        enforce = step(self.CONFORMANCE, "Enforce conformance outcomes")
        for surface, step_id in (("server-start", "start-server"), ("live", "live"), ("protocols", "protocols")):
            with self.subTest(surface):
                variable = re.search(rf"(\w+): \$\{{\{{ steps\.{step_id}\.outcome \}}\}}", enforce)
                self.assertIn(f'"{surface}:${{{variable.group(1)}}}"', enforce)

    def test_live_tests_have_no_branches_for_older_packages(self):
        for suite in ("Conformance", "ProtocolIntegration"):
            for path in (ROOT / f"tests/Honua.Sdk.{suite}.Tests").rglob("*.cs"):
                with self.subTest(path.name):
                    self.assertNotIn("#if ", path.read_text(encoding="utf-8"))


class ExecutedTestCountTests(unittest.TestCase):
    def check(self, content: str) -> int:
        with tempfile.TemporaryDirectory() as directory:
            results = Path(directory) / "results.trx"
            results.write_text(content, encoding="utf-8")
            return EXECUTED_TESTS.main(["--minimum", "43", str(results)])

    def test_skipped_tests_do_not_count(self):
        trx = '<TestRun><ResultSummary><Counters total="50" executed="{}" passed="{}" /></ResultSummary></TestRun>'
        self.assertEqual(0, self.check(trx.format(43, 43)))
        self.assertEqual(1, self.check(trx.format(42, 42)))

    def test_missing_counters_fail(self):
        self.assertEqual(1, self.check("<TestRun />"))


if __name__ == "__main__":
    unittest.main()

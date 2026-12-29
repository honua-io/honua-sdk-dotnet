from __future__ import annotations

import importlib.util
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
WORKFLOWS = ROOT / ".github/workflows"
CERTIFICATION = WORKFLOWS / "sdk-certification.yml"
SPEC = importlib.util.spec_from_file_location("certification_generator", ROOT / "scripts/generate-sdk-certification.py")
assert SPEC and SPEC.loader
generator = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(generator)


class CertificationWorkflowTests(unittest.TestCase):
    def test_the_workflow_has_no_way_to_accept_a_failing_test(self) -> None:
        workflow = CERTIFICATION.read_text(encoding="utf-8")
        emit = workflow.split("- name: Emit and enforce normalized certification evidence\n", 1)[1].split("\n      - ", 1)[0]
        known = {option for action in generator._argument_parser()._actions for option in action.option_strings}
        invocation = emit.split("scripts/generate-sdk-certification.py", 1)[1]
        for option in re.findall(r"(?<![\w-])--[a-z][a-z-]+", invocation):
            with self.subTest(option):
                self.assertIn(option, known)
        self.assertFalse([option for option in known if option.startswith("--allow")])
        self.assertNotIn("continue-on-error", workflow)
        self.assertNotIn("||", invocation)

    def test_the_published_package_is_certified_only_on_dispatch(self) -> None:
        workflow = CERTIFICATION.read_text(encoding="utf-8")
        triggers = workflow.split("\non:\n", 1)[1].split("\nenv:", 1)[0]
        self.assertEqual(["workflow_dispatch"], re.findall(r"^  (\w+):", triggers, re.MULTILINE))
        for path in WORKFLOWS.glob("*.yml"):
            other = path.read_text(encoding="utf-8")
            if path != CERTIFICATION:
                with self.subTest(path.name):
                    self.assertNotIn("gh workflow run sdk-certification.yml", other)
                    self.assertNotIn("installed-package.json", other)


if __name__ == "__main__":
    unittest.main()

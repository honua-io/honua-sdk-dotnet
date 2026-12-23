from __future__ import annotations

from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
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


if __name__ == "__main__":
    unittest.main()

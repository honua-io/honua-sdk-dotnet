from __future__ import annotations

from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "scripts" / "promote-public-api.py"


class PromotePublicApiTests(unittest.TestCase):
    def run_script(self, root: Path, *extra_args: str) -> subprocess.CompletedProcess[str]:
        return subprocess.run(
            [sys.executable, str(SCRIPT), "--root", str(root), *extra_args],
            check=False,
            capture_output=True,
            text=True,
        )

    def write_package(
        self,
        package_dir: Path,
        shipped_text: str,
        unshipped_text: str,
    ) -> tuple[Path, Path]:
        package_dir.mkdir(parents=True, exist_ok=True)
        shipped_path = package_dir / "PublicAPI.Shipped.txt"
        unshipped_path = package_dir / "PublicAPI.Unshipped.txt"
        shipped_path.write_text(shipped_text, encoding="utf-8", newline="\n")
        unshipped_path.write_text(unshipped_text, encoding="utf-8", newline="\n")
        return shipped_path, unshipped_path

    def test_apply_promotes_additions_applies_removals_sorts_and_deduplicates(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            shipped, unshipped = self.write_package(
                root / "src" / "Honua.Sdk.Sample",
                "#nullable enable\n"
                "Honua.Sdk.Sample.Zeta\n"
                "Honua.Sdk.Sample.OldType\n"
                "Honua.Sdk.Sample.Alpha\n"
                "Honua.Sdk.Sample.Alpha\n",
                "#nullable enable\n"
                "Honua.Sdk.Sample.Beta\n"
                "*REMOVED*Honua.Sdk.Sample.OldType\n"
                "Honua.Sdk.Sample.Beta\n",
            )

            check_before = self.run_script(root, "--check")
            self.assertEqual(1, check_before.returncode)
            self.assertIn("Honua.Sdk.Sample: +1 added, -1 removed", check_before.stderr)

            apply_first = self.run_script(root, "--apply")
            self.assertEqual(0, apply_first.returncode, apply_first.stderr)
            self.assertEqual(
                "#nullable enable\n"
                "Honua.Sdk.Sample.Alpha\n"
                "Honua.Sdk.Sample.Beta\n"
                "Honua.Sdk.Sample.Zeta\n",
                shipped.read_text(encoding="utf-8"),
            )
            self.assertEqual("#nullable enable\n", unshipped.read_text(encoding="utf-8"))

            check_after = self.run_script(root, "--check")
            self.assertEqual(0, check_after.returncode, check_after.stderr)

            apply_second = self.run_script(root, "--apply")
            self.assertEqual(0, apply_second.returncode, apply_second.stderr)
            self.assertIn("No PublicAPI changes needed", apply_second.stdout)

    def test_check_detects_unsorted_shipped_baseline_even_when_unshipped_is_empty(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            shipped, _ = self.write_package(
                root / "src" / "Honua.Sdk.Sample",
                "#nullable enable\nHonua.Sdk.Sample.Zeta\nHonua.Sdk.Sample.Alpha\n",
                "#nullable enable\n",
            )

            check_before = self.run_script(root, "--check")
            self.assertEqual(1, check_before.returncode)
            self.assertIn("normalize formatting/order", check_before.stderr)

            apply_result = self.run_script(root, "--apply")
            self.assertEqual(0, apply_result.returncode, apply_result.stderr)
            self.assertEqual(
                "#nullable enable\nHonua.Sdk.Sample.Alpha\nHonua.Sdk.Sample.Zeta\n",
                shipped.read_text(encoding="utf-8"),
            )
            self.assertEqual(0, self.run_script(root, "--check").returncode)

    def test_dangling_removed_entry_fails_closed(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            self.write_package(
                root / "src" / "Honua.Sdk.Sample",
                "#nullable enable\nHonua.Sdk.Sample.Alpha\n",
                "#nullable enable\n*REMOVED*Honua.Sdk.Sample.DoesNotExist\n",
            )

            result = self.run_script(root, "--apply")
            self.assertEqual(1, result.returncode)
            self.assertIn("not found in PublicAPI.Shipped.txt", result.stderr)

    def test_conflicting_add_and_remove_in_unshipped_fails_closed(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            self.write_package(
                root / "src" / "Honua.Sdk.Sample",
                "#nullable enable\nHonua.Sdk.Sample.Alpha\n",
                "#nullable enable\nHonua.Sdk.Sample.Alpha\n*REMOVED*Honua.Sdk.Sample.Alpha\n",
            )

            result = self.run_script(root, "--apply")
            self.assertEqual(1, result.returncode)
            self.assertIn("both additions and *REMOVED*", result.stderr)

    def test_removed_marker_in_shipped_baseline_fails_closed(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            self.write_package(
                root / "src" / "Honua.Sdk.Sample",
                "#nullable enable\n*REMOVED*Honua.Sdk.Sample.Old\n",
                "#nullable enable\n",
            )

            result = self.run_script(root, "--check")
            self.assertEqual(1, result.returncode)
            self.assertIn("unexpected *REMOVED* entry", result.stderr)

    def test_missing_unshipped_pair_fails_closed(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            package_dir = root / "src" / "Honua.Sdk.Sample"
            package_dir.mkdir(parents=True)
            (package_dir / "PublicAPI.Shipped.txt").write_text("#nullable enable\n", encoding="utf-8")

            result = self.run_script(root, "--check")
            self.assertEqual(1, result.returncode)
            self.assertIn("Missing PublicAPI.Unshipped.txt", result.stderr)

    def test_package_filter_targets_only_selected_package(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            _, unshipped_a = self.write_package(
                root / "src" / "Honua.Sdk.Alpha",
                "#nullable enable\n",
                "#nullable enable\nHonua.Sdk.Alpha.One\n",
            )
            _, unshipped_b = self.write_package(
                root / "src" / "Honua.Sdk.Beta",
                "#nullable enable\n",
                "#nullable enable\nHonua.Sdk.Beta.Two\n",
            )

            result = self.run_script(root, "--apply", "--package", "Honua.Sdk.Alpha")
            self.assertEqual(0, result.returncode, result.stderr)
            self.assertEqual("#nullable enable\n", unshipped_a.read_text(encoding="utf-8"))
            self.assertIn("Honua.Sdk.Beta.Two", unshipped_b.read_text(encoding="utf-8"))

    def test_repository_public_api_files_are_valid_and_discoverable(self) -> None:
        result = self.run_script(ROOT, "--check")
        self.assertIn(result.returncode, (0, 1), result.stderr)
        self.assertNotIn("error:", result.stderr)


if __name__ == "__main__":
    unittest.main()

from __future__ import annotations

import json
import os
from pathlib import Path
import subprocess
import tempfile
import textwrap
import unittest


ROOT = Path(__file__).resolve().parents[2]
PACKAGE = "Honua.Sdk.Fixture"
MANIFEST = "eng/shipped-packages.txt"
LIBRARY = "src/Library.cs"
PROJECT = "src/Library.csproj"
CANDIDATE_PIN = {"sdk": {"version": "11.0.100", "workloadVersion": "11.0.100", "rollForward": "disable"}}
RELEASED_PIN = {"sdk": {"version": "10.0.401", "workloadVersion": "10.0.401", "rollForward": "disable"}}

# A package holds the lines of Library.cs; the comparison reports each released line that is gone.
FAKE_DOTNET = """
    #!/usr/bin/env python3
    import json, os, sys
    from pathlib import Path
    args = sys.argv[1:]
    call = {'args': args}
    if args[0] == 'pack':
        checkout = Path(args[1]).parents[1]
        call['sdk'] = json.loads((checkout / 'global.json').read_text())
        call['project'] = Path(args[1]).read_text()
        call['library'] = (checkout / 'src/Library.cs').read_text()
        (Path(args[args.index('-o') + 1]) / 'Fixture.1.0.0.nupkg').write_text(call['library'])
        if 'TEST_PACK_FAILURE' in os.environ:
            sys.exit('Could not build the package.')
    with open(os.environ['TEST_COMMAND_LOG'], 'a') as output:
        output.write(json.dumps(call) + '\\n')
    if args[:3] == ['tool', 'run', 'apicompat']:
        if 'TEST_TOOL_FAILURE' in os.environ:
            sys.exit('Could not load the package.')
        current = Path(args[5]).read_text().splitlines()
        released = Path(args[args.index('--baseline-package') + 1]).read_text().splitlines()
        missing = [member for member in released if member not in current]
        for member in missing:
            print(f"error CP0002: Member '{member}' exists on [Baseline] but not on the current package")
        sys.exit(1 if missing else 0)
"""


class ApiCompatibilityTests(unittest.TestCase):
    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.directory = Path(temporary.name)
        self.repository = self.directory / "repository"
        self.log = self.directory / "commands.jsonl"
        self.log.touch()
        self.bin_directory = self.directory / "bin"
        self.bin_directory.mkdir()
        fake = self.bin_directory / "dotnet"
        fake.write_text(textwrap.dedent(FAKE_DOTNET).lstrip())
        fake.chmod(0o755)

        self.repository.mkdir()
        self.git("init", "--quiet", "--initial-branch=trunk")
        self.write("scripts/validate-api-compat.sh", (ROOT / "scripts/validate-api-compat.sh").read_text())
        self.write(".gitignore", "artifacts/\n")
        self.write(MANIFEST, f"{PROJECT}|{PACKAGE}\n")
        self.write(PROJECT, "<Project />")
        self.write(LIBRARY, "Open\nClose\nRead\n")
        self.write("global.json", json.dumps(RELEASED_PIN))
        self.write_version("7.0.0")
        self.commit("chore: release 7.0.0")
        self.git("tag", "dotnet-sdk-v7.0.0")
        self.write("global.json", json.dumps(CANDIDATE_PIN))
        self.commit("chore: update the toolchain")

    def git(self, *args: str) -> str:
        identity = ["-c", "user.name=Test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false"]
        return subprocess.run(
            ["git", *identity, "-C", str(self.repository), *args], check=True, capture_output=True, text=True
        ).stdout

    def write(self, name: str, text: str) -> None:
        path = self.repository / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)

    def write_version(self, version: str) -> None:
        self.write("Directory.Build.props", f"<Project><HonuaSdkVersion>{version}</HonuaSdkVersion></Project>\n")

    def commit(self, message: str) -> None:
        self.git("add", "--all")
        self.git("commit", "--quiet", "--message", message)

    def change_library(self, members: str, message: str) -> None:
        self.write(LIBRARY, members)
        self.commit(message)

    def validate(self, title: str = "", **variables: str) -> subprocess.CompletedProcess[str]:
        environment = {key: value for key, value in os.environ.items()
                       if not key.startswith(("HONUA_API_COMPAT", "GITHUB_"))}
        environment.update(variables)
        environment["PATH"] = f"{self.bin_directory}{os.pathsep}{environment['PATH']}"
        environment["TEST_COMMAND_LOG"] = str(self.log)
        environment["HONUA_API_COMPAT_DECLARATION"] = title
        return subprocess.run(
            ["bash", str(self.repository / "scripts/validate-api-compat.sh"), "HEAD~1"],
            env=environment, capture_output=True, text=True, check=False,
        )

    def assert_passes(self, result: subprocess.CompletedProcess[str]) -> None:
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def assert_undeclared(self, result: subprocess.CompletedProcess[str]) -> None:
        self.assertEqual(1, result.returncode, result.stdout + result.stderr)
        self.assertIn("Undeclared breaking API changes", result.stderr)

    def packs(self) -> list[dict]:
        calls = [json.loads(line) for line in self.log.read_text().splitlines()]
        return [call for call in calls if call["args"][0] == "pack"]

    def report(self) -> str:
        return (self.repository / "artifacts/api-compat/differences.md").read_text()

    def test_undeclared_break_fails(self) -> None:
        self.change_library("Open\nRead\n", "fix: tidy up")
        result = self.validate("fix: tidy up")
        self.assert_undeclared(result)
        self.assertIn("CP0002: Member 'Close'", result.stdout)

    def test_declared_break_passes_and_is_reported(self) -> None:
        self.change_library("Open\nRead\n", "fix: tidy up")
        for title in ("fix!: remove Close", "feat(ai)!: remove Close"):
            with self.subTest(title=title):
                self.assert_passes(self.validate(title))
                self.assertIn("Introduced by this change", self.report())
                self.assertIn("CP0002: Member 'Close'", self.report())

    def test_title_without_the_mark_overrules_a_marked_commit(self) -> None:
        self.change_library("Open\nRead\n", "fix!: remove Close")
        self.assert_undeclared(self.validate("fix: tidy up"))

    def test_commits_declare_the_break_when_there_is_no_title(self) -> None:
        self.change_library("Open\nRead\n", "fix: tidy up\n\nBREAKING CHANGE: Close is gone.")
        self.assert_passes(self.validate())

    def test_break_on_the_base_does_not_fail_an_unrelated_change(self) -> None:
        self.change_library("Open\nRead\n", "fix!: remove Close")
        self.change_library("Open\nRead\nWrite\n", "feat: add Write")
        self.assert_passes(self.validate("feat: add Write"))
        self.assertIn("Accepted earlier", self.report())
        self.assertNotIn("Introduced by this change", self.report())

    def test_break_on_the_base_does_not_hide_another(self) -> None:
        self.change_library("Open\nRead\n", "fix!: remove Close")
        self.change_library("Read\n", "fix: tidy up")
        result = self.validate("fix: tidy up")
        self.assert_undeclared(result)
        self.assertIn("Member 'Open'", result.stdout)
        self.assertNotIn("Member 'Close'", result.stdout)

    def test_suppression_directory_fails(self) -> None:
        self.write(f"eng/api-compat/{PACKAGE}.xml", "<Suppressions />")
        self.commit("chore: suppress")
        result = self.validate("fix!: remove Close")
        self.assertEqual(1, result.returncode)
        self.assertIn("holds API suppressions", result.stderr)

    def test_tool_failure_fails_even_when_a_break_is_declared(self) -> None:
        result = self.validate("fix!: remove Close", TEST_TOOL_FAILURE="1")
        self.assertNotEqual(0, result.returncode)
        self.assertIn("Could not load the package.", result.stderr)

    def test_pack_failure_fails(self) -> None:
        self.assertNotEqual(0, self.validate(TEST_PACK_FAILURE="1").returncode)

    def test_removed_package_is_a_break(self) -> None:
        self.write(MANIFEST, "src/Other.csproj|Honua.Sdk.Other\n")
        self.commit("chore: drop a package")
        self.assert_undeclared(self.validate("chore: drop a package"))

    def test_missing_release_tag_fails(self) -> None:
        self.git("tag", "--delete", "dotnet-sdk-v7.0.0")
        result = self.validate()
        self.assertNotEqual(0, result.returncode)
        self.assertIn("No stable dotnet-sdk-v* release tag", result.stderr)

    def test_preview_is_not_the_released_baseline(self) -> None:
        self.change_library("Open\nRead\n", "fix!: remove Close")
        self.git("tag", "dotnet-sdk-v8.0.0-preview.1")
        self.change_library("Open\nRead\nWrite\n", "feat: add Write")
        self.assert_passes(self.validate("feat: add Write"))
        self.assertIn("since dotnet-sdk-v7.0.0", self.report())

    def test_release_with_breaks_needs_a_new_major_version(self) -> None:
        for version, passes in (("7.1.0", False), ("8.0.0", True)):
            with self.subTest(version=version):
                self.write_version(version)
                self.change_library("Open\nRead\n", f"chore: release {version}")
                self.git("tag", f"dotnet-sdk-v{version}")
                result = self.validate()
                self.git("tag", "--delete", f"dotnet-sdk-v{version}")
                if passes:
                    self.assert_passes(result)
                else:
                    self.assert_undeclared(result)

    def test_released_source_is_packed_unchanged_with_the_candidate_toolchain(self) -> None:
        self.write(LIBRARY, "Open\nClose\nRead\nWrite\n")
        self.commit("feat: add Write")
        self.assert_passes(self.validate())
        released, candidate = self.packs()
        self.assertEqual("Open\nClose\nRead\n", released["library"])
        self.assertEqual("Open\nClose\nRead\nWrite\n", candidate["library"])
        for call in (released, candidate):
            self.assertEqual(CANDIDATE_PIN, call["sdk"])
            self.assertIn("/p:TreatWarningsAsErrors=true", call["args"])
            self.assertIn("/p:ContinuousIntegrationBuild=true", call["args"])
        for argument in ("/p:TargetFramework=net11.0", "/p:TargetFrameworks=net11.0",
                         "/p:RestoreEnablePackagePruning=false", "/p:NuGetAudit=false"):
            self.assertIn(argument, released["args"])
            self.assertNotIn(argument, candidate["args"])

    def test_comparison_checks_the_api_and_parameter_names(self) -> None:
        self.assert_passes(self.validate())
        comparison = json.loads(self.log.read_text().splitlines()[-1])["args"]
        self.assertEqual(["tool", "run", "apicompat", "--", "package"], comparison[:5])
        self.assertIn("--run-api-compat", comparison)
        self.assertIn("--enable-rule-cannot-change-parameter-name", comparison)

    def test_net11_baseline_keeps_framework_package_pruning(self) -> None:
        self.write(PROJECT, "<Project><TargetFrameworks>net11.0</TargetFrameworks></Project>")
        self.commit("chore: target net11.0")
        self.git("tag", "--force", "dotnet-sdk-v7.0.0")
        self.change_library("Open\nClose\nRead\nWrite\n", "feat: add Write")
        self.assert_passes(self.validate())
        self.assertNotIn("/p:RestoreEnablePackagePruning=false", self.packs()[0]["args"])


class ReleaseConfigurationTests(unittest.TestCase):
    def test_releases_are_numbered_previews(self) -> None:
        package = json.loads((ROOT / "release-please-config.json").read_text())["packages"]["."]
        self.assertEqual("prerelease", package["versioning"])
        self.assertEqual("preview.1", package["prerelease-type"])
        self.assertIs(True, package["prerelease"])


if __name__ == "__main__":
    unittest.main()

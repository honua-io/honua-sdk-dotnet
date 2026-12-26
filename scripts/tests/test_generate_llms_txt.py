import importlib.util
import pathlib
import unittest

SCRIPT = pathlib.Path(__file__).resolve().parents[1] / "generate-llms-txt.py"
SPEC = importlib.util.spec_from_file_location("generate_llms_txt", SCRIPT)
assert SPEC and SPEC.loader
MOD = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MOD)


class GenerateLlmsTxtTests(unittest.TestCase):
    def test_render_includes_version_entry_points_and_all_packages(self) -> None:
        text = MOD.render()
        self.assertIn(f"v{MOD.read_version()}", text)
        self.assertIn("`net11.0` only", text)
        for symbol in ("AddHonua", "AddHonuaClient", "IHonuaClient", "HonuaClient.Create"):
            self.assertIn(symbol, text)
        packages = MOD.read_packages()
        self.assertEqual(len(packages), 19)
        for pkg_id, _ in packages:
            self.assertIn(f"`{pkg_id}`", text)


if __name__ == "__main__":
    unittest.main()

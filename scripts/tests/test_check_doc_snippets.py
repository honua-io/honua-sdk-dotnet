import importlib.util
import pathlib
import tempfile
import unittest

SCRIPT = pathlib.Path(__file__).resolve().parents[1] / "check-doc-snippets.py"
SPEC = importlib.util.spec_from_file_location("check_doc_snippets", SCRIPT)
assert SPEC and SPEC.loader
MOD = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MOD)


class CheckDocSnippetsTests(unittest.TestCase):
    def test_split_leading_usings_handles_comments_and_using_var(self) -> None:
        lines = [
            "using Honua.Sdk; // umbrella",
            "using System.Text.Json;",
            "using var doc = JsonDocument.Parse(\"{}\");",
        ]
        usings, rest = MOD.split_leading_usings(lines)
        self.assertEqual(usings, ["using Honua.Sdk;", "using System.Text.Json;"])
        self.assertEqual(rest, ["using var doc = JsonDocument.Parse(\"{}\");"])

    def test_split_types_keeps_primary_constructor_class(self) -> None:
        lines = [
            "public sealed class Store(",
            "    object dep)",
            "{",
            "    public void Run() { }",
            "}",
            "var s = new Store(new object());",
        ]
        types, stmts = MOD.split_types_and_statements(lines)
        self.assertEqual(types, lines[:5])
        self.assertEqual(stmts, ["var s = new Store(new object());"])

    def test_skip_directive_requires_non_empty_reason(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = pathlib.Path(tmp)
            (root / "src").mkdir()
            (root / "README.md").write_text(
                '<!-- doc-compile: skip reason="" -->\n```csharp\nbroken();\n```\n',
                encoding="utf-8",
            )
            _, _, errors = MOD.generate_sources(root, root / "out", {})
            self.assertEqual(len(errors), 1)
            self.assertIn("non-empty reason", errors[0])

    def test_skip_directive_with_reason_skips_block(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = pathlib.Path(tmp)
            (root / "src").mkdir()
            (root / "README.md").write_text(
                '<!-- doc-compile: skip reason="pseudo-code" -->\n```csharp\nbroken();\n```\n',
                encoding="utf-8",
            )
            total, skipped, errors = MOD.generate_sources(root, root / "out", {})
            self.assertEqual((total, skipped, errors), (1, 1, []))

    def test_has_value_return_detects_top_level_return(self) -> None:
        self.assertTrue(MOD.has_value_return(["if (true) {", "}", "return 0;"]))
        self.assertFalse(MOD.has_value_return(["Func<int> f = () => {", "    return 1;", "};"]))


if __name__ == "__main__":
    unittest.main()

from __future__ import annotations

import importlib.util
from pathlib import Path
import sys
import tempfile
import unittest

SCRIPT = Path(__file__).resolve().parents[1] / "verify_skills.py"
SPEC = importlib.util.spec_from_file_location("verify_skills", SCRIPT)
verify_skills = importlib.util.module_from_spec(SPEC)
sys.modules[SPEC.name] = verify_skills
SPEC.loader.exec_module(verify_skills)

REPO_ROOT = Path(__file__).resolve().parents[2]


class VerifySkillsTests(unittest.TestCase):
    def test_repo_skills_pass_validation_and_generate_compile_project(self) -> None:
        snippets, errors = verify_skills.validate_skills(REPO_ROOT)
        self.assertEqual([], errors)
        self.assertGreaterEqual(len(snippets), 8)

        with tempfile.TemporaryDirectory() as tmp:
            out_dir = Path(tmp) / "skill-snippets"
            proj = verify_skills.generate_compile_project(REPO_ROOT, out_dir, snippets)
            self.assertTrue(proj.is_file())
            self.assertIn("<IsAotCompatible>true</IsAotCompatible>", proj.read_text(encoding="utf-8"))
            generated_cs = sorted(out_dir.glob("S*.cs"))
            self.assertEqual(len(snippets), len(generated_cs))

    def test_rejects_mismatched_name_and_line_budget_overflow(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            skill_dir = root / "skills" / "demo-skill"
            skill_dir.mkdir(parents=True)
            (root / "skills" / "README.md").write_text("[demo](demo-skill/SKILL.md)\n", encoding="utf-8")
            oversized_body = "\n".join(f"// line {i}" for i in range(130))
            (skill_dir / "SKILL.md").write_text(
                f"---\nname: wrong-name\ndescription: demo\n---\n```csharp\n{oversized_body}\n```\n",
                encoding="utf-8",
            )

            _, errors = verify_skills.validate_skills(root, vocab_path=root / "none.json", max_lines=120)
            self.assertTrue(any("wrong-name" in err for err in errors), errors)
            self.assertTrue(any("exceeds budget" in err for err in errors), errors)

    def test_rejects_retired_vocabulary_and_missing_csharp_blocks(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            skill_dir = root / "skills" / "clean-skill"
            skill_dir.mkdir(parents=True)
            (root / "skills" / "README.md").write_text("[clean](clean-skill/SKILL.md)\n", encoding="utf-8")
            (skill_dir / "SKILL.md").write_text(
                "---\nname: clean-skill\ndescription: uses retired term\n---\nQuery a hosted feature layer.\n",
                encoding="utf-8",
            )

            _, errors = verify_skills.validate_skills(root, vocab_path=REPO_ROOT / "scripts" / "ci" / "vocabulary.v1.json")
            self.assertTrue(any("retired term" in err for err in errors), errors)
            self.assertTrue(any("at least one compilable" in err for err in errors), errors)


if __name__ == "__main__":
    unittest.main()

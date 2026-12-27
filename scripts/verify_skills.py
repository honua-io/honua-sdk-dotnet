#!/usr/bin/env python3
"""Validate Honua .NET SDK agent skills and compile every fenced C# snippet with AOT analyzers."""
from __future__ import annotations

import argparse
from dataclasses import dataclass
import json
import os
import pathlib
import re
import shutil
import subprocess
import sys

REPO_ROOT = pathlib.Path(__file__).resolve().parents[1]
SKILLS_DIR = REPO_ROOT / "skills"
VOCAB_PATH = REPO_ROOT / "scripts" / "ci" / "vocabulary.v1.json"
DEFAULT_OUT = REPO_ROOT / "artifacts" / "skill-snippets"
MAX_SKILL_LINES = 120

SCALAR_RE = re.compile(r"^([A-Za-z_][A-Za-z0-9_-]*):\s*(.*)$")
CSHARP_FENCE_RE = re.compile(r"```(?:csharp|cs)\b[^\n]*\n(?P<code>.*?)```", re.DOTALL)
FORBIDDEN_ATTRIBUTION_RE = re.compile(
    r"co-authored-by:\s*.*(?:claude|anthropic|codex|copilot|chatgpt|openai|gemini|gpt-[0-9])"
    r"|generated with\s*(?:\[)?(?:claude|codex|github copilot)",
    re.IGNORECASE,
)


@dataclass(frozen=True)
class SkillSnippet:
    skill_name: str
    rel_path: str
    start_line: int
    code: str


def parse_frontmatter(text: str) -> tuple[dict[str, str] | None, str | None]:
    normalized = text.replace("\r\n", "\n")
    if not normalized.startswith("---\n"):
        return None, "missing YAML frontmatter opening fence"
    lines = normalized.split("\n")
    fields: dict[str, str] = {}
    for index, raw in enumerate(lines[1:], start=2):
        if raw.strip() == "---":
            return fields, None
        if not raw.strip():
            continue
        match = SCALAR_RE.match(raw)
        if not match:
            return fields, f"frontmatter line {index} is not a 'key: value' pair"
        fields[match.group(1)] = match.group(2).strip().strip("\"'")
    return fields, "unclosed YAML frontmatter fence"


def count_lines(text: str) -> int:
    normalized = text.replace("\r\n", "\n")
    lines = normalized.split("\n")
    return len(lines) - 1 if normalized.endswith("\n") else len(lines)


def load_retired_doc_patterns(vocab_path: pathlib.Path) -> list[tuple[re.Pattern[str], str]]:
    if not vocab_path.is_file():
        return []
    policy = json.loads(vocab_path.read_text(encoding="utf-8"))
    return [
        (re.compile(rule["pattern"], re.IGNORECASE), rule["replacement"])
        for rule in policy.get("docPhrases", [])
    ]


def extract_csharp_snippets(skill_name: str, rel_path: str, text: str) -> list[SkillSnippet]:
    snippets: list[SkillSnippet] = []
    for match in CSHARP_FENCE_RE.finditer(text):
        start_line = text.count("\n", 0, match.start("code")) + 1
        snippets.append(SkillSnippet(skill_name, rel_path, start_line, match.group("code")))
    return snippets


def validate_skills(
    root: pathlib.Path,
    vocab_path: pathlib.Path = VOCAB_PATH,
    max_lines: int = MAX_SKILL_LINES,
) -> tuple[list[SkillSnippet], list[str]]:
    skills_dir = root / "skills"
    if not skills_dir.is_dir():
        return [], [f"missing skills directory: {skills_dir}"]

    errors: list[str] = []
    snippets: list[SkillSnippet] = []
    patterns = load_retired_doc_patterns(vocab_path)
    readme_path = skills_dir / "README.md"
    readme_text = readme_path.read_text(encoding="utf-8") if readme_path.is_file() else ""
    if not readme_text:
        errors.append("skills/README.md is missing or empty")

    skill_files = sorted(skills_dir.glob("*/SKILL.md"))
    if not skill_files:
        errors.append("no skills/*/SKILL.md files found")
        return [], errors

    for skill_path in skill_files:
        skill_name = skill_path.parent.name
        rel = skill_path.relative_to(root).as_posix()
        text = skill_path.read_text(encoding="utf-8")

        fields, fm_err = parse_frontmatter(text)
        if fm_err or fields is None:
            errors.append(f"{rel}: {fm_err}")
        else:
            if fields.get("name") != skill_name:
                errors.append(f"{rel}: frontmatter name '{fields.get('name')}' != directory '{skill_name}'")
            if not fields.get("description"):
                errors.append(f"{rel}: frontmatter description is required")

        line_count = count_lines(text)
        if line_count > max_lines:
            errors.append(f"{rel}: {line_count} lines exceeds budget of {max_lines}")

        if f"{skill_name}/SKILL.md" not in readme_text:
            errors.append(f"skills/README.md does not link {skill_name}/SKILL.md")

        if FORBIDDEN_ATTRIBUTION_RE.search(text):
            errors.append(f"{rel}: contains forbidden AI attribution text")

        for regex, replacement in patterns:
            if regex.search(text):
                errors.append(f"{rel}: matches retired term pattern /{regex.pattern}/ (use {replacement})")

        found = extract_csharp_snippets(skill_name, rel, text)
        if not found:
            errors.append(f"{rel}: must contain at least one compilable ```csharp block")
        snippets.extend(found)

    return snippets, errors


def generate_compile_project(root: pathlib.Path, out_dir: pathlib.Path, snippets: list[SkillSnippet]) -> pathlib.Path:
    if out_dir.exists():
        shutil.rmtree(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)

    sdk_proj = os.path.relpath(root / "src" / "Honua.Sdk" / "Honua.Sdk.csproj", out_dir)
    csproj = f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <IsAotCompatible>true</IsAotCompatible>
    <IsTrimmable>true</IsTrimmable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <RestorePackagesWithLockFile>false</RestorePackagesWithLockFile>
    <!-- Snippet classes illustrate application code; keep all CS*/IL* AOT/trim and correctness analyzers as errors. -->
    <NoWarn>CA1050;CA1062;CA2007</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="{sdk_proj}" />
  </ItemGroup>
</Project>
"""
    proj_path = out_dir / "SkillSnippets.csproj"
    proj_path.write_text(csproj, encoding="utf-8")

    for index, snippet in enumerate(snippets, start=1):
        safe_name = re.sub(r"[^A-Za-z0-9]+", "_", snippet.skill_name).strip("_")
        source_path = root / snippet.rel_path
        content = f'#line {snippet.start_line} "{source_path}"\n{snippet.code}\n'
        (out_dir / f"S{index:02d}_{safe_name}.cs").write_text(content, encoding="utf-8")

    return proj_path


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=pathlib.Path, default=REPO_ROOT)
    parser.add_argument("--out", type=pathlib.Path, default=DEFAULT_OUT)
    parser.add_argument("--generate-only", action="store_true")
    parser.add_argument("--configuration", default="Release")
    args = parser.parse_args(argv)

    snippets, errors = validate_skills(args.root.resolve(), args.root.resolve() / "scripts" / "ci" / "vocabulary.v1.json")
    if errors:
        for err in errors:
            print(f"error: {err}", file=sys.stderr)
        return 1

    proj_path = generate_compile_project(args.root.resolve(), args.out.resolve(), snippets)
    print(f"Validated {len(snippets)} C# skill snippet(s) into {proj_path}")
    if args.generate_only:
        return 0

    cmd = [
        "dotnet",
        "build",
        str(proj_path),
        "-c",
        args.configuration,
        "-p:TreatWarningsAsErrors=true",
        "-p:IsAotCompatible=true",
        "-p:MSBuildEnableWorkloadResolver=false",
        "--nologo",
    ]
    return subprocess.call(cmd)


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))

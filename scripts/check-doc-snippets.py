#!/usr/bin/env python3
"""Compile every fenced C# code block in docs and package READMEs.

Extracts all ```csharp / ```cs blocks from README.md, INSTALL.md,
COMPATIBILITY.md, docs/*.md (excluding generated SUMMARY.md), docs/features/*.md,
and src/*/README.md, writes a temporary project referencing every shipped SDK
library project (plus Microsoft.Extensions.Hosting), and compiles it with
`dotnet build`.

Real ambient variables referenced by fragment snippets are declared per file in
scripts/doc-snippets/contexts.json using their exact SDK/BCL types (never
`dynamic`). A block may opt out only with an explicit directive immediately
above the fence:

    <!-- doc-compile: skip reason="why this block is not compilable C#" -->

An empty or missing reason fails the check.
"""
from __future__ import annotations

import argparse
import glob
import json
import os
import pathlib
import re
import shutil
import subprocess
import sys

REPO_ROOT = pathlib.Path(__file__).resolve().parents[1]
CONTEXTS_PATH = REPO_ROOT / "scripts" / "doc-snippets" / "contexts.json"
DEFAULT_OUT = REPO_ROOT / "artifacts" / "doc-snippets"

FENCE_RE = re.compile(
    r"(?P<directive>(?:<!--\s*doc-(?:compile|run):[^>]*-->\s*\n)?)"
    r"```(?:csharp|cs)\b[^\n]*\n(?P<code>.*?)```",
    re.DOTALL,
)
SKIP_RE = re.compile(r"<!--\s*doc-compile:\s*skip(?:\s+reason=\"(?P<reason>[^\"]*)\")?\s*-->")
DOCRUN_FILE_RE = re.compile(r"<!--\s*doc-run:\s*file=[^>]+-->")
TYPE_DECL_RE = re.compile(
    r"^(?:public|internal|private|protected|file)?\s*"
    r"(?:sealed|abstract|static|partial)?\s*"
    r"(?:class|struct|record|interface|enum)\s+\w+"
)
USING_NS_RE = re.compile(r"^using\s+(?!var\b)(?!\()")


def discover_markdown_files(root: pathlib.Path) -> list[pathlib.Path]:
    patterns = [
        "README.md",
        "INSTALL.md",
        "COMPATIBILITY.md",
        "docs/*.md",
        "docs/features/*.md",
        "src/*/README.md",
    ]
    found: set[pathlib.Path] = set()
    for pat in patterns:
        for path in glob.glob(str(root / pat)):
            p = pathlib.Path(path)
            if p.name == "SUMMARY.md" and p.parent.name == "docs":
                continue
            found.add(p)
    return sorted(found)


def split_leading_usings(lines: list[str]) -> tuple[list[str], list[str]]:
    usings: list[str] = []
    prefix: list[str] = []
    idx = 0
    while idx < len(lines):
        raw = lines[idx]
        code = re.sub(r"//.*$", "", raw).strip()
        if USING_NS_RE.match(code) and code.endswith(";"):
            usings.append(code)
            idx += 1
        elif code == "" or raw.strip().startswith("//"):
            prefix.append(raw)
            idx += 1
        else:
            break
    return usings, prefix + lines[idx:]


def split_types_and_statements(lines: list[str]) -> tuple[list[str], list[str]]:
    types: list[str] = []
    stmts: list[str] = []
    in_type = False
    brace_depth = 0
    paren_depth = 0
    saw_brace = False
    for line in lines:
        code = re.sub(r"//.*$", "", line)
        stripped = code.strip()
        if not in_type and TYPE_DECL_RE.match(stripped) and brace_depth == 0:
            in_type = True
            saw_brace = "{" in code
            types.append(line)
            brace_depth += code.count("{") - code.count("}")
            paren_depth += code.count("(") - code.count(")")
            if paren_depth == 0 and ((saw_brace and brace_depth == 0) or (not saw_brace and stripped.endswith(";"))):
                in_type = False
                brace_depth = 0
                saw_brace = False
            continue
        if in_type:
            if "{" in code:
                saw_brace = True
            types.append(line)
            brace_depth += code.count("{") - code.count("}")
            paren_depth += code.count("(") - code.count(")")
            if paren_depth == 0 and ((saw_brace and brace_depth == 0) or (not saw_brace and stripped.endswith(";"))):
                in_type = False
                brace_depth = 0
                saw_brace = False
        else:
            stmts.append(re.sub(r"=\s*/\*[^*]+\*/\s*;", "= default!;", line))
    return types, stmts


def has_value_return(stmt_lines: list[str]) -> bool:
    depth = 0
    for line in stmt_lines:
        code = re.sub(r"//.*$", "", line)
        if depth == 0 and re.match(r"^\s*return\s+\S", code):
            return True
        depth += code.count("{") - code.count("}")
    return False


def load_contexts(path: pathlib.Path) -> dict[str, dict]:
    if not path.is_file():
        return {}
    return json.loads(path.read_text(encoding="utf-8"))


def write_project(root: pathlib.Path, out_dir: pathlib.Path) -> pathlib.Path:
    lib_csprojs = sorted(
        p for p in (root / "src").glob("*/*.csproj")
        if p.name != "Honua.Sdk.Cli.csproj"
    )
    refs = "\n".join(
        f'    <ProjectReference Include="{os.path.relpath(p, out_dir)}" />'
        for p in lib_csprojs
    )
    csproj = f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
    <EnableNETAnalyzers>false</EnableNETAnalyzers>
    <RestorePackagesWithLockFile>false</RestorePackagesWithLockFile>
    <NoWarn>CS0168;CS0219;CS1998;CS8321;CS0618;CS8600;CS8601;CS8602;CS8603;CS8604;CS8618;CS8625;CS0162;CS0164;CS0414;CS0649</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Extensions.Hosting" />
    <PackageReference Include="xunit" />
  </ItemGroup>
  <ItemGroup>
{refs}
  </ItemGroup>
</Project>
"""
    proj_path = out_dir / "DocSnippets.csproj"
    proj_path.write_text(csproj, encoding="utf-8")
    return proj_path


def _merge_usings(target: list[str], seen: set[str], items: list[str]) -> None:
    for item in items:
        stmt = item if item.endswith(";") else f"using {item};"
        if stmt not in seen:
            seen.add(stmt)
            target.append(stmt)


def _collect_blocks(
    rel: str,
    text: str,
    usings: list[str],
    seen_usings: set[str],
) -> tuple[int, int, list[str], list[tuple[int, int, list[str]]], list[tuple[int, int, list[str], bool]], list[tuple[int, int, list[str], list[str], list[str]]]]:
    file_types: list[tuple[int, int, list[str]]] = []
    file_methods: list[tuple[int, int, list[str], bool]] = []
    standalone: list[tuple[int, int, list[str], list[str], list[str]]] = []
    errors: list[str] = []
    total = 0
    skipped = 0

    for bidx, match in enumerate(FENCE_RE.finditer(text), 1):
        total += 1
        directive = match.group("directive").strip()
        is_docrun = bool(directive and DOCRUN_FILE_RE.match(directive))
        if directive and directive.startswith("<!-- doc-compile:"):
            skip = SKIP_RE.match(directive)
            if not skip or not (skip.group("reason") or "").strip():
                line_no = text[:match.start()].count("\n") + 1
                errors.append(f"{rel}:{line_no}: doc-compile skip directive requires a non-empty reason")
                continue
            skipped += 1
            continue

        start_line = text[:match.start("code")].count("\n") + 1
        block_usings, rest = split_leading_usings(match.group("code").splitlines())
        type_lines, stmt_lines = split_types_and_statements(rest)
        if is_docrun and not any("static class HonuaHost" in ln for ln in type_lines):
            standalone.append((bidx, start_line, block_usings, type_lines, stmt_lines))
            continue

        _merge_usings(usings, seen_usings, block_usings)
        if type_lines:
            file_types.append((bidx, start_line, type_lines))
        if any(ln.strip() and not ln.strip().startswith("//") for ln in stmt_lines):
            file_methods.append((bidx, start_line, stmt_lines, has_value_return(stmt_lines)))

    return total, skipped, errors, file_types, file_methods, standalone


def _render_file_types(md_path: pathlib.Path, file_types: list[tuple[int, int, list[str]]]) -> list[str]:
    lines: list[str] = []
    seen_names: set[str] = set()
    for bidx, start_line, tlines in file_types:
        m_name = re.search(r"\b(?:class|struct|record|interface|enum)\s+(\w+)", "\n".join(tlines))
        tname = m_name.group(1) if m_name else f"T{bidx}"
        if tname in seen_names:
            lines.extend([f"    namespace Dup_{bidx:02d}", "    {", f'#line {start_line} "{md_path}"', *tlines, "    }"])
        else:
            seen_names.add(tname)
            lines.extend([f'#line {start_line} "{md_path}"', *tlines])
    return lines


def _render_methods(
    md_path: pathlib.Path,
    fidx: int,
    file_methods: list[tuple[int, int, list[str], bool]],
    locals_list: list[str],
) -> list[str]:
    if not file_methods:
        return []
    lines = [f"    internal static class Snippets_{fidx:02d}", "    {"]
    for bidx, start_line, slines, returns_int in file_methods:
        ret = "Task<int>" if returns_int else "Task"
        body_text = "\n".join(slines)
        params = [
            f"{decl} = default!"
            for decl in locals_list
            if not re.search(rf"\b(?:var|[\w<>\[\]?\.]+)\s+{re.escape(decl.strip().split()[-1])}\s*=", body_text)
        ]
        lines.append(f"        public static async {ret} B{bidx:02d}({', '.join(params)})")
        lines.extend(["        {", f'#line {start_line} "{md_path}"', *("            " + ln for ln in slines), "        }"])
    lines.append("    }")
    return lines


def _render_standalone(
    md_path: pathlib.Path,
    standalone: list[tuple[int, int, list[str], list[str], list[str]]],
) -> list[str]:
    lines: list[str] = []
    for bidx, start_line, busings, tlines, slines in standalone:
        lines.extend([f"    namespace Standalone_{bidx:02d}", "    {", *(f"        {u}" for u in busings)])
        if tlines:
            lines.extend([f'#line {start_line} "{md_path}"', *tlines])
        if any(ln.strip() and not ln.strip().startswith("//") for ln in slines):
            lines.extend([
                f"        internal static class Program_{bidx:02d}",
                "        {",
                "            public static async Task MainAsync(string[] args = null!)",
                "            {",
                f'#line {start_line} "{md_path}"',
                *("                " + ln for ln in slines),
                "            }",
                "        }",
            ])
        lines.append("    }")
    return lines


def generate_sources(root: pathlib.Path, out_dir: pathlib.Path, contexts: dict[str, dict]) -> tuple[int, int, list[str]]:
    if out_dir.exists():
        shutil.rmtree(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    write_project(root, out_dir)

    global_ctx = contexts.get("_default", {})
    total_blocks = 0
    skipped_blocks = 0
    errors: list[str] = []

    for fidx, md_path in enumerate(discover_markdown_files(root), 1):
        text = md_path.read_text(encoding="utf-8")
        if not FENCE_RE.search(text):
            continue
        rel = md_path.relative_to(root).as_posix()
        file_ctx = contexts.get(rel, {})
        ns = "DocSnippets.F_" + re.sub(r"[^A-Za-z0-9]+", "_", rel).strip("_")
        usings: list[str] = []
        seen_usings: set[str] = set()
        _merge_usings(usings, seen_usings, global_ctx.get("usings", []) + file_ctx.get("usings", []))

        total, skipped, block_errors, file_types, file_methods, standalone = _collect_blocks(
            rel, text, usings, seen_usings,
        )
        total_blocks += total
        skipped_blocks += skipped
        errors.extend(block_errors)

        locals_list = global_ctx.get("vars", []) + file_ctx.get("vars", [])
        lines = [
            f"namespace {ns}",
            "{",
            *(f"    {u}" for u in usings),
            *_render_file_types(md_path, file_types),
            *_render_methods(md_path, fidx, file_methods, locals_list),
            *_render_standalone(md_path, standalone),
            "}",
        ]
        (out_dir / f"F{fidx:02d}.cs").write_text("\n".join(lines) + "\n", encoding="utf-8")

    return total_blocks, skipped_blocks, errors


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=pathlib.Path, default=DEFAULT_OUT)
    parser.add_argument("--generate-only", action="store_true")
    parser.add_argument("--no-restore", action="store_true")
    parser.add_argument("--configuration", default="Release")
    args = parser.parse_args(argv)

    contexts = load_contexts(CONTEXTS_PATH)
    total, skipped, errors = generate_sources(REPO_ROOT, args.out, contexts)
    if errors:
        for err in errors:
            print(f"::error::{err}", file=sys.stderr)
        return 1

    print(f"Generated doc snippet project for {total} C# block(s) ({skipped} skipped) in {args.out}")
    if args.generate_only:
        return 0

    cmd = [
        "dotnet",
        "build",
        str(args.out / "DocSnippets.csproj"),
        "-c",
        args.configuration,
        "-p:MSBuildEnableWorkloadResolver=false",
        "--nologo",
    ]
    if args.no_restore:
        cmd.append("--no-restore")
    return subprocess.call(cmd)


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))

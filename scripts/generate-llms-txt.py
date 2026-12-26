#!/usr/bin/env python3
"""Generate docs/llms.txt for coding agents from the shipped repo metadata.

Derives the index mechanically from:
- Directory.Build.props (version)
- eng/shipped-packages.txt (package inventory)
- src/*/README.md (first summary line per package)
- docs/okf-bundle.v1.json + doc frontmatter (published guides & references)

Run with --check in CI to fail when docs/llms.txt drifts from source.
"""
from __future__ import annotations

import argparse
import json
import pathlib
import re
import sys

REPO_ROOT = pathlib.Path(__file__).resolve().parents[1]
MANIFEST_PATH = REPO_ROOT / "docs" / "okf-bundle.v1.json"
SHIPPED_PATH = REPO_ROOT / "eng" / "shipped-packages.txt"
PROPS_PATH = REPO_ROOT / "Directory.Build.props"
OUTPUT_PATH = REPO_ROOT / "docs" / "llms.txt"
SCALAR_RE = re.compile(r"^([A-Za-z_][A-Za-z0-9_]*):\s*(.*)$")
VERSION_RE = re.compile(r"<HonuaSdkVersion>([^<]+)</HonuaSdkVersion>")
REPO_URL = "https://github.com/honua-io/honua-sdk-dotnet/blob/trunk"


def read_version() -> str:
    match = VERSION_RE.search(PROPS_PATH.read_text(encoding="utf-8"))
    if not match:
        raise ValueError("Could not locate <HonuaSdkVersion> in Directory.Build.props")
    return match.group(1).strip()


def read_frontmatter(path: pathlib.Path) -> dict[str, str]:
    text = path.read_text(encoding="utf-8")
    if not text.startswith("---"):
        return {}
    end = text.find("---", 3)
    if end == -1:
        return {}
    fields: dict[str, str] = {}
    for line in text[3:end].splitlines():
        match = SCALAR_RE.match(line.strip())
        if match:
            fields[match.group(1)] = match.group(2).strip().strip('"')
    return fields


def read_package_summary(csproj_rel: str) -> str:
    readme = (REPO_ROOT / csproj_rel).parent / "README.md"
    if not readme.is_file():
        return ""
    lines: list[str] = []
    for raw in readme.read_text(encoding="utf-8").splitlines():
        line = raw.strip()
        if not line:
            if lines:
                break
            continue
        if line.startswith("#") or line.startswith(">") or line.startswith("```"):
            continue
        if line.startswith("- "):
            lines.append(line[2:])
            break
        lines.append(line)
    summary = " ".join(lines).strip()
    return summary.split(". ")[0].rstrip(".") + "." if summary else ""


def read_packages() -> list[tuple[str, str]]:
    packages: list[tuple[str, str]] = []
    for raw in SHIPPED_PATH.read_text(encoding="utf-8").splitlines():
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        csproj_rel, pkg_id = line.split("|", 1)
        packages.append((pkg_id.strip(), read_package_summary(csproj_rel.strip())))
    return packages


def read_docs() -> list[tuple[str, str, str]]:
    manifest = json.loads(MANIFEST_PATH.read_text(encoding="utf-8"))
    root = REPO_ROOT / manifest["root"]
    excluded_dirs = {(REPO_ROOT / e["path"]).resolve() for e in manifest["excludedDirs"]}
    excluded_files = {(REPO_ROOT / e["path"]).resolve() for e in manifest["excludedFiles"]}
    pages: list[tuple[str, str, str]] = []
    for path in sorted(root.rglob("*.md")):
        resolved = path.resolve()
        if resolved in excluded_files or any(p in excluded_dirs for p in resolved.parents):
            continue
        fields = read_frontmatter(path)
        if not fields.get("type"):
            continue
        rel = path.relative_to(root).as_posix()
        title = fields.get("title") or rel
        desc = fields.get("description") or ""
        pages.append((rel, title, desc))
    return pages


def render() -> str:
    version = read_version()
    packages = read_packages()
    docs = read_docs()
    lines = [
        "# Honua .NET SDK",
        "",
        f"> Official .NET client libraries for Honua Server (v{version}, `net11.0` only — requires the .NET 11 SDK pinned in `global.json`).",
        "",
        "## Entry points",
        "",
        "- `services.AddHonua(o => { o.BaseAddress = ...; })`: single DI call registering enabled core clients.",
        "- `services.AddHonuaClient(o => { o.BaseAddress = ...; })`: returns composable `IHonuaBuilder` for DI hosts.",
        "- `IHonuaClient`: unified facade exposing every enabled protocol and admin client.",
        "- `HonuaClient.Create(new Uri(...), o => ...)`: standalone disposable client for tools without a DI host.",
        "",
        f"## Packages ({len(packages)} shipped in lockstep)",
        "",
    ]
    for pkg_id, summary in packages:
        suffix = f": {summary}" if summary else ""
        lines.append(f"- `{pkg_id}`{suffix}")
    lines.extend(["", "## Documentation", ""])
    for rel, title, desc in docs:
        detail = f": {desc}" if desc else ""
        lines.append(f"- [{title}]({REPO_URL}/docs/{rel}){detail}")
    lines.extend([
        "",
        "## Core pages",
        "",
        f"- [README]({REPO_URL}/README.md): overview, install, and quick usage.",
        f"- [INSTALL]({REPO_URL}/INSTALL.md): NuGet, GitHub Packages, prereleases, and authentication.",
        f"- [COMPATIBILITY]({REPO_URL}/COMPATIBILITY.md): SemVer, deprecation window, and breaking-change policy.",
        "",
    ])
    return "\n".join(lines)


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="fail if docs/llms.txt is stale")
    args = parser.parse_args(argv)

    rendered = render()
    if args.check:
        current = OUTPUT_PATH.read_text(encoding="utf-8") if OUTPUT_PATH.is_file() else ""
        if current != rendered:
            print(
                "::error::docs/llms.txt is stale. Run 'python3 scripts/generate-llms-txt.py' and commit the result.",
                file=sys.stderr,
            )
            return 1
        print(f"docs/llms.txt is current ({len(rendered.splitlines())} lines).")
        return 0

    OUTPUT_PATH.write_text(rendered, encoding="utf-8", newline="\n")
    print(f"Wrote docs/llms.txt ({len(rendered.splitlines())} lines).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))

#!/usr/bin/env python3
"""Promote Roslyn PublicAPI.Unshipped.txt entries into PublicAPI.Shipped.txt."""

from __future__ import annotations

import argparse
from dataclasses import dataclass
from pathlib import Path
import sys
from typing import Sequence

SHIPPED_FILENAME = "PublicAPI.Shipped.txt"
UNSHIPPED_FILENAME = "PublicAPI.Unshipped.txt"
REMOVED_PREFIX = "*REMOVED*"
DEFAULT_HEADER = "#nullable enable"


@dataclass(frozen=True)
class ParsedApiFile:
    headers: tuple[str, ...]
    symbols: tuple[str, ...]
    removals: tuple[str, ...]


@dataclass(frozen=True)
class PackagePlan:
    package_name: str
    shipped_path: Path
    unshipped_path: Path
    added_count: int
    removed_count: int
    next_shipped_text: str
    next_unshipped_text: str
    shipped_changed: bool
    unshipped_changed: bool

    @property
    def needs_update(self) -> bool:
        return self.shipped_changed or self.unshipped_changed


def parse_api_text(text: str, source_label: str) -> ParsedApiFile:
    headers: list[str] = []
    symbols: list[str] = []
    removals: list[str] = []
    seen_headers: set[str] = set()

    for line_no, raw_line in enumerate(text.splitlines(), start=1):
        line = raw_line.strip()
        if not line:
            continue
        if line.startswith("#"):
            if line not in seen_headers:
                seen_headers.add(line)
                headers.append(line)
            continue
        if line.startswith(REMOVED_PREFIX):
            removed_symbol = line[len(REMOVED_PREFIX) :].strip()
            if not removed_symbol:
                raise ValueError(f"{source_label}:{line_no}: empty {REMOVED_PREFIX} entry.")
            removals.append(removed_symbol)
            continue
        symbols.append(line)

    return ParsedApiFile(
        headers=tuple(headers),
        symbols=tuple(symbols),
        removals=tuple(removals),
    )


def merge_headers(primary: Sequence[str], secondary: Sequence[str]) -> tuple[str, ...]:
    merged: list[str] = []
    for header in (*primary, *secondary):
        if header not in merged:
            merged.append(header)
    if not merged:
        return (DEFAULT_HEADER,)
    return tuple(merged)


def format_api_text(headers: Sequence[str], symbols: Sequence[str]) -> str:
    lines = [*headers, *symbols]
    return "\n".join(lines) + "\n"


def build_package_plan(package_dir: Path) -> PackagePlan:
    shipped_path = package_dir / SHIPPED_FILENAME
    unshipped_path = package_dir / UNSHIPPED_FILENAME
    if not shipped_path.is_file():
        raise FileNotFoundError(f"Missing {SHIPPED_FILENAME} in {package_dir}")
    if not unshipped_path.is_file():
        raise FileNotFoundError(f"Missing {UNSHIPPED_FILENAME} in {package_dir}")

    shipped_raw = shipped_path.read_text(encoding="utf-8")
    unshipped_raw = unshipped_path.read_text(encoding="utf-8")
    shipped = parse_api_text(shipped_raw, str(shipped_path))
    unshipped = parse_api_text(unshipped_raw, str(unshipped_path))

    if shipped.removals:
        raise ValueError(f"{shipped_path}: unexpected {REMOVED_PREFIX} entry in shipped baseline.")

    shipped_set = set(shipped.symbols)
    added_set = set(unshipped.symbols)
    removed_set = set(unshipped.removals)

    validate_promotion(package_dir.name, shipped, unshipped)

    promoted_symbols = sorted((shipped_set - removed_set) | added_set)
    shipped_headers = merge_headers(shipped.headers, unshipped.headers)
    unshipped_headers = merge_headers(unshipped.headers, shipped.headers)

    next_shipped_text = format_api_text(shipped_headers, promoted_symbols)
    next_unshipped_text = format_api_text(unshipped_headers, ())

    return PackagePlan(
        package_name=package_dir.name,
        shipped_path=shipped_path,
        unshipped_path=unshipped_path,
        added_count=len(added_set),
        removed_count=len(removed_set),
        next_shipped_text=next_shipped_text,
        next_unshipped_text=next_unshipped_text,
        shipped_changed=shipped_raw != next_shipped_text,
        unshipped_changed=unshipped_raw != next_unshipped_text,
    )


def validate_promotion(
    package_name: str,
    shipped: ParsedApiFile,
    unshipped: ParsedApiFile,
) -> None:
    shipped_set = set(shipped.symbols)
    added_set = set(unshipped.symbols)
    removed_set = set(unshipped.removals)
    overlap = sorted(added_set & removed_set)
    if overlap:
        raise ValueError(
            f"{package_name}: symbol(s) appear in both additions and {REMOVED_PREFIX}: {overlap[0]}"
        )
    dangling = sorted(removed_set - shipped_set)
    if dangling:
        raise ValueError(
            f"{package_name}: {REMOVED_PREFIX} entry not found in {SHIPPED_FILENAME}: {dangling[0]}"
        )


def discover_package_dirs(root: Path, requested_packages: Sequence[str]) -> list[Path]:
    src_dir = root / "src"
    if not src_dir.is_dir():
        raise FileNotFoundError(f"Expected src directory under {root}")

    if requested_packages:
        package_dirs: list[Path] = []
        for name in requested_packages:
            candidate = src_dir / name
            if not candidate.is_dir():
                raise FileNotFoundError(f"Package directory not found: {candidate}")
            package_dirs.append(candidate)
        return sorted(package_dirs, key=lambda path: path.name)

    discovered = {
        path.parent
        for filename in (SHIPPED_FILENAME, UNSHIPPED_FILENAME)
        for path in src_dir.glob(f"*/{filename}")
    }
    return sorted(discovered, key=lambda path: path.name)


def format_plan_summary(plan: PackagePlan) -> str:
    details: list[str] = []
    if plan.added_count:
        details.append(f"+{plan.added_count} added")
    if plan.removed_count:
        details.append(f"-{plan.removed_count} removed")
    if not details:
        details.append("normalize formatting/order")
    return f"  - {plan.package_name}: {', '.join(details)}"


def check_plans(plans: Sequence[PackagePlan]) -> int:
    pending = [plan for plan in plans if plan.needs_update]
    if not pending:
        print(f"PublicAPI baselines are clean across {len(plans)} package(s).")
        return 0

    print(
        f"PublicAPI promotion required for {len(pending)} of {len(plans)} package(s):",
        file=sys.stderr,
    )
    for plan in pending:
        print(format_plan_summary(plan), file=sys.stderr)
    return 1


def apply_plans(plans: Sequence[PackagePlan]) -> int:
    updated = [plan for plan in plans if plan.needs_update]
    for plan in updated:
        if plan.shipped_changed:
            plan.shipped_path.write_text(plan.next_shipped_text, encoding="utf-8", newline="\n")
        if plan.unshipped_changed:
            plan.unshipped_path.write_text(plan.next_unshipped_text, encoding="utf-8", newline="\n")

    if not updated:
        print(f"No PublicAPI changes needed across {len(plans)} package(s).")
        return 0

    total_added = sum(plan.added_count for plan in updated)
    total_removed = sum(plan.removed_count for plan in updated)
    print(
        f"Promoted PublicAPI baselines for {len(updated)} of {len(plans)} package(s) "
        f"(+{total_added} added, -{total_removed} removed):"
    )
    for plan in updated:
        print(format_plan_summary(plan))
    return 0


def parse_args(argv: Sequence[str] | None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Promote PublicAPI.Unshipped.txt entries into PublicAPI.Shipped.txt."
    )
    mode_group = parser.add_mutually_exclusive_group(required=True)
    mode_group.add_argument(
        "--check",
        action="store_const",
        const="check",
        dest="mode",
        help="Exit non-zero if any package has unpromoted entries or unnormalized baseline files.",
    )
    mode_group.add_argument(
        "--apply",
        action="store_const",
        const="apply",
        dest="mode",
        help="Promote unshipped additions/removals into PublicAPI.Shipped.txt and reset unshipped files.",
    )
    parser.add_argument(
        "--root",
        type=Path,
        default=Path(__file__).resolve().parents[1],
        help="Repository root containing src/*/PublicAPI.*.txt (defaults to this repository).",
    )
    parser.add_argument(
        "--package",
        action="append",
        default=[],
        help="Optional package directory name under src/ to process (repeatable).",
    )
    return parser.parse_args(argv)


def main(argv: Sequence[str] | None = None) -> int:
    args = parse_args(argv)
    try:
        package_dirs = discover_package_dirs(args.root.resolve(), args.package)
        if not package_dirs:
            print(f"No PublicAPI packages found under {args.root / 'src'}.", file=sys.stderr)
            return 1
        plans = [build_package_plan(package_dir) for package_dir in package_dirs]
    except (FileNotFoundError, ValueError) as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 1

    if args.mode == "check":
        return check_plans(plans)
    return apply_plans(plans)


if __name__ == "__main__":
    raise SystemExit(main())

#!/usr/bin/env python3
"""Fail when test result files record fewer executed tests than expected."""
from __future__ import annotations

import argparse
import sys
import xml.etree.ElementTree as ElementTree
from pathlib import Path


def executed_tests(results: Path) -> int:
    counters = ElementTree.parse(results).find(".//{*}ResultSummary/{*}Counters")
    if counters is None or "executed" not in counters.attrib:
        raise ValueError(f"{results} has no count of executed tests")
    return int(counters.attrib["executed"])


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("results", type=Path, nargs="+")
    parser.add_argument("--minimum", type=int, required=True)
    args = parser.parse_args(argv)
    try:
        executed = sum(executed_tests(results) for results in args.results)
    except (OSError, ValueError, ElementTree.ParseError) as error:
        print(f"::error::{error}", file=sys.stderr)
        return 1
    print(f"{executed} tests executed; at least {args.minimum} are required")
    if executed < args.minimum:
        print(f"::error::only {executed} of the required {args.minimum} tests were executed", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

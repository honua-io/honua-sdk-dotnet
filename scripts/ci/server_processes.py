#!/usr/bin/env python3
"""Keep the committed description of the server's processes equal to what a running server declares.

The unit tests of Honua.Sdk.Processes answer from this file, so it must not drift from the server.
Set HONUA_BASE_URL and HONUA_API_KEY; pass --update to rewrite the file from that server.
"""

from __future__ import annotations

import argparse
import json
import os
import sys
import urllib.request
from pathlib import Path


FIXTURE = Path(__file__).resolve().parents[2] / "tests" / "Shared" / "Processes" / "pinned-server-processes.json"
PAGE = 50
INPUT_KEYS = ("minOccurs", "maxOccurs", "schema")


def read(path: str) -> dict:
    request = urllib.request.Request(os.environ["HONUA_BASE_URL"].rstrip("/") + path)
    request.add_header("X-API-Key", os.environ.get("HONUA_API_KEY", ""))
    with urllib.request.urlopen(request, timeout=60) as response:
        return json.load(response)


def contract_of(description: dict) -> dict:
    """The parts of a process description that decide whether a request is accepted."""
    return {
        "id": description["id"],
        "jobControlOptions": description["jobControlOptions"],
        "outputTransmission": description["outputTransmission"],
        "outputs": {name: {"schema": output["schema"]} for name, output in description["outputs"].items()},
        "inputs": {
            name: {key: value[key] for key in INPUT_KEYS if key in value}
            for name, value in sorted(description["inputs"].items())
        },
    }


def read_server() -> dict[str, dict]:
    ids: list[str] = []
    while True:
        page = read(f"/ogc/processes/processes?limit={PAGE}&offset={len(ids)}")["processes"]
        ids += [process["id"] for process in page]
        if len(page) < PAGE:
            break
    return {name: contract_of(read(f"/ogc/processes/processes/{name}")) for name in sorted(ids)}


def render(processes: dict[str, dict]) -> str:
    def compact(value: object) -> str:
        return json.dumps(value, sort_keys=True, separators=(",", ":"))

    blocks = []
    for name, process in sorted(processes.items()):
        lines = [f"    {json.dumps(key)}: {compact(process[key])}" for key in ("id", "jobControlOptions", "outputTransmission", "outputs")]
        inputs = ",\n".join(f"      {json.dumps(key)}: {compact(value)}" for key, value in sorted(process["inputs"].items()))
        lines.append(f'    "inputs": {{\n{inputs}\n    }}')
        blocks.append(f"  {json.dumps(name)}: {{\n" + ",\n".join(lines) + "\n  }")
    return "{\n" + ",\n".join(blocks) + "\n}\n"


def differences(committed: dict[str, dict], served: dict[str, dict]) -> list[str]:
    found = [f"{name}: the server no longer offers it" for name in sorted(committed.keys() - served.keys())]
    found += [f"{name}: missing from the file" for name in sorted(served.keys() - committed.keys())]
    for name in sorted(committed.keys() & served.keys()):
        for part in ("jobControlOptions", "outputTransmission", "outputs"):
            if committed[name][part] != served[name][part]:
                found.append(f"{name}: {part} differ")
        old, new = committed[name]["inputs"], served[name]["inputs"]
        found += [f"{name}: input {key} differs" for key in sorted(old.keys() | new.keys()) if old.get(key) != new.get(key)]
    return found


def main(arguments: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--update", action="store_true", help="rewrite the file from the server")
    options = parser.parse_args(arguments)
    served = read_server()
    if options.update:
        FIXTURE.write_text(render(served), encoding="utf-8")
        return 0

    found = differences(json.loads(FIXTURE.read_text(encoding="utf-8")), served)
    for difference in found:
        print(f"::error file={FIXTURE.name}::{difference}")
    print(f"Compared {len(served)} processes: {len(found)} differences.")
    if found:
        print("Run scripts/ci/server_processes.py --update against the pinned server, then the Honua.Sdk.Processes tests.")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

#!/usr/bin/env python3
"""Check the files the buffer-and-clip example wrote, without using the SDK or a geometry library."""

from __future__ import annotations

import json
import math
import sys
from pathlib import Path


CENTER = (-157.86, 21.31)
RADIUS_METERS = 1000.0
BOX = (-157.88, 21.29, -157.84, 21.33)
TOLERANCE_METERS = 2.0
SMALLEST_SHARE_OF_CIRCLE = 0.97
LARGEST_SHARE_OF_CIRCLE = 1.001
WGS84_A = 6378137.0
WGS84_E2 = 0.00669437999014


def to_meters(point: list[float]) -> tuple[float, float]:
    """Position relative to the center on the WGS 84 ellipsoid; exact to millimetres at this distance."""
    latitude = math.radians((point[1] + CENTER[1]) / 2)
    curvature = 1 - WGS84_E2 * math.sin(latitude) ** 2
    east = WGS84_A / math.sqrt(curvature) * math.cos(latitude) * math.radians(point[0] - CENTER[0])
    north = WGS84_A * (1 - WGS84_E2) / curvature**1.5 * math.radians(point[1] - CENTER[1])
    return east, north


def ring_of(document: dict) -> list[list[float]]:
    layers = [output["value"] for output in document.values() if output.get("value", {}).get("type") == "FeatureCollection"]
    if len(layers) != 1 or len(layers[0]["features"]) != 1:
        raise ValueError("expected one layer with one feature")
    geometry = layers[0]["features"][0]["geometry"]
    polygons = [geometry["coordinates"]] if geometry["type"] == "Polygon" else geometry["coordinates"]
    if geometry["type"] not in ("Polygon", "MultiPolygon") or len(polygons) != 1 or len(polygons[0]) != 1:
        raise ValueError("expected one polygon without holes")
    return polygons[0][0]


def problems(document: dict) -> list[str]:
    try:
        ring = ring_of(document)
    except (ValueError, KeyError) as error:
        return [str(error)]

    meters = [to_meters(point) for point in ring]
    found = []
    furthest = max(abs(math.hypot(*point) - RADIUS_METERS) for point in meters)
    if furthest > TOLERANCE_METERS:
        found.append(f"a vertex is {furthest:.1f} m away from the {RADIUS_METERS:.0f} m circle")
    area = abs(sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(meters, meters[1:]))) / 2
    if not SMALLEST_SHARE_OF_CIRCLE <= area / (math.pi * RADIUS_METERS**2) <= LARGEST_SHARE_OF_CIRCLE:
        found.append(f"the area is {area:.0f} square meters")
    if any(not (BOX[0] <= x <= BOX[2] and BOX[1] <= y <= BOX[3]) for x, y in ring):
        found.append("a vertex is outside the clip boundary")
    return found


def main(arguments: list[str]) -> int:
    outputs = list(Path(arguments[0]).glob("buffer-clip-*"))
    if len(outputs) != 1:
        print(f"::error::expected the output of one run, found {len(outputs)}")
        return 1

    failed = False
    for name in ("buffer.json", "clip.json"):
        found = problems(json.loads((outputs[0] / name).read_text(encoding="utf-8")))
        failed = failed or bool(found)
        print(f"{name}: " + ("; ".join(found) if found else "correct"))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

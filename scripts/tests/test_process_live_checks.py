from __future__ import annotations

import copy
import importlib.util
import json
import math
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[2]


def load(name: str):
    spec = importlib.util.spec_from_file_location(name, ROOT / "scripts" / "ci" / f"{name}.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


PROCESSES = load("server_processes")
EXAMPLE = load("check_buffer_clip_example")


def circle(radius: float, center: tuple[float, float] = EXAMPLE.CENTER) -> dict:
    per_degree = (
        EXAMPLE.to_meters([EXAMPLE.CENTER[0] + 0.01, EXAMPLE.CENTER[1]])[0] * 100,
        EXAMPLE.to_meters([EXAMPLE.CENTER[0], EXAMPLE.CENTER[1] + 0.01])[1] * 100,
    )
    ring = [
        [center[0] + radius * math.cos(angle) / per_degree[0], center[1] + radius * math.sin(angle) / per_degree[1]]
        for angle in (2 * math.pi * step / 64 for step in range(65))
    ]
    feature = {"type": "Feature", "properties": {}, "geometry": {"type": "Polygon", "coordinates": [ring]}}
    return {"outputFeatureLayer": {"value": {"type": "FeatureCollection", "features": [feature]}}}


class ServerProcessesTests(unittest.TestCase):
    def setUp(self) -> None:
        self.text = PROCESSES.FIXTURE.read_text(encoding="utf-8")
        self.committed = json.loads(self.text)

    def test_the_file_is_what_an_update_writes(self) -> None:
        self.assertEqual(self.text, PROCESSES.render(self.committed))

    def test_equal_contracts_have_no_differences(self) -> None:
        self.assertEqual([], PROCESSES.differences(self.committed, copy.deepcopy(self.committed)))

    def test_every_kind_of_drift_is_reported(self) -> None:
        served = copy.deepcopy(self.committed)
        served["overlay.clip"]["inputs"]["sourceCrs"] = {"minOccurs": 0, "schema": {"type": "string"}}
        served["proximity.near"]["outputs"] = {}
        served["sink.honua-layer"] = served.pop("overlay.union")

        found = PROCESSES.differences(self.committed, served)

        self.assertEqual(
            [
                "overlay.union: the server no longer offers it",
                "sink.honua-layer: missing from the file",
                "overlay.clip: input sourceCrs differs",
                "proximity.near: outputs differ",
            ],
            found,
        )


class BufferClipExampleTests(unittest.TestCase):
    def test_a_circle_of_the_right_size_is_correct(self) -> None:
        self.assertEqual([], EXAMPLE.problems(circle(1000)))

    def test_a_wrong_size_place_or_empty_layer_is_reported(self) -> None:
        empty = {"outputFeatureLayer": {"value": {"type": "FeatureCollection", "features": []}}}

        self.assertTrue(EXAMPLE.problems(circle(900)))
        self.assertTrue(EXAMPLE.problems(circle(1000, (-157.90, 21.31))))
        self.assertTrue(EXAMPLE.problems(empty))


if __name__ == "__main__":
    unittest.main()

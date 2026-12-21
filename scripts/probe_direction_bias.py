#!/usr/bin/env python3
"""Check deterministic ONNX policy outputs for directional bias (RTX/CUDA not required)."""
from __future__ import annotations

import argparse
import sys

import numpy as np
import onnx
from onnx.reference import ReferenceEvaluator

DIRECTIONS = [0, 45, 90, 135, 180, 225, 270, 315]
DISTANCE = 0.3


def probe(path: str) -> tuple[float, float, list[tuple[int, float, float, float, float]]]:
    model = onnx.load(path)
    output_names = [output.name for output in model.graph.output]
    action_output = (
        "deterministic_continuous_actions"
        if "deterministic_continuous_actions" in output_names
        else output_names[-1]
    )
    session = ReferenceEvaluator(path)
    input_name = session.input_names[0]
    rows = []
    for degrees in DIRECTIONS:
        radians = np.deg2rad(degrees)
        direction = np.array([np.cos(radians), np.sin(radians)], dtype=np.float32)
        observation = np.array([[direction[0], direction[1], DISTANCE, 0.0, 0.0]], dtype=np.float32)
        outputs = session.run([action_output], {input_name: observation})
        action = np.asarray(outputs[0], dtype=np.float32).reshape(-1)[:2]
        dot = float(np.dot(direction, action))
        rows.append((degrees, float(action[0]), float(action[1]), dot, degrees))
    actions = np.array([[row[1], row[2]] for row in rows])
    mean_magnitude = float(np.linalg.norm(actions.mean(axis=0)))
    min_dot = min(row[3] for row in rows)
    return mean_magnitude, min_dot, rows


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("models", nargs="+")
    parser.add_argument("--min-dot", type=float, default=0.3)
    parser.add_argument("--max-mean", type=float, default=0.05)
    args = parser.parse_args()

    failed = False
    for path in args.models:
        mean_magnitude, min_dot, rows = probe(path)
        ok = min_dot > args.min_dot and mean_magnitude < args.max_mean
        failed |= not ok
        print(f"{path}: min_dot={min_dot:.3f} mean_action_norm={mean_magnitude:.3f} {'PASS' if ok else 'FAIL'}")
        for degrees, action_x, action_z, dot, _ in rows:
            print(f"  target {degrees:3d} deg -> action ({action_x:+.3f}, {action_z:+.3f}) dot={dot:+.3f}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())

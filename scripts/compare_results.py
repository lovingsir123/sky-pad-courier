#!/usr/bin/env python3
"""Compare Sky-Pad Courier evaluation CSV logs (and optional TensorBoard scalars)."""
from __future__ import annotations

import argparse
import csv
import glob
import os
import statistics
from collections import defaultdict


def find_csv_files(root: str, label: str, mode: str) -> list[str]:
    logs = os.path.join(root, "Logs")
    exact = os.path.join(logs, f"eval_{label}_{mode}.csv")
    if os.path.exists(exact):
        return [exact]
    # Ignore playtest/smoke CSV written in Default mode; final comparison uses InferenceOnly logs.
    return sorted(
        path
        for path in glob.glob(os.path.join(logs, f"eval_{label}_*.csv"))
        if not path.endswith("_Default.csv")
    )


def read_rows(files: list[str]) -> list[dict[str, str]]:
    rows: list[dict[str, str]] = []
    for path in files:
        with open(path, newline="", encoding="utf-8") as handle:
            reader = csv.DictReader(handle)
            for row in reader:
                if row.get("outcome"):
                    rows.append(row)
    return rows


def summarize(rows: list[dict[str, str]]) -> dict[str, object]:
    total = len(rows)
    outcomes = [row.get("outcome", "") for row in rows]
    success_rows = [row for row in rows if row.get("outcome") == "Success"]
    rewards = [float(row.get("cumulative_reward", "0") or 0) for row in rows]
    success_steps = [int(float(row.get("steps", "0") or 0)) for row in success_rows]

    def pct(count: int) -> float:
        return 100.0 * count / total if total else 0.0

    return {
        "episodes": total,
        "success_rate": pct(outcomes.count("Success")),
        "fall_rate": pct(outcomes.count("Fall")),
        "timeout_rate": pct(outcomes.count("Timeout")),
        "avg_success_steps": statistics.mean(success_steps) if success_steps else 0.0,
        "avg_reward": statistics.mean(rewards) if rewards else 0.0,
        "final_reward": rewards[-1] if rewards else 0.0,
    }


def tensorboard_scalars(root: str, run_id: str) -> dict[str, dict[str, float]]:
    """Return latest scalar per tag for event files under results matching run_id."""
    try:
        from tensorboard.backend.event_processing.event_accumulator import EventAccumulator
    except Exception:
        return {}

    results_dir = os.path.join(root, "results")
    if not os.path.isdir(results_dir):
        return {}
    event_files = sorted(
        path
        for path in glob.glob(os.path.join(results_dir, "**", "events.out.tfevents.*"), recursive=True)
        if run_id in path or run_id in os.path.relpath(path, results_dir).split(os.sep)
    )
    if not event_files:
        return {}

    # Prefer the deepest directory containing event files for this run.
    event_files.sort(key=lambda path: os.path.dirname(path))
    event_file = event_files[-1]
    try:
        accumulator = EventAccumulator(os.path.dirname(event_file))
        accumulator.Reload()
        tags = accumulator.Tags().get("scalars", [])
        latest: dict[str, float] = {}
        for tag in tags:
            events = accumulator.Scalars(tag)
            if events:
                latest[tag] = float(events[-1].value)
        return {run_id: latest}
    except Exception:
        return {}


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--root", default=os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    args = parser.parse_args()
    root = os.path.abspath(args.root)

    experiments = [
        ("ExpA_Baseline", "Training A (Baseline, step -0.001)"),
        ("ExpB_Modified", "Training B (Modified, step -0.005)"),
    ]

    summaries = {}
    for label, _ in experiments:
        files = find_csv_files(root, label, "*")
        rows = read_rows(files)
        summaries[label] = summarize(rows)
        print(f"# {label}: {len(files)} CSV file(s), {len(rows)} episode(s)")

    headers = [
        "Total Episodes",
        "Success Rate (%)",
        "Fall Rate (%)",
        "Timeout Rate (%)",
        "Avg Steps (success only)",
        "Avg Cumulative Reward",
        "Final Reward",
    ]
    print("\n| Metric | " + " | ".join(title for _, title in experiments) + " |")
    print("| :--- | ---: | ---: |")
    keys = ["episodes", "success_rate", "fall_rate", "timeout_rate", "avg_success_steps", "avg_reward", "final_reward"]
    for header, key in zip(headers, keys):
        values = []
        for label, _ in experiments:
            value = summaries[label][key]
            if key in ("episodes",):
                values.append(str(int(value)))
            elif key in ("avg_success_steps", "avg_reward", "final_reward"):
                values.append(f"{value:.2f}" if key == "avg_success_steps" else f"{value:.4f}")
            else:
                values.append(f"{value:.1f}")
        print(f"| {header} | " + " | ".join(values) + " |")

    tb_all: dict[str, dict[str, float]] = {}
    for label, _ in experiments:
        tb_all.update(tensorboard_scalars(root, label))
    if tb_all:
        print("\n## TensorBoard latest scalars")
        for run_id, scalars in tb_all.items():
            print(f"\n### {run_id}")
            print("| Tag | Latest |")
            print("| :--- | ---: |")
            for tag in sorted(scalars):
                print(f"| {tag} | {scalars[tag]:.4f} |")
    else:
        print("\n_TensorBoard event scalars unavailable or no matching runs in results/._")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

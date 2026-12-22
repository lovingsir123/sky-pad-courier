#!/usr/bin/env python3
"""Compare Sky-Pad Courier v2 obstacle avoidance evaluation CSV logs."""
from __future__ import annotations

import argparse
import csv
import glob
import os
import statistics


def find_csv_files(root: str, label: str) -> list[str]:
    logs = os.path.join(root, "Logs")
    exact = os.path.join(logs, f"obs_eval_{label}_InferenceOnly.csv")
    if os.path.exists(exact):
        return [exact]
    return sorted(
        path
        for path in glob.glob(os.path.join(logs, f"obs_eval_{label}_*.csv"))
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
    clearances = [float(row.get("min_clearance", "0") or 0) for row in rows]

    def pct(count: int) -> float:
        return 100.0 * count / total if total else 0.0

    return {
        "episodes": total,
        "success_rate": pct(outcomes.count("Success")),
        "obstacle_hit_rate": pct(outcomes.count("ObstacleHit")),
        "fall_rate": pct(outcomes.count("Fall")),
        "timeout_rate": pct(outcomes.count("Timeout")),
        "avg_success_steps": statistics.mean(success_steps) if success_steps else 0.0,
        "avg_min_clearance": statistics.mean(clearances) if clearances else 0.0,
        "avg_reward": statistics.mean(rewards) if rewards else 0.0,
        "final_reward": rewards[-1] if rewards else 0.0,
    }


def tensorboard_scalars(root: str, run_id: str) -> dict[str, dict[str, float]]:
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
    event_files.sort(key=lambda path: os.path.dirname(path))
    event_file = event_files[-1]
    try:
        accumulator = EventAccumulator(os.path.dirname(event_file))
        accumulator.Reload()
        latest: dict[str, float] = {}
        for tag in accumulator.Tags().get("scalars", []):
            events = accumulator.Scalars(tag)
            if events:
                latest[tag] = float(events[-1].value)
        return {run_id: latest}
    except Exception:
        return {}


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--root", default=os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    parser.add_argument("--output", default="")
    args = parser.parse_args()
    root = os.path.abspath(args.root)
    output_path = args.output or os.path.join(root, "results", "obstacles_comparison_table.md")

    experiments = [
        ("ObsA_Sparse", "ObsA Sparse (+1 target / -1 obstacle / -1 fall / -0.001 step)"),
        ("ObsB_Shaped", "ObsB Shaped (proximity penalty -0.002/step if gap < 0.55)"),
        ("ObsC_Neutral", "ObsC Neutral (fall -3, progress shaping +0.05)"),
    ]
    summaries = {}
    lines: list[str] = []
    for label, _ in experiments:
        files = find_csv_files(root, label)
        rows = read_rows(files)
        summaries[label] = summarize(rows)
        lines.append(f"# {label}: {len(files)} CSV file(s), {len(rows)} episode(s)")

    headers = [
        "Total Episodes",
        "Success Rate (%)",
        "Obstacle Hit Rate (%)",
        "Fall Rate (%)",
        "Timeout Rate (%)",
        "Avg Steps (success only)",
        "Avg Min Clearance",
        "Avg Cumulative Reward",
        "Final Reward",
    ]
    keys = [
        "episodes",
        "success_rate",
        "obstacle_hit_rate",
        "fall_rate",
        "timeout_rate",
        "avg_success_steps",
        "avg_min_clearance",
        "avg_reward",
        "final_reward",
    ]
    lines.append("")
    lines.append("| Metric | " + " | ".join(title for _, title in experiments) + " |")
    lines.append("| :--- | " + " | ".join("---:" for _ in experiments) + " |")
    for header, key in zip(headers, keys):
        values = []
        for label, _ in experiments:
            value = summaries[label][key]
            if key == "episodes":
                values.append(str(int(value)))
            elif key == "avg_success_steps":
                values.append(f"{value:.2f}")
            elif key == "avg_min_clearance":
                values.append(f"{value:.3f}")
            elif key in ("avg_reward", "final_reward"):
                values.append(f"{value:.4f}")
            else:
                values.append(f"{value:.1f}")
        lines.append(f"| {header} | " + " | ".join(values) + " |")

    tb_all: dict[str, dict[str, float]] = {}
    for label, _ in experiments:
        tb_all.update(tensorboard_scalars(root, label))
    if tb_all:
        lines.append("")
        lines.append("## TensorBoard latest scalars")
        for run_id, scalars in tb_all.items():
            lines.append("")
            lines.append(f"### {run_id}")
            lines.append("| Tag | Latest |")
            lines.append("| :--- | ---: |")
            for tag in sorted(scalars):
                lines.append(f"| {tag} | {scalars[tag]:.4f} |")
    else:
        lines.append("")
        lines.append("_TensorBoard event scalars unavailable or no matching runs in results/._")

    text = "\n".join(lines)
    print(text)
    os.makedirs(os.path.dirname(output_path), exist_ok=True)
    with open(output_path, "w", encoding="utf-8") as handle:
        handle.write(text + "\n")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

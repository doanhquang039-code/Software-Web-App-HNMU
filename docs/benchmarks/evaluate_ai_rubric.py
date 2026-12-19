"""
Evaluate AI Rubric grading accuracy against human teacher scores (MAE, RMSE, Within +-1.0pt, Pearson r).

Usage:
  python docs/benchmarks/evaluate_ai_rubric.py docs/benchmarks/essay_samples.csv
"""

from __future__ import annotations

import csv
import math
import sys
from pathlib import Path


def pearson(xs: list[float], ys: list[float]) -> float:
    n = len(xs)
    if n < 2:
        return 0.0
    mx = sum(xs) / n
    my = sum(ys) / n
    num = sum((x - mx) * (y - my) for x, y in zip(xs, ys))
    dx = math.sqrt(sum((x - mx) ** 2 for x in xs))
    dy = math.sqrt(sum((y - my) ** 2 for y in ys))
    return 0.0 if dx == 0 or dy == 0 else num / (dx * dy)


def main() -> None:
    if len(sys.argv) < 2:
        print("Usage: python docs/benchmarks/evaluate_ai_rubric.py <csv_path>")
        sys.exit(1)

    csv_path = Path(sys.argv[1])
    ai_scores: list[float] = []
    teacher_scores: list[float] = []

    with csv_path.open(encoding="utf-8-sig", newline="") as f:
        reader = csv.DictReader(f)
        for row in reader:
            ai_raw = (row.get("ai_score") or "").strip()
            t_raw = (row.get("teacher_score") or "").strip()
            if not ai_raw or not t_raw:
                continue
            ai_scores.append(float(ai_raw))
            teacher_scores.append(float(t_raw))

    if not ai_scores:
        print("No completed (ai_score, teacher_score) rows found yet. Fill in essay_samples.csv and re-run.")
        sys.exit(0)

    n = len(ai_scores)
    diffs = [a - t for a, t in zip(ai_scores, teacher_scores)]
    mae = sum(abs(d) for d in diffs) / n
    rmse = math.sqrt(sum(d ** 2 for d in diffs) / n)
    within_half = sum(1 for d in diffs if abs(d) <= 0.5) * 100.0 / n
    within_one = sum(1 for d in diffs if abs(d) <= 1.0) * 100.0 / n
    r = pearson(ai_scores, teacher_scores)

    print(f"=== AI Rubric vs Teacher Evaluation (n={n}) ===")
    print(f"MAE            : {mae:.3f} points")
    print(f"RMSE           : {rmse:.3f} points")
    print(f"Within +-0.5pt : {within_half:.1f}%")
    print(f"Within +-1.0pt : {within_one:.1f}%")
    print(f"Pearson r      : {r:.3f}")


if __name__ == "__main__":
    main()


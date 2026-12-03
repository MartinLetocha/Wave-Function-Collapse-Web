"""Summarize exported WFC measurements using only Python's standard library."""
import csv
import math
import statistics
import sys
from collections import defaultdict


def summarize(rows):
    groups = defaultdict(list)
    keys = ("fixture", "input_hash", "size", "instructions", "collapse", "recovery", "algorithm_version", "runtime", "build")
    for row in rows:
        groups[tuple(row[key] for key in keys)].append(row)
    for key, group in groups.items():
        complete = [row for row in group if row["success"].lower() == "true"]
        n, successes = len(group), len(complete)
        rate, z = successes / n, 1.959963984540054
        denominator = 1 + z * z / n
        center = (rate + z * z / (2 * n)) / denominator
        radius = z * math.sqrt(rate * (1 - rate) / n + z * z / (4 * n * n)) / denominator
        times = sorted(float(row["milliseconds"]) for row in complete)
        yield dict(zip(keys, key), runs=n, complete=successes, failed=n-successes,
                   completion_rate=rate, completion_ci95_low=max(0, center-radius),
                   completion_ci95_high=min(1, center+radius),
                   success_median_ms=statistics.median(times) if times else "",
                   success_p95_ms=times[math.ceil(.95*len(times))-1] if times else "",
                   all_runs_median_ms=statistics.median(float(r["milliseconds"]) for r in group),
                   success_median_allocated_bytes=statistics.median(int(r["allocated_bytes"]) for r in complete) if complete else "",
                   complete_runs_with_invalid_edges=sum(int(r["adjacency_violations"]) > 0 for r in complete))


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit("Usage: python summarize-experiments.py measurements.csv summary.csv")
    with open(sys.argv[1], newline="", encoding="utf-8-sig") as source:
        rows = list(summarize(csv.DictReader(source)))
    if not rows:
        raise SystemExit("No measurements found.")
    with open(sys.argv[2], "w", newline="", encoding="utf-8") as target:
        writer = csv.DictWriter(target, fieldnames=rows[0].keys())
        writer.writeheader()
        writer.writerows(rows)
    print(f"Saved {len(rows)} configuration summaries to {sys.argv[2]}.")

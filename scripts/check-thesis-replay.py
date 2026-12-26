"""Check the archived River results and optionally compare fresh runs with solver 2.1."""
import argparse
from collections import Counter
import io
import json
from pathlib import Path
from statistics import median
from zipfile import ZipFile


SUPPLEMENT = (Path(__file__).resolve().parents[1] / "docs" / "experiments" /
              "WFC-thesis-reproducibility-2.1-reviewed.zip")
ARCHIVE = "WFC-thesis-reproducibility-2.1.zip"


def check_borders(supplement):
    borders = json.loads(supplement.read("borders.json"))
    updated = json.loads(supplement.read("borders-current.json"))
    if len(borders) != 94 or len(updated) != 94:
        raise ValueError("Expected 94 failed chunk requests")
    for old, new in zip(borders, updated):
        if old["attempts"] != 8 or new["attempts"] != 1 or old != dict(new, attempts=8):
            raise ValueError("The fixed borders changed between 2.1 and 2.1.1")
    return updated


def check_columns(borders):
    """For directional River, the upper and lower tiles in each column must match."""
    conflicts = {}
    for case in borders:
        if case["fixture"] != "River" or (case["x"], case["y"]) != (0, 0):
            continue
        seed = case["seed"]
        if seed in conflicts:
            raise ValueError(f"Duplicate River origin for seed {seed}")
        cells = {(c["x"], c["y"]): c["tile"] for c in case["border"]}
        conflicts[seed] = [x for x in range(20) if cells[x, -1] != cells[x, 20]]
    if set(conflicts) != set(range(30)):
        raise ValueError("Expected the thirty River origins from the primary study")
    counts = [len(columns) for columns in conflicts.values()]
    print(f"River: {sum(counts)}/600 conflicting columns. Range {min(counts)} to {max(counts)}, median {median(counts):g}.")
    print("Table 9, seed experiment-000000:", conflicts[0])


def spanning_channels(rows, water):
    """Yield the occupied columns of each four-connected region reaching both ends."""
    remaining = {(x, y) for y, row in enumerate(rows) for x, tile in enumerate(row) if tile == water}
    while remaining:
        stack = [remaining.pop()]
        columns, levels = set(), set()
        while stack:
            x, y = stack.pop()
            columns.add(x)
            levels.add(y)
            for other in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if other in remaining:
                    remaining.remove(other)
                    stack.append(other)
        if len(levels) == len(rows):
            yield columns


def check_crossings(grids):
    water, = (t["Symbol"] for t in grids["Palette"] if t["Name"] == "Water")
    seen = set()
    passed = []
    counts = {selector: Counter() for selector in ("Entropy", "Random", "Sequential")}
    for grid in grids["Maps"]:
        if grid["Fixture"] != "River" or grid["Recovery"] != "Restart":
            continue
        key = grid["Instructions"], grid["Collapse"], grid["Seed"]
        rows = grid["Rows"]
        if key in seen or not grid["Complete"] or len(rows) != 20 or any(len(row) != 20 for row in rows):
            raise ValueError(f"Duplicate or incomplete River map: {key}")
        seen.add(key)
        channels = list(spanning_channels(rows, water))
        group = counts[grid["Collapse"]]
        group["maps"] += 1
        group["any"] += bool(channels)
        group["one"] += len(channels) == 1
        if len(channels) == 1 and channels[0].isdisjoint({0, 19}):
            group["clear"] += 1
            passed.append((*key, sorted(channels[0])))

    expected = {(mode, selector, f"experiment-{seed:06d}")
                for mode in ("TileByTile", "Directional", "Weight")
                for selector in counts
                for seed in range(30)}
    if seen != expected:
        raise ValueError("The River comparison requires all nine groups of thirty seeds")
    print("Table 1.7: selector, maps, any north-south channel, exactly one, one clear of both sides")
    for selector, row in counts.items():
        print(f"  {selector}: {row['maps']}, {row['any']}, {row['one']}, {row['clear']}")
    print(f"One north-south channel clear of both side edges: {len(passed)}/{len(seen)}")
    for mode, selector, seed, columns in sorted(passed):
        print(f"  {mode}, {selector}, {seed}, zero-based columns {columns}")
    return counts, passed


def compare_rows(name, original, rerun, expected):
    if len(original) != expected or len(rerun) != expected:
        raise ValueError(f"{name}: expected {expected} original and replayed records")
    for i, (old, new) in enumerate(zip(original, rerun), 1):
        for key in ("Milliseconds", "AllocatedBytes"):
            old.pop(key, None)
            new.pop(key, None)
        # 2.1 repeated each proven initial contradiction eight times. The
        # compatible updates stop after one attempt and report a different error.
        if name == "boundary" and old["FailedChunks"]:
            for key in ("Attempts", "Contradictions"):
                old[key] -= 7 * old["FailedChunks"]
            if not old.pop("Error") or not new.pop("Error"):
                raise ValueError(f"boundary row {i}: expected a failure diagnostic")
        if old != new:
            fields = sorted(k for k in old.keys() | new.keys() if old.get(k) != new.get(k))
            raise ValueError(f"{name} row {i} differs in {fields}")
    print(f"{name}: {expected} records match")


def compare_runs(archive, primary, centered):
    for name, filename, count in [
        ("pilot outcomes including controls", "pilot-results.json", 1710),
        ("pilot hashes", "pilot-output-hashes.json", 1620),
        ("recovery", "recovery-bundle.json", 810),
        ("boundary", "boundary-bundle.json", 1620),
        ("centered", "centered-bundle.json", 1080),
    ]:
        prefix = f"{ARCHIVE[:-4]}/rerun-2.1/"
        if name == "centered":
            prefix += "centered-control/"
        old = json.loads(archive.read(prefix + filename))
        new = json.loads(((centered if name == "centered" else primary) / filename).read_bytes())
        if filename.endswith("-bundle.json"):
            old, new = old["Results"], new["Results"]
        compare_rows(name, old, new, count)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("primary", type=Path, nargs="?", help="ThesisRerun output directory")
    parser.add_argument("centered", type=Path, nargs="?", help="CenteredRoutes output directory")
    args = parser.parse_args()
    if bool(args.primary) != bool(args.centered):
        parser.error("Supply both output directories, or neither to check the archived River results.")
    with ZipFile(SUPPLEMENT) as supplement, ZipFile(io.BytesIO(supplement.read(ARCHIVE))) as archive:
        borders = check_borders(supplement)
        check_columns(borders)
        grids = json.loads(archive.read(f"{ARCHIVE[:-4]}/rerun-2.1/pilot-grids.json"))
        check_crossings(grids)
        if args.primary:
            fresh = json.loads((args.primary / "borders.json").read_bytes())
            if fresh != borders:
                raise ValueError("The fixed borders or failed requests diverged from version 2.1.1")
            fresh_grids = json.loads((args.primary / "pilot-grids.json").read_bytes())
            if grids != dict(fresh_grids, AlgorithmVersion=grids["AlgorithmVersion"]):
                raise ValueError("The replayed pilot grids differ from the measured maps")
            compare_runs(archive, args.primary, args.centered)


if __name__ == "__main__":
    main()

"""Summarize a versioned thesis rerun and independently verify retained pilot grids.

Usage: python scripts/summarize-thesis-rerun.py OUTPUT_DIRECTORY
Only Restart rows enter the 27 RQ2 groups. Quantiles use linear interpolation at
(n - 1) * p; paired deltas are computed before summary. No population inference.
"""
import csv
import hashlib
import json
import math
import statistics as stats
import sys
from collections import Counter, defaultdict
from pathlib import Path

directory = Path(sys.argv[1])


def read_csv(name):
    with (directory / name).open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def read_json(name):
    return json.loads((directory / name).read_text(encoding="utf-8-sig"))


def write_json(name, data):
    (directory / name).write_text(json.dumps(data, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def write_csv(name, rows):
    with (directory / name).open("w", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)


def quantile(values, p):
    values = sorted(values)
    index = (len(values) - 1) * p
    lo, hi = math.floor(index), math.ceil(index)
    return values[lo] + (values[hi] - values[lo]) * (index - lo)


def describe(values):
    values = list(values)
    assert values
    return dict(n=len(values), mean=stats.mean(values), median=stats.median(values),
                q1=quantile(values, .25), q3=quantile(values, .75), minimum=min(values), maximum=max(values))


pilot = read_csv("pilot-results.csv")
recovery = read_csv("recovery-results.csv")
boundary = read_csv("boundary-results.csv")
inputs = read_json("pilot-inputs.json")
names = inputs["TileNames"]
version = inputs["AlgorithmVersion"]
assert len(pilot) == 1710 and len(recovery) == 810 and len(boundary) == 1620
assert all(r["algorithm_version"] == version for rows in (pilot, recovery, boundary) for r in rows)

fixture_tiles = {f["Name"]: sorted({c["Tile"] for c in f["Input"]}, key=lambda t: names[t]) for f in inputs["Fixtures"]}
fixture_input_coverage = {f["Name"]: {names[t]: count / len(f["Input"]) for t, count in Counter(c["Tile"] for c in f["Input"]).items()}
                          for f in inputs["Fixtures"]}
modes = ("TileByTile", "Directional", "Weight")
labels = dict(TileByTile="Undirected", Directional="Directional", Weight="Weighted")
strategies = ("Entropy", "Random", "Sequential")
samples = ("Coast", "Forest", "River")
seeds = {f"experiment-{s:06d}" for s in range(30)}

wfc = [r for r in pilot if r["instructions"] in modes]
assert len(wfc) == 1620 and all(r["success"] == "True" and int(r["cached_tiles"]) == 400 for r in wfc)
assert all(int(r["adjacency_violations"]) == 0 for r in wfc)
pilot_index = {(r["fixture"], r["seed"], r["instructions"], r["collapse"], r["recovery"]): r for r in wfc}
assert len(pilot_index) == 1620
hashes = read_json("pilot-output-hashes.json")
hash_index = {(r["Fixture"], r["Seed"], r["Instructions"], r["Collapse"], r["Recovery"]): r["OutputHash"] for r in hashes}
assert len(hash_index) == 1620

# Independent geometry audit uses the saved cell grids, not the C# Measure routine.
grid_data = read_json("pilot-grids.json")
palette = {p["Symbol"]: p["Tile"] for p in grid_data["Palette"]}
assert len(grid_data["Maps"]) == 1620
for grid in grid_data["Maps"]:
    key = (grid["Fixture"], grid["Seed"], grid["Instructions"], grid["Collapse"], grid["Recovery"])
    record = pilot_index[key]
    rows = grid["Rows"]
    assert len(rows) == 20 and all(len(row) == 20 for row in rows)
    cells = {(x, y): palette[symbol] for y, row in enumerate(rows) for x, symbol in enumerate(row)}
    map_text = "\n".join(f"{x},{y},{cells[x,y]}" for y in range(20) for x in range(20))
    assert hashlib.sha256(map_text.encode()).hexdigest().upper() == hash_index[key]
    remaining = set(cells)
    components = []
    while remaining:
        start = remaining.pop()
        tile = cells[start]
        stack, size = [start], 0
        while stack:
            x, y = stack.pop()
            size += 1
            for adjacent in ((x-1, y), (x+1, y), (x, y-1), (x, y+1)):
                if adjacent in remaining and cells[adjacent] == tile:
                    remaining.remove(adjacent)
                    stack.append(adjacent)
        components.append(size)
    assert len(components) == int(record["regions"])
    assert max(components)/400 == float(record["largest_region_fraction"])
    actual = {t: n/400 for t, n in Counter(cells.values()).items()}
    assert actual == json.loads(record["tile_proportions"])

recovery_equal = 0
coast_river_equal = 0
for fixture in samples:
    for seed in seeds:
        for mode in modes:
            for strategy in strategies:
                assert hash_index[(fixture,seed,mode,strategy,"Restart")] == hash_index[(fixture,seed,mode,strategy,"Backtracking")]
                recovery_equal += 1
for seed in seeds:
    for strategy in strategies:
        for policy in ("Restart", "Backtracking"):
            assert hash_index[("Coast",seed,"TileByTile",strategy,policy)] == hash_index[("River",seed,"TileByTile",strategy,policy)]
            coast_river_equal += 1

selected = [r for r in wfc if r["recovery"] == "Restart"]
groups = defaultdict(dict)
for r in selected:
    g = (r["fixture"], r["collapse"], r["instructions"])
    assert r["seed"] not in groups[g]
    coverage = json.loads(r["tile_proportions"])
    assert math.isclose(sum(coverage.values()), 1, abs_tol=1e-12)
    groups[g][r["seed"]] = dict(regions=int(r["regions"]), largest_region_fraction=float(r["largest_region_fraction"]),
                               coverage={names[t]: coverage.get(t, 0) for t in fixture_tiles[r["fixture"]]})
assert len(groups) == 27 and all(set(group) == seeds for group in groups.values())
group_stats, paired, flat_groups, flat_paired = [], [], [], []
for fixture in samples:
    for strategy in strategies:
        for mode in modes:
            group = groups[(fixture, strategy, mode)]
            tile_stats = {names[t]: describe(group[s]["coverage"][names[t]] for s in seeds) for t in fixture_tiles[fixture]}
            for tile, summary in tile_stats.items():
                summary["n_absent"] = sum(group[s]["coverage"][tile] == 0 for s in seeds)
            entry = dict(sample=fixture, strategy=strategy, mode=labels[mode], mode_code=mode, n=30,
                         regions=describe(group[s]["regions"] for s in seeds),
                         largest_region_fraction=describe(group[s]["largest_region_fraction"] for s in seeds),
                         tile_coverage=tile_stats)
            group_stats.append(entry)
            flat_groups.append(dict(sample=fixture,strategy=strategy,mode=labels[mode],n=30,
                                    mean_tile_coverage=json.dumps({t:d["mean"] for t,d in tile_stats.items()}),
                                    regions_median=entry["regions"]["median"],regions_q1=entry["regions"]["q1"],regions_q3=entry["regions"]["q3"],
                                    largest_fraction_median=entry["largest_region_fraction"]["median"],
                                    largest_fraction_q1=entry["largest_region_fraction"]["q1"],largest_fraction_q3=entry["largest_region_fraction"]["q3"]))
        base = groups[(fixture,strategy,"TileByTile")]
        for mode in modes[1:]:
            variant = groups[(fixture,strategy,mode)]
            entry = dict(sample=fixture,strategy=strategy,contrast=f"{labels[mode]} minus Undirected",n_pairs=30,
                         regions_delta=describe(variant[s]["regions"]-base[s]["regions"] for s in seeds),
                         largest_region_fraction_delta=describe(variant[s]["largest_region_fraction"]-base[s]["largest_region_fraction"] for s in seeds),
                         tile_coverage_delta={names[t]:describe(variant[s]["coverage"][names[t]]-base[s]["coverage"][names[t]] for s in seeds) for t in fixture_tiles[fixture]})
            paired.append(entry)
            flat_paired.append(dict(sample=fixture,strategy=strategy,contrast=entry["contrast"],n_pairs=30,
                                    median_regions_delta=entry["regions_delta"]["median"],
                                    median_largest_fraction_delta=entry["largest_region_fraction_delta"]["median"],
                                    median_tile_coverage_delta=json.dumps({t:d["median"] for t,d in entry["tile_coverage_delta"].items()})))

river = groups[("River","Entropy","Weight")]
water = sorted(r["coverage"]["Water"] for r in river.values())
low = [v for v in water if v < .02]
high = [v for v in water if v >= .02]
middle = [v for v in water if .02 <= v < .5]
water_dominant = [v for v in water if v >= .5]
water_split = dict(n=30,n_zero=water.count(0),n_below_2_percent=len(low),
                   low_minimum=min(low) if low else None,low_maximum=max(low) if low else None,
                   n_at_least_2_percent=len(high),high_minimum=min(high) if high else None,high_maximum=max(high) if high else None,
                   n_from_2_to_under_50_percent=len(middle),middle_values=middle,
                   n_at_least_50_percent=len(water_dominant),water_dominant_minimum=min(water_dominant) if water_dominant else None,
                   water_dominant_maximum=max(water_dominant) if water_dominant else None,
                   sorted_values=water,values_by_seed={s:river[s]["coverage"]["Water"] for s in sorted(seeds)})
figure = read_json("figure1-tiles.json")
for m in figure["Maps"]:
    record = groups[("River","Entropy",m["Mode"])]["experiment-000000"]
    assert m["Regions"] == record["regions"] and m["LargestRegionFraction"] == record["largest_region_fraction"]
    assert {names[t]:m["TileProportions"].get(t,0) for t in fixture_tiles["River"]} == record["coverage"]

rq2 = dict(analysis=f"Algorithm {version} pilot with independent checks of the CSV and stored grids",
           algorithm_version=version,runtime=inputs["Runtime"],input_samples=fixture_input_coverage,
           selection=dict(recovery="Restart",n_selected=810,n_groups=27,n_per_group=30),
           methods=dict(quantiles="Linear interpolation at (n - 1) * p (Hyndman-Fan type 7)",
                        coverage_unit="Fraction of 400 generated cells",paired_deltas="Variant minus undirected within sample, strategy and seed",
                        inference="Descriptive fixed-seed analysis; no population inference or hypothesis test"),
           validation=dict(independently_verified_grid_metrics=1620,verified_map_hashes=1620,
                           identical_recovery_policy_pairs=recovery_equal,identical_undirected_coast_river_pairs=coast_river_equal),
           groups=group_stats,paired_comparisons=paired,river_weighted_split=water_split)
write_json("rq2-findings.json",rq2)
write_json("rq2_analysis.json",rq2)
write_csv("rq2-groups.csv",flat_groups)
write_csv("rq2-paired-differences.csv",flat_paired)

# Paired recovery costs on the intersection of successful seeds.
rec = defaultdict(list)
for r in recovery:
    rec[(r["fixture"],r["seed"],r["recovery"],int(r["backtrack_limit"]))].append(r)
paired_costs=[]
for fixture in ("Regression4x4","Synthetic31","Synthetic97"):
    for limit in (10,100):
        common=[]
        for seed in range(30):
            seed_label=f"experiment-{seed:06d}"
            a,b=rec[(fixture,seed_label,"Restart",0)],rec[(fixture,seed_label,"Backtracking",limit)]
            assert len(a)==3 and len(b)==3
            if all(r["complete"]=="True" for r in a+b):
                ma,mb=stats.median(float(r["milliseconds"]) for r in a),stats.median(float(r["milliseconds"]) for r in b)
                aa,ab=stats.median(int(r["allocated_bytes"]) for r in a),stats.median(int(r["allocated_bytes"]) for r in b)
                common.append(dict(seed=seed,milliseconds_delta=mb-ma,time_ratio=mb/ma,allocated_bytes_delta=ab-aa))
        paired_costs.append(dict(fixture=fixture,backtrack_limit=limit,common_successful_seeds=len(common),
                                 milliseconds_delta=describe(r["milliseconds_delta"] for r in common) if common else None,
                                 time_ratio=describe(r["time_ratio"] for r in common) if common else None,
                                 allocated_bytes_delta=describe(r["allocated_bytes_delta"] for r in common) if common else None,
                                 paired_values=common))
write_json("recovery-paired-costs.json",paired_costs)

failures=read_json("boundary-failure-replays.json")
failure_summary=[]
for fixture in ("Coast","Forest","River"):
    f=[r for r in failures if r["Fixture"]==fixture]
    if not f: continue
    first=Counter()
    any_failure=Counter()
    for r in f:
        failed=[q for q in r["Requests"] if q["Failed"]]
        assert failed
        first[(failed[0]["ChunkX"],failed[0]["ChunkY"])]+=1
        any_failure.update((q["ChunkX"],q["ChunkY"]) for q in failed)
    failure_summary.append(dict(fixture=fixture,incomplete_runs=len(f),
                                 first_failure_coordinates={str(k):v for k,v in sorted(first.items())},
                                 all_failure_coordinates={str(k):v for k,v in sorted(any_failure.items())}))
write_json("boundary-failure-summary.json",failure_summary)
facts=dict(algorithm_version=version,pilot_wfc_executions=len(wfc),pilot_complete=sum(r["success"]=="True" for r in wfc),
           pilot_invalid_edges=sum(int(r["adjacency_violations"]) for r in wfc),pilot_backtracks=sum(int(r["backtracks"]) for r in wfc),
           pilot_random_controls=len(pilot)-len(wfc),pilot_random_invalid_edges=sum(int(r["adjacency_violations"]) for r in pilot if r["instructions"]=="Independent random"),
           rq2_groups=len(group_stats),river_weighted_split=water_split,boundary_failure_summary=failure_summary)
write_json("thesis-findings.json",facts)
print(json.dumps(facts,indent=2))

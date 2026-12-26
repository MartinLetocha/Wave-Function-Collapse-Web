# Map-generation experiments

For the thesis, start with the [local supplement](WFC-thesis-reproducibility-2.1-reviewed.zip). Its README separates the original 2.1 records, the 2.1.1 replay and the exploratory River and border checks. For a new 2.1.2 run, follow the [reproduction guide](algorithm-2.1.md#reproduce-a-run). The [verification record](../verification.md) covers the comparison with the archive. The loose results below document earlier 2.0 development runs.

## 30-seed pilot, 25 November 2026

This is a real local Release run of the implemented experiment runner, retained as a reproducibility example. It is a single-chunk pilot, not the completed thesis study.

| Item | Observed result |
| --- | --- |
| Fixtures | Coast, Forest, River |
| Seeds per configuration | 30 |
| Region size | 20 × 20 |
| WFC configurations | 3 modes × 3 collapse strategies × 2 recovery policies |
| Total runs | 1,710: 1,620 WFC + 90 independent random controls |
| WFC complete runs | 1,620 / 1,620 |
| WFC invalid edges | 0 |
| Random-control invalid edges | 10,192 across 90 complete maps |
| WFC backtracks | 0 |
| Median time, restart (pooled configurations) | 1.306 ms |
| Median time, bounded backtracking (pooled configurations) | 25.711 ms |

All 810 pairs of recovery variants produced identical non-timing map outcomes. The single-chunk templates did not need rollback, so this pilot cannot establish whether backtracking improves completion on harder problems. Its additional snapshot bookkeeping still has a cost. The targeted regression fixture separately exercises successful rollback, budget limits, placement-history repair, and preservation of fixed seams. The pooled timing medians above are descriptive; use per-configuration summaries for comparisons.

Coast and River also have identical undirected neighbour rules: Grass accepts Grass or Sand; Sand accepts Grass, Sand or Water; Water accepts Sand or Water. A direct tile-by-tile reproduction confirmed that all 180 matched undirected Coast/River pairs produce identical maps (30 seeds × three cell-selection strategies × two recovery policies). The pilot therefore covers two distinct undirected rule sets, not three. Its 1,620 WFC entries count executions, not unique maps or independent rule problems. Keep Coast and River as a controlled illustration of information lost when direction and frequency are discarded. Do not count their undirected results as separate evidence of template diversity or double-weight that rule set in pooled comparisons. Their directional and weighted configurations remain separate comparisons.

Measurements ran on .NET 10.0.14, Release, Windows 10.0.26300.0, with 20 logical processors. This was an ordinary desktop session, with no CPU affinity, thermal controls, or independent repetitions of each seed. See [environment and source hashes](pilot-environment.json). The working tree was uncommitted; a final thesis measurement should identify a committed source revision and exact runtime.

- [Exact fixtures, tile names, and plan](pilot-inputs.json)
- [All raw measurements](pilot-results.csv)
- [57 configuration summaries](pilot-summary.csv)

Repeat from the repository root:

```sh
dotnet run --project tests/WaveFunctionCollapseWeb.Checks -c Release -- --replay-experiments docs/experiments/pilot-inputs.json repeated-pilot.csv
python scripts/summarize-experiments.py repeated-pilot.csv repeated-summary.csv
```

Timing and allocation measurements can vary. The seed, rule, completion, adjacency, and structure results should reproduce with the same implementation and runtime. Do not treat an all-success sample or its confidence interval as a guarantee for arbitrary inputs.

## Follow-up protocol, 1 December 2026

The [frozen study plan](extended-study-plan.json) adds separate recovery and boundary evaluations. The plan was fixed before the measurements, including the two new synthetic inputs; no sample was replaced after seeing its outcome. The original measurements used the command-line study runner linked to the application's actual solver source. All failures and timeouts are retained.

As of 2 December 2026, the same studies are available as **Backtracking study** and **Chunk-boundary study** presets on the **Experiments** page. The page and command-line entry point share `Algorithm/Studies.cs`; the archived plan is embedded in the application, including the original tile IDs. The presets default to 30 seeds; a smaller seed count is a quick check, not the complete recorded study. Each study receives its warm-ups immediately before its shuffled measurements. The original CSVs below remain unchanged.

Download CSV for analysis and the experiment bundle to retain exact inputs, plan, routes and results. A bundle can be replayed with `dotnet run --project tests/WaveFunctionCollapseWeb.Checks -c Release -- --replay-study wfc-recovery-bundle.json repeated-study.csv` (substitute the boundary bundle as needed). The current runner also checks the run deadline after final verification; user cancellation stops the entire batch rather than recording a timeout.

The recovery study uses three 4 × 4 input samples, thirty seeds, directional rules and Entropy cell selection. The existing Regression4x4 sample was previously selected because it exercises rollback, so it is a positive demonstration rather than an unbiased sample of inputs. Synthetic31 and Synthetic97 were generated from fixed Python random seeds, with all sixteen cells preserved in the plan. Each problem is solved using Restart, Backtracking with ten rollbacks per attempt, and Backtracking with one hundred rollbacks per attempt. Every configuration has three timing repetitions, giving 810 executions for 90 input/seed problems. Repetitions are not counted as additional seeds.

The solver permits eight attempts per chunk and retains at most 32 decision frames. A rollback budget is per attempt, not per entire run. Restart and backtracking therefore have different potential work budgets. Completion differences must be considered alongside runtime and managed allocation costs. The study does not claim that a higher completion rate implies a faster solver.

The boundary study uses the exact Coast, Forest and River pilot inputs, all three rule modes, Entropy cell selection, Restart recovery, sizes 40 × 40 and 60 × 60, three request orders and thirty seeds. This gives 1,620 world-generation runs. Row-major and reverse-row-major cover a square starting at (0,0). Origin-last starts the square at (-20,-20), defers the block at (0,0), and requests it last. At size 40 this block has two previously fixed neighbouring sides; at size 60 it has all four. This also covers negative coordinates. The equivalence of Coast and River in undirected mode applies here too.

Each completed 40 × 40 map contains 80 cross-block neighbour pairs; each completed 60 × 60 map contains 240. The checker derives adjacency directly from the input sample, checks both directions of each published pair, and separates internal edges from block boundaries. Its own checks include deliberately invalid edges at x=19/20 and x=-1/0, and exact counts on full grids. Existing tiles are compared before and after every block request. Requests continue after ordinary failures, and quality metrics on incomplete maps cover only the tiles that were actually published.

Both studies run in Release without biomes, traces or rendering. Each input/mode/policy receives an unmeasured one-chunk warm-up. Execution order is shuffled using declared fixed seeds. A fresh generator is used for each execution. Reported time and managed thread allocations cover construction and generation calls, excluding validation and export. A ten-second wall-clock limit per run includes validation; timeouts are reported explicitly. Ordinary desktop activity and garbage collection still affect timing. Allocated bytes are cumulative managed allocations, not peak memory or the retained map size.

Reproduce the studies from the repository root:

```sh
dotnet run --project tests/WaveFunctionCollapseWeb.Studies -c Release -- docs/experiments/extended-study-plan.json docs/experiments/repeated
python scripts/summarize-studies.py docs/experiments/repeated
```

Source and plan hashes are saved in `extended-environment.json`; output hashes and exact routes are included in every raw measurement. The numerical summaries in the thesis are ordinary document text and do not require these files to open.

## Observed recovery results

All three repetitions of each of the 270 fixture/seed/policy configurations produced the same completion result, counters and map hash. There were no timeouts or invalid published edges. The following counts use thirty seeds per input, not ninety timing repetitions. Runtime is the median across seeds of each seed's median successful execution time. Successful-case timing distributions cover different subsets when completion differs; they are descriptive and must not be interpreted as a paired speed comparison.

| Input | Policy | Completed seeds | Seeds using rollback | Median time on completed seeds |
| --- | --- | ---: | ---: | ---: |
| Regression4x4 | Restart | 26/30 | 0 | 13.37 ms |
| Regression4x4 | Backtracking, limit 10 | 30/30 | 25 | 14.46 ms |
| Regression4x4 | Backtracking, limit 100 | 30/30 | 25 | 13.92 ms |
| Synthetic31 | Restart | 30/30 | 0 | 2.63 ms |
| Synthetic31 | Backtracking, limit 10 | 30/30 | 0 | 43.49 ms |
| Synthetic31 | Backtracking, limit 100 | 30/30 | 0 | 41.88 ms |
| Synthetic97 | Restart | 1/30 | 0 | 24.85 ms |
| Synthetic97 | Backtracking, limit 10 | 30/30 | 30 | 16.92 ms |
| Synthetic97 | Backtracking, limit 100 | 30/30 | 30 | 16.18 ms |

Restart completed 57 of the 90 input/seed problems. Both rollback limits completed all 90, recovering 33 cases missed by Restart under its eight-attempt limit. Neither limit lost a case completed by Restart. These findings apply to these three inputs and declared budgets. Synthetic31 required no recovery and exposes the cost of snapshot bookkeeping: median managed allocations were approximately 2.73 MiB for Restart and 33.16 MiB for either backtracking limit. Synthetic97's Restart timing is based on only one successful seed and cannot support a broad runtime conclusion. The current data do not establish that limit 100 is preferable to limit 10.

The synthetic inputs were retained even when easy. Regression4x4 was previously chosen to demonstrate rollback, and the two additional inputs are small artificial patterns. This is a focused recovery evaluation, not a representative sample of all game maps. Exhausting the bounded solver establishes failure under the limits, not mathematical unsatisfiability.

## Observed boundary results

Of 1,620 runs, 1,575 completed their requested square. There were no timeouts, no violations among 254,440 checked cross-block pairs, and no violations among 7,946,560 checked internal pairs. Across 13,596,400 comparisons of previously published tile values, no tile changed or disappeared. These edge counts include published parts of incomplete maps; missing edges are not counted as valid. The absence of seam violations therefore does not imply universal completion.

Only two configurations had incomplete runs:

| Input and mode | Size and order | Completed seeds |
| --- | --- | ---: |
| Coast, directional | 60 × 60, origin-last | 0/30 |
| River, directional | 60 × 60, origin-last | 15/30 |

Every other configuration completed 30/30 runs. In directional River, independently established vertical columns can impose conflicting fixed borders on a later block, illustrating the limitation discussed in the thesis. The Coast failures are also reported as observed failures under the bounded policy; they are not labelled proven-unsatisfiable instances. The output hashes additionally confirm identical worlds for all 180 matched undirected Coast/River boundary-study pairs. They remain one undirected rule family.

Detailed evidence:

- [Exact protocol and all input cells](extended-study-plan.json)
- [Runtime, source and protocol hashes](extended-environment.json)
- [810 recovery measurements](recovery-results.csv) and [nine configuration summaries](recovery-summary.csv)
- [1,620 boundary measurements](boundary-results.csv) and [54 configuration summaries](boundary-summary.csv)
- [Machine-readable numerical findings](extended-findings.json)

## Publication status

These records remain local and unpublished at the author's request. No DOI or public dataset URL is claimed. A future versioned deposit should contain the exact inputs, raw results, summaries, environment records, source snapshot and reproduction instructions. Replace the unpublished-data citation with the real persistent identifier only after that deposit exists. The first ten thesis pages must remain readable without access to the repository.

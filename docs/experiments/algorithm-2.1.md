# Algorithm 2.1: corrected chunk seeding

The [reviewed supplement](WFC-thesis-reproducibility-2.1-reviewed.zip) contains the original data ZIP, the exact 2.1 runner sources in `measured/`, the 2.1.1 app in `current/` and scripts for comparing them. Extract it and follow its README to reproduce the thesis. Version 2.1.1 reads 2.1 projects and preserves the seed mapping. It skips retries before the first choice, records each rollback as a single event and avoids redundant domain snapshots. The timing results below belong to 2.1.

The original measured generator (algorithm 2.0) is preserved at Git revision
`6cb14fdbdc177b8a3faf2a3d942469a18090a350`. Its `InfiniteMapGenerator.cs` SHA-256,
`9D5D53EF3D4E38E4947DBA62B0251A32A65CF68D274A8C51C66E6CD0F324EEB1`,
matches the original experiment manifest. The archived CSV files are unchanged.

## Correction and compatibility

The former 32-bit FNV coordinate arithmetic could return opposite signed seeds
for mirrored chunks. `Random(int)` maps those signs to the same pseudorandom
stream. The initial streams at `(0,-1)` and `(0,1)` coincide for 50,000 of the
100,000 world seeds `experiment-000000` through `experiment-099999`.

Version 2.1 hashes an explicitly encoded tuple with SHA-256: a versioned domain
tag, the world-seed length, signed chunk coordinates, attempt number, and exact
UTF-16 code units. All numeric fields use little-endian encoding. The first
64 digest bits are reduced modulo `Int32.MaxValue`, producing seeds in
`0..2147483646`. This removes the systematic opposite-sign aliases. The finite
seed space can still collide; neither distinct seeds nor this regression suite
prove statistically independent random streams.

The algorithm version is owned by `InfiniteMapGenerator` and reused by
`WFCCore`, project files and experiment exports. Project import rejects version
2.0 before mutating the workspace. It does not silently reconstruct an old world
with the new algorithm. Study CSVs now include algorithm and runtime versions.

## Validation

The Release application and checks harness built with zero warnings and errors
using SDK 10.0.403 / runtime 10.0.14. All 41 executable checks passed. They include:

- Stable seed vectors calculated independently from the specified tuple bytes,
  including Unicode, embedded NULs, unpaired UTF-16 surrogates and signed extremes.
- 1,600,000 actual `Random` stream-prefix comparisons: 100,000 world seeds,
  both mirrored axes and all eight attempt indices. None of the tested mirrored
  pairs coincided; the old implementation reproduced the 50,000 initial y-axis
  aliases. Each tested chunk's attempt seeds were also distinct.
- Reproducible worlds, fixed boundaries, atomic generation failure, recovery
  limits, placement replay, serialization, version rejection and cancellation.
- Version 2.1 golden study outputs and unchanged archived input definitions.

The template/biome test now uses the same sample-based biome projection as the
application. Its directional River fixture with seed `template-biomes` exhausts
all four chunk budgets in version 2.1: 32 attempts, four failed chunks, and no
published cells or placement history. This exact atomic failure is checked;
the other fourteen template/mode cases retain their completion assertions.
The updated application detects this fixture's four initial contradictions in four attempts. The original measurements remain unchanged.

Run the updated application checks or the standalone seeding checks from the repository root.

```sh
dotnet run --project tests/WaveFunctionCollapseWeb.Checks -c Release
dotnet run --project tests/WaveFunctionCollapseWeb.SeedChecks -c Release
```

## Reproduce a run

For the original 2.1 measurements, follow the README in the supplement. Its `current/` directory preserves the 2.1.1 application used for the listings and screenshots.

For **2.1.2**, run the commands below from the repository root. The solver now shares unchanged domains across decision snapshots. A reduction replaces the cell's domain so that the saved set remains available for rollback. The seed mapping is unchanged. Choose two new or empty output directories.

The primary runner records 1,710 pilot executions including 90 controls, 810 recovery executions and 1,620 boundary executions. It saves the environment, source hashes, pilot grids, example tiles for Figure 7 (the file retains its old name `figure1-tiles.json`) and fixed borders at failed requests.

```sh
dotnet run --project tests/WaveFunctionCollapseWeb.ThesisRerun -c Release -- docs/experiments/pilot-inputs.json docs/experiments/extended-study-plan.json /absolute/fresh/output
python scripts/summarize-studies.py /absolute/fresh/output
python scripts/summarize-experiments.py /absolute/fresh/output/pilot-results.csv /absolute/fresh/output/pilot-summary.csv
python scripts/summarize-thesis-rerun.py /absolute/fresh/output
```

The centered routes hold the coordinates fixed and change the order. The runner compares 1,080 additional row-major and reverse-row-major runs with 540 primary origin-last cases. Report these comparisons separately.

```sh
dotnet run --project tests/WaveFunctionCollapseWeb.CenteredRoutes -c Release -- docs/experiments/extended-study-plan.json /absolute/fresh/output/boundary-bundle.json /absolute/fresh/centered-control
python scripts/check-thesis-replay.py /absolute/fresh/output /absolute/fresh/centered-control
```

The Python check compares outcomes, hashes, pilot grids and fixed borders with the reviewed supplement. It allows for the change from eight attempts to one on initial contradictions and ignores timing and allocation differences. Run it without arguments to recalculate the River results in Tables 9 and 1.7 from the archive alone.

The thesis reports the 2.1 Linux measurements. Keep the 2.0 Windows results and any new measurements separate. Allocation counts are cumulative bytes on the solver thread. The centered comparison addresses completion and correctness only.

# Wave Function Collapse lab

A Blazor Interactive Server application for editing tile samples, learning four-neighbor constraints, exploring immutable 20 × 20 chunks, and comparing WFC variants. The thesis outline is in [docs/osnova-bakalarske-prace.md](docs/osnova-bakalarske-prace.md).

See the [verification record](docs/verification.md) and [archived 30-seed pilot](docs/experiments/README.md) for observed results and remaining evaluation limits.

## Run

Install the .NET 10 SDK. `global.json` selects the latest installed .NET 10 feature band. Node.js is only needed for the JavaScript coordinate check.

```sh
dotnet restore tests/WaveFunctionCollapseWeb.Checks/WaveFunctionCollapseWeb.Checks.csproj
dotnet run --project WaveFunctionCollapseWeb -c Release --no-launch-profile --urls http://localhost:5157
```

Open `http://localhost:5157`. Each browser circuit has a separate workspace. Navigation within the app preserves it; a reload, closed circuit, or server restart can discard it. Download a project before closing the tab. This is a local thesis demonstrator, with no accounts or database.

## Editor workflow

1. Choose a template or click input cells to paint. Left-drag pans, right-drag paints continuously, and the wheel zooms. Open **Extra settings** in the sidebar for Eraser, Undo, Clear, recovery settings, and trace capture. Undo restores up to 50 drawing snapshots. Selecting **None** after a template restores the previous manual drawing.
2. Use **Tile Overview** to create, edit, assign palette slots, or delete tiles. Deletion removes references in input, palette, rules, and biomes, then clears the world. Images are decoded, limited to 10 MB / 16 megapixels / 4096 pixels per side, and normalized to PNG at at most 512 pixels per side. Animated images use the first frame.
3. With **Use input** enabled, observed adjacent pairs become constraints. Gaps and sample edges contribute no pairs. With biomes enabled, each biome draws from its tiles present in the sample. If a multi-tile biome loses all but one tile, a mixed biome that supports the same tile and borders can take its place. Deliberately single-tile biomes stay eligible. With **Use input** disabled, **Rules** supplies the tile constraints for the active palette or biome catalog.
4. Compare **Tile by tile**, **Directional**, and **Weight** instructions and **Entropy**, **Random**, and **Sequential** cell selection. Weight mode combines observed tile frequencies and neighbor-conditioned frequencies; it does not guarantee matching global proportions.
5. Select **Regenerate** after changing input, rules, seed, biome, or recovery settings. Template and algorithm dropdown changes regenerate automatically. Existing chunks keep their original recipe and never change when input is edited.
6. Placement replay reveals committed placements per chunk. **Capture solver trace** records domains, observations, propagation, contradictions, and backtracking for the final attempt of the last attempted chunk. Open **Rule inspector and solver trace** in **Extra settings** to inspect up to 6,000 events.
7. **Projects** opens save/load and preserves images, IDs, custom rules, biomes, current edits, the original generation recipe, exploration route, and replay position. Import validates and reconstructs in staging before replacing the current workspace. Undo history is not saved.

## Recovery and limits

Restart mode tries a new chunk at most eight times. Bounded backtracking retains at most 32 decision snapshots and tries up to the selected number of alternatives per attempt (default 100, maximum 1,000), then falls back to the same restart budget. Alternatives after rollback are sampled uniformly, including in Weight mode. Backtracking never changes an already committed chunk, so incompatible fixed borders can remain unsatisfiable. The coarse biome solver currently uses restart recovery.

World reproduction needs the same tile IDs and order, input/rules, seed, options, algorithm version, runtime family, and viewport request sequence. Project files record these; algorithm version is `2.0`. Keep the exact runtime and source revision with research results. The generator is expandable, not unlimited: visited chunks remain in memory, and the UI limits views to 128 × 128 and places budgets on world size and route length. Project files are limited to 32 MB, 128 tiles, 64 biomes, 10,000 input cells, and 1,000 viewport requests. Session image URLs contain random workspace tokens; these are not an authentication system.

## Checks

```sh
dotnet build tests/WaveFunctionCollapseWeb.Checks/WaveFunctionCollapseWeb.Checks.csproj -c Release
dotnet run --project tests/WaveFunctionCollapseWeb.Checks -c Release --no-build
node tests/map-coordinates.check.cjs
```

The checks are an executable harness, **not** a test-adapter project: `dotnet test` does not execute them. Failures throw and return a nonzero exit code. CI runs the harness and JavaScript check on Windows and Linux. The harness covers adjacency and seams, negative coordinates, replay, modes, templates, biomes, circuit-state separation, image decoding, deletion, project reconstruction, trace events, bounded recovery, experiment metrics, and cancellation.

## Reproducible experiments

Use a Release build and the **Experiments** page. **Study preset** selects the existing **Pilot matrix**, **Backtracking study**, or **Chunk-boundary study**. The two study presets use the exact archived inputs, independently of the current drawing or tile catalog. They default to 30 seeds; select one seed for a quick check. Export both CSV and the experiment bundle.

- **Pilot matrix** keeps the configurable inputs, region sizes, recovery comparison, and random baseline described below. Its bundle also contains the current input project.
- **Backtracking study** compares Restart and backtracking limits of 10 and 100 on Regression4x4, Synthetic31, and Synthetic97. It uses directional rules, Entropy, 20 × 20 output, and three timing repetitions: 810 executions for 90 input/seed problems at 30 seeds.
- **Chunk-boundary study** compares Coast, Forest, and River in all three modes, at 40 × 40 and 60 × 60, in row-major, reverse-row-major, and origin-last order: 1,620 runs at 30 seeds. It checks internal edges, shared edges, and preservation of old tiles separately.

The study presets and command-line study runner share the same implementation. Both perform warm-ups, shuffle executions with the recorded seed, and retain failures and ten-second timeouts. Generation timing excludes verification; the timeout covers generation and verification. Cancelling a batch discards its partial results. The downloaded study bundle includes the exact inputs, executed plan, every request route, output hashes, results, runtime and build metadata. Biomes and trace capture are off. See the [study protocol and interpretation limits](docs/experiments/README.md).

Replay either downloaded study bundle:

```sh
dotnet run --project tests/WaveFunctionCollapseWeb.Checks -c Release -- --replay-study wfc-recovery-bundle.json repeated-study.csv
```

For the pilot matrix, start with one seed at 20 × 20 to validate the setup. Larger size matrices allow a separate scale comparison; keep their results distinct from the fixed thesis studies.

Each configuration receives the same sample and `experiment-000000`, `experiment-000001`, … seed sequence. The route requests 20 × 20 chunks in row-major order, starting at (0, 0). There are 3 instruction modes × 3 collapse strategies × 2 recovery policies, plus one uniform independent random baseline. The baseline uses `Random(integer seed)` and is checked against the undirected learned constraints. Its `success` means all cells were assigned, not that constraints hold. Biomes are excluded from this matrix to isolate the other factors.

Every WFC configuration receives an unmeasured 20 × 20 warm-up. Measured runs create fresh worlds. Timing includes rule construction and chunk generation, and excludes rendering, quality analysis, and export. Managed allocation is measured on the solver thread; it is **not peak or retained process memory**. Cached tile count is a separate measure. Failed runs remain in the CSV and still visit every requested chunk. Adjacency violations count each existing horizontal/vertical edge once, checking both endpoints. Regions use four-connected components of equal tile IDs; these are not walkable regions. Tile proportions are computed over committed cells, including partial worlds on failure.

Replay an exported bundle without opening a browser:

```sh
dotnet run --project tests/WaveFunctionCollapseWeb.Checks -c Release -- --replay-experiments wfc-experiment-bundle.json repeated-results.csv
python scripts/summarize-experiments.py repeated-results.csv summary.csv
```

The summary groups configurations, retains failure counts, reports median/p95 timing for successful runs separately, and includes Wilson intervals for completion rates. Keep raw CSV and bundles, record CPU/RAM/OS, runtime, build, source revision, and background workload, and repeat batches to assess timing noise. A quick functional check is not a thesis performance conclusion. Follow the protocol and research questions in the Czech outline before interpreting differences.

## Sources and dependencies

The theoretical starting points are [Gumin's WFC description and implementation](https://github.com/mxgmn/WaveFunctionCollapse) and [Karth and Smith, *WaveFunctionCollapse is Constraint Solving in the Wild* (2017)](https://adamsmith.as/papers/wfc_is_constraint_solving_in_the_wild.pdf). This app implements a tile-adjacency model; it is not an overlapping-pattern model. Image validation uses SkiaSharp (MIT). .NET 10 is the current LTS target selected for this project; see [Microsoft's support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core).

# Wave Function Collapse lab

Draw a tile sample, inspect the four-neighbor rules it produces and watch a map grow in 20 × 20 chunks. The editor and the thesis experiments use the same C# solver.

[Thesis outline (Czech)](docs/osnova-bakalarske-prace.md) · [Verification record](docs/verification.md) · [Reproduction guide](docs/experiments/algorithm-2.1.md)

## Run locally

Use the .NET 10 SDK. `global.json` also allows a newer stable SDK if 10 is unavailable. The app still targets .NET 10 and needs its ASP.NET Core runtime.

```sh
dotnet run --project WaveFunctionCollapseWeb -c Release --no-launch-profile --urls http://localhost:5157
```

Open [localhost:5157](http://localhost:5157). Each Blazor Server circuit has its own workspace. Navigation keeps it alive, but refreshing or closing the tab can discard it. Save a project before leaving. This local demonstrator has no accounts or database.

## Try a map

1. Choose **River** or click a cell to paint. Left-drag to pan, right-drag to paint and use the wheel to zoom. **Extra settings** includes Eraser, Undo (50 edits) and Clear. Choosing **None** restores your drawing from before the template.
2. With **Use input** on, the solver learns from pairs of adjacent cells. Gaps and sample edges supply no neighbors. Turn it off to use **Rules** for the palette or biome catalog. **Tile Overview** manages tiles and palette slots. Deleting a tile removes its references and clears the generated world.
3. Keep the seed fixed and try **Tile by tile**, **Directional** and **Weight**. Weight combines tile and neighbor frequencies, so individual maps can differ from the sample’s proportions. **Entropy**, **Random** and **Sequential** choose which cell to resolve next.
4. Select **Regenerate** to apply edits to the drawing, rules, seed, biomes or recovery settings. Template and algorithm dropdowns regenerate automatically. Existing chunks and future extensions otherwise use the recipe captured when the world started.
5. The slider replays committed placements within each chunk, from empty (1) to complete (100). For individual decisions, enable **Capture solver trace** before generating. **Rule inspector and solver trace** in **Extra settings** shows up to 6,000 events from the final attempt of the last chunk, including rollbacks.

## Projects and limits

**Projects** saves tiles, rules, biomes, edits, the generation recipe, the exploration route and the exact replay position. Import builds a separate workspace first. Canceling or rejecting the file leaves your current work intact. Undo history starts fresh.

Solver **2.1.2** opens 2.1, 2.1.1 and 2.1.2 projects saved on the same .NET major version. Version 2.1 stores only the slider position. Version 2.0 used a different seed mapping and requires the original application.

- A viewport holds up to 128 × 128 cells. A world records up to 1,000 requests, skipping consecutive duplicates, and 600 distinct chunks including unsuccessful requests.
- A project can contain 128 tiles, 64 biomes and 10,000 input cells within 32 MiB. Image uploads are limited to 10 MiB, 16 megapixels and 4,096 pixels per side. The first frame becomes a PNG at most 512 pixels per side.
- **Restart** permits eight attempts per chunk. An initial contradiction ends the request immediately. **Backtracking** keeps 32 decisions and tries up to 100 alternatives per attempt by default (maximum 1,000). Alternatives are sampled uniformly, including in Weight mode. Neither policy changes a committed chunk.
- Biome selection uses restart. With sample input, biomes use only tiles present in the sample. A supported mixed biome can replace one reduced to a single tile by filtering. Deliberately single-tile biomes stay eligible.

## Check the implementation

Run the executable harness directly. `dotnet test` does not run these checks. Node.js is needed only for the coordinate check. Python 3 checks the archived data without running the solver.

```sh
dotnet run --project tests/WaveFunctionCollapseWeb.Checks -c Release
node tests/map-coordinates.check.cjs
python scripts/check-thesis-replay.py
```

## Repeat an experiment

On **Experiments**, start with one seed and export the CSV and JSON bundle. Canceling a batch discards partial results. The fixed studies use archived inputs regardless of the current drawing.

| Preset | What it compares | At 30 seeds |
| --- | --- | --- |
| Pilot matrix | Configurable samples and sizes, three rule modes, three cell selectors, two recovery policies and a uniform random control | 570 runs per sample and size |
| Backtracking study | Restart and rollback limits 10 and 100 on three fixed samples, each repeated three times | 810 runs for 90 problems |
| Chunk-boundary study | Three samples, three rule modes, two sizes and three request orders | 1,620 worlds |

The pilot counts equal-tile regions using shared sides. The random control can fill a grid while violating adjacency rules. Failed worlds retain their generated cells. The fixed studies keep failures and ten-second timeouts. Generation timing excludes verification, while the timeout includes it. Managed allocations count cumulative bytes on the solver thread.

Replay a 2.1.1 or 2.1.2 bundle with the same .NET major version. Use `--replay-study` for either fixed study and `--replay-experiments` for the pilot.

```sh
dotnet run --project tests/WaveFunctionCollapseWeb.Checks -c Release -- --replay-study wfc-recovery-bundle.json repeated-study.csv
dotnet run --project tests/WaveFunctionCollapseWeb.Checks -c Release -- --replay-experiments wfc-experiment-bundle.json repeated-results.csv
python scripts/summarize-experiments.py repeated-results.csv summary.csv
```

The [local supplement](docs/experiments/WFC-thesis-reproducibility-2.1-reviewed.zip) contains the measured 2.1 sources and data, the 2.1.1 application and independent checks. Keep new timings separate from the thesis measurements and the [earlier 2.0 runs](docs/experiments/README.md).

## Sources and dependencies

This tile-adjacency model draws on [Gumin’s WFC implementation](https://github.com/mxgmn/WaveFunctionCollapse) and [Karth and Smith, *WaveFunctionCollapse is Constraint Solving in the Wild* (2017)](https://adamsmith.as/papers/wfc_is_constraint_solving_in_the_wild.pdf). Image validation uses SkiaSharp (MIT). See [Microsoft’s support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) for the .NET lifecycle.

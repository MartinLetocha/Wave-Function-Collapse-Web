# Implementation verification

## Application 2.1.2 and thesis replay — 26 December 2026

On Windows x64 (SDK 11.0.101, .NET 10.0.16), all 54 Release checks and the JavaScript coordinate check passed. The new cases cover undo, tile edits, reciprocal rules, project validation, canceled imports, exploration limits and locale-independent map hashes.

In Edge, all 24 quick clicks registered. Canceling a large import or navigating away preserved the previous project. A 2.1.1 project loaded with its exact replay position. The editor, tiles, settings, rules, projects and experiments fit widths from 320 to 1,366 pixels. Replaying 2.1.1 and 2.1.2 browser exports reproduced the outcomes and hashes of all 27 recovery and 54 boundary rows per version. A separate 2.1.2 pilot with the current drawing reproduced all 19 rows outside the timing and allocation fields.

Section 5.5 starts from the working prototype in Git revision `15819a6`. To repeat the editor check, paint two adjacent Grass cells, select Regenerate and replace both input cells with Water. Pan into an unseen chunk. In Edge the extension stayed Grass, the downloaded project retained both inputs and selecting Regenerate switched the output to Water. The Release harness checks all 400 cells of the extension.

The [full replay](experiments/algorithm-2.1.md#reproduce-a-run) matched all 5,130 saved WFC hashes, all 1,620 pilot grids and the fixed borders of all 94 failed requests. The latter took 94 attempts, as in 2.1.1. The thesis retains the 2.1 Linux timings. In a separate local check of the snapshot change, the two solvers produced the same 94,400 committed placements across 270 recovery cases. On Synthetic31, median managed allocation per run fell from 34.03 to 4.82 MiB at both rollback limits (30 seeds each, trace off).

Run `python scripts/check-thesis-replay.py` from the repository root to reproduce the additional River analysis. Opposite borders disagree in 405 of the 600 columns at the 30 missing origins. Of 270 Restart maps, 100 had a water region connecting the top and bottom, 15 had exactly one and two kept it clear of the side edges. Table 1.7 describes those saved maps. Player reachability was not tested.

## Application 2.1.1 and thesis follow-up — 12 December 2026

The Release harness passed all 44 checks. The JavaScript coordinate check also passed. New tests cover deleting a tile before a template switch, including catalogs with fewer than five tiles, undo with an active template, and an exact timed replay round trip. Loading at 200 of 400 placements restores those same 200 cells. A legacy 2.1 project with only slider position 50 restores the original 197 placements. Tests also compare rollback domains and reject out-of-range replay progress.

The [local supplement](experiments/WFC-thesis-reproducibility-2.1-reviewed.zip) contains the exact measured source files, unmodified 2.1 archive, updated application and verification scripts. All 5,130 retained WFC output hashes matched the updated solver across 1,620 pilot, 810 recovery, 1,620 boundary and 1,080 centered executions. These counts include repetitions. The independent pilot check found 690 distinct grids and verified 1,231,200 shared edges. A separate replay of the 60 incomplete worlds matched every fixed border. Each of the 94 missing chunks contained an empty domain after propagating the fixed constraints. The failed requests took 94 attempts with the update and 752 previously.

With Synthetic97 and a limit of 100 rollbacks, 9 of 30 traces reached the 6,000-event cap in 2.1 and none did in 2.1.1. At limit 10 the corresponding counts were 1 and 0. The measured Linux performance numbers have not been replaced by these correctness checks. Both measured runners compiled from an extracted copy of the supplement. A new rerun against a nonempty directory was rejected before changing the preexisting figure file.

The browser check used an isolated Edge session at 1366 × 768. A release arriving while Blazor waited for the map size could lose the stroke. The input map now records the press before that call. Eight clicks at each hold time of 0, 5 and 45 ms reached the grid. The check deleted Rock, edited and undid a River stroke, restored a one-cell manual drawing, inspected the Sequential trace and re-exported a project loaded at half playback. Canceling a boundary study left no partial download. The backtracking and boundary studies with one seed produced 27 and 54 rows respectively in both CSV and JSON. The supplement includes the optional Playwright check.

## Original application checks — 25 November 2026

The map editor uses the original background, typography, native controls, palette, and side-by-side map arrangement on desktop. The sidebar’s Extra settings page contains the eraser, undo, clear, recovery settings, rule inspector, and solver trace.

The Release build completed with zero warnings and zero errors. All 35 executable checks and the JavaScript coordinate check passed. Coverage includes WFC behavior, state isolation, image decoding, deletion cleanup, editor undo, project reconstruction, world resets, solver trace, recovery bounds, experiment metrics, and cancellation.

With Biomes enabled and seed `00000000`, a hand-painted sample of grass, sand, and water previously produced three solid-grass chunks on a 21-chunk route. After adjusting biome selection, the same route produced zero solid-grass chunks and zero grass-to-water edges. Replaying the older saved recipe reproduced its original grass region. Browser checks covered wheel zoom and panning with textured, solid-color, and rectangular grids.

The code simplification pass consolidated world resets, removed redundant initialization and JSON conversion, and separated experiment setup from measured runs. Its additional regression check verifies that resetting clears world diagnostics and that restoring an empty world clears stale errors and restores the replay position. All 57 saved experiment runs reproduced their non-timing outcomes after cleanup. Fresh browser checks confirmed startup, generation, rule inspection, experiment completion, and cancellation of a larger batch, with the restored layout and styling preserved.

Browser verification at 1280 × 720 covered:

- Visible empty-input errors; template generation and actual tile images.
- Rule-inspector refresh and solver-trace event navigation after generation.
- Native pointer erase, undo, and dragging the output to generate another chunk.
- Independent tabs and preservation of state during app navigation.
- Duplicate-name rejection, tile creation/deletion, and rejection of a fake PNG.
- Invalid numeric settings and rule weights, with visible feedback.
- A completed 57-run quick matrix and an exported experiment bundle.
- Project download and import, restoring the seed, world, and tile images.
- Home, Rules, and Experiments layouts with no horizontal page overflow at the tested size.

All 57 exported runs were replayed through the Release command-line runner. Completion, solver counters, adjacency, regions, tile proportions, and input hashes matched the browser run; timing and allocation are intentionally not compared for equality. A subsequent [30-seed pilot](experiments/README.md) generated 1,710 archived measurements.

The map editor fit without page scrolling at 1280 × 720 and 1366 × 768. At a 390 × 844 browser viewport, the maps stacked vertically and the document fit the available width. A hosted Linux CI result, the larger-size performance study, and any participant usability study remain outstanding.

Temporary local test servers were stopped after verification. Browser screenshots and intermediate build outputs are kept under ignored `.artifacts/`; repository source and exported pilot measurements are the deliverables.

## Study presets — 2 December 2026

The Experiments page now offers Pilot matrix, Backtracking study, and Chunk-boundary study through one native select control. The original styles, sidebar, buttons, panels, and table presentation are retained; `wwwroot/app.css` is byte-identical to the version before this change. The two fixed study presets use the archived inputs and default to 30 seeds. The web page and command-line study entry point use the same runner, and downloaded study bundles can be replayed by the checks executable.

The Release application, checks harness, and study runner built with zero warnings and errors. All 39 executable checks passed. Four new checks cover the frozen input sets, archived rollback and incompatible-border outputs, independent seam-count validation, repeated timing cases, serialization of the plan, and cancellation.

The full shared-runner verification reproduced all 810 recovery and 1,620 boundary records. All 30 non-timing CSV fields matched the original archived rows, including execution order, input and output hashes, completion, routes, recovery counters, edge counts and preservation checks. The recovery matrix retained 711 completed executions out of 810 (timing repetitions included); the boundary matrix retained 1,575 out of 1,620. Time and allocated bytes were excluded from equality checks. These were regression checks during development, not replacement thesis performance measurements; the original CSVs remain unchanged.

Browser checks at 1280 × 720 covered selecting each preset, the 30-seed defaults, clearing stale results on preset changes, disabling settings during a run, cancelling a larger batch, and returning to the original pilot. The one-seed recovery run retained all 27 executions (21 complete); the boundary run retained all 54 (52 complete). Both presets downloaded valid CSV and JSON bundles. Replaying those actual browser downloads reproduced every non-timing CSV field, and their JSON results agreed with the CSV. The original pilot completed 57 of 57 executions. The final Release build also passed after clarifying that the backtracking limit applies per attempt.

## Algorithm 2.1 integration — 8 December 2026

The verified 2.1 patch was applied to the working application with the author's approval. It changes chunk seed derivation, centralises the algorithm version used by persistence, and adds algorithm/runtime metadata to study CSVs. No Razor, CSS or JavaScript file changed. Version 2.0 projects are rejected before replacing the workspace; they are not silently migrated.

All 41 Release console checks passed in the integrated working tree. The separate JavaScript coordinate check also passed. The two added seed checks include deterministic byte-encoding vectors and 1,600,000 opposite-chunk stream comparisons, with no tested paired alias; the old control reproduces 50,000 aliases among 100,000 world seeds. This finite regression does not prove collision freedom or independent random streams.

The exact patch had already been tested in an isolated checkout on 3 December. Full Windows replays matched the corrected package's pilot grids/hashes and non-cost outcomes for all 1,710 pilot executions (including ninety controls), 810 recovery executions, 1,620 primary boundary executions and 1,080 centered follow-up executions. A separate data audit recomputed the structural and adjacency measures of all 1,620 saved WFC pilot grids. These validation runs do not replace the package's Linux timing measurements.

Corrected results are 56/90 recovery problems completed by Restart and 90/90 by either backtracking limit; 1,560/1,620 primary boundary worlds completed. The boundary records contain 253,040 published cross-chunk pairs, 7,931,360 internal pairs and 13,594,400 old-tile comparisons, with no invalid pair or changed old tile. The centered follow-up completed all 1,080 added worlds. The historical 2.0 sections above are retained as development records, not the current thesis conclusions.

The local supplement is [WFC-thesis-reproducibility-2.1.zip](experiments/WFC-thesis-reproducibility-2.1.zip); [algorithm-2.1.md](experiments/algorithm-2.1.md) documents reproduction. Nothing was uploaded or published during integration. The browser scenarios above remain dated 2.0 checks; no new full browser acceptance run is claimed for 2.1.

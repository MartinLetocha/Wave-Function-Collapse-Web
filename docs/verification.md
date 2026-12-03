# Implementation verification — 25 November 2026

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

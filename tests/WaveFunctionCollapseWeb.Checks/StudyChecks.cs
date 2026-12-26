using System.Text.Json;
using WaveFunctionCollapseWeb.Algorithm;

internal static class StudyChecks
{
    public static async Task<int> RunAsync()
    {
        Studies.VerifyMetrics();
        var recovery = Studies.CreatePlan(StudyPreset.Backtracking, 1);
        var boundary = Studies.CreatePlan(StudyPreset.ChunkBoundaries, 1);
        Assert(recovery.Fixtures.Select(f => f.Name).SequenceEqual(["Regression4x4", "Synthetic31", "Synthetic97"]),
            "The recovery preset lost an archived input.");
        Assert(boundary.Fixtures.Select(f => f.Name).SequenceEqual(["Coast", "Forest", "River"]),
            "The boundary preset lost an archived input.");
        Assert(Studies.CreatePlan(StudyPreset.Backtracking).Seeds == 30, "The full preset must use thirty seeds.");
        foreach (int seeds in new[] { 0, 101 })
        {
            bool rejected = false;
            try { Studies.CreatePlan(StudyPreset.Backtracking, seeds); }
            catch (ArgumentException) { rejected = true; }
            Assert(rejected, "An out-of-range study size was accepted.");
        }
        Console.WriteLine("PASS archived study inputs, limits, and independent seam checker");

        // Algorithm 2.1 golden outcomes, regenerated from the unchanged archived
        // inputs after correcting chunk seeding. Version 2.0 CSVs stay unchanged.
        var runs = await Studies.RunAsync(recovery, StudyPreset.Backtracking);
        Assert(runs.Count == 27 && runs.Count(r => r.Complete) == 24, "Recovery cases or retained failures changed.");
        var restored = runs.Single(r => r.Case.Fixture == "Regression4x4" && r.Case.Limit == 100 && r.Case.Repeat == 1);
        Assert(restored.Backtracks == 4 && restored.OutputHash == "7D54264BAAEAFEDC091D7D4B4AE000F46AD807BB7E0A7BCD5AA76F042C792457",
            "The preset no longer reproduces the version 2.1 rollback case.");
        foreach (var group in runs.GroupBy(r => (r.Case.Fixture, r.Case.Recovery, r.Case.Limit)))
            Assert(group.Count() == 3 && group.Select(r => (r.Complete, r.OutputHash, r.Backtracks)).Distinct().Count() == 1,
                "Timing repetitions changed the seed or reused a different world.");
        Assert(runs.All(r => r.Edges.InternalInvalid == 0 && r.Edges.BoundaryInvalid == 0), "Recovery output violates its input rules.");
        Assert(Studies.Csv(runs).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 28,
            "The CSV dropped failed recovery runs.");
        Assert(Studies.Csv(runs).StartsWith("algorithm_version,runtime,", StringComparison.Ordinal) &&
            Studies.Csv(runs).Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1)
                .All(line => line.StartsWith($"\"{InfiniteMapGenerator.AlgorithmVersion}\",\"{Environment.Version}\",", StringComparison.Ordinal)),
            "The study CSV lost the algorithm or runtime version.");
        Console.WriteLine("PASS recovery preset reproduces version 2.1 maps, failures, and repeated seeds");

        // The serialized plan is the same payload downloaded from the page.
        boundary = JsonSerializer.Deserialize<StudyPlan>(JsonSerializer.Serialize(boundary))!;
        // Some locales print a minus sign as U+2212. Negative coordinates must hash
        // to the same bytes as in the archived ASCII representation.
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        var alternate = (System.Globalization.CultureInfo)culture.Clone();
        alternate.NumberFormat.NegativeSign = "−";
        List<StudyResult> borders;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = alternate;
            borders = await Studies.RunAsync(boundary, StudyPreset.ChunkBoundaries);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
        Assert(borders.Count == 54 && borders.Count(r => !r.Complete) == 2, "Boundary matrix or retained failures changed.");
        Assert(borders.All(r => r.Changed == 0 && r.Edges.InternalInvalid == 0 && r.Edges.BoundaryInvalid == 0),
            "A boundary study changed published tiles or accepted an invalid edge.");
        Assert(borders.Where(r => r.Complete).All(r => r.Edges.Boundary == (r.Case.Size == 40 ? 80 : 240)),
            "Complete worlds have the wrong seam counts.");
        var surrounded = borders.Single(r => r.Case.Fixture == "River" && r.Case.Mode == TileInstructionMode.Directional &&
            r.Case.Size == 60 && r.Case.Route == "origin-last");
        Assert(!surrounded.Complete && surrounded.CachedTiles == 3200 && surrounded.PreservedChecks > 0 && surrounded.Attempts == 9 &&
            surrounded.OutputHash == "B24FB8676E5392B4612E9FAD5A5E3796F651D111D9AF6EEC222D904A3903CC78",
            "The preset lost the version 2.1 incompatible-border case.");
        Assert(surrounded.Case.Requests.First() == new StudyRequest(-20, -20) &&
            surrounded.Case.Requests.Last() == new StudyRequest(0, 0), "Origin-last no longer tests negative coordinates and a surrounded chunk.");
        Console.WriteLine("PASS boundary preset replays exported inputs and keeps incomplete maps distinct from valid edges");

        using var cancel = new CancellationTokenSource();
        int completed = 0;
        var progress = new StudyProgress(p => { if (p.Done == 1) { completed++; cancel.Cancel(); } });
        bool cancelled = false;
        try { await Studies.RunAsync(recovery, StudyPreset.Backtracking, progress, cancel.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        Assert(cancelled && completed == 1, "User cancellation was ignored or reported as a run timeout.");
        cancelled = false;
        try { await Studies.RunAsync(boundary, StudyPreset.ChunkBoundaries, cancellation: cancel.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        Assert(cancelled, "A cancelled study started work.");
        Console.WriteLine("PASS study cancellation stops the batch without publishing partial results");

        var tile = Guid.NewGuid();
        var extremes = new Dictionary<(int, int), Guid> { [(int.MinValue, 0)] = tile, [(int.MaxValue, 0)] = tile };
        var metrics = Experiments.Measure(extremes, [new(tile)], TileInstructionMode.TileByTile);
        Assert(metrics.Regions == 2 && metrics.Largest == 0.5 && metrics.Violations == 0,
            "Opposite ends of the coordinate range were treated as adjacent.");
        Console.WriteLine("PASS experiment metrics keep extreme coordinates separate");

        using var pilotCancel = new CancellationTokenSource();
        var lastRun = new StudyProgress(p => { if (p.Done == p.Total) pilotCancel.Cancel(); });
        var fixture = new ExperimentFixture("uniform", [new(0, 0, tile), new(1, 0, tile), new(0, 1, tile)]);
        cancelled = false;
        try { await Experiments.RunAsync([fixture], new(1, [20], false), lastRun, pilotCancel.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        Assert(cancelled, "A pilot cancelled during its final run still published results.");
        Console.WriteLine("PASS pilot honors cancellation before publishing the last result");
        return 6;
    }

    private static void Assert(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }

    private sealed class StudyProgress(Action<(int Done, int Total)> report) : IProgress<(int Done, int Total)>
    { public void Report((int Done, int Total) value) => report(value); }
}

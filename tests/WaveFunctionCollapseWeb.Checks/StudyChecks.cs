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

        // These hashes were recorded before extracting the shared runner, in the thesis CSV.
        var runs = await Studies.RunAsync(recovery, StudyPreset.Backtracking);
        Assert(runs.Count == 27 && runs.Count(r => r.Complete) == 21, "Recovery cases or retained failures changed.");
        var restored = runs.Single(r => r.Case.Fixture == "Regression4x4" && r.Case.Limit == 100 && r.Case.Repeat == 1);
        Assert(restored.Backtracks == 4 && restored.OutputHash == "26A520AD93F6A4D3B4F0119AE10477D032CE66513947FA90BEDA73890ED788DC",
            "The preset no longer reproduces the archived rollback case.");
        foreach (var group in runs.GroupBy(r => (r.Case.Fixture, r.Case.Recovery, r.Case.Limit)))
            Assert(group.Count() == 3 && group.Select(r => (r.Complete, r.OutputHash, r.Backtracks)).Distinct().Count() == 1,
                "Timing repetitions changed the seed or reused a different world.");
        Assert(runs.All(r => r.Edges.InternalInvalid == 0 && r.Edges.BoundaryInvalid == 0), "Recovery output violates its input rules.");
        Assert(Studies.Csv(runs).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 28,
            "The CSV dropped failed recovery runs.");
        Console.WriteLine("PASS recovery preset reproduces archived maps, failures, and repeated seeds");

        // The serialized plan is the same payload downloaded from the page.
        boundary = JsonSerializer.Deserialize<StudyPlan>(JsonSerializer.Serialize(boundary))!;
        var borders = await Studies.RunAsync(boundary, StudyPreset.ChunkBoundaries);
        Assert(borders.Count == 54 && borders.Count(r => !r.Complete) == 2, "Boundary matrix or retained failures changed.");
        Assert(borders.All(r => r.Changed == 0 && r.Edges.InternalInvalid == 0 && r.Edges.BoundaryInvalid == 0),
            "A boundary study changed published tiles or accepted an invalid edge.");
        Assert(borders.Where(r => r.Complete).All(r => r.Edges.Boundary == (r.Case.Size == 40 ? 80 : 240)),
            "Complete worlds have the wrong seam counts.");
        var surrounded = borders.Single(r => r.Case.Fixture == "River" && r.Case.Mode == TileInstructionMode.Directional &&
            r.Case.Size == 60 && r.Case.Route == "origin-last");
        Assert(!surrounded.Complete && surrounded.CachedTiles == 3200 && surrounded.PreservedChecks > 0 &&
            surrounded.OutputHash == "06998E84D62436BBFD3888CDE5A0E796FC28D0C649CFD42B05DC74FA82706A10",
            "The preset lost the archived incompatible-border case.");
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
        return 4;
    }

    private static void Assert(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }

    private sealed class StudyProgress(Action<(int Done, int Total)> report) : IProgress<(int Done, int Total)>
    { public void Report((int Done, int Total) value) => report(value); }
}

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WaveFunctionCollapseWeb.Algorithm;

public enum StudyPreset { Backtracking, ChunkBoundaries }
public sealed record StudyPlan(int Seeds, int RecoveryRepeats, int SecondsPerRun, int ExecutionOrderSeed,
    StudyFixture[] Fixtures, string ProtocolVersion = "1.0.0");
public sealed record StudyFixture(string Name, string Study, string Description, StudyCell[] Cells);
public sealed record StudyCell(int X, int Y, Guid Tile);
public sealed record StudyRequest(int X, int Y);
public sealed record StudyCase(string Study, string Fixture, TileInstructionMode Mode, RecoveryStrategy Recovery,
    int Limit, int Seed, int Repeat, int Size, string Route, StudyRequest[] Requests);
public sealed record StudyEdges(int Internal, int InternalInvalid, int Boundary, int BoundaryInvalid);
public sealed record StudyResult(StudyCase Case, int ExecutionIndex, string InputHash,
    bool Complete, bool TimedOut, double Milliseconds, long AllocatedBytes, int CachedTiles,
    int Attempts, int Contradictions, int Backtracks, int FailedChunks, StudyEdges Edges,
    long PreservedChecks, int Changed, string OutputHash, string? Error);

/// <summary>The thesis study protocol, shared by the Experiments page and command-line runner.</summary>
public static class Studies
{
    public const string CsvHeader = "algorithm_version,runtime,study,execution_index,fixture,input_hash,mode,collapse,recovery,backtrack_limit,seed,repeat,size,route,route_json,complete,timed_out,milliseconds,allocated_bytes,cached_tiles,expected_tiles,attempts,contradictions,backtracks,failed_chunks,internal_edges,internal_violations,boundary_edges,boundary_violations,expected_boundary_edges,preserved_tile_checks,changed_published_tiles,output_hash,error";

    public static string Name(StudyPreset preset) => preset switch
    {
        StudyPreset.Backtracking => "recovery",
        StudyPreset.ChunkBoundaries => "boundary",
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };

    public static StudyPlan CreatePlan(StudyPreset preset, int seeds = 30)
    {
        // Embed the archived file itself: published apps need no repository checkout,
        // and neither entry point can silently substitute today's editor tile IDs.
        using var source = typeof(Studies).Assembly.GetManifestResourceStream("WfcStudyPlan.json")
            ?? throw new InvalidOperationException("The archived study plan is missing.");
        var plan = JsonSerializer.Deserialize<StudyPlan>(source)!;
        plan = plan with { Seeds = seeds, Fixtures = plan.Fixtures.Where(f => f.Study == Name(preset)).ToArray() };
        Validate(plan, preset);
        return plan;
    }

    internal static void Validate(StudyPlan plan, StudyPreset preset)
    {
        if (plan.ProtocolVersion != "1.0.0" || plan.Seeds is < 1 or > 100 ||
            plan.RecoveryRepeats != 3 || plan.SecondsPerRun != 10)
            throw new ArgumentException("Use protocol 1.0.0, 1–100 seeds, three recovery repetitions and a ten-second run limit.");
        if (plan.Fixtures == null || plan.Fixtures.Any(f => f == null))
            throw new ArgumentException("The study plan is missing its input fixtures.");
        var fixtures = plan.Fixtures.Where(f => f.Study == Name(preset)).ToArray();
        if (fixtures.Length is < 1 or > 5 || fixtures.Select(f => f.Name).Distinct().Count() != fixtures.Length ||
            fixtures.Any(f => string.IsNullOrWhiteSpace(f.Name) || f.Cells is not { Length: >= 1 and <= 10000 } ||
                f.Cells.Any(c => c == null) ||
                f.Cells.Select(c => (c.X, c.Y)).Distinct().Count() != f.Cells.Length))
            throw new ArgumentException("A study needs 1–5 named inputs with nonempty, distinct cell positions.");
    }

    private static List<StudyCase> Cases(StudyPlan plan, StudyPreset preset)
    {
        var fixtures = plan.Fixtures.Where(f => f.Study == Name(preset));
        if (preset == StudyPreset.Backtracking)
            return (from fixture in fixtures
                from seed in Enumerable.Range(0, plan.Seeds)
                from policy in new[] { (RecoveryStrategy.Restart, 0), (RecoveryStrategy.Backtracking, 10), (RecoveryStrategy.Backtracking, 100) }
                from repeat in Enumerable.Range(1, plan.RecoveryRepeats)
                select new StudyCase("recovery", fixture.Name, TileInstructionMode.Directional, policy.Item1, policy.Item2,
                    seed, repeat, 20, "single", [new(0, 0)])).ToList();
        return (from fixture in fixtures
            from mode in Enum.GetValues<TileInstructionMode>()
            from size in new[] { 40, 60 }
            from route in new[] { "row-major", "reverse-row-major", "origin-last" }
            from seed in Enumerable.Range(0, plan.Seeds)
            select new StudyCase("boundary", fixture.Name, mode, RecoveryStrategy.Restart, 0,
                seed, 1, size, route, Route(size, route))).ToList();
    }

    public static Task<List<StudyResult>> RunAsync(StudyPlan plan, StudyPreset preset,
        IProgress<(int Done, int Total)>? progress = null, CancellationToken cancellation = default)
    {
        Validate(plan, preset);
        return Task.Run(() =>
        {
            cancellation.ThrowIfCancellationRequested();
            var fixtures = plan.Fixtures.Where(f => f.Study == Name(preset)).ToDictionary(f => f.Name);
            var samples = fixtures.ToDictionary(p => p.Key, p => p.Value.Cells.ToDictionary(c => (c.X, c.Y), c => c.Tile));
            var allowed = samples.ToDictionary(p => p.Key, p => ExtractPairs(p.Value));
            var inputHashes = fixtures.ToDictionary(p => p.Key, p => Hash(JsonSerializer.SerializeToUtf8Bytes(p.Value.Cells)));
            var cases = Cases(plan, preset);
            progress?.Report((0, cases.Count));
            foreach (var c in cases.DistinctBy(c => (c.Fixture, c.Mode, c.Recovery, c.Limit)))
            {
                cancellation.ThrowIfCancellationRequested();
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                deadline.CancelAfter(TimeSpan.FromSeconds(plan.SecondsPerRun));
                try
                {
                    new InfiniteMapGenerator(samples[c.Fixture], "warm-up", new(c.Mode, CollapseStrategy.Entropy, c.Recovery, c.Limit, false))
                        .EnsureViewport(0, 0, 20, 20, deadline.Token);
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { }
            }
            Shuffle(cases, unchecked(plan.ExecutionOrderSeed + (preset == StudyPreset.ChunkBoundaries ? 1 : 0)));
            var results = new List<StudyResult>(cases.Count);
            foreach (var c in cases)
            {
                cancellation.ThrowIfCancellationRequested();
                results.Add(Execute(c, results.Count + 1, inputHashes[c.Fixture], samples[c.Fixture],
                    allowed[c.Fixture], plan.SecondsPerRun, cancellation));
                progress?.Report((results.Count, cases.Count));
            }
            cancellation.ThrowIfCancellationRequested();
            return results;
        }, cancellation);
    }

    internal static StudyResult Execute(StudyCase c, int index, string inputHash, Dictionary<(int, int), Guid> sample,
        HashSet<(Guid A, Guid B, int Direction)> pairs, int seconds, CancellationToken cancellation)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
        long allocated = 0, ticks = 0, checks = 0;
        bool timeout = false;
        string? error = null;
        var changed = new HashSet<(int, int)>();
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread(), started = Stopwatch.GetTimestamp();
        var map = new InfiniteMapGenerator(sample, $"experiment-{c.Seed:D6}",
            new(c.Mode, CollapseStrategy.Entropy, c.Recovery, c.Limit, false));
        ticks += Stopwatch.GetTimestamp() - started;
        allocated += GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
        foreach (var request in c.Requests)
        {
            cancellation.ThrowIfCancellationRequested();
            // Copies and independent checks stay outside measured solver work.
            var before = map.Tiles.ToDictionary();
            bytesBefore = GC.GetAllocatedBytesForCurrentThread(); started = Stopwatch.GetTimestamp();
            try
            {
                var result = map.EnsureViewport(request.X, request.Y, 20, 20, deadline.Token);
                error ??= result.Error;
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            { timeout = true; error ??= "Ten-second per-run wall-clock timeout."; }
            finally
            {
                ticks += Stopwatch.GetTimestamp() - started;
                allocated += GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
            }
            foreach (var p in before)
            {
                checks++;
                if (!map.Tiles.TryGetValue(p.Key, out var value) || value != p.Value) changed.Add(p.Key);
            }
            if (timeout) break;
        }
        var edges = MeasureEdges(map.Tiles, pairs, c.Mode);
        string outputHash = MapHash(map.Tiles);
        cancellation.ThrowIfCancellationRequested();
        if (deadline.IsCancellationRequested) { timeout = true; error ??= "Ten-second per-run wall-clock timeout."; }
        return new(c, index, inputHash, error == null && !timeout && map.Tiles.Count == c.Size * c.Size, timeout,
            ticks * 1000d / Stopwatch.Frequency, allocated, map.Tiles.Count, map.Statistics.Attempts,
            map.Statistics.Contradictions, map.Statistics.Backtracks, map.Statistics.FailedChunks, edges,
            checks, changed.Count, outputHash, error);
    }

    internal static void Shuffle(List<StudyCase> cases, int seed)
    {
        var random = new Random(seed);
        for (int i = cases.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (cases[i], cases[j]) = (cases[j], cases[i]);
        }
    }

    internal static StudyRequest[] Route(int size, string name)
    {
        int start = name is "origin-last" or "centered-row-major" or "centered-reverse-row-major" ? -20 : 0;
        var cells = (from y in Enumerable.Range(0, size / 20) from x in Enumerable.Range(0, size / 20)
            select new StudyRequest(start + x * 20, start + y * 20)).ToList();
        if (name is "reverse-row-major" or "centered-reverse-row-major") cells.Reverse();
        if (name == "origin-last")
        {
            cells.Remove(new(0, 0));
            cells.Add(new(0, 0));
        }
        return cells.ToArray();
    }

    internal static HashSet<(Guid A, Guid B, int Direction)> ExtractPairs(Dictionary<(int X, int Y), Guid> cells)
    {
        var pairs = new HashSet<(Guid, Guid, int)>();
        (int X, int Y)[] directions = [(-1, 0), (1, 0), (0, -1), (0, 1)];
        foreach (var p in cells)
        for (int d = 0; d < directions.Length; d++)
        {
            long x = (long)p.Key.X + directions[d].X;
            long y = (long)p.Key.Y + directions[d].Y;
            if (x is >= int.MinValue and <= int.MaxValue && y is >= int.MinValue and <= int.MaxValue &&
                cells.TryGetValue(((int)x, (int)y), out var neighbor))
                pairs.Add((p.Value, neighbor, d));
        }
        return pairs;
    }

    private static StudyEdges MeasureEdges(IReadOnlyDictionary<(int X, int Y), Guid> cells,
        HashSet<(Guid A, Guid B, int Direction)> pairs, TileInstructionMode mode)
    {
        int inner = 0, innerBad = 0, border = 0, borderBad = 0;
        var pooled = pairs.Select(p => (p.A, p.B)).ToHashSet();
        (int X, int Y, int Direction)[] edges = [(1, 0, 1), (0, 1, 3)];
        foreach (var p in cells)
        foreach (var (dx, dy, direction) in edges)
        {
            if (p.Key.X > int.MaxValue - dx || p.Key.Y > int.MaxValue - dy) continue;
            var q = (X: p.Key.X + dx, Y: p.Key.Y + dy);
            if (!cells.TryGetValue(q, out var neighbor)) continue;
            bool valid = mode == TileInstructionMode.Directional
                ? pairs.Contains((p.Value, neighbor, direction)) && pairs.Contains((neighbor, p.Value, direction ^ 1))
                : pooled.Contains((p.Value, neighbor)) && pooled.Contains((neighbor, p.Value));
            // Independent floor division also checks seams at negative coordinates.
            bool seam = Math.Floor(p.Key.X / 20d) != Math.Floor(q.X / 20d) || Math.Floor(p.Key.Y / 20d) != Math.Floor(q.Y / 20d);
            if (seam) { border++; if (!valid) borderBad++; }
            else { inner++; if (!valid) innerBad++; }
        }
        return new(inner, innerBad, border, borderBad);
    }

    public static void VerifyMetrics()
    {
        var a = Guid.Parse("00000001-0000-0000-0000-000000000000");
        var b = Guid.Parse("00000002-0000-0000-0000-000000000000");
        var pairs = new HashSet<(Guid, Guid, int)>(Enumerable.Range(0, 4).Select(d => (a, a, d)));
        foreach (int x in new[] { -1, 19 })
        {
            var bad = MeasureEdges(new Dictionary<(int, int), Guid> { [(x, 0)] = a, [(x + 1, 0)] = b }, pairs, TileInstructionMode.Directional);
            if (bad.Boundary != 1 || bad.BoundaryInvalid != 1 || bad.Internal != 0)
                throw new InvalidOperationException("Seam checker missed a deliberate invalid edge.");
        }
        foreach (int size in new[] { 40, 60 })
        {
            var full = (from y in Enumerable.Range(-20, size) from x in Enumerable.Range(-20, size) select (x, y)).ToDictionary(p => p, _ => a);
            var counted = MeasureEdges(full, pairs, TileInstructionMode.Directional);
            if (counted.Boundary != 2 * size * (size / 20 - 1) || counted.Internal + counted.Boundary != 2 * size * (size - 1)
                || counted.BoundaryInvalid != 0 || counted.InternalInvalid != 0)
                throw new InvalidOperationException("Complete-grid edge counts are incorrect.");
        }
    }

    public static string Csv(IEnumerable<StudyResult> results)
    {
        var csv = new StringBuilder(CsvHeader).AppendLine();
        foreach (var r in results)
        {
            var c = r.Case;
            object?[] row = [InfiniteMapGenerator.AlgorithmVersion, Environment.Version, c.Study, r.ExecutionIndex, c.Fixture, r.InputHash, c.Mode, "Entropy", c.Recovery, c.Limit,
                $"experiment-{c.Seed:D6}", c.Repeat, c.Size, c.Route, JsonSerializer.Serialize(c.Requests), r.Complete,
                r.TimedOut, r.Milliseconds, r.AllocatedBytes, r.CachedTiles, c.Size * c.Size, r.Attempts, r.Contradictions,
                r.Backtracks, r.FailedChunks, r.Edges.Internal, r.Edges.InternalInvalid, r.Edges.Boundary, r.Edges.BoundaryInvalid,
                2 * c.Size * (c.Size / 20 - 1), r.PreservedChecks, r.Changed, r.OutputHash, r.Error];
            csv.AppendLine(string.Join(',', row.Select(Escape)));
        }
        return csv.ToString();
    }

    internal static string MapHash(IReadOnlyDictionary<(int X, int Y), Guid> tiles)
    {
        var rows = tiles.OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X)
            .Select(p => FormattableString.Invariant($"{p.Key.X},{p.Key.Y},{p.Value:D}"));
        return Hash(Encoding.UTF8.GetBytes(string.Join('\n', rows)));
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static string Escape(object? value)
    {
        string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        if (value is string && text.Length > 0 && "=+-@".Contains(text[0])) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}

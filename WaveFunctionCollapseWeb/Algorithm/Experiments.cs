using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WaveFunctionCollapseWeb.Models;

namespace WaveFunctionCollapseWeb.Algorithm;

public sealed record ExperimentFixture(string Name, MapCell[] Input, BiomeDefinition[]? Biomes = null);
public sealed record ExperimentPlan(int Seeds, int[] Sizes, bool CompareRecovery = true, bool IncludeBaseline = true);
public sealed record ExperimentResult(string Fixture, string InputHash, string Seed, int Size, string Instructions, string Collapse, string Recovery,
    bool Success, double Milliseconds, long AllocatedBytes, int CachedTiles, int Attempts, int Contradictions, int Backtracks,
    int AdjacencyViolations, int Regions, double LargestRegionFraction, string TileProportions, string? Error);

public static class Experiments
{
    private static readonly (int X, int Y, int Direction)[] Edges = [(1, 0, 1), (0, 1, 3)];
    private static readonly (int X, int Y)[] Neighbors = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    public static string BuildConfiguration =>
#if DEBUG
        "Debug";
#else
        "Release";
#endif
    public static Task<List<ExperimentResult>> RunAsync(ExperimentFixture[] fixtures, ExperimentPlan plan,
        IProgress<(int Done, int Total)>? progress = null, CancellationToken cancellation = default)
    {
        if (plan.Seeds is < 1 or > 100 || fixtures is not { Length: >= 1 and <= 5 } ||
            plan.Sizes is not { Length: >= 1 and <= 5 } || plan.Sizes.Distinct().Count() != plan.Sizes.Length ||
            plan.Sizes.Any(s => s is < 20 or > 100 || s % InfiniteMapGenerator.ChunkSize != 0))
            throw new ArgumentException("Use 1–100 seeds, 1–5 fixtures, and distinct sizes from 20 to 100 in multiples of 20.");
        if (fixtures.Any(f => f == null || string.IsNullOrWhiteSpace(f.Name) ||
                              f.Input is not { Length: > 0 and <= 10_000 } || f.Input.Any(c => c == null)) ||
            fixtures.DistinctBy(f => f.Name).Count() != fixtures.Length)
            throw new ArgumentException("Each fixture needs a unique name and 1–10,000 input cells.");

        var modes = Enum.GetValues<TileInstructionMode>();
        var strategies = Enum.GetValues<CollapseStrategy>();
        var recoveries = plan.CompareRecovery ? Enum.GetValues<RecoveryStrategy>() : [RecoveryStrategy.Restart];
        int variants = modes.Length * strategies.Length * recoveries.Length + (plan.IncludeBaseline ? 1 : 0);
        int total = fixtures.Length * plan.Sizes.Length * plan.Seeds * variants;
        return Task.Run(() =>
        {
            var results = new List<ExperimentResult>(total);
            foreach (var fixture in fixtures)
            {
                var sample = fixture.Input.ToDictionary(c => (c.X, c.Y), c => c.Tile);
                string hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(fixture)));
                foreach (var mode in modes)
                foreach (var strategy in strategies)
                foreach (var recovery in recoveries)
                {
                    var options = new GenerationOptions(mode, strategy, recovery, 100, false);
                    // Unmeasured warm-up, same implementation and fixture; never reuses measured worlds.
                    new InfiniteMapGenerator(sample, "warm-up", options, fixture.Biomes)
                        .EnsureViewport(0, 0, InfiniteMapGenerator.ChunkSize, InfiniteMapGenerator.ChunkSize, cancellation);
                    foreach (int size in plan.Sizes)
                    for (int seed = 0; seed < plan.Seeds; seed++)
                    {
                        results.Add(RunWfc(fixture, hash, sample, options, size, seed, cancellation));
                        progress?.Report((results.Count, total));
                    }
                }
                if (plan.IncludeBaseline)
                {
                    var types = sample.Values.Distinct().ToArray();
                    var rules = new InfiniteMapGenerator(sample, "rules").DescribeRules();
                    foreach (int size in plan.Sizes)
                    for (int seed = 0; seed < plan.Seeds; seed++)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        results.Add(RunBaseline(fixture.Name, hash, types, rules, size, seed));
                        progress?.Report((results.Count, total));
                    }
                }
            }
            cancellation.ThrowIfCancellationRequested();
            return results;
        }, cancellation);
    }

    private static ExperimentResult RunWfc(ExperimentFixture fixture, string hash,
        Dictionary<(int, int), Guid> sample, GenerationOptions options, int size, int seed, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        string seedText = $"experiment-{seed:D6}";
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        var map = new InfiniteMapGenerator(sample, seedText, options, fixture.Biomes);
        string? error = null;

        // Visit the complete row-major route, including chunks after a failed chunk.
        for (int y = 0; y < size; y += InfiniteMapGenerator.ChunkSize)
        for (int x = 0; x < size; x += InfiniteMapGenerator.ChunkSize)
        {
            var request = map.EnsureViewport(x, y, InfiniteMapGenerator.ChunkSize, InfiniteMapGenerator.ChunkSize, cancellation);
            error ??= request.Error;
        }
        watch.Stop();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        // Quality analysis is outside both resource measurements.
        var quality = Measure(map.Tiles, map.DescribeRules(), options.Instructions);
        return new(fixture.Name, hash, seedText, size, options.Instructions.ToString(), options.Collapse.ToString(), options.Recovery.ToString(),
            error == null && map.Tiles.Count == size * size, watch.Elapsed.TotalMilliseconds, allocated, map.Tiles.Count,
            map.Statistics.Attempts, map.Statistics.Contradictions, map.Statistics.Backtracks,
            quality.Violations, quality.Regions, quality.Largest, quality.Proportions, error);
    }

    private static ExperimentResult RunBaseline(string fixture, string hash, Guid[] types, RuleTile[] rules, int size, int seed)
    {
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        var random = new Random(seed);
        var output = new Dictionary<(int X, int Y), Guid>();
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
            output[(x, y)] = types[random.Next(types.Length)];
        watch.Stop();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        var quality = Measure(output, rules, TileInstructionMode.TileByTile);
        return new(fixture, hash, $"random-int-{seed}", size, "Independent random", "None", "None", true,
            watch.Elapsed.TotalMilliseconds, allocated, output.Count, 0, 0, 0,
            quality.Violations, quality.Regions, quality.Largest, quality.Proportions, null);
    }

    public static (int Violations, int Regions, double Largest, string Proportions) Measure(
        IReadOnlyDictionary<(int X, int Y), Guid> tiles, RuleTile[] rules, TileInstructionMode mode)
    {
        var byId = rules.ToDictionary(r => r.ID);
        int violations = 0, regions = 0, largest = 0;
        bool Allowed(Guid a, Guid b, int direction) => mode == TileInstructionMode.Directional
            ? byId[a].AllowedNeighborsDirectional[direction].Contains(b)
            : byId[a].AllowedNeighbors.Contains(b);
        foreach (var (position, id) in tiles)
        foreach (var (dx, dy, direction) in Edges)
            if (position.X <= int.MaxValue - dx && position.Y <= int.MaxValue - dy &&
                tiles.TryGetValue((position.X + dx, position.Y + dy), out var neighbor) &&
                (!Allowed(id, neighbor, direction) || !Allowed(neighbor, id, direction ^ 1)))
                violations++;

        var unseen = tiles.Keys.ToHashSet();
        var queue = new Queue<(int X, int Y)>();
        foreach (var first in tiles.Keys)
        {
            if (!unseen.Remove(first)) continue;
            queue.Enqueue(first);
            int size = 0;
            regions++;
            while (queue.TryDequeue(out var position))
            {
                size++;
                foreach (var (dx, dy) in Neighbors)
                {
                    long x = (long)position.X + dx;
                    long y = (long)position.Y + dy;
                    if (x is < int.MinValue or > int.MaxValue || y is < int.MinValue or > int.MaxValue)
                        continue;
                    var neighbor = ((int)x, (int)y);
                    if (tiles.TryGetValue(neighbor, out var type) && type == tiles[first] && unseen.Remove(neighbor))
                        queue.Enqueue(neighbor);
                }
            }
            largest = Math.Max(largest, size);
        }
        var proportions = tiles.Values.GroupBy(id => id).ToDictionary(g => g.Key, g => (double)g.Count() / tiles.Count);
        return (violations, regions, tiles.Count == 0 ? 0 : (double)largest / tiles.Count, JsonSerializer.Serialize(proportions));
    }

    public static string Csv(IEnumerable<ExperimentResult> results)
    {
        var text = new StringBuilder("algorithm_version,runtime,build,os,processors,fixture,input_hash,seed,size,instructions,collapse,recovery,success,milliseconds,allocated_bytes,cached_tiles,attempts,contradictions,backtracks,adjacency_violations,regions,largest_region_fraction,tile_proportions,error\r\n");
        foreach (var r in results)
        {
            object?[] row = [WFCCore.AlgorithmVersion, Environment.Version, BuildConfiguration, Environment.OSVersion,
                Environment.ProcessorCount, r.Fixture, r.InputHash, r.Seed, r.Size, r.Instructions, r.Collapse, r.Recovery,
                r.Success, r.Milliseconds, r.AllocatedBytes, r.CachedTiles, r.Attempts, r.Contradictions, r.Backtracks,
                r.AdjacencyViolations, r.Regions, r.LargestRegionFraction, r.TileProportions, r.Error];
            text.AppendLine(string.Join(",", row.Select(Escape)));
        }
        return text.ToString();
    }
    private static string Escape(object? value)
    {
        string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        if (value is string && text.Length > 0 && "=+-@".Contains(text[0])) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}

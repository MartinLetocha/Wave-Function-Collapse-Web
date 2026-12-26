using System.Buffers.Binary;
using System.Security.Cryptography;
using WaveFunctionCollapseWeb.Models;
using Domains = System.Collections.Generic.Dictionary<(int X, int Y), System.Collections.Generic.HashSet<System.Guid>>;

namespace WaveFunctionCollapseWeb.Algorithm;

/// <summary>A cached world with immutable chunks and four-neighbor WFC rules.</summary>
/// <remarks>
/// The same input, seed, and viewport sequence reproduce a world. Exploration order matters
/// because already generated neighbors constrain later chunks. Visited chunks stay in memory
/// until regeneration. Contradictions retry only the new chunk; existing terrain is never rewritten.
/// </remarks>
public sealed class InfiniteMapGenerator
{
    public const string AlgorithmVersion = "2.1.2";
    public const int ChunkSize = 20;
    private const int MaxAttempts = 8;
    private const int MaxSavedDecisions = 32;
    private const int MaxTraceEvents = 6_000;
    private const double EntropyTolerance = 1e-12;
    private static readonly (int X, int Y)[] Directions = [(-1, 0), (1, 0), (0, -1), (0, 1)];
    private readonly Dictionary<Guid, HashSet<Guid>> rules = new();
    private readonly Dictionary<Guid, HashSet<Guid>[]> directionalRules = new();
    private readonly Dictionary<Guid, double> frequencies = new();
    private readonly Dictionary<Guid, Dictionary<Guid, double>> neighborCounts = new();
    private readonly Dictionary<Guid, double> neighborTotals = new();
    private InfiniteMapGenerator? biomeMap;
    private Dictionary<Guid, HashSet<Guid>> biomeMembers = new();
    private readonly GenerationOptions options;
    private readonly Guid[] tileTypes;
    private readonly string seed;
    private readonly Dictionary<(int X, int Y), Guid> tiles = new();
    private readonly HashSet<(int X, int Y)> chunks = new();
    private readonly HashSet<(int X, int Y)> failedChunks = new();

    public IReadOnlyDictionary<(int X, int Y), Guid> Tiles => tiles;
    public int ChunkCount => chunks.Count;

    public RuleTile[] DescribeRules() => tileTypes.Select(id => new RuleTile(id)
    {
        Weight = frequencies[id], AllowedNeighbors = new(rules[id]),
        AllowedNeighborsWeighted = neighborCounts[id].Select(p => (p.Key, (float)p.Value)).ToHashSet(),
        AllowedNeighborsDirectional = directionalRules[id].Select(set => new HashSet<Guid>(set)).ToArray()
    }).ToArray();

    public GenerationStatistics Statistics { get; } = new();
    public List<SolverStep> Trace { get; } = new();
    public bool TraceTruncated { get; private set; }

    private void Record((int X, int Y) p, string kind, HashSet<Guid> domain, string explanation,
        double? entropy = null, int? restorePrefixLength = null)
    {
        if (!options.CaptureTrace) return;
        if (Trace.Count >= MaxTraceEvents)
        {
            TraceTruncated = true;
            return;
        }
        Trace.Add(new(p.X, p.Y, kind, tileTypes.Where(domain.Contains).ToArray(),
            entropy ?? Math.Log(Math.Max(1, domain.Count)), explanation, restorePrefixLength));
    }

    // Propagation replaces reduced domains instead of modifying them. A snapshot
    // can therefore share every unchanged set with the live search.
    private sealed record DecisionFrame(Domains Cells, (int X, int Y) Position,
        List<Guid> Remaining, int HistoryCount, int TraceCount);

    private sealed class ChunkSearch(int backtrackLimit)
    {
        public Domains Cells { get; set; } = new(ChunkSize * ChunkSize);
        public List<TilePlacement> History { get; } = new(ChunkSize * ChunkSize);
        public List<DecisionFrame> Decisions { get; } = [];
        public int BacktracksLeft { get; set; } = backtrackLimit;
    }

    public InfiniteMapGenerator(IReadOnlyDictionary<(int X, int Y), Guid> input, string seed,
        GenerationOptions? options = null, IReadOnlyList<BiomeDefinition>? biomes = null)
    {
        this.seed = seed;
        this.options = options ?? new GenerationOptions();
        // Coordinate order makes a run independent of dictionary insertion order and random tile IDs.
        tileTypes = input.OrderBy(t => t.Key.Y).ThenBy(t => t.Key.X).Select(t => t.Value).Distinct().ToArray();
        foreach (var type in tileTypes)
        {
            rules[type] = new HashSet<Guid>();
            directionalRules[type] = Enumerable.Range(0, 4).Select(_ => new HashSet<Guid>()).ToArray();
            frequencies[type] = 0;
            neighborCounts[type] = new Dictionary<Guid, double>();
            neighborTotals[type] = 0;
        }

        foreach (var (position, type) in input)
        {
            frequencies[type]++;
            foreach (var (neighborPosition, direction) in Neighbors(position))
            {
                if (!input.TryGetValue(neighborPosition, out var neighbor))
                    continue;
                rules[type].Add(neighbor);
                directionalRules[type][direction].Add(neighbor);
                neighborCounts[type][neighbor] = neighborCounts[type].GetValueOrDefault(neighbor) + 1;
                neighborTotals[type]++;
            }
        }
        ConfigureBiomes(biomes);
    }

    public InfiniteMapGenerator(IReadOnlyList<RuleTile> configuredRules, string seed,
        GenerationOptions? options = null, IReadOnlyList<BiomeDefinition>? biomes = null)
    {
        this.seed = seed;
        this.options = options ?? new GenerationOptions();
        tileTypes = configuredRules.Select(r => r.ID).Distinct().ToArray();
        foreach (var rule in configuredRules)
        {
            frequencies[rule.ID] = double.IsFinite(rule.Weight) && rule.Weight > 0 ? rule.Weight : 1;
            var weights = rule.AllowedNeighborsWeighted.Where(p => float.IsFinite(p.Item2) && p.Item2 > 0)
                .GroupBy(p => p.Item1).ToDictionary(g => g.Key, g => g.Sum(p => (double)p.Item2));
            neighborCounts[rule.ID] = weights;
            neighborTotals[rule.ID] = weights.Values.Sum();
            rules[rule.ID] = this.options.Instructions == TileInstructionMode.Weight ? weights.Keys.ToHashSet() : new(rule.AllowedNeighbors);
            directionalRules[rule.ID] = rule.AllowedNeighborsDirectional.Select(d => new HashSet<Guid>(d)).ToArray();
        }
        ConfigureBiomes(biomes);
    }

    private void ConfigureBiomes(IReadOnlyList<BiomeDefinition>? definitions)
    {
        if (definitions == null) return;
        biomeMembers = definitions.ToDictionary(b => b.ID, b => b.Tiles.Intersect(tileTypes).ToHashSet());
        var active = definitions.Where(b => biomeMembers[b.ID].Count > 0).ToArray();
        if (active.Length == 0)
            throw new ArgumentException("Assign the selected tiles to at least one biome on the Rules page.");
        var macroRules = active.Select(b =>
        {
            var rule = new RuleTile(b.ID);
            foreach (var neighbor in active.Where(n => b.AllowedNeighbors.Contains(n.ID) && n.AllowedNeighbors.Contains(b.ID)))
            for (int d = 0; d < 4; d++)
            {
                // A permitted biome border also needs at least one legal tile pair.
                if (biomeMembers[b.ID].Any(a => biomeMembers[neighbor.ID].Any(c => CanTouch(a, c, d))))
                    rule.AllowedNeighborsDirectional[d].Add(neighbor.ID);
            }
            return rule;
        }).ToArray();
        biomeMap = new InfiniteMapGenerator(macroRules, seed + ":biomes",
            new GenerationOptions(TileInstructionMode.Directional, this.options.Collapse));
    }

    public Guid? GetBiomeAt(int x, int y) => biomeMap != null && biomeMap.Tiles.TryGetValue((ChunkCoordinate(x), ChunkCoordinate(y)), out var id) ? id : null;

    public GenerationResult EnsureViewport(int x, int y, int width, int height, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        int lastX = checked(x + (width - 1));
        int lastY = checked(y + (height - 1));
        var additions = new Dictionary<(int, int), Guid>();
        var history = new List<TilePlacement>();
        string? error = null;

        for (int chunkY = ChunkCoordinate(y); chunkY <= ChunkCoordinate(lastY); chunkY++)
        for (int chunkX = ChunkCoordinate(x); chunkX <= ChunkCoordinate(lastX); chunkX++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunk = (chunkX, chunkY);
            if (chunks.Contains(chunk))
                continue;

            if (biomeMap != null)
            {
                var macro = biomeMap.EnsureViewport(chunkX - 1, chunkY - 1, 3, 3, cancellationToken);
                if (macro.Error != null)
                {
                    error ??= "Biome rules cannot extend here. Check biome adjacency and tile borders on the Rules page.";
                    continue;
                }
            }

            GeneratedChunk? generated = null;
            if (!failedChunks.Contains(chunk))
            {
                for (int attempt = 0; attempt < MaxAttempts && generated == null; attempt++)
                {
                    Statistics.Attempts++;
                    if (options.CaptureTrace)
                    {
                        Trace.Clear();
                        TraceTruncated = false;
                    }
                    int decisionsBefore = Statistics.Decisions;
                    var random = new Random(DeriveChunkSeed(seed, chunkX, chunkY, attempt));
                    generated = GenerateChunk(chunkX, chunkY, random, cancellationToken);
                    // A different random stream cannot change initial propagation.
                    if (generated == null && Statistics.Decisions == decisionsBefore)
                    {
                        error ??= $"Cannot extend the map at chunk ({chunkX}, {chunkY}). " +
                                  "The fixed borders or input rules conflict before the first choice. Check the rules or regenerate the surrounding map.";
                        break;
                    }
                }
            }

            if (generated == null)
            {
                if (failedChunks.Add(chunk)) Statistics.FailedChunks++;
                error ??= $"Cannot extend the map at chunk ({chunkX}, {chunkY}) with these neighbor rules. " +
                          "Try a different seed or add more neighboring pairs to the input, then select Regenerate.";
                continue;
            }

            foreach (var (position, type) in generated.Tiles)
            {
                tiles.Add(position, type);
                additions.Add(position, type);
            }
            history.AddRange(generated.History);
            chunks.Add(chunk);
        }

        return new GenerationResult(additions, error, history);
    }

    public static int ChunkCoordinate(int coordinate) => (int)Math.Floor((double)coordinate / ChunkSize);

    private GeneratedChunk? GenerateChunk(int chunkX, int chunkY, Random random, CancellationToken cancellation)
    {
        int limit = options.Recovery == RecoveryStrategy.Backtracking ? Math.Clamp(options.BacktrackLimit, 0, 1000) : 0;
        var search = new ChunkSearch(limit);
        if (!InitializeDomains(search, chunkX, chunkY) || !Propagate(search, search.Cells.Keys, cancellation))
            return null;

        var candidates = new List<(int X, int Y)>();
        while (SelectCell(search.Cells, candidates, random) is { } position)
        {
            cancellation.ThrowIfCancellationRequested();
            Observe(search, position, random);
            if (!Propagate(search, [position], cancellation) && !TryBacktrack(search, random, cancellation))
                return null;
        }

        return new GeneratedChunk(search.Cells.ToDictionary(c => c.Key, c => c.Value.Single()), search.History);
    }

    private bool InitializeDomains(ChunkSearch search, int chunkX, int chunkY)
    {
        // Use long bounds so the outermost chunks stop at the edge of the integer grid.
        long left = (long)chunkX * ChunkSize;
        long top = (long)chunkY * ChunkSize;
        long right = Math.Min((long)int.MaxValue + 1, left + ChunkSize);
        long bottom = Math.Min((long)int.MaxValue + 1, top + ChunkSize);
        for (long y = Math.Max(int.MinValue, top); y < bottom; y++)
        for (long x = Math.Max(int.MinValue, left); x < right; x++)
        {
            var position = ((int)x, (int)y);
            var possibilities = biomeMap == null ? new HashSet<Guid>(tileTypes)
                : new HashSet<Guid>(biomeMembers[biomeMap.Tiles[(chunkX, chunkY)]]);
            foreach (var (neighbor, direction) in Neighbors(position))
            {
                if (tiles.TryGetValue(neighbor, out var fixedType))
                {
                    possibilities.IntersectWith(AllowedNeighbors(fixedType, direction ^ 1));
                    possibilities.RemoveWhere(type => !AllowedNeighbors(type, direction).Contains(fixedType));
                }
                else if (biomeMap != null)
                {
                    var adjacentChunk = (ChunkCoordinate(neighbor.X), ChunkCoordinate(neighbor.Y));
                    if (adjacentChunk == (chunkX, chunkY)) continue;
                    var neighborTypes = biomeMembers[biomeMap.Tiles[adjacentChunk]];
                    possibilities.RemoveWhere(type => !neighborTypes.Any(n => CanTouch(type, n, direction)));
                }
            }

            if (possibilities.Count == 0)
            {
                Statistics.Contradictions++;
                Record(position, "Contradiction", possibilities, "No tile fits the fixed chunk or biome border.");
                return false;
            }
            search.Cells.Add(position, possibilities);
            Record(position, "Initialize", possibilities, "Possible tiles after fixed border and biome constraints.");
            if (possibilities.Count == 1)
                search.History.Add(new(position, possibilities.Single()));
        }
        return true;
    }

    private (int X, int Y)? SelectCell(Domains cells, List<(int X, int Y)> candidates, Random random)
    {
        candidates.Clear();
        double minimum = double.PositiveInfinity;
        foreach (var (position, possibilities) in cells)
        {
            if (possibilities.Count <= 1) continue;
            if (options.Collapse == CollapseStrategy.Sequential) return position;

            if (options.Collapse == CollapseStrategy.Entropy)
            {
                double score = options.Instructions == TileInstructionMode.Weight
                    ? Entropy(ChoiceWeights(position, possibilities, cells)) : possibilities.Count;
                if (score > minimum + EntropyTolerance) continue;
                if (score < minimum - EntropyTolerance)
                {
                    minimum = score;
                    candidates.Clear();
                }
            }
            candidates.Add(position);
        }
        return candidates.Count == 0 ? null : candidates[random.Next(candidates.Count)];
    }

    private void Observe(ChunkSearch search, (int X, int Y) position, Random random)
    {
        var domain = search.Cells[position];
        var choices = tileTypes.Where(domain.Contains).ToArray();
        var weights = options.Instructions == TileInstructionMode.Weight
            ? ChoiceWeights(position, domain, search.Cells) : null;
        var chosen = weights == null ? choices[random.Next(choices.Length)] : ChooseWeighted(choices, weights, random);

        if (search.BacktracksLeft > 0)
        {
            if (search.Decisions.Count == MaxSavedDecisions)
                search.Decisions.RemoveAt(0);
            var remaining = choices.Where(t => t != chosen).ToList();
            search.Decisions.Add(new(new Domains(search.Cells), position, remaining, search.History.Count, Trace.Count));
        }

        if (options.CaptureTrace)
            Record(position, "Observe", domain, "Choose this cell, then select a tile from its remaining domain.",
                weights == null ? Math.Log(choices.Length) : Entropy(weights));
        Collapse(search, position, chosen, "Random tile choice within the hard constraints.");
    }

    private void Collapse(ChunkSearch search, (int X, int Y) position, Guid type, string explanation)
    {
        Statistics.Decisions++;
        search.Cells[position] = [type];
        search.History.Add(new(position, type));
        Record(position, "Collapse", search.Cells[position], explanation);
    }

    private bool TryBacktrack(ChunkSearch search, Random random, CancellationToken cancellation)
    {
        var decisions = search.Decisions;
        while (decisions.Count > 0 && search.BacktracksLeft > 0)
        {
            var decision = decisions[^1];
            if (decision.Remaining.Count == 0)
            {
                decisions.RemoveAt(decisions.Count - 1);
                continue;
            }

            search.BacktracksLeft--;
            Statistics.Backtracks++;
            // Keep the frame in the 32-decision window until we revisit it. Its
            // last alternative can take ownership of the dictionary itself.
            search.Cells = decision.Remaining.Count == 1 ? decision.Cells : new Domains(decision.Cells);
            search.History.RemoveRange(decision.HistoryCount, search.History.Count - decision.HistoryCount);
            Record(decision.Position, "Backtrack", search.Cells[decision.Position],
                "Restore all domains before the previous choice.", restorePrefixLength: decision.TraceCount);

            int index = random.Next(decision.Remaining.Count);
            var next = decision.Remaining[index];
            decision.Remaining.RemoveAt(index);
            Collapse(search, decision.Position, next, "Try an untried alternative after backtracking.");
            if (Propagate(search, [decision.Position], cancellation)) return true;
        }
        return false;
    }

    private bool Propagate(ChunkSearch search, IEnumerable<(int X, int Y)> changed, CancellationToken cancellation)
    {
        var cells = search.Cells;
        var queue = new Queue<(int X, int Y)>(changed);
        var queued = new HashSet<(int X, int Y)>(queue);
        while (queue.TryDequeue(out var position))
        {
            cancellation.ThrowIfCancellationRequested();
            queued.Remove(position);
            foreach (var (neighbor, direction) in Neighbors(position))
            {
                if (!cells.TryGetValue(neighbor, out var previous)) continue;

                var allowed = new HashSet<Guid>();
                foreach (var type in cells[position])
                    allowed.UnionWith(AllowedNeighbors(type, direction));
                allowed.IntersectWith(previous);
                if (allowed.Count == previous.Count) continue;

                cells[neighbor] = allowed;
                Statistics.Propagations++;
                Statistics.RemovedPossibilities += previous.Count - allowed.Count;
                if (options.CaptureTrace)
                    Record(neighbor, allowed.Count == 0 ? "Contradiction" : "Propagate", allowed,
                        $"Remove unsupported tiles because of ({position.X}, {position.Y}).");
                if (allowed.Count == 0)
                {
                    Statistics.Contradictions++;
                    return false;
                }
                if (allowed.Count == 1)
                    search.History.Add(new(neighbor, allowed.Single()));
                if (queued.Add(neighbor))
                    queue.Enqueue(neighbor);
            }
        }
        return true;
    }

    private bool CanTouch(Guid tile, Guid neighbor, int direction) =>
        AllowedNeighbors(tile, direction).Contains(neighbor) && AllowedNeighbors(neighbor, direction ^ 1).Contains(tile);

    private HashSet<Guid> AllowedNeighbors(Guid type, int direction) =>
        options.Instructions == TileInstructionMode.Directional ? directionalRules[type][direction] : rules[type];

    private double[] ChoiceWeights((int X, int Y) position, HashSet<Guid> possibilities, Domains cells)
    {
        var resolvedNeighbors = new List<Guid>();
        foreach (var (neighbor, _) in Neighbors(position))
        {
            if (tiles.TryGetValue(neighbor, out var fixedType))
                resolvedNeighbors.Add(fixedType);
            else if (cells.TryGetValue(neighbor, out var states) && states.Count == 1)
                resolvedNeighbors.Add(states.Single());
        }

        var logWeights = tileTypes.Where(possibilities.Contains).Select(type =>
        {
            // With no fixed neighbors use the sample's tile frequencies. Otherwise
            // combine the observed conditional probabilities for its fixed neighbors.
            double weight = resolvedNeighbors.Count == 0 ? Math.Log(frequencies[type]) : 0;
            foreach (var neighbor in resolvedNeighbors)
                weight += Math.Log(neighborCounts[neighbor].GetValueOrDefault(type)) - Math.Log(neighborTotals[neighbor]);
            return weight;
        }).ToArray();
        double maximum = logWeights.Max();
        return logWeights.Select(w => Math.Exp(w - maximum)).ToArray();
    }

    private static double Entropy(double[] weights)
    {
        double total = weights.Sum();
        return weights.Where(w => w > 0).Sum(w => -(w / total) * Math.Log(w / total));
    }

    private static Guid ChooseWeighted(Guid[] choices, double[] weights, Random random)
    {
        double remaining = random.NextDouble() * weights.Sum();
        for (int i = 0; i < choices.Length; i++)
        {
            remaining -= weights[i];
            if (remaining < 0)
                return choices[i];
        }
        return choices[Array.FindLastIndex(weights, w => w > 0)];
    }

    private static IEnumerable<((int X, int Y) Position, int Direction)> Neighbors((int X, int Y) position)
    {
        for (int i = 0; i < Directions.Length; i++)
        {
            var direction = Directions[i];
            long x = (long)position.X + direction.X;
            long y = (long)position.Y + direction.Y;
            if (x >= int.MinValue && x <= int.MaxValue && y >= int.MinValue && y <= int.MaxValue)
                yield return (((int)x, (int)y), i);
        }
    }

    internal static int DeriveChunkSeed(string worldSeed, int x, int y, int attempt)
    {
        // Random(int) folds s and -s onto the same stream. The former 32-bit FNV
        // coordinate arithmetic produced that alias systematically for mirrored
        // chunks. Hash the whole, unambiguous tuple before reducing its range.
        // Explicit little-endian UTF-16 code units preserve every .NET string,
        // including embedded NULs and unpaired surrogates, across processes/CPUs.
        ReadOnlySpan<byte> tag = "WFC/chunk/v2.1"u8;
        byte[] payload = new byte[checked(tag.Length + 16 + 2 * worldSeed.Length)];
        tag.CopyTo(payload);
        Span<byte> tuple = payload.AsSpan(tag.Length);
        BinaryPrimitives.WriteInt32LittleEndian(tuple, worldSeed.Length);
        BinaryPrimitives.WriteInt32LittleEndian(tuple[4..], x);
        BinaryPrimitives.WriteInt32LittleEndian(tuple[8..], y);
        BinaryPrimitives.WriteInt32LittleEndian(tuple[12..], attempt);
        for (int i = 0; i < worldSeed.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(tuple[(16 + 2 * i)..], worldSeed[i]);
        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(payload, digest);
        // Use 0..Int32.MaxValue-1: no sign aliases and no MaxValue endpoint.
        // This finite seed space still permits accidental collisions; distinct
        // derived seeds are not a proof of independent random streams.
        return (int)(BinaryPrimitives.ReadUInt64LittleEndian(digest) % int.MaxValue);
    }

    private sealed record GeneratedChunk(Dictionary<(int X, int Y), Guid> Tiles, List<TilePlacement> History);
}

public readonly record struct TilePlacement((int X, int Y) Position, Guid TileId);

public sealed record GenerationResult(Dictionary<(int X, int Y), Guid> Tiles, string? Error,
    IReadOnlyList<TilePlacement> History);

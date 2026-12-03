using WaveFunctionCollapseWeb.Models;

namespace WaveFunctionCollapseWeb.Algorithm;

/// <summary>A cached world with immutable chunks and four-neighbor WFC rules.</summary>
/// <remarks>
/// The same input, seed, and viewport sequence reproduce a world. Exploration order matters
/// because already generated neighbors constrain later chunks. Visited chunks stay in memory
/// until regeneration. Contradictions retry only the new chunk; existing terrain is never rewritten.
/// </remarks>
public sealed class InfiniteMapGenerator
{
    public const int ChunkSize = 20;
    private const int MaxAttempts = 8;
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
    private CancellationToken cancellation;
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
    private void Record((int X, int Y) p, string kind, HashSet<Guid> domain, string explanation, double? entropy = null)
    {
        if (!options.CaptureTrace) return;
        if (Trace.Count >= 6000) { TraceTruncated = true; return; }
        Trace.Add(new(p.X, p.Y, kind, tileTypes.Where(domain.Contains).ToArray(), entropy ?? Math.Log(Math.Max(1, domain.Count)), explanation));
    }
    private static Dictionary<(int X, int Y), HashSet<Guid>> CopyCells(Dictionary<(int X, int Y), HashSet<Guid>> cells)
        => cells.ToDictionary(p => p.Key, p => new HashSet<Guid>(p.Value));
    private sealed record DecisionFrame(Dictionary<(int X, int Y), HashSet<Guid>> Cells, (int X, int Y) Position, List<Guid> Remaining, int HistoryCount);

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
                if (biomeMembers[b.ID].Any(a => biomeMembers[neighbor.ID].Any(c => AllowedNeighbors(a, d).Contains(c) && AllowedNeighbors(c, d ^ 1).Contains(a))))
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
        cancellation = cancellationToken; cancellation.ThrowIfCancellationRequested();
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
            cancellation.ThrowIfCancellationRequested();
            var chunk = (chunkX, chunkY);
            if (chunks.Contains(chunk))
                continue;

            if (biomeMap != null)
            {
                var macro = biomeMap.EnsureViewport(chunkX - 1, chunkY - 1, 3, 3, cancellation);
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
                    if (options.CaptureTrace) { Trace.Clear(); TraceTruncated = false; }
                    generated = GenerateChunk(chunkX, chunkY, new Random(ChunkSeed(chunkX, chunkY, attempt)));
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

    private GeneratedChunk? GenerateChunk(int chunkX, int chunkY, Random random)
    {
        var cells = new Dictionary<(int X, int Y), HashSet<Guid>>();
        // Record each singleton when it is first resolved, rather than revealing the
        // final dictionary in row order. Failed attempts discard their local history.
        var history = new List<TilePlacement>();
        // Long bounds also allow chunks that straddle the limit of integer world coordinates.
        long left = (long)chunkX * ChunkSize;
        long top = (long)chunkY * ChunkSize;
        for (long y = Math.Max(int.MinValue, top); y < Math.Min((long)int.MaxValue + 1, top + ChunkSize); y++)
        for (long x = Math.Max(int.MinValue, left); x < Math.Min((long)int.MaxValue + 1, left + ChunkSize); x++)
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
                else if (biomeMap != null && (ChunkCoordinate(neighbor.X), ChunkCoordinate(neighbor.Y)) != (chunkX, chunkY))
                {
                    var neighborTypes = biomeMembers[biomeMap.Tiles[(ChunkCoordinate(neighbor.X), ChunkCoordinate(neighbor.Y))]];
                    possibilities.RemoveWhere(type => !neighborTypes.Any(n => AllowedNeighbors(type, direction).Contains(n) && AllowedNeighbors(n, direction ^ 1).Contains(type)));
                }
            }
            if (possibilities.Count == 0) { Statistics.Contradictions++; Record(position, "Contradiction", possibilities, "No tile fits the fixed chunk or biome border."); return null; }
            cells.Add(position, possibilities);
            Record(position, "Initialize", possibilities, "Possible tiles after fixed border and biome constraints.");
            if (possibilities.Count == 1)
                history.Add(new TilePlacement(position, possibilities.Single()));
        }

        // Propagate every fixed boundary before making any random choice.
        if (!Propagate(cells, cells.Keys, history))
            return null;

        var decisions = new List<DecisionFrame>();
        int backtracks = 0;
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            double minimum = double.PositiveInfinity;
            var candidates = new List<(int X, int Y)>();
            foreach (var (position, possibilities) in cells)
            {
                if (possibilities.Count <= 1)
                    continue;
                if (options.Collapse == CollapseStrategy.Sequential)
                {
                    candidates.Add(position);
                    break;
                }
                double entropy = options.Collapse == CollapseStrategy.Random ? 0
                    : options.Instructions == TileInstructionMode.Weight
                        ? Entropy(ChoiceWeights(position, possibilities, cells)) : possibilities.Count;
                if (entropy > minimum + 1e-12)
                    continue;
                if (entropy < minimum - 1e-12)
                {
                    minimum = entropy;
                    candidates.Clear();
                }
                candidates.Add(position);
            }

            if (candidates.Count == 0)
                return new GeneratedChunk(cells.ToDictionary(c => c.Key, c => c.Value.Single()), history);

            var chosen = options.Collapse == CollapseStrategy.Sequential ? candidates[0] : candidates[random.Next(candidates.Count)];
            var choices = tileTypes.Where(cells[chosen].Contains).ToArray();
            var chosenType = options.Instructions == TileInstructionMode.Weight
                ? ChooseWeighted(choices, ChoiceWeights(chosen, cells[chosen], cells), random)
                : choices[random.Next(choices.Length)];
            if (options.Recovery == RecoveryStrategy.Backtracking)
            {
                if (decisions.Count == 32) decisions.RemoveAt(0);
                decisions.Add(new(CopyCells(cells), chosen, choices.Where(t => t != chosenType).ToList(), history.Count));
            }
            Statistics.Decisions++;
            Record(chosen, "Observe", cells[chosen], "Choose this cell, then select a tile from its remaining domain.", options.Instructions == TileInstructionMode.Weight ? Entropy(ChoiceWeights(chosen, cells[chosen], cells)) : Math.Log(cells[chosen].Count));
            cells[chosen] = new HashSet<Guid> { chosenType };
            Record(chosen, "Collapse", cells[chosen], "Random tile choice within the hard constraints.");
            history.Add(new TilePlacement(chosen, chosenType));
            if (!Propagate(cells, [chosen], history))
            {
                bool recovered = false;
                while (decisions.Count > 0 && backtracks < Math.Clamp(options.BacktrackLimit, 0, 1000))
                {
                    var decision = decisions[^1];
                    if (decision.Remaining.Count == 0) { decisions.RemoveAt(decisions.Count - 1); continue; }
                    backtracks++; Statistics.Backtracks++;
                    cells = CopyCells(decision.Cells);
                    history.RemoveRange(decision.HistoryCount, history.Count - decision.HistoryCount);
                    foreach (var cell in cells) Record(cell.Key, "Backtrack", cell.Value, "Restore domains before the previous choice.");
                    int nextIndex = random.Next(decision.Remaining.Count);
                    var next = decision.Remaining[nextIndex]; decision.Remaining.RemoveAt(nextIndex);
                    cells[decision.Position] = new() { next };
                    Statistics.Decisions++;
                    history.Add(new(decision.Position, next));
                    Record(decision.Position, "Collapse", cells[decision.Position], "Try an untried alternative after backtracking.");
                    if (Propagate(cells, [decision.Position], history)) { recovered = true; break; }
                }
                if (!recovered) return null;
            }
        }
    }

    private bool Propagate(Dictionary<(int X, int Y), HashSet<Guid>> cells,
        IEnumerable<(int X, int Y)> changed, List<TilePlacement> history)
    {
        var queue = new Queue<(int X, int Y)>(changed);
        var queued = new HashSet<(int X, int Y)>(queue);
        while (queue.TryDequeue(out var position))
        {
            cancellation.ThrowIfCancellationRequested();
            queued.Remove(position);
            foreach (var (neighbor, direction) in Neighbors(position))
            {
                if (!cells.TryGetValue(neighbor, out var possibilities))
                    continue;
                var allowed = new HashSet<Guid>();
                foreach (var type in cells[position])
                    allowed.UnionWith(AllowedNeighbors(type, direction));
                int previousCount = possibilities.Count;
                possibilities.IntersectWith(allowed);
                if (possibilities.Count < previousCount)
                {
                    Statistics.Propagations++; Statistics.RemovedPossibilities += previousCount - possibilities.Count;
                    Record(neighbor, possibilities.Count == 0 ? "Contradiction" : "Propagate", possibilities, $"Remove unsupported tiles because of ({position.X}, {position.Y}).");
                }
                if (possibilities.Count == 0) { Statistics.Contradictions++; return false; }
                if (previousCount > 1 && possibilities.Count == 1)
                    history.Add(new TilePlacement(neighbor, possibilities.Single()));
                if (possibilities.Count < previousCount && queued.Add(neighbor))
                    queue.Enqueue(neighbor);
            }
        }
        return true;
    }

    private HashSet<Guid> AllowedNeighbors(Guid type, int direction) =>
        options.Instructions == TileInstructionMode.Directional ? directionalRules[type][direction] : rules[type];

    private double[] ChoiceWeights((int X, int Y) position, HashSet<Guid> possibilities,
        Dictionary<(int X, int Y), HashSet<Guid>> cells)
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

    private int ChunkSeed(int x, int y, int attempt)
    {
        // Stable FNV-1a instead of string.GetHashCode(), which changes between processes.
        unchecked
        {
            uint hash = 2166136261;
            foreach (char character in seed)
                hash = (hash ^ character) * 16777619;
            hash = (hash ^ (uint)x) * 16777619;
            hash = (hash ^ (uint)y) * 16777619;
            return (int)((hash ^ (uint)attempt) * 16777619);
        }
    }

    private sealed record GeneratedChunk(Dictionary<(int X, int Y), Guid> Tiles, List<TilePlacement> History);
}

public readonly record struct TilePlacement((int X, int Y) Position, Guid TileId);

public sealed record GenerationResult(Dictionary<(int X, int Y), Guid> Tiles, string? Error,
    IReadOnlyList<TilePlacement> History);

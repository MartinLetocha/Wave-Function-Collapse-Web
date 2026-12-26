namespace WaveFunctionCollapseWeb.Algorithm;

public sealed class GenerationStatistics
{
    public int Attempts { get; set; }
    public int Contradictions { get; set; }
    public int Backtracks { get; set; }
    public int Decisions { get; set; }
    public int Propagations { get; set; }
    public int RemovedPossibilities { get; set; }
    public int FailedChunks { get; set; }
}

public sealed record SolverStep(int X, int Y, string Kind, Guid[] Possibilities, double Entropy,
    string Explanation, int? RestorePrefixLength = null)
{
    // Walk backward to the most recent event per cell. A rollback jumps over
    // the whole rejected branch, including any nested rollbacks.
    public static Dictionary<(int, int), SolverStep> DomainsAt(IReadOnlyList<SolverStep> trace, int index)
    {
        var cells = new Dictionary<(int, int), SolverStep>();
        while (index >= 0)
        {
            var step = trace[index];
            cells.TryAdd((step.X, step.Y), step);
            index = (step.RestorePrefixLength ?? index) - 1;
        }
        return cells;
    }
}

public sealed record ViewportRequest(int X, int Y, int Width, int Height)
{
    public const int MaxSize = 128;
    public const int MaxOffset = 999_999;

    public bool IsValid() =>
        Width is >= 1 and <= MaxSize && Height is >= 1 and <= MaxSize &&
        X is >= -MaxOffset and <= MaxOffset && Y is >= -MaxOffset and <= MaxOffset;

    internal IEnumerable<(int X, int Y)> CoveredChunks()
    {
        int right = InfiniteMapGenerator.ChunkCoordinate(X + Width - 1);
        int bottom = InfiniteMapGenerator.ChunkCoordinate(Y + Height - 1);
        for (int y = InfiniteMapGenerator.ChunkCoordinate(Y); y <= bottom; y++)
        for (int x = InfiniteMapGenerator.ChunkCoordinate(X); x <= right; x++)
            yield return (x, y);
    }
}

public sealed record MapCell(int X, int Y, Guid Tile);
public sealed record WorldRecipe(string Seed, GenerationOptions Options, MapCell[]? Input,
    Models.RuleTile[]? Rules, Models.BiomeDefinition[]? Biomes);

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

public sealed record SolverStep(int X, int Y, string Kind, Guid[] Possibilities, double Entropy, string Explanation);
public sealed record ViewportRequest(int X, int Y, int Width, int Height);
public sealed record MapCell(int X, int Y, Guid Tile);
public sealed record WorldRecipe(string Seed, GenerationOptions Options, MapCell[]? Input,
    Models.RuleTile[]? Rules, Models.BiomeDefinition[]? Biomes);

namespace WaveFunctionCollapseWeb.Algorithm;

public partial class WFCCore
{
    public const string AlgorithmVersion = InfiniteMapGenerator.AlgorithmVersion;
    public RecoveryStrategy Recovery { get; set; } = RecoveryStrategy.Restart;
    public int BacktrackLimit { get; set; } = 100;
    public bool CaptureTrace { get; set; }
    public WorldRecipe? Recipe { get; private set; }
    private ExplorationRoute exploration = new();
    public IReadOnlyList<ViewportRequest> Route => exploration.Requests;
    public GenerationStatistics? Statistics => map?.Statistics;
    public IReadOnlyList<SolverStep> Trace { get; private set; } = Array.Empty<SolverStep>();
    public bool TraceTruncated { get; private set; }

    public async Task ResetAsync(CancellationToken cancellation = default)
    {
        await GenerationLock.WaitAsync(cancellation);
        try
        {
            cancellation.ThrowIfCancellationRequested();
            ResetWorld();
        }
        finally { GenerationLock.Release(); }
    }

    public async Task RestoreWorldAsync(WorldRecipe? recipe, IReadOnlyList<ViewportRequest> route,
        int slider, double? progress = null, CancellationToken cancellation = default)
    {
        await GenerationLock.WaitAsync(cancellation);
        try
        {
            if (recipe == null && route.Count != 0)
                throw new ArgumentException("An exploration route requires a world recipe.");
            var restored = recipe == null ? null : CreateMap(recipe);
            ResetWorld();
            Recipe = recipe;
            map = restored;
            foreach (var view in route)
                await GenerateViewportAsync(view, cancellation);
            DataManager.RestorePlayback(slider, progress);
        }
        finally { GenerationLock.Release(); }
    }

    internal void AdoptWorld(WFCCore staged)
    {
        map = staged.map;
        Recipe = staged.Recipe;
        exploration = staged.exploration;
        GenerationError = staged.GenerationError;
        Trace = staged.Trace;
        TraceTruncated = staged.TraceTruncated;
        // The property setter would seek to the end of the restored timeline.
        maxGenerationSpeed = staged.MaxGenerationSpeed;
        GenerationSpeed = staged.GenerationSpeed;
        UseInput = staged.UseInput;
        Biomes = staged.Biomes;
        Seed = staged.Seed;
        Collapse = staged.Collapse;
        Instructions = staged.Instructions;
        Recovery = staged.Recovery;
        BacktrackLimit = staged.BacktrackLimit;
        CaptureTrace = staged.CaptureTrace;
    }
}

// Failed chunks are part of the recipe too. Counting published tiles underestimates
// the cost of replaying projects that contain many contradictions.
internal sealed class ExplorationRoute
{
    public const int MaxRequests = 1_000;
    private const int MaxChunks = 600;
    private readonly HashSet<(int X, int Y)> chunks = [];
    private readonly List<ViewportRequest> requests = [];
    public IReadOnlyList<ViewportRequest> Requests => requests;

    public string? Record(ViewportRequest request)
    {
        if (request == null || !request.IsValid())
            return "Viewport dimensions or coordinates are out of bounds.";
        if (requests.Count > 0 && requests[^1] == request)
            return null;
        if (requests.Count >= MaxRequests)
            return "The map has reached the 1,000-request limit. Save the project before regenerating.";

        var newChunks = request.CoveredChunks().Where(chunk => !chunks.Contains(chunk)).ToArray();
        if (chunks.Count + newChunks.Length > MaxChunks)
            return "The map would exceed 600 chunks. Save the project before regenerating.";

        chunks.UnionWith(newChunks);
        requests.Add(request);
        return null;
    }
}

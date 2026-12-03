namespace WaveFunctionCollapseWeb.Algorithm;

public partial class WFCCore
{
    public const string AlgorithmVersion = "2.0";
    public RecoveryStrategy Recovery { get; set; } = RecoveryStrategy.Restart;
    public int BacktrackLimit { get; set; } = 100;
    public bool CaptureTrace { get; set; }
    public WorldRecipe? Recipe { get; private set; }
    public List<ViewportRequest> Route { get; private set; } = new();
    public GenerationStatistics? Statistics => map?.Statistics;
    public IReadOnlyList<SolverStep> Trace { get; private set; } = Array.Empty<SolverStep>();
    public bool TraceTruncated { get; private set; }

    public async Task ResetAsync()
    {
        await GenerationLock.WaitAsync();
        try { ResetWorld(); }
        finally { GenerationLock.Release(); }
    }

    public async Task RestoreWorldAsync(WorldRecipe? recipe, IReadOnlyList<ViewportRequest> route, int slider)
    {
        await GenerationLock.WaitAsync();
        try
        {
            ResetWorld();
            Recipe = recipe;
            if (recipe != null)
            {
                map = recipe.Input != null
                    ? new InfiniteMapGenerator(recipe.Input.ToDictionary(c => (c.X, c.Y), c => c.Tile), recipe.Seed, recipe.Options, recipe.Biomes)
                    : new InfiniteMapGenerator(recipe.Rules ?? [], recipe.Seed, recipe.Options, recipe.Biomes);
                foreach (var view in route)
                    await GenerateViewportAsync(view.X, view.Y, view.Width, view.Height);
            }
            DataManager.SetOutputTimeValue(slider);
        }
        finally { GenerationLock.Release(); }
    }

    internal void AdoptWorld(WFCCore staged)
    {
        map = staged.map;
        Recipe = staged.Recipe;
        Route = new(staged.Route);
        GenerationError = staged.GenerationError;
        Trace = staged.Trace;
        TraceTruncated = staged.TraceTruncated;
        Recovery = staged.Recovery;
        BacktrackLimit = staged.BacktrackLimit;
        CaptureTrace = staged.CaptureTrace;
    }
}

using System.Diagnostics;
using WaveFunctionCollapseWeb.Data;

namespace WaveFunctionCollapseWeb.Algorithm;

public partial class WFCCore : IDisposable
{
    private readonly DataManager DataManager;
    public WFCCore(DataManager data) => DataManager = data;
    public void Dispose() => StopPlayback();

    public string Seed = "00000000";
    private bool maxGenerationSpeed = true;
    public bool MaxGenerationSpeed
    {
        get => maxGenerationSpeed;
        set
        {
            maxGenerationSpeed = value;
            if (value)
            {
                StopPlayback();
                DataManager.SetOutputTimeValue(100);
            }
        }
    }
    public int GenerationSpeed = 10;
    public bool UseInput = true;
    public bool Biomes;
    public string Instructions = "Tile by tile";
    public string Collapse = "Entropy";

    private readonly SemaphoreSlim GenerationLock = new(1, 1);
    private InfiniteMapGenerator? map;
    private CancellationTokenSource? playbackCancellation;
    private readonly object PlaybackLock = new();

    public string? GenerationError { get; private set; }
    public bool HasGeneratedMap => map != null;

    public async Task GenerateAsync()
    {
        await GenerationLock.WaitAsync();
        try
        {
            ResetWorld();
            Recipe = CaptureRecipe();
            map = CreateMap(Recipe);
            if (!MaxGenerationSpeed)
                DataManager.BeginPlayback();

            await GenerateViewportAsync(new(DataManager.offsetXOutput, DataManager.offsetYOutput,
                Math.Max(1, DataManager.widthOutput), Math.Max(1, DataManager.heightOutput)));

            if (DataManager.GenerationStepCount == 0)
                DataManager.SetOutputTimeValue(100);
            else if (DataManager.IsPlaybackRunning)
            {
                lock (PlaybackLock)
                {
                    playbackCancellation = new CancellationTokenSource();
                    _ = PlayAsync(playbackCancellation.Token);
                }
            }
        }
        catch (ArgumentException ex)
        {
            ResetWorld();
            GenerationError = ex.Message;
            DataManager.NotifyWorldChanged();
        }
        finally
        {
            GenerationLock.Release();
        }
    }

    private WorldRecipe CaptureRecipe()
    {
        var mode = Instructions switch
        {
            "Directional" => TileInstructionMode.Directional,
            "Weight" => TileInstructionMode.Weight,
            _ => TileInstructionMode.TileByTile
        };
        var strategy = Collapse switch
        {
            "Random" => CollapseStrategy.Random,
            "Sequential" => CollapseStrategy.Sequential,
            _ => CollapseStrategy.Entropy
        };
        var options = new GenerationOptions(mode, strategy, Recovery, BacktrackLimit, CaptureTrace);

        if (UseInput)
        {
            // Freeze the drawing once per world, before generation moves to a worker thread.
            var sample = DataManager.InputTiles.Select(p => new MapCell(p.Key.X, p.Key.Y, p.Value)).ToArray();
            if (sample.Length == 0)
                throw new ArgumentException("Paint neighboring tiles in the input map, then select Regenerate.");

            var regions = Biomes ? DataManager.Rules.BiomesForSample(sample.Select(c => c.Tile)) : null;
            return new(Seed, options, sample, null, regions);
        }

        var biomes = Biomes ? DataManager.Rules.SnapshotBiomes() : null;
        var types = biomes == null ? DataManager.tilePalette : biomes.SelectMany(b => b.Tiles);
        var rules = DataManager.Rules.SnapshotTiles(types.Where(id => DataManager.TryGetTileFromDb(id, out _)));
        return new(Seed, options, null, rules, biomes);
    }

    private static InfiniteMapGenerator CreateMap(WorldRecipe recipe) =>
        recipe.Input is { } sample
            ? new InfiniteMapGenerator(sample.ToDictionary(c => (c.X, c.Y), c => c.Tile),
                recipe.Seed, recipe.Options, recipe.Biomes)
            : new InfiniteMapGenerator(recipe.Rules ?? [], recipe.Seed, recipe.Options, recipe.Biomes);

    // Called while GenerationLock is held, so every reset clears the same state.
    private void ResetWorld()
    {
        StopPlayback();
        map = null;
        Recipe = null;
        exploration = new ExplorationRoute();
        Trace = Array.Empty<SolverStep>();
        TraceTruncated = false;
        GenerationError = null;
        DataManager.RecordPlacements([], reset: true);
    }

    private void StopPlayback()
    {
        lock (PlaybackLock)
        {
            playbackCancellation?.Cancel();
            playbackCancellation?.Dispose();
            playbackCancellation = null;
        }
    }

    private async Task PlayAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        var clock = Stopwatch.StartNew();
        var previous = clock.Elapsed;
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                var now = clock.Elapsed;
                lock (PlaybackLock)
                {
                    if (cancellationToken.IsCancellationRequested || !DataManager.AdvancePlayback(now - previous, GenerationSpeed))
                        return;
                }
                previous = now;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    public async Task CheckOutputChangeAsync(int x, int y, int width, int height)
    {
        await GenerationLock.WaitAsync();
        try
        {
            // Generate only missing chunks intersecting the visible rectangle.
            // Replay filters the published result; exploration still completes
            // new chunks immediately at every slider position.
            if (map != null)
                await GenerateViewportAsync(new(x, y, width, height));
        }
        finally
        {
            GenerationLock.Release();
        }
    }

    private async Task GenerateViewportAsync(ViewportRequest view, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (exploration.Record(view) is { } error)
        {
            GenerationError = error;
            DataManager.NotifyWorldChanged();
            return;
        }

        var currentMap = map!;
        var result = await Task.Run(() =>
            currentMap.EnsureViewport(view.X, view.Y, view.Width, view.Height, cancellation), cancellation);
        Trace = currentMap.Trace.ToArray();
        TraceTruncated = currentMap.TraceTruncated;
        GenerationError = result.Error;
        DataManager.RecordPlacements(result.History);
    }
}

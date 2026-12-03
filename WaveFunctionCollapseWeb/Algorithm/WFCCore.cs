using WaveFunctionCollapseWeb.Data;
using System.Diagnostics;

namespace WaveFunctionCollapseWeb.Algorithm;

public partial class WFCCore : IDisposable
{
    private readonly DataManager DataManager;
    public WFCCore(DataManager data) { DataManager = data; }
    public void Dispose() { StopPlayback(); }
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
    public bool Biomes = false;
    public string Instructions = "Tile by tile";
    public string Collapse = "Entropy";
    public int OutputTimeValue
    {
        get => DataManager.OutputTimeValue;
        set => DataManager.SetOutputTimeValue(value);
    }

    private readonly object InputLock = new();
    private readonly SemaphoreSlim GenerationLock = new(1, 1);
    private Dictionary<(int, int), Guid> InputTiles = new();
    private InfiniteMapGenerator? map;
    private CancellationTokenSource? playbackCancellation;
    private readonly object PlaybackLock = new();

    public string? GenerationError { get; private set; }
    public bool HasGeneratedMap => map != null;

    public void ChangeInputTiles(Dictionary<(int, int), Guid> input)
    {
        // Painting must not change the rules of an already generated world.
        lock (InputLock)
            InputTiles = new(input);
    }

    public async Task GenerateAsync()
    {
        await GenerationLock.WaitAsync();
        try
        {
            ResetWorld();
            Dictionary<(int, int), Guid> input;
            lock (InputLock)
                input = new(InputTiles);

            if (!MaxGenerationSpeed)
                DataManager.BeginPlayback();

            if (UseInput && input.Count == 0)
                GenerationError = "Paint neighboring tiles in the input map, then select Regenerate.";
            else
            {
                var instructionMode = Instructions switch
                {
                    "Directional" => TileInstructionMode.Directional,
                    "Weight" => TileInstructionMode.Weight,
                    _ => TileInstructionMode.TileByTile
                };
                var collapseStrategy = Collapse switch
                {
                    "Random" => CollapseStrategy.Random,
                    "Sequential" => CollapseStrategy.Sequential,
                    _ => CollapseStrategy.Entropy
                };
                var options = new GenerationOptions(instructionMode, collapseStrategy, Recovery, BacktrackLimit, CaptureTrace);
                if (UseInput)
                {
                    var biomes = Biomes ? DataManager.Rules.BiomesForSample(input.Values) : null;
                    Recipe = new(Seed, options, input.Select(c => new MapCell(c.Key.Item1, c.Key.Item2, c.Value)).ToArray(), null, biomes);
                    map = new InfiniteMapGenerator(input, Seed, options, biomes);
                }
                else
                {
                    var biomes = Biomes ? DataManager.Rules.SnapshotBiomes() : null;
                    var types = biomes == null ? DataManager.tilePalette.Distinct()
                        : biomes.SelectMany(b => b.Tiles).Distinct();
                    var rules = DataManager.Rules.SnapshotTiles(types.Where(id => DataManager.TryGetTileFromDb(id, out _)));
                    Recipe = new(Seed, options, null, rules, biomes);
                    map = new InfiniteMapGenerator(rules, Seed, options, biomes);
                }
                await GenerateViewportAsync(DataManager.offsetXOutput, DataManager.offsetYOutput,
                    Math.Max(1, DataManager.widthOutput), Math.Max(1, DataManager.heightOutput));
                if (DataManager.GenerationStepCount == 0)
                    DataManager.SetOutputTimeValue(100);
                if (DataManager.IsPlaybackRunning)
                {
                    lock (PlaybackLock)
                    {
                        playbackCancellation = new CancellationTokenSource();
                        _ = PlayAsync(playbackCancellation.Token);
                    }
                }
                return;
            }

            DataManager.SetOutputTimeValue(100);
        }
        catch (ArgumentException ex)
        {
            ResetWorld();
            GenerationError = ex.Message;
            DataManager.SetOutputTimeValue(100);
        }
        finally
        {
            GenerationLock.Release();
        }
    }

    // Called while GenerationLock is held, so every reset clears the same state.
    private void ResetWorld()
    {
        StopPlayback();
        map = null;
        Recipe = null;
        Route.Clear();
        Trace = Array.Empty<SolverStep>();
        TraceTruncated = false;
        GenerationError = null;
        DataManager.UpdateOutputTiles(new Dictionary<(int, int), Guid>(), reset: true);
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
                await GenerateViewportAsync(x, y, width, height);
        }
        finally
        {
            GenerationLock.Release();
        }
    }

    private async Task GenerateViewportAsync(int x, int y, int width, int height)
    {
        if (width is < 1 or > 128 || height is < 1 or > 128 || Math.Abs((long)x) >= 1_000_000 || Math.Abs((long)y) >= 1_000_000 || DataManager.GetTileCount() > 200_000 || Route.Count >= 1000)
        { GenerationError = "This session reached its map budget. Save the project and regenerate a smaller region."; DataManager.NotifyOutputChanged(); return; }
        var currentMap = map!;
        var request = new ViewportRequest(x, y, width, height);
        if (Route.Count == 0 || Route[^1] != request) Route.Add(request);
        var result = await Task.Run(() => currentMap.EnsureViewport(x, y, width, height));
        Trace = currentMap.Trace.ToArray(); TraceTruncated = currentMap.TraceTruncated;
        GenerationError = result.Error;
        // Publish complete chunks together, never partially collapsed cells.
        DataManager.UpdateOutputTiles(result.Tiles, history: result.History);
    }
}

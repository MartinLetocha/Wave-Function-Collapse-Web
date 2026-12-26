using WaveFunctionCollapseWeb.Algorithm;

namespace WaveFunctionCollapseWeb.Data;

public partial class DataManager
{
    public Dictionary<(int X, int Y), Guid> OutputTiles = new();

    // Each published cell has one placement in its chunk's final history.
    private Dictionary<(int, int), double> placedAt = new();
    private int outputTimeValue = 100;
    private double playbackProgress = 1;
    private bool playbackRunning;

    public int OutputTimeValue { get { lock (_lock) return outputTimeValue; } }
    public bool IsPlaybackRunning { get { lock (_lock) return playbackRunning; } }
    public int GenerationStepCount { get { lock (_lock) return placedAt.Count; } }
    public int GetTileCount() { lock (_lock) return OutputTiles.Count; }
    public int VisibleGenerationStepCount { get { lock (_lock) return placedAt.Values.Count(IsVisible); } }

    public void RecordPlacements(IReadOnlyList<TilePlacement> history, bool reset = false)
    {
        lock (_lock)
        {
            if (reset)
            {
                OutputTiles.Clear();
                placedAt.Clear();
                outputTimeValue = 100;
                playbackProgress = 1;
                playbackRunning = false;
                settings[Setting.Replay] = 100;
            }

            // Give each chunk its own timeline so that exploring a new chunk
            // leaves earlier chunks at the same replay position.
            foreach (var chunk in history.GroupBy(p => (InfiniteMapGenerator.ChunkCoordinate(p.Position.X),
                                                        InfiniteMapGenerator.ChunkCoordinate(p.Position.Y))))
            {
                int step = 0;
                int count = chunk.Count();
                foreach (var placement in chunk)
                {
                    OutputTiles.Add(placement.Position, placement.TileId);
                    step++;
                    placedAt.Add(placement.Position, (double)step / count);
                }
            }
        }
        NotifyWorldChanged();
    }

    public void SetOutputTimeValue(int value) => RestorePlayback(value, null);

    internal void RestorePlayback(int value, double? progress)
    {
        lock (_lock)
        {
            outputTimeValue = Math.Clamp(value, 1, 100);
            playbackProgress = progress ?? (outputTimeValue - 1) / 99.0;
            playbackRunning = false;
            settings[Setting.Replay] = outputTimeValue;
        }
        OnDisplayChange?.Invoke();
    }

    public void BeginPlayback()
    {
        lock (_lock)
        {
            playbackProgress = 0;
            outputTimeValue = 1;
            settings[Setting.Replay] = 1;
            playbackRunning = true;
        }
        OnDisplayChange?.Invoke();
    }

    public bool AdvancePlayback(TimeSpan elapsed, int tilesPerSecond)
    {
        bool running;
        lock (_lock)
        {
            if (!playbackRunning) return false;
            int total = OutputTiles.Count;
            if (total == 0)
                return playbackRunning = false;
            double steps = Math.Max(0, elapsed.TotalSeconds) * Math.Clamp(tilesPerSecond, 1, 400);
            playbackProgress = Math.Min(1, playbackProgress + steps / total);
            outputTimeValue = SliderPosition(playbackProgress);
            settings[Setting.Replay] = outputTimeValue;
            running = playbackRunning = playbackProgress < 1;
        }
        OnDisplayChange?.Invoke();
        return running;
    }

    // Repeated timer advances can land just below a placement's exact fraction.
    private bool IsVisible(double time) => time <= playbackProgress + 1e-12;

    public Dictionary<(int, int), Guid> GetOutputViewport(int x, int y, int width, int height)
    {
        var visible = new Dictionary<(int, int), Guid>();
        lock (_lock)
        {
            for (int row = 0; row < height; row++)
            for (int column = 0; column < width; column++)
            {
                var position = (checked(x + column), checked(y + row));
                if (OutputTiles.TryGetValue(position, out var id) && IsVisible(placedAt[position]))
                    visible[position] = id;
            }
        }
        return visible;
    }

    // The solver trace changes when a chunk is generated, never on a playback tick.
    internal void NotifyWorldChanged()
    {
        OnWorldChange?.Invoke();
        OnDisplayChange?.Invoke();
    }

    internal static int SliderPosition(double progress) => progress >= 1 ? 100 : 1 + (int)(progress * 99);
}

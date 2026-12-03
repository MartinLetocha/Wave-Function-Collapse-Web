using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using WaveFunctionCollapseWeb.Algorithm;
using WaveFunctionCollapseWeb.Models;

namespace WaveFunctionCollapseWeb.Data;

public partial class DataManager : IDisposable
{
    public RuleConfiguration Rules { get; } = new();
    public WFCCore Generator { get; }
    public DataManager() { Generator = new WFCCore(this); }
    //meta
    private readonly object _lock = new();
    private bool once = false;
    private readonly Dictionary<string, Guid> templateTileIds = new();
    private string activeTemplate = "None";
    private InputSnapshot? manualInput;
    private sealed record InputSnapshot(Dictionary<(int, int), Guid> Tiles, int Width, int Height, int X, int Y, Guid[] Palette, Guid Brush);
    //persistent
    public Guid selectedTileOverview = Guid.Empty;
    public Guid[] tilePalette = [Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty];
    public Tile paintingTile = new();
    public Dictionary<(int, int), Guid> tiles = new();
    private readonly Dictionary<(int, int), ChunkHistory> generationHistories = new();
    private readonly Dictionary<(int, int), Guid> playbackTiles = new();
    private int outputTimeValue = 100;
    private double playbackProgress = 1;
    private bool playbackRunning;

    private readonly record struct GenerationChange((int, int) Position, Guid? Before, Guid After);
    private sealed class ChunkHistory
    {
        public List<GenerationChange> Steps { get; } = new();
        public int PlaybackStep { get; set; }
    }

    public int OutputTimeValue { get { lock (_lock) return outputTimeValue; } }
    public bool IsPlaybackRunning { get { lock (_lock) return playbackRunning; } }
    public int GenerationStepCount { get { lock (_lock) return generationHistories.Values.Sum(h => h.Steps.Count); } }
    public int VisibleGenerationStepCount { get { lock (_lock) return generationHistories.Values.Sum(h => h.PlaybackStep); } }
    public Dictionary<Guid, Tile> tileDatabase = new();
    //input tileMap
    public int width = 8;
    public int height = 8;
    public int offsetX = 0;
    public int offsetY = 0;
    public Dictionary<(int, int), Guid> viewTiles = new();
    //output tileMap
    public int widthOutput = 12;
    public int heightOutput = 12;
    public int offsetXOutput = 0;
    public int offsetYOutput = 0;
    //options
    public delegate void SettingChanged<T>(int id, T value);
    public Dictionary<int, object> settings = new();
    public event SettingChanged<int>? OnSettingChangeInt;
    public event SettingChanged<string>? OnSettingChangeString;
    public event SettingChanged<bool>? OnSettingChangeBool;
    public event SettingChanged<double>? OnSettingChangeDouble;
    //refresh
    public delegate void Refresh();
    public event Refresh? OnDisplayChange;
    public event Refresh? OnInputChange;

    public void Start(string? webRootPath = null)
    {
        lock (_lock)
        {
            if (once) return;
            string rootpath = webRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            Guid first = AddTileToDatabase(new Tile() { Category = "Basic", Name = "Grass", TextColor = "#fff", Background = "#445", Image = new Image(){Data=File.ReadAllBytes(Path.Combine(rootpath, "pics/grassTile.png")), DataType = "image/png"}});
            AddTileToDatabase(new Tile() { Category = "Basic", Name = "Rock", TextColor = "#fff", Background = "#445", Image = new Image(){Data=File.ReadAllBytes(Path.Combine(rootpath, "pics/rockTile.png")), DataType = "image/png"}});
            AddTileToDatabase(new Tile() { Category = "Basic", Name = "Sand", TextColor = "#fff", Background = "#445", Image = new Image(){Data=File.ReadAllBytes(Path.Combine(rootpath, "pics/sandTile.png")), DataType = "image/png"}});
            AddTileToDatabase(new Tile() { Category = "Basic", Name = "Water", TextColor = "#fff", Background = "#445", Image = new Image(){Data=File.ReadAllBytes(Path.Combine(rootpath, "pics/seaTile.png")), DataType = "image/png"}});
            AddTileToDatabase(new Tile() { Category = "Basic", Name = "Tree", TextColor = "#fff", Background = "#445", Image = new Image(){Data=File.ReadAllBytes(Path.Combine(rootpath, "pics/treeTile.png")), DataType = "image/png"}});
            var tileList = GetTilesFromDbByCategory("Basic");
            for (int i = 0; i < tilePalette.Length; i++)
            {
                tilePalette[i] = tileList[i].ID;
            }
            paintingTile = tileList[0];
            selectedTileOverview = first;
            foreach (var tile in tileList)
                templateTileIds[tile.Name] = tile.ID;
            templateTileIds["Road"] = AddTileToDatabase(new Tile { Name = "Road", Category = "City", Background = "#737782" });
            templateTileIds["Building"] = AddTileToDatabase(new Tile { Name = "Building", Category = "City", Background = "#bd7251", Text = "▦" });
            Rules.InitializeBiomes(templateTileIds);
            AddDefaultSettings();
            once = true;
        }
    }

    private void OnSettingChange<T>(int id, T value)
    {
        switch (id)
        {
            case 2:
                ApplyInputTemplate(value?.ToString() ?? "None");
                break;
            case 3:
                //just if WFC should use input or direct tile instructions (send to WFC)
                Generator.UseInput = Convert.ToBoolean(value);
                break;
            case 4: //biomes (send to WFC)
                Generator.Biomes = Convert.ToBoolean(value);
                break;
            case 5: //instructions (send to WFC) INPUT CAN BE OFF BUT ALL PICKED TILES HAVE TO HAVE INSTRUCTIONS FOR CHOSEN TYPE
                Generator.Instructions = value?.ToString() ?? "Tile by tile";
                break;
            case 6: //collapse, send to WFC
                Generator.Collapse = value?.ToString() ?? "Entropy";
                break;
            case 7: //7 and 8 generation speed, send to WFC
                Generator.MaxGenerationSpeed = Convert.ToBoolean(value);
                break;
            case 8:
                Generator.GenerationSpeed = Convert.ToInt32(value);
                break;
            case 9: //seed, send to WFC
                Generator.Seed = value?.ToString() ?? "";
                break;
            case 10: //output time slider, get WFC snapshot at value
                Generator.OutputTimeValue = Convert.ToInt32(value);
                break;
            default: //shouldn't happen but just in case
                break;
        }
    }

    private void AddDefaultSettings()
    {
        settings.Add(0, 8.0);
        settings.Add(1, 20);
        settings.Add(2, "None");
        settings.Add(3, true);
        settings.Add(4, false);
        settings.Add(5, "Tile by tile");
        settings.Add(6, "Entropy");
        settings.Add(7, true);
        settings.Add(8, 10);
        settings.Add(9, "00000000");
        settings.Add(10, 100);
    }

    private void ApplyInputTemplate(string name)
    {
        if (name == activeTemplate)
            return;
        BeginStroke();
        if (name == "None")
        {
            if (manualInput is { } saved)
            {
                viewTiles = new(saved.Tiles);
                width = saved.Width;
                height = saved.Height;
                offsetX = saved.X;
                offsetY = saved.Y;
                tilePalette = saved.Palette.ToArray();
                paintingTile = GetTileFromDb(saved.Brush);
            }
            manualInput = null;
        }
        else
        {
            if (activeTemplate == "None")
                manualInput = new(new(viewTiles), width, height, offsetX, offsetY, tilePalette.ToArray(), paintingTile.ID);
            var template = InputTemplates.Create(name, templateTileIds);
            viewTiles = template.Tiles;
            width = template.Width;
            height = template.Height;
            offsetX = offsetY = 0;
            tilePalette = viewTiles.Values.Concat(tilePalette).Concat(templateTileIds.Values).Distinct().Take(5).ToArray();
            paintingTile = GetTileFromDb(tilePalette[0]);
        }
        activeTemplate = name;
        Generator.ChangeInputTiles(viewTiles);
        OnInputChange?.Invoke();
    }
    
    public void AddTile((int, int) index, Guid id)
    {
        UpdateOutputTiles(new Dictionary<(int, int), Guid> { [index] = id });
    }

    public void UpdateOutputTiles(IReadOnlyDictionary<(int, int), Guid> additions, bool reset = false,
        IReadOnlyList<TilePlacement>? history = null)
    {
        lock (_lock)
        {
            if (reset)
            {
                tiles.Clear();
                playbackTiles.Clear();
                generationHistories.Clear();
                outputTimeValue = 100;
                playbackProgress = 1;
                playbackRunning = false;
                settings[10] = 100;
            }

            foreach (var placement in history ?? additions.Select(t => new TilePlacement(t.Key, t.Value)).ToArray())
            {
                var chunk = (InfiniteMapGenerator.ChunkCoordinate(placement.Position.X),
                    InfiniteMapGenerator.ChunkCoordinate(placement.Position.Y));
                if (!generationHistories.TryGetValue(chunk, out var chunkHistory))
                    generationHistories[chunk] = chunkHistory = new ChunkHistory();
                Guid? before = tiles.TryGetValue(placement.Position, out var previous) ? previous : null;
                chunkHistory.Steps.Add(new GenerationChange(placement.Position, before, placement.TileId));
                tiles[placement.Position] = placement.TileId;
            }
            MovePlaybackToSelectedTime();
        }
        NotifyOutputChanged();
    }

    public void SetOutputTimeValue(int value)
    {
        lock (_lock)
        {
            outputTimeValue = Math.Clamp(value, 1, 100);
            playbackProgress = (outputTimeValue - 1) / 99.0;
            playbackRunning = false;
            settings[10] = outputTimeValue;
            MovePlaybackToSelectedTime();
        }
        NotifyOutputChanged();
    }

    public void BeginPlayback()
    {
        lock (_lock)
        {
            playbackProgress = 0;
            outputTimeValue = 1;
            settings[10] = 1;
            playbackRunning = true;
            MovePlaybackToSelectedTime();
        }
        NotifyOutputChanged();
    }

    public bool AdvancePlayback(TimeSpan elapsed, int tilesPerSecond)
    {
        bool running;
        lock (_lock)
        {
            if (!playbackRunning) return false;
            int total = generationHistories.Values.Sum(h => h.Steps.Count);
            if (total == 0)
                return playbackRunning = false;
            playbackProgress = Math.Min(1, playbackProgress + Math.Max(0, elapsed.TotalSeconds) * Math.Clamp(tilesPerSecond, 1, 400) / total);
            outputTimeValue = playbackProgress >= 1 ? 100 : 1 + (int)(playbackProgress * 99);
            settings[10] = outputTimeValue;
            MovePlaybackToSelectedTime();
            running = playbackRunning = playbackProgress < 1;
        }
        NotifyOutputChanged();
        return running;
    }

    // Keep the existing slider's 1..100 range: left is before the first placement,
    // right is the complete map. Replay each chunk's actual resolution order at
    // the same percentage, so exploring a new chunk never advances older chunks.
    // Store deltas, not a full map for every step.
    private void MovePlaybackToSelectedTime()
    {
        foreach (var history in generationHistories.Values)
        {
            int target = Math.Min(history.Steps.Count, (int)(history.Steps.Count * playbackProgress + 1e-9));
            while (history.PlaybackStep < target)
            {
                var change = history.Steps[history.PlaybackStep++];
                playbackTiles[change.Position] = change.After;
            }
            while (history.PlaybackStep > target)
            {
                var change = history.Steps[--history.PlaybackStep];
                if (change.Before is Guid previous)
                    playbackTiles[change.Position] = previous;
                else
                    playbackTiles.Remove(change.Position);
            }
        }
    }

    public Dictionary<(int, int), Guid> GetOutputViewport(int x, int y, int width, int height)
    {
        var visible = new Dictionary<(int, int), Guid>();
        lock (_lock)
        {
            for (int row = 0; row < height; row++)
            for (int column = 0; column < width; column++)
            {
                var position = (checked(x + column), checked(y + row));
                if (playbackTiles.TryGetValue(position, out var id))
                    visible[position] = id;
            }
        }
        return visible;
    }

    public void NotifyOutputChanged() => OnDisplayChange?.Invoke();

    public void SetPalette(int number, Guid id)
    {
        tilePalette[number] = id;
    }

    public List<Tile> GetTilesFromDbByCategory(string category)
    {
        List<Tile> tiles = new();
        foreach (Tile tile in tileDatabase.Values)
        {
            if (tile.Category == category)
            {
                tiles.Add(tile);
            }
        }
        return tiles;
    }
    public Tile GetTileFromDb(Guid id)
    {
        lock (_lock)
        {
            return tileDatabase[id];
        }
    }

    public bool TryGetTileFromDb(Guid id, [NotNullWhen(true)] out Tile? tile)
    {
        lock (_lock)
            return tileDatabase.TryGetValue(id, out tile);
    }

    public bool EditTileInDatabase(Guid id, Tile tile)
    {
        lock (_lock)
        {
            if (tileDatabase.ContainsKey(id))
            {
                ValidateTileName(tile.Name, id);
                tile.Name = tile.Name.Trim();
                tileDatabase[id] = tile;
                PublishImage(tile);
                if (paintingTile.ID == id)
                    paintingTile = tile;
            }
            else
            {
                return false;
            }
        }
        return true;
    }
    public Guid AddTileToDatabase(Tile tile, Guid? withId = null)
    {
        lock (_lock)
        {
            ValidateTileName(tile.Name);
            tile.Name = tile.Name.Trim();
            if (tileDatabase.Count >= 128) throw new ArgumentException("A project supports up to 128 tile types.");

            var id = withId == null ? Guid.NewGuid() : withId.Value;
            tile.ID = id;
            tileDatabase.TryAdd(id, tile);
            PublishImage(tile);
            return id;
        }
    }

    public int GetTileCount()
    {
        lock (_lock)
        {
            int count = tiles.Count;
            return count;
        }
    }

    public bool InvokeSettingsChangeEvent<T>(int id, T value)
    {
        // HTML number inputs supply strings. Dispatch by the setting's type,
        // and reject incomplete/invalid edits before publishing any change.
        if (value == null || id is < 0 or > 10)
            return false;
        string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        object normalized;
        if (id == 0)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var sensitivity) ||
                !double.IsFinite(sensitivity) || sensitivity < 0.1 || sensitivity > 100)
                return false;
            normalized = sensitivity;
        }
        else if (id is 1 or 8 or 10)
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ||
                number < 1 || (id == 1 && number > 128) || (id == 8 && number > 400) || (id == 10 && number > 100))
                return false;
            normalized = number;
        }
        else if (id is 3 or 4 or 7)
        {
            if (!bool.TryParse(text, out var enabled))
                return false;
            normalized = enabled;
        }
        else
        {
            if ((id == 2 && !AvailableTemplates.Contains(text)) ||
                (id == 5 && text is not ("Tile by tile" or "Directional" or "Weight")) ||
                (id == 6 && text is not ("Entropy" or "Random" or "Sequential")))
                return false;
            normalized = text;
        }

        if (id == 9 && text.Length > 256) return false;
        settings[id] = normalized;
        OnSettingChange(id, normalized);
        switch (normalized)
        {
            case double number: OnSettingChangeDouble?.Invoke(id, number); break;
            case int number: OnSettingChangeInt?.Invoke(id, number); break;
            case bool enabled: OnSettingChangeBool?.Invoke(id, enabled); break;
            case string textValue: OnSettingChangeString?.Invoke(id, textValue); break;
        }
        return true;
    }
}

using System.Text;
using System.Text.Json;
using WaveFunctionCollapseWeb.Algorithm;

namespace WaveFunctionCollapseWeb.Data;

public partial class DataManager
{
    public const int MaxProjectBytes = 32 * 1024 * 1024;
    public static readonly JsonSerializerOptions ProjectJson = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        MaxDepth = 32,
        AllowDuplicateProperties = false
    };

    public string SaveProject()
    {
        var document = new ProjectDocument
        {
            Tiles = tileDatabase.Values.ToArray(),
            Rules = Rules.CustomTiles(),
            Biomes = Rules.SnapshotBiomes(),
            TemplateTiles = new(templateTileIds),
            Input = SaveInput(CaptureInput()),
            ManualInput = manualInput == null ? null : SaveInput(manualInput),
            OutputViewport = new(offsetXOutput, offsetYOutput, Math.Max(1, widthOutput), Math.Max(1, heightOutput)),
            World = Generator.Recipe,
            Route = Generator.Route.ToArray(),
            Recovery = Generator.Recovery,
            BacktrackLimit = Generator.BacktrackLimit,
            CaptureTrace = Generator.CaptureTrace
        };

        // A timer tick changes both the slider setting and the exact fraction.
        lock (_lock)
        {
            document.Settings = settings.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value));
            document.PlaybackProgress = playbackProgress;
        }

        document.Validate();
        string json = JsonSerializer.Serialize(document, ProjectJson);
        if (Encoding.UTF8.GetByteCount(json) > MaxProjectBytes)
            throw new ArgumentException("The project exceeds 32 MB. Remove unused tile images before saving.");
        return json;
    }

    private static InputDocument SaveInput(InputSnapshot input) => new(
        input.Tiles.Select(p => new MapCell(p.Key.Item1, p.Key.Item2, p.Value)).ToArray(),
        Math.Max(1, input.Width), Math.Max(1, input.Height), input.X, input.Y, input.Palette, input.Brush);

    private static InputSnapshot ReadInput(InputDocument input) => new(
        input.Cells.ToDictionary(c => (c.X, c.Y), c => c.Tile),
        input.Width, input.Height, input.X, input.Y, input.Palette, input.Brush);

    public async Task LoadProjectAsync(string json, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (Encoding.UTF8.GetByteCount(json) > MaxProjectBytes)
            throw new ArgumentException("Project files must be at most 32 MB.");

        ProjectDocument document;
        try
        {
            document = JsonSerializer.Deserialize<ProjectDocument>(json, ProjectJson)
                ?? throw new ArgumentException("Empty project file.");
        }
        catch (JsonException ex)
        {
            throw new ArgumentException("Invalid project JSON or missing required fields.", ex);
        }
        document.Validate();

        // Decoding an image or replaying a recipe can still fail after validation.
        // Leave the current world and its playback timer alone until both succeed.
        using var staged = new DataManager();
        await staged.ReconstructAsync(document, cancellation);
        await Generator.ResetAsync(cancellation);
        AdoptWorkspace(staged);
        OnInputChange?.Invoke();
        NotifyWorldChanged();
    }

    private async Task ReconstructAsync(ProjectDocument document, CancellationToken cancellation)
    {
        foreach (var tile in document.Tiles)
        {
            cancellation.ThrowIfCancellationRequested();
            if (tile.Image.Data is { } bytes)
                tile.Image = TileImages.Validate(bytes);
            AddTileToDatabase(tile, tile.ID);
        }
        foreach (var (name, id) in document.TemplateTiles)
            if (tileDatabase.ContainsKey(id)) templateTileIds[name] = id;
        Rules.Replace(document.Rules, document.Biomes);
        initialized = true;

        // A template may have been edited after it was selected. Loading it again
        // would replace the saved drawing with the original pattern.
        foreach (var (id, value) in document.Settings)
        {
            if (id is Setting.Template or Setting.Replay) continue;
            if (!TrySetSetting(id, value.ToString()))
                throw new ArgumentException($"Invalid setting {id}.");
        }
        activeTemplate = document.Settings.TryGetValue(Setting.Template, out var template)
            ? template.GetString()! : "None";
        settings[Setting.Template] = activeTemplate;
        RestoreInput(ReadInput(document.Input));
        selectedTileOverview = paintingTile.ID;
        manualInput = document.ManualInput == null ? null : ReadInput(document.ManualInput);
        (offsetXOutput, offsetYOutput, widthOutput, heightOutput) = document.OutputViewport;

        Generator.Recovery = document.Recovery;
        Generator.BacktrackLimit = document.BacktrackLimit;
        Generator.CaptureTrace = document.CaptureTrace;
        int slider = document.Settings.TryGetValue(Setting.Replay, out var time) ? time.GetInt32() : 100;
        await Generator.RestoreWorldAsync(document.World, document.Route, slider, document.PlaybackProgress, cancellation);
    }

    private void AdoptWorkspace(DataManager staged)
    {
        imageRegistry?.Clear(WorkspaceId);
        tileDatabase = staged.tileDatabase;
        Rules.Replace(staged.Rules.CustomTiles(), staged.Rules.SnapshotBiomes());
        templateTileIds.Clear();
        foreach (var (name, id) in staged.templateTileIds) templateTileIds[name] = id;
        initialized = true;

        settings = staged.settings;
        InputTiles = staged.InputTiles;
        tilePalette = staged.tilePalette;
        paintingTile = staged.paintingTile;
        selectedTileOverview = staged.selectedTileOverview;
        activeTemplate = staged.activeTemplate;
        manualInput = staged.manualInput;
        (width, height, offsetX, offsetY) = (staged.width, staged.height, staged.offsetX, staged.offsetY);
        (widthOutput, heightOutput) = (staged.widthOutput, staged.heightOutput);
        (offsetXOutput, offsetYOutput) = (staged.offsetXOutput, staged.offsetYOutput);
        undo.Clear();
        pendingStroke = false;
        Eraser = false;

        OutputTiles = staged.OutputTiles;
        placedAt = staged.placedAt;
        outputTimeValue = staged.outputTimeValue;
        playbackProgress = staged.playbackProgress;
        playbackRunning = false;
        Generator.AdoptWorld(staged.Generator);
        foreach (var tile in tileDatabase.Values) PublishImage(tile);
    }
}

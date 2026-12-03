using System.Text.Json;
using WaveFunctionCollapseWeb.Algorithm;
using WaveFunctionCollapseWeb.Models;
namespace WaveFunctionCollapseWeb.Data;

public sealed record InputDocument(MapCell[] Cells, int Width, int Height, int X, int Y, Guid[] Palette, Guid Brush);
public sealed class ProjectDocument
{
    public int Schema { get; set; } = 1;
    public string AlgorithmVersion { get; set; } = WFCCore.AlgorithmVersion;
    public string Runtime { get; set; } = Environment.Version.ToString();
    public Tile[] Tiles { get; set; } = [];
    public RuleTile[] Rules { get; set; } = [];
    public BiomeDefinition[] Biomes { get; set; } = [];
    public Dictionary<string, Guid> TemplateTiles { get; set; } = new();
    public Dictionary<int, JsonElement> Settings { get; set; } = new();
    public InputDocument Input { get; set; } = new([], 8, 8, 0, 0, [], Guid.Empty);
    public InputDocument? ManualInput { get; set; }
    public ViewportRequest OutputViewport { get; set; } = new(0, 0, 12, 12);
    public WorldRecipe? World { get; set; }
    public ViewportRequest[] Route { get; set; } = [];
    public RecoveryStrategy Recovery { get; set; }
    public int BacktrackLimit { get; set; } = 100;
    public bool CaptureTrace { get; set; }
}

public partial class DataManager
{
    public const int MaxProjectBytes = 32 * 1024 * 1024;
    public static readonly JsonSerializerOptions ProjectJson = new() { WriteIndented = true, IncludeFields = true, MaxDepth = 32 };
    private static MapCell[] Cells(Dictionary<(int, int), Guid> map) => map.Select(p => new MapCell(p.Key.Item1, p.Key.Item2, p.Value)).ToArray();
    public string SaveProject()
    {
        var document = new ProjectDocument
        {
            Tiles = tileDatabase.Values.ToArray(), Rules = Rules.CustomTiles(), Biomes = Rules.SnapshotBiomes(),
            TemplateTiles = new(templateTileIds), Settings = settings.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value)),
            Input = new(Cells(viewTiles), Math.Max(1, width), Math.Max(1, height), offsetX, offsetY, tilePalette.ToArray(), paintingTile.ID),
            ManualInput = manualInput == null ? null : new(Cells(manualInput.Tiles), Math.Max(1, manualInput.Width), Math.Max(1, manualInput.Height), manualInput.X, manualInput.Y, manualInput.Palette, manualInput.Brush),
            OutputViewport = new(offsetXOutput, offsetYOutput, Math.Max(1, widthOutput), Math.Max(1, heightOutput)),
            World = Generator.Recipe, Route = Generator.Route.ToArray(), Recovery = Generator.Recovery,
            BacktrackLimit = Generator.BacktrackLimit, CaptureTrace = Generator.CaptureTrace
        };
        ValidateDocument(document);
        string json = JsonSerializer.Serialize(document, ProjectJson);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxProjectBytes) throw new ArgumentException("The project exceeds 32 MB. Remove unused tile images before saving.");
        return json;
    }
    public async Task LoadProjectAsync(string json)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxProjectBytes) throw new ArgumentException("Project files must be at most 32 MB.");
        ProjectDocument document;
        try { document = JsonSerializer.Deserialize<ProjectDocument>(json, ProjectJson) ?? throw new ArgumentException("Empty project file."); }
        catch (JsonException ex) { throw new ArgumentException("The file is not valid project JSON.", ex); }
        ValidateDocument(document);
        // Stage parsing, image decoding, and world reconstruction before touching this workspace.
        using var staged = new DataManager();
        foreach (var tile in document.Tiles)
        {
            if (tile.Image.Data is { Length: > 0 } bytes) tile.Image = TileImages.Validate(bytes);
            staged.AddTileToDatabase(tile, tile.ID);
        }
        foreach (var item in document.TemplateTiles) staged.templateTileIds[item.Key] = item.Value;
        staged.Rules.Replace(document.Rules, document.Biomes);
        staged.AddDefaultSettings(); staged.once = true;
        foreach (var item in document.Settings.Where(p => p.Key != 2 && p.Key != 10))
            if (!staged.InvokeSettingsChangeEvent(item.Key, item.Value.ToString())) throw new ArgumentException($"Invalid setting {item.Key}.");
        var input = document.Input;
        staged.viewTiles = input.Cells.ToDictionary(c => (c.X, c.Y), c => c.Tile);
        staged.width = input.Width; staged.height = input.Height; staged.offsetX = input.X; staged.offsetY = input.Y;
        staged.tilePalette = input.Palette; staged.paintingTile = staged.GetTileFromDb(input.Brush); staged.selectedTileOverview = input.Brush;
        staged.activeTemplate = document.Settings.GetValueOrDefault(2).ToString();
        if (!staged.AvailableTemplates.Contains(staged.activeTemplate)) staged.activeTemplate = "None";
        staged.settings[2] = staged.activeTemplate;
        if (document.ManualInput is { } manual)
            staged.manualInput = new(manual.Cells.ToDictionary(c => (c.X, c.Y), c => c.Tile), manual.Width, manual.Height, manual.X, manual.Y, manual.Palette, manual.Brush);
        staged.Generator.ChangeInputTiles(staged.viewTiles);
        staged.Generator.Recovery = document.Recovery; staged.Generator.BacktrackLimit = document.BacktrackLimit; staged.Generator.CaptureTrace = document.CaptureTrace;
        int progress = document.Settings.TryGetValue(10, out var time) ? time.GetInt32() : 100;
        await staged.Generator.RestoreWorldAsync(document.World, document.Route, progress);
        await Generator.ResetAsync();
        imageRegistry?.Clear(WorkspaceId);
        tileDatabase = staged.tileDatabase; Rules.Replace(document.Rules, document.Biomes);
        templateTileIds.Clear(); foreach (var pair in staged.templateTileIds) templateTileIds[pair.Key] = pair.Value;
        settings = staged.settings; viewTiles = staged.viewTiles; tilePalette = staged.tilePalette; paintingTile = staged.paintingTile;
        selectedTileOverview = staged.selectedTileOverview; activeTemplate = staged.activeTemplate; manualInput = staged.manualInput;
        width = staged.width; height = staged.height; offsetX = staged.offsetX; offsetY = staged.offsetY;
        widthOutput = document.OutputViewport.Width; heightOutput = document.OutputViewport.Height;
        offsetXOutput = document.OutputViewport.X; offsetYOutput = document.OutputViewport.Y;
        tiles = staged.tiles; generationHistories.Clear(); foreach (var pair in staged.generationHistories) generationHistories[pair.Key] = pair.Value;
        playbackTiles.Clear(); foreach (var pair in staged.playbackTiles) playbackTiles[pair.Key] = pair.Value;
        outputTimeValue = staged.outputTimeValue; playbackProgress = staged.playbackProgress; playbackRunning = false;
        foreach (var setting in settings.Where(s => s.Key != 2 && s.Key != 10).ToArray()) OnSettingChange(setting.Key, setting.Value);
        Generator.AdoptWorld(staged.Generator); Generator.ChangeInputTiles(viewTiles); SetOutputTimeValue(progress); undo.Clear(); Eraser = false;
        foreach (var tile in tileDatabase.Values) PublishImage(tile);
        OnInputChange?.Invoke(); NotifyOutputChanged();
    }
    private static void ValidateDocument(ProjectDocument d)
    {
        void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string message) { if (!condition) throw new ArgumentException(message); }
        Require(d.Schema == 1 && d.AlgorithmVersion == WFCCore.AlgorithmVersion, "This project uses an unsupported schema or algorithm version.");
        Require(Version.TryParse(d.Runtime, out var runtime) && runtime.Major == Environment.Version.Major, "Reconstruct this project with the same .NET major version used to save it.");
        Require(d.Tiles is { Length: > 0 and <= 128 } && d.Tiles.All(t => t != null && t.ID != Guid.Empty && t.Image != null), "The tile catalog is invalid.");
        var ids = d.Tiles.Select(t => t.ID).ToHashSet();
        Require(ids.Count == d.Tiles.Length, "Tile IDs must be unique.");
        Require(d.Rules != null && d.Biomes != null && d.TemplateTiles != null && d.Settings != null && d.Input != null && d.OutputViewport != null && d.Route != null, "Project sections are missing.");
        Require(d.Settings.Keys.All(k => k is >= 0 and <= 10), "Unknown project setting.");
        Require(!d.Settings.TryGetValue(2, out var template) || (template.ValueKind == JsonValueKind.String && InputTemplates.Names.Contains(template.GetString())), "Unknown input template.");
        Require(!d.Settings.TryGetValue(10, out var progress) || (progress.ValueKind == JsonValueKind.Number && progress.TryGetInt32(out int p) && p is >= 1 and <= 100), "Placement replay must be between 1 and 100.");
        void CheckInput(InputDocument input)
        {
            Require(input.Cells is { Length: <= 10000 } && input.Cells.All(c => c != null && ids.Contains(c.Tile)) && input.Cells.Select(c => (c.X, c.Y)).Distinct().Count() == input.Cells.Length, "Input cells are invalid or duplicated.");
            Require(input.Palette is { Length: 5 } && input.Palette.All(ids.Contains) && ids.Contains(input.Brush), "The palette or brush references an unknown tile.");
            CheckViewport(new(input.X, input.Y, input.Width, input.Height));
        }
        void CheckViewport(ViewportRequest view) => Require(view != null && view.Width is >= 1 and <= 128 && view.Height is >= 1 and <= 128 && Math.Abs((long)view.X) < 1_000_000 && Math.Abs((long)view.Y) < 1_000_000, "Viewport dimensions or coordinates are out of bounds.");
        void CheckRules(RuleTile[] rules)
        {
            Require(rules.Length <= 128 && rules.All(r => r != null) && rules.Select(r => r.ID).Distinct().Count() == rules.Length, "Rules must have unique tile IDs.");
            foreach (var r in rules)
                Require(ids.Contains(r.ID) && double.IsFinite(r.Weight) && r.Weight > 0 && r.AllowedNeighbors != null && r.AllowedNeighbors.All(ids.Contains) && r.AllowedNeighborsDirectional is { Length: 4 } && r.AllowedNeighborsDirectional.All(set => set != null && set.All(ids.Contains)) && r.AllowedNeighborsWeighted != null && r.AllowedNeighborsWeighted.All(p => ids.Contains(p.Item1) && float.IsFinite(p.Item2) && p.Item2 > 0), "A rule contains invalid weights or unknown tiles.");
        }
        void CheckBiomes(BiomeDefinition[] biomes)
        {
            Require(biomes.Length <= 64 && biomes.All(b => b != null), "Too many or invalid biomes.");
            var biomeIds = biomes.Select(b => b.ID).ToHashSet();
            Require(biomeIds.Count == biomes.Length && !biomeIds.Contains(Guid.Empty), "Biome IDs must be nonempty and unique.");
            foreach (var b in biomes) Require(!string.IsNullOrWhiteSpace(b.Name) && b.Name.Length <= 80 && b.Tiles != null && b.Tiles.All(ids.Contains) && b.AllowedNeighbors != null && b.AllowedNeighbors.All(biomeIds.Contains), "A biome has an invalid name or reference.");
        }
        CheckInput(d.Input); if (d.ManualInput != null) CheckInput(d.ManualInput);
        CheckRules(d.Rules); CheckBiomes(d.Biomes); CheckViewport(d.OutputViewport);
        Require(Enum.IsDefined(d.Recovery) && d.BacktrackLimit is >= 0 and <= 1000, "Invalid recovery settings.");
        Require(d.Route.Length <= 1000, "The saved exploration route is too long.");
        foreach (var view in d.Route) CheckViewport(view);
        var chunks = new HashSet<(int, int)>();
        foreach (var v in d.Route)
        for (int y = InfiniteMapGenerator.ChunkCoordinate(v.Y); y <= InfiniteMapGenerator.ChunkCoordinate(v.Y + v.Height - 1); y++)
        for (int x = InfiniteMapGenerator.ChunkCoordinate(v.X); x <= InfiniteMapGenerator.ChunkCoordinate(v.X + v.Width - 1); x++) chunks.Add((x, y));
        Require(chunks.Count <= 600, "The saved route exceeds the 600-chunk reconstruction budget.");
        Require(d.World != null || d.Route.Length == 0, "An exploration route requires a world recipe.");
        if (d.World is { } world)
        {
            Require(world.Seed != null && world.Seed.Length <= 256 && world.Options != null && Enum.IsDefined(world.Options.Instructions) && Enum.IsDefined(world.Options.Collapse) && Enum.IsDefined(world.Options.Recovery) && world.Options.BacktrackLimit is >= 0 and <= 1000, "Invalid world recipe.");
            Require((world.Input == null) != (world.Rules == null), "A world must contain either sample input or configured rules.");
            if (world.Input != null) CheckInput(d.Input with { Cells = world.Input });
            if (world.Rules != null) CheckRules(world.Rules);
            if (world.Biomes != null) CheckBiomes(world.Biomes);
        }
    }
}

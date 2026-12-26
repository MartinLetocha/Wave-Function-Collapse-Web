using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using WaveFunctionCollapseWeb.Algorithm;
using WaveFunctionCollapseWeb.Models;

namespace WaveFunctionCollapseWeb.Data;

public sealed record InputDocument(MapCell[] Cells, int Width, int Height, int X, int Y, Guid[] Palette, Guid Brush);

public sealed class ProjectDocument
{
    [JsonRequired] public int Schema { get; set; } = 1;
    [JsonRequired] public string AlgorithmVersion { get; set; } = WFCCore.AlgorithmVersion;
    [JsonRequired] public string Runtime { get; set; } = Environment.Version.ToString();
    [JsonRequired] public Tile[] Tiles { get; set; } = [];
    [JsonRequired] public RuleTile[] Rules { get; set; } = [];
    [JsonRequired] public BiomeDefinition[] Biomes { get; set; } = [];
    public Dictionary<string, Guid> TemplateTiles { get; set; } = new();
    [JsonRequired] public Dictionary<int, JsonElement> Settings { get; set; } = new();
    public double? PlaybackProgress { get; set; }
    [JsonRequired] public InputDocument Input { get; set; } = new([], 8, 8, 0, 0, [], Guid.Empty);
    public InputDocument? ManualInput { get; set; }
    [JsonRequired] public ViewportRequest OutputViewport { get; set; } = new(0, 0, 12, 12);
    public WorldRecipe? World { get; set; }
    [JsonRequired] public ViewportRequest[] Route { get; set; } = [];
    public RecoveryStrategy Recovery { get; set; }
    public int BacktrackLimit { get; set; } = 100;
    public bool CaptureTrace { get; set; }

    public void Validate()
    {
        Require(Schema == 1 && AlgorithmVersion is WFCCore.AlgorithmVersion or "2.1.1" or "2.1",
            "This project uses an unsupported schema or algorithm version.");
        Require(Version.TryParse(Runtime, out var version) && version.Major == Environment.Version.Major,
            "Reconstruct this project with the same .NET major version used to save it.");
        Require(Tiles is { Length: > 0 and <= 128 } && Tiles.All(t => t != null && t.ID != Guid.Empty),
            "The tile catalog is invalid.");
        var ids = Tiles.Select(t => t.ID).ToHashSet();
        Require(ids.Count == Tiles.Length, "Tile IDs must be unique.");
        foreach (var tile in Tiles)
        {
            Require(IsColor(tile.Background) && IsColor(tile.TextColor) && tile.Text != null && tile.Category != null,
                "Tile colors must be #RGB or #RRGGBB, with valid text and category fields.");
            Require(tile.Image != null && tile.Image.Data is not { Length: 0 }, "A tile image is missing or empty.");
        }

        Require(TemplateTiles != null && Settings != null && Input != null && OutputViewport != null && Route != null,
            "Project sections are missing.");
        CheckSettings();
        CheckInput(Input, ids);
        if (ManualInput != null) CheckInput(ManualInput, ids);
        CheckRules(Rules, ids);
        CheckBiomes(Biomes, ids);
        Require(OutputViewport.IsValid(), "Output viewport is out of bounds.");
        Require(Route.Length <= ExplorationRoute.MaxRequests, "The saved exploration route is too long.");
        var exploration = new ExplorationRoute();
        foreach (var request in Route)
            if (exploration.Record(request) is { } error)
                throw new ArgumentException(error);

        Require(World != null || Route.Length == 0, "An exploration route requires a world recipe.");
        if (World == null) return;

        var options = World.Options;
        Require(World.Seed is { Length: <= 256 } && options != null && Enum.IsDefined(options.Instructions) &&
            Enum.IsDefined(options.Collapse) && Enum.IsDefined(options.Recovery) && options.BacktrackLimit is >= 0 and <= 1000,
            "Invalid world recipe.");
        Require((World.Input == null) != (World.Rules == null),
            "A world must contain either sample input or configured rules.");
        if (World.Input != null) CheckCells(World.Input, ids);
        if (World.Rules != null) CheckRules(World.Rules, ids);
        if (World.Biomes != null) CheckBiomes(World.Biomes, ids);
    }

    private static bool IsColor(string? color) =>
        color is { Length: 4 or 7 } && color[0] == '#' && color.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0;

    private void CheckSettings()
    {
        Require(Enum.IsDefined(Recovery) && BacktrackLimit is >= 0 and <= 1000, "Invalid recovery settings.");
        foreach (var (id, value) in Settings)
        {
            bool correctType = id switch
            {
                Setting.Template or Setting.Instructions or Setting.Collapse or Setting.Seed => value.ValueKind == JsonValueKind.String,
                Setting.UseInput or Setting.Biomes or Setting.MaxSpeed => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                Setting.DragSensitivity or Setting.Speed or Setting.Replay or Setting.TileLimit => value.ValueKind == JsonValueKind.Number,
                _ => false
            };
            Require(correctType, $"Unknown or invalid setting {id}.");
        }
        if (Settings.TryGetValue(Setting.Template, out var template))
            Require(InputTemplates.Names.Contains(template.GetString()), "Unknown input template.");

        int slider = 100;
        if (Settings.TryGetValue(Setting.Replay, out var saved))
            Require(saved.TryGetInt32(out slider) && slider is >= 1 and <= 100, "Placement replay must be between 1 and 100.");
        if (PlaybackProgress is { } progress)
        {
            Require(progress is >= 0 and <= 1, "Replay progress must be between 0 and 1.");
            Require(progress == (slider - 1) / 99.0 || DataManager.SliderPosition(progress) == slider,
                "Replay progress disagrees with the saved slider.");
        }
    }

    private static void CheckInput(InputDocument input, HashSet<Guid> ids)
    {
        CheckCells(input.Cells, ids);
        Require(input.Palette is { Length: 5 } && input.Palette.All(ids.Contains) && ids.Contains(input.Brush),
            "The palette or brush references an unknown tile.");
        Require(new ViewportRequest(input.X, input.Y, input.Width, input.Height).IsValid(),
            "Input viewport is out of bounds.");
    }

    private static void CheckCells(MapCell[] cells, HashSet<Guid> ids)
    {
        Require(cells is { Length: <= DataManager.MaxInputCells }, "The input must contain at most 10,000 cells.");
        var positions = new HashSet<(int, int)>();
        foreach (var cell in cells)
            Require(cell != null && ids.Contains(cell.Tile) && positions.Add((cell.X, cell.Y)),
                "Input cells are invalid or duplicated.");
    }

    private static void CheckRules(RuleTile[] rules, HashSet<Guid> ids)
    {
        Require(rules is { Length: <= 128 }, "Missing or too many tile rules.");
        var seen = new HashSet<Guid>();
        foreach (var rule in rules)
        {
            Require(rule != null && ids.Contains(rule.ID) && seen.Add(rule.ID), "Rules need unique, known tile IDs.");
            Require(double.IsFinite(rule.Weight) && rule.Weight > 0, "Tile weights must be positive and finite.");
            Require(rule.AllowedNeighbors != null && rule.AllowedNeighbors.IsSubsetOf(ids) &&
                rule.AllowedNeighborsDirectional is { Length: 4 } &&
                rule.AllowedNeighborsDirectional.All(set => set != null && set.IsSubsetOf(ids)),
                "A rule contains invalid neighbors.");
            Require(rule.AllowedNeighborsWeighted != null &&
                rule.AllowedNeighborsWeighted.All(p => ids.Contains(p.Item1) && float.IsFinite(p.Item2) && p.Item2 > 0),
                "A rule contains invalid weights or unknown tiles.");
        }
    }

    private static void CheckBiomes(BiomeDefinition[] biomes, HashSet<Guid> ids)
    {
        Require(biomes is { Length: <= 64 } && biomes.All(b => b != null), "Too many or invalid biomes.");
        var biomeIds = biomes.Select(b => b.ID).ToHashSet();
        Require(biomeIds.Count == biomes.Length && !biomeIds.Contains(Guid.Empty), "Biome IDs must be nonempty and unique.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var biome in biomes)
        {
            Require(!string.IsNullOrWhiteSpace(biome.Name) && biome.Name.Length <= 80 && names.Add(biome.Name.Trim()),
                "Biomes need unique names of 1–80 characters.");
            Require(biome.Tiles != null && biome.Tiles.IsSubsetOf(ids) &&
                biome.AllowedNeighbors != null && biome.AllowedNeighbors.IsSubsetOf(biomeIds),
                "A biome references an unknown tile or biome.");
        }
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition) throw new ArgumentException(message);
    }
}

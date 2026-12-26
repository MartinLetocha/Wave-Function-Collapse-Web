using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using WaveFunctionCollapseWeb.Algorithm;
using WaveFunctionCollapseWeb.Controllers;
using WaveFunctionCollapseWeb.Data;
using WaveFunctionCollapseWeb.Models;

if (args.Length > 0)
{
    if (args.Length != 3 || args[0] is not ("--replay-experiments" or "--replay-study"))
        throw new ArgumentException("Usage: --replay-experiments bundle.json results.csv, or --replay-study bundle.json results.csv");
    using var bundle = JsonDocument.Parse(await File.ReadAllTextAsync(args[1]));
    var root = bundle.RootElement;
    var version = root.GetProperty("AlgorithmVersion").GetString();
    if (version is not (InfiniteMapGenerator.AlgorithmVersion or "2.1.1"))
        throw new ArgumentException("Replay this experiment with the original solver version.");
    if (version != InfiniteMapGenerator.AlgorithmVersion)
        Console.Error.WriteLine($"Replaying {version} on {InfiniteMapGenerator.AlgorithmVersion}. Keep cost measurements separate.");
    if (!Version.TryParse(root.GetProperty("Runtime").GetString(), out var runtime) || runtime.Major != Environment.Version.Major)
        throw new ArgumentException("Replay experiments with the same .NET major version used by the bundle.");
    if (args[0] == "--replay-study")
    {
        var studyPlan = root.GetProperty("Plan").Deserialize<StudyPlan>()!;
        if (!Enum.TryParse<StudyPreset>(root.GetProperty("Preset").GetString(), out var preset) || !Enum.IsDefined(preset))
            throw new ArgumentException("Unknown study preset.");
        var studyResults = await Studies.RunAsync(studyPlan, preset);
        await File.WriteAllTextAsync(args[2], Studies.Csv(studyResults));
        Console.WriteLine($"Saved {studyResults.Count} study runs to {args[2]}.");
        return;
    }
    var fixtures = root.GetProperty("Fixtures").Deserialize<ExperimentFixture[]>()!;
    var plan = root.GetProperty("Plan").Deserialize<ExperimentPlan>()!;
    var results = await Experiments.RunAsync(fixtures, plan);
    await File.WriteAllTextAsync(args[2], Experiments.Csv(results));
    Console.WriteLine($"Saved {results.Count} runs to {args[2]}.");
    return;
}

var DataManager = new DataManager();
var WFCCore = DataManager.Generator;
var RuleConfiguration = DataManager.Rules;
var imageRegistry = new TileImageRegistry();
DataManager.AttachImages(imageRegistry);
var grass = Guid.Parse("00000000-0000-0000-0000-000000000001");
var sand = Guid.Parse("00000000-0000-0000-0000-000000000002");
var water = Guid.Parse("00000000-0000-0000-0000-000000000003");
var uniform = Pattern(grass, grass);
var terrain = Pattern(grass, grass, sand, sand, water, water);
var checkerboard = Pattern(grass, water);
int passed = 0;
var timer = Stopwatch.StartNew();
passed += SeedChecks.Run();

Check("concurrent startup initializes the catalog and settings once", () =>
{
    string webRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
    Parallel.For(0, 8, _ => DataManager.Start(webRoot));
    Assert(DataManager.tileDatabase.Count == 7 && DataManager.settings.Count == 11, "Startup duplicated or omitted data.");
    Assert(DataManager.TryGetTileFromDb(DataManager.selectedTileOverview, out _), "Overview has no valid initial selection.");
});

Check("HTML settings are typed, validated, and committed before notification", () =>
{
    var changes = new List<(int Id, object Value)>();
    void Record(int id) => changes.Add((id, DataManager.settings[id]));
    DataManager.SettingChanged += Record;
    try
    {
        DataManager.TrySetSetting(Setting.DragSensitivity, "2.5");
        DataManager.TrySetSetting(Setting.TileLimit, "30");
        Assert(changes.SequenceEqual([(Setting.DragSensitivity, (object)2.5), (Setting.TileLimit, 30)]),
            "The listener must see the typed values after each update.");
        foreach (var invalid in new string?[] { null, "", "not a number", "0", "-1", "NaN", "Infinity" })
        {
            DataManager.TrySetSetting(Setting.DragSensitivity, invalid);
            DataManager.TrySetSetting(Setting.TileLimit, invalid);
        }
        Assert(changes.Count == 2, "Invalid settings were accepted.");
        DataManager.TrySetSetting(Setting.Speed, "401");
        Assert(Equals(DataManager.settings[Setting.Speed], 10), "Out-of-range generation speed was accepted.");
        DataManager.TrySetSetting(Setting.UseInput, "false");
        Assert(!WFCCore.UseInput && Equals(DataManager.settings[Setting.UseInput], false), "Boolean setting was not forwarded.");
    }
    finally
    {
        DataManager.SettingChanged -= Record;
        DataManager.TrySetSetting(Setting.DragSensitivity, 8.0);
        DataManager.TrySetSetting(Setting.TileLimit, 20);
        DataManager.TrySetSetting(Setting.UseInput, true);
    }
});

Check("missing tile images return 404 and edited brushes use updated tile data", () =>
{
    var controller = new ApiController(imageRegistry);
    Assert(controller.TileImage(DataManager.WorkspaceId, Guid.Empty) is NotFoundResult, "Unknown tile must not throw a server error.");
    Assert(controller.TileImage(DataManager.WorkspaceId, DataManager.tilePalette[0]) is FileContentResult, "Known image was not returned.");
    var textTile = new Tile { Name = "Text only", Text = "Before" };
    var id = DataManager.AddTileToDatabase(textTile);
    Assert(controller.TileImage(DataManager.WorkspaceId, id) is NotFoundResult, "A tile without an image must return 404.");
    DataManager.paintingTile = textTile;
    Assert(DataManager.EditTileInDatabase(id, new Tile { ID = id, Name = "Updated", Text = "After" }), "Tile edit failed.");
    Assert(DataManager.paintingTile.Text == "After", "Brush still points at the old tile object.");
    DataManager.paintingTile = DataManager.GetTileFromDb(DataManager.tilePalette[0]);
});

Check("viewport coverage, negative coordinates, zoom, and cached revisits", () =>
{
    var map = new InfiniteMapGenerator(uniform, "scroll");
    Fill(map, 0, 0, 12, 12);
    Assert(map.Tiles.Count == 400 && map.ChunkCount == 1, "Initial viewport should need one chunk.");
    var original = map.Tiles.ToDictionary();
    Assert(map.EnsureViewport(0, 0, 20, 20).Tiles.Count == 0, "Exclusive upper bound generated an extra chunk.");
    Fill(map, 0, 0, 21, 20);
    Assert(map.Tiles.Count == 800, "Zoom should generate only the newly exposed chunk.");
    Fill(map, -1, -1, 12, 12);
    Fill(map, -21, -20, 20, 20);
    Fill(map, 1000, -1000, 31, 7);
    Assert(original.All(t => map.Tiles[t.Key] == t.Value), "Scrolling changed previously generated tiles.");
    Assert(map.EnsureViewport(0, 0, 12, 12).Tiles.Count == 0, "Revisiting regenerated cached tiles.");
    Assert(InfiniteMapGenerator.ChunkCoordinate(-1) == -1, "Negative coordinate rounding.");
    Assert(InfiniteMapGenerator.ChunkCoordinate(-20) == -1, "Negative chunk boundary.");
    Assert(InfiniteMapGenerator.ChunkCoordinate(-21) == -2, "Negative chunk boundary crossing.");
});

Check("terrain adjacency across all four seams and a surrounded chunk", () =>
{
    for (int seed = 0; seed < 12; seed++)
    {
        var map = new InfiniteMapGenerator(terrain, seed.ToString());
        // Leave the center until last, so all four neighboring edges are fixed.
        foreach (var (x, y) in new[] { (-20, -20), (0, -20), (20, -20), (20, 0), (20, 20), (0, 20), (-20, 20), (-20, 0), (0, 0) })
            Fill(map, x, y, 20, 20);
        ValidateAdjacency(map.Tiles, terrain);
    }
});

Check("strict checkerboard propagation and preserved boundaries", () =>
{
    var map = new InfiniteMapGenerator(checkerboard, "strict");
    Fill(map, 0, 0, 20, 20);
    Fill(map, -20, -20, 60, 60);
    ValidateAdjacency(map.Tiles, checkerboard);
    Assert(map.Tiles.Count == 3600, "Incomplete checkerboard.");
});

Check("repeatable seed and viewport sequence", () =>
{
    var first = new InfiniteMapGenerator(terrain, "stable-seed");
    var second = new InfiniteMapGenerator(terrain.Reverse().ToDictionary(), "stable-seed");
    foreach (var (x, y) in new[] { (0, 0), (15, 4), (-12, -9), (28, 19) })
    {
        Fill(first, x, y, 12, 12);
        Fill(second, x, y, 12, 12);
    }
    Assert(first.Tiles.Count == second.Tiles.Count && first.Tiles.All(t => second.Tiles[t.Key] == t.Value), "Same seed and route produced different output.");
    var different = new InfiniteMapGenerator(terrain, "different-seed");
    Fill(different, 0, 0, 12, 12);
    Assert(different.Tiles.Any(t => first.Tiles[t.Key] != t.Value), "Changing the seed did not change the terrain.");
});

Check("unextendable boundaries fail atomically", () =>
{
    bool foundConflict = false;
    for (int seed = 0; seed < 32 && !foundConflict; seed++)
    {
        var map = new InfiniteMapGenerator(checkerboard, seed.ToString());
        Fill(map, 0, 0, 20, 20);
        Fill(map, 40, 0, 20, 20);
        var before = map.Tiles.ToDictionary();
        var result = map.EnsureViewport(20, 0, 20, 20);
        if (result.Error == null)
            continue;
        foundConflict = true;
        Assert(result.Tiles.Count == 0 && result.History.Count == 0 && map.Tiles.Count == before.Count, "Failed chunk leaked partial output or history.");
        Assert(before.All(t => map.Tiles[t.Key] == t.Value), "Failed extension changed fixed tiles.");
        Assert(map.EnsureViewport(20, 0, 20, 20).Error != null, "Failed region must continue to explain missing tiles.");
        ValidateAdjacency(map.Tiles, checkerboard);
    }
    Assert(foundConflict, "Fixture did not exercise incompatible fixed edges.");
});

Check("empty and isolated input report contradictions", () =>
{
    foreach (var input in new[] { new Dictionary<(int, int), Guid>(), Pattern(grass) })
    {
        var map = new InfiniteMapGenerator(input, "empty");
        var result = map.EnsureViewport(0, 0, 12, 12);
        Assert(result.Error != null && map.Tiles.Count == 0, "Invalid input must not publish tiles.");
    }
});

Check("coordinate extremes do not wrap", () =>
{
    var map = new InfiniteMapGenerator(uniform, "limits");
    Fill(map, int.MinValue, int.MinValue, 1, 1);
    Fill(map, int.MaxValue, int.MaxValue, 1, 1);
});

await CheckAsync("serialized requests, viewport snapshots, and regeneration", async () =>
{
    DataManager.InputTiles = new(uniform);
    DataManager.widthOutput = 12;
    DataManager.heightOutput = 12;
    await WFCCore.GenerateAsync();
    Assert(DataManager.GetTileCount() == 400, "Initial generation missing.");
    await Task.WhenAll(
        WFCCore.CheckOutputChangeAsync(-20, 0, 20, 20),
        WFCCore.CheckOutputChangeAsync(20, 0, 20, 20),
        WFCCore.CheckOutputChangeAsync(0, -20, 20, 20));
    Assert(DataManager.GetTileCount() == 1600, "Concurrent requests lost or duplicated output.");
    Assert(DataManager.GetOutputViewport(-1, -1, 4, 3).Count == 11, "Viewport snapshot has incorrect coverage.");

    DataManager.InputTiles.Clear();
    foreach (var (position, tile) in Pattern(water, water))
        DataManager.InputTiles[position] = tile;
    await WFCCore.CheckOutputChangeAsync(40, 0, 20, 20);
    var extension = DataManager.GetOutputViewport(40, 0, 20, 20);
    Assert(extension.Count == 400 && extension.Values.All(t => t == grass),
        "Editing the sample must leave all 400 tiles of the next chunk under the original rules.");
    DataManager.offsetXOutput = -40;
    DataManager.offsetYOutput = -40;
    await WFCCore.GenerateAsync();
    Assert(DataManager.GetTileCount() == 400, "Regenerate retained stale chunks.");
    var viewport = DataManager.GetOutputViewport(-40, -40, 12, 12);
    Assert(viewport.Count == 144 && DataManager.OutputTiles.Values.All(t => t == water),
        "Regeneration did not use the edited sample at the current viewport.");

    DataManager.InputTiles.Clear();
    await WFCCore.GenerateAsync();
    Assert(DataManager.GetTileCount() == 0 && WFCCore.GenerationError != null, "Empty regeneration left stale output or no feedback.");

    WFCCore.UseInput = false;
    await WFCCore.GenerateAsync();
    Assert(WFCCore.HasGeneratedMap && WFCCore.GenerationError == null && DataManager.GetTileCount() == 400,
        "Use Input off should generate from palette rules without a drawn pattern.");
    WFCCore.UseInput = true;
});

Check("history records collapse and propagation in resolution order", () =>
{
    foreach (var input in new[] { uniform, terrain, checkerboard })
    {
        var map = new InfiniteMapGenerator(input, "history");
        var first = map.EnsureViewport(0, 0, 20, 20);
        Assert(first.Error == null && first.History.Count == 400, "History must record every resolved tile.");
        Assert(first.History.Select(t => t.Position).Distinct().Count() == 400, "A tile was recorded more than once.");
        Assert(first.History.All(t => first.Tiles[t.Position] == t.TileId), "History disagrees with completed output.");
        if (ReferenceEquals(input, checkerboard))
        {
            var resolved = new HashSet<(int X, int Y)>();
            foreach (var step in first.History)
            {
                var (x, y) = step.Position;
                Assert(resolved.Count == 0 || new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) }.Any(resolved.Contains),
                    "A propagation step appeared before any resolved neighbor.");
                resolved.Add(step.Position);
            }
            Assert(!first.History.Select(t => t.Position).SequenceEqual(first.Tiles.Keys), "History was flattened into row order.");
        }
        var extension = map.EnsureViewport(-20, 0, 20, 20);
        Assert(extension.Error == null && extension.History.Count == 400, "Boundary-constrained history is incomplete.");
        Assert(extension.History.Select(t => t.Position).Distinct().Count() == 400, "Boundary propagation duplicated steps.");
        Assert(map.EnsureViewport(-20, 0, 40, 20).History.Count == 0, "Revisiting cached chunks added history.");
    }
});

Check("slider seeks the actual history without changing completed tiles", () =>
{
    var map = new InfiniteMapGenerator(terrain, "replay");
    var first = map.EnsureViewport(0, 0, 20, 20);
    DataManager.RecordPlacements(first.History, reset: true);
    foreach (int value in new[] { 1, 50, 100, 25, 99, 1, 100 })
    {
        DataManager.TrySetSetting(Setting.Replay, value.ToString());
        int count = first.History.Count * (value - 1) / 99;
        var expected = first.History.Take(count).ToDictionary(t => t.Position, t => t.TileId);
        var visible = DataManager.GetOutputViewport(0, 0, 20, 20);
        Assert(DataManager.VisibleGenerationStepCount == count, "Slider selected an incorrect step.");
        Assert(visible.Count == expected.Count && expected.All(t => visible.TryGetValue(t.Key, out var id) && id == t.Value), "Replay did not show the recorded prefix.");
        Assert(DataManager.GetTileCount() == 400 && DataManager.GenerationStepCount == 400, "Scrubbing changed the completed map or its history.");
    }

    var extension = map.EnsureViewport(-20, 0, 20, 20);
    DataManager.RecordPlacements(extension.History);
    DataManager.TrySetSetting(Setting.Replay, "51");
    var extendedExpected = first.History.Take(400 * 50 / 99)
        .Concat(extension.History.Take(400 * 50 / 99)).ToDictionary(t => t.Position, t => t.TileId);
    var extendedVisible = DataManager.GetOutputViewport(-20, 0, 40, 20);
    Assert(extendedVisible.Count == extendedExpected.Count && extendedExpected.All(t => extendedVisible[t.Key] == t.Value), "Chunks did not replay their recorded order at the same percentage.");
    DataManager.TrySetSetting(Setting.Replay, "100");
    Assert(DataManager.GetOutputViewport(-20, 0, 40, 20).Count == 800, "Forward replay failed to restore extended map.");
});

Check("new chunks preserve the selected progress and existing replay", () =>
{
    var map = new InfiniteMapGenerator(terrain, "pan-during-replay");
    var first = map.EnsureViewport(0, 0, 20, 20);
    DataManager.RecordPlacements(first.History, reset: true);
    DataManager.TrySetSetting(Setting.Replay, "50");
    var before = DataManager.GetOutputViewport(0, 0, 20, 20);
    Assert(before.Count == 197, "Fixture must start halfway through a chunk.");

    // Simulate a pan/zoom revealing chunks on all sides, including negatives.
    // Publishing them after a seek also covers generation completing mid-scrub.
    var extension = map.EnsureViewport(-20, -20, 60, 60);
    DataManager.RecordPlacements(extension.History);
    var after = DataManager.GetOutputViewport(0, 0, 20, 20);
    Assert(after.Count == before.Count && before.All(t => after.TryGetValue(t.Key, out var id) && id == t.Value),
        "Exploration advanced the previously visible generation history.");
    Assert(DataManager.OutputTimeValue == 50 && Equals(DataManager.settings[Setting.Replay], 50), "Exploration moved the slider.");
    foreach (var chunk in extension.History.GroupBy(t => (InfiniteMapGenerator.ChunkCoordinate(t.Position.X), InfiniteMapGenerator.ChunkCoordinate(t.Position.Y))))
    {
        var expected = chunk.Take(197).ToDictionary(t => t.Position, t => t.TileId);
        var visible = DataManager.GetOutputViewport(chunk.Key.Item1 * 20, chunk.Key.Item2 * 20, 20, 20);
        Assert(visible.Count == 197 && expected.All(t => visible.TryGetValue(t.Key, out var id) && id == t.Value),
            "A newly exposed chunk was blank, complete, or at the wrong history step.");
    }
    Assert(DataManager.GenerationStepCount == 3600 && DataManager.VisibleGenerationStepCount == 9 * 197,
        "Pan/zoom produced incomplete history or incorrect progress.");
    DataManager.TrySetSetting(Setting.Replay, "1");
    Assert(DataManager.GetOutputViewport(-20, -20, 60, 60).Count == 0, "Rewind did not clear all chunks.");
    DataManager.TrySetSetting(Setting.Replay, "50");
    var restored = DataManager.GetOutputViewport(0, 0, 20, 20);
    Assert(restored.Count == before.Count && before.All(t => restored[t.Key] == t.Value), "Revisiting the same percentage changed existing tiles.");
    DataManager.TrySetSetting(Setting.Replay, "100");
    Assert(DataManager.GetOutputViewport(-20, -20, 60, 60).Count == 3600, "Full replay left holes in generated chunks.");
});

await CheckAsync("exploration works during replay and regeneration resets its timeline", async () =>
{
    DataManager.InputTiles = new(terrain);
    DataManager.offsetXOutput = 0;
    DataManager.offsetYOutput = 0;
    await WFCCore.GenerateAsync();
    DataManager.TrySetSetting(Setting.Replay, "50");
    var beforePan = DataManager.GetOutputViewport(0, 0, 20, 20);
    await WFCCore.CheckOutputChangeAsync(-20, 0, 20, 20);
    var afterPan = DataManager.GetOutputViewport(0, 0, 20, 20);
    Assert(DataManager.GenerationStepCount == 800 && DataManager.GetOutputViewport(-20, 0, 20, 20).Count == 197,
        "Panning during replay did not generate and rewind the new chunk.");
    Assert(beforePan.Count == afterPan.Count && beforePan.All(t => afterPan[t.Key] == t.Value), "Panning changed existing replay tiles.");
    DataManager.TrySetSetting(Setting.Replay, "1");
    await WFCCore.CheckOutputChangeAsync(40, 0, 20, 20);
    Assert(DataManager.GenerationStepCount == 1200 && DataManager.VisibleGenerationStepCount == 0,
        "Exploring at the start should generate history without revealing future tiles.");
    DataManager.TrySetSetting(Setting.Replay, "100");
    Assert(DataManager.GenerationStepCount == 1200 && DataManager.GetOutputViewport(40, 0, 20, 20).Count == 400,
        "Returning to the end did not reveal the completed map.");
    DataManager.TrySetSetting(Setting.Replay, "35");
    DataManager.InputTiles = Pattern(water, water);
    await WFCCore.GenerateAsync();
    Assert(DataManager.OutputTimeValue == 100 && Equals(DataManager.settings[Setting.Replay], 100), "Regenerate did not reset the slider.");
    Assert(DataManager.GenerationStepCount == 400 && DataManager.VisibleGenerationStepCount == 400,
        "Regenerate retained previous history.");
    Assert(DataManager.GetOutputViewport(0, 0, 20, 20).Values.All(t => t == water), "Regenerate retained previous tiles.");
    DataManager.TrySetSetting(Setting.Replay, "1");
    Assert(DataManager.GetOutputViewport(-20, 0, 40, 20).Count == 0, "Rewinding new generation revealed the old map.");
    DataManager.TrySetSetting(Setting.Replay, "100");
});

Check("collapse strategies choose row order or random cells", () =>
{
    var all = new[] { RuleConfiguration.Unrestricted(grass, new[] { grass, water }), RuleConfiguration.Unrestricted(water, new[] { grass, water }) };
    var sequential = new InfiniteMapGenerator(all, "order", new GenerationOptions(Collapse: CollapseStrategy.Sequential)).EnsureViewport(0, 0, 20, 20);
    var random = new InfiniteMapGenerator(all, "order", new GenerationOptions(Collapse: CollapseStrategy.Random)).EnsureViewport(0, 0, 20, 20);
    var expected = Enumerable.Range(0, 400).Select(i => (i % 20, i / 20)).ToArray();
    Assert(sequential.Error == null && sequential.History.Select(t => t.Position).SequenceEqual(expected), "Sequential collapse did not visit rows in order.");
    Assert(random.Error == null && !random.History.Select(t => t.Position).SequenceEqual(expected), "Random collapse was sequential.");
});

Check("directional rules preserve orientation across chunk boundaries", () =>
{
    var input = new Dictionary<(int, int), Guid>();
    var types = new[] { grass, sand, water };
    for (int y = 0; y < 6; y++)
    for (int x = 0; x < 4; x++)
        input[(x, y)] = types[y % 3];
    foreach (var strategy in Enum.GetValues<CollapseStrategy>())
    {
        var map = new InfiniteMapGenerator(input, "orientation", new GenerationOptions(TileInstructionMode.Directional, strategy));
        Fill(map, -20, -20, 60, 60);
        ValidateDirectional(map.Tiles, input);
    }
});

Check("River distinguishes directional columns from undirected neighbors", () =>
{
    var ids = DataManager.tileDatabase.Values.ToDictionary(t => t.Name, t => t.ID);
    var input = InputTemplates.Create("River", ids).Tiles;
    foreach (var strategy in Enum.GetValues<CollapseStrategy>())
    {
        var directional = new InfiniteMapGenerator(input, "river-modes", new GenerationOptions(TileInstructionMode.Directional, strategy));
        var undirected = new InfiniteMapGenerator(input, "river-modes", new GenerationOptions(TileInstructionMode.TileByTile, strategy));
        Fill(directional, -20, -20, 40, 40);
        Fill(undirected, -20, -20, 40, 40);
        ValidateDirectional(directional.Tiles, input);
        ValidateAdjacency(undirected.Tiles, input);
        Assert(directional.Tiles.All(t => !directional.Tiles.TryGetValue((t.Key.X, t.Key.Y + 1), out var below) || t.Value == below),
            "Directional River did not preserve vertical columns.");
        Assert(undirected.Tiles.Any(t => undirected.Tiles.TryGetValue((t.Key.X, t.Key.Y + 1), out var below) && t.Value != below),
            "Tile by tile unexpectedly enforced River's vertical directions.");
    }
});

Check("weighted choices follow frequencies while respecting hard neighbor rules", () =>
{
    var all = new[] { grass, water }.Select(t => RuleConfiguration.Unrestricted(t, new[] { grass, water })).ToArray();
    foreach (var rule in all)
    {
        rule.Weight = rule.ID == grass ? 9 : 1;
        rule.AllowedNeighborsWeighted = new() { (grass, 9), (water, 1) };
    }
    int weightedGrass = 0, uniformGrass = 0;
    for (int seed = 0; seed < 4; seed++)
    {
        var weighted = new InfiniteMapGenerator(all, seed.ToString(), new GenerationOptions(TileInstructionMode.Weight, CollapseStrategy.Random));
        var regular = new InfiniteMapGenerator(all, seed.ToString(), new GenerationOptions(Collapse: CollapseStrategy.Random));
        Fill(weighted, 0, 0, 20, 20); Fill(regular, 0, 0, 20, 20);
        weightedGrass += weighted.Tiles.Values.Count(t => t == grass);
        uniformGrass += regular.Tiles.Values.Count(t => t == grass);
    }
    Assert(weightedGrass > uniformGrass * 1.4, "Neighbor weights had no meaningful effect on selection.");
    var constrained = new InfiniteMapGenerator(terrain, "weighted-terrain", new GenerationOptions(TileInstructionMode.Weight));
    Fill(constrained, -20, 0, 60, 20);
    ValidateAdjacency(constrained.Tiles, terrain);
});

await CheckAsync("templates load editable inputs and restore the previous drawing", async () =>
{
    var manual = new Dictionary<(int, int), Guid> { [(3, -2)] = DataManager.tilePalette[0] };
    DataManager.InputTiles = new(manual);
    DataManager.width = DataManager.height = 11;
    DataManager.offsetX = 3; DataManager.offsetY = -2;
    var originalPalette = DataManager.tilePalette.ToArray();
    DataManager.offsetXOutput = DataManager.offsetYOutput = 0;
    WFCCore.UseInput = true;
    foreach (string name in InputTemplates.Names.Where(n => n != "None"))
    {
        DataManager.TrySetSetting(Setting.Template, name);
        var sample = DataManager.InputTiles.ToDictionary();
        Assert(sample.Count == 64 && DataManager.offsetX == 0 && DataManager.offsetY == 0, "Template was not framed and fully loaded.");
        foreach (var instruction in Enum.GetValues<TileInstructionMode>())
        foreach (var collapse in Enum.GetValues<CollapseStrategy>())
        {
            var map = new InfiniteMapGenerator(sample, "template", new GenerationOptions(instruction, collapse));
            Fill(map, 0, 0, 40, 20);
            if (instruction == TileInstructionMode.Directional) ValidateDirectional(map.Tiles, sample);
            else ValidateAdjacency(map.Tiles, sample);
        }
        foreach (var instruction in Enum.GetValues<TileInstructionMode>())
        {
            // Match the application's learned-input path: project catalogue
            // biomes onto the tiles actually present in this template.
            var biomes = RuleConfiguration.BiomesForSample(sample.Values);
            var map = new InfiniteMapGenerator(sample, "template-biomes", new GenerationOptions(instruction), biomes);
            if (name == "River" && instruction == TileInstructionMode.Directional)
            {
                // Initial biome constraints conflict before any random choice.
                var failed = map.EnsureViewport(0, 0, 40, 40);
                Assert(failed.Error?.Contains("chunk (0, 0)", StringComparison.Ordinal) == true &&
                    map.Tiles.Count == 0 && failed.Tiles.Count == 0 && failed.History.Count == 0 &&
                    map.Statistics.FailedChunks == 4 && map.Statistics.Attempts == 4 && map.Statistics.Decisions == 0,
                    "Directional River biome failure was hidden, changed its budget, or published partial cells.");
            }
            else Fill(map, 0, 0, 40, 40);
            if (instruction == TileInstructionMode.Directional) ValidateDirectional(map.Tiles, sample);
            else ValidateAdjacency(map.Tiles, sample);
            foreach (var (position, tile) in map.Tiles)
                Assert(biomes.Single(b => b.ID == map.GetBiomeAt(position.X, position.Y)).Tiles.Contains(tile), "Template biome used an unassigned tile.");
        }
        await WFCCore.GenerateAsync();
        Assert(DataManager.GetTileCount() == 400 && WFCCore.GenerationError == null, $"Template {name} was not forwarded to generation.");
        DataManager.InputTiles[(0, 0)] = DataManager.tilePalette[^1]; // Editing must not mutate the saved template.
    }
    DataManager.TrySetSetting(Setting.Template, "None");
    Assert(DataManager.InputTiles.Count == 1 && DataManager.InputTiles[(3, -2)] == manual[(3, -2)] && DataManager.width == 11 && DataManager.offsetX == 3 && DataManager.offsetY == -2,
        "Choosing None did not restore the previous drawing and viewport.");
    Assert(originalPalette.SequenceEqual(DataManager.tilePalette), "Choosing None did not restore the palette.");
});

Check("biomes use coarse WFC adjacency and restrict each region's tiles", () =>
{
    var land = new BiomeDefinition { Name = "Land", Tiles = new() { grass } };
    var sea = new BiomeDefinition { Name = "Sea", Tiles = new() { water } };
    land.AllowedNeighbors.Add(sea.ID); sea.AllowedNeighbors.Add(land.ID);
    var rules = new[] { grass, water }.Select(t => RuleConfiguration.Unrestricted(t, new[] { grass, water })).ToArray();
    var map = new InfiniteMapGenerator(rules, "biomes", biomes: new[] { land, sea });
    land.Tiles.Clear(); // The generated world must own a snapshot.
    Fill(map, -20, -20, 60, 60);
    foreach (var (position, type) in map.Tiles)
        Assert(type == (map.GetBiomeAt(position.X, position.Y) == land.ID ? grass : water), "Region contains a tile from another biome.");
    for (int y = -20; y <= 20; y += 20)
    for (int x = -20; x < 20; x += 20)
        Assert(map.GetBiomeAt(x, y) != map.GetBiomeAt(x + 20, y), "Biome WFC violated its checkerboard adjacency.");
    var replay = map.EnsureViewport(-20, -20, 60, 60);
    Assert(replay.Tiles.Count == 0, "Revisiting biomes regenerated terrain.");
});

Check("playback speed counts tiles and manual scrubbing pauses it", () =>
{
    var generated = new InfiniteMapGenerator(terrain, "speed").EnsureViewport(0, 0, 20, 20);
    DataManager.RecordPlacements(generated.History, reset: true);
    DataManager.BeginPlayback();
    Assert(DataManager.GetTileCount() == 400 && DataManager.VisibleGenerationStepCount == 0, "Animation delayed computation or started with visible future tiles.");
    DataManager.AdvancePlayback(TimeSpan.FromSeconds(0.2), 10);
    Assert(DataManager.VisibleGenerationStepCount == 2, "Playback speed is not measured in tiles per second.");
    DataManager.SetOutputTimeValue(50);
    int paused = DataManager.VisibleGenerationStepCount;
    Assert(!DataManager.AdvancePlayback(TimeSpan.FromSeconds(10), 400) && DataManager.VisibleGenerationStepCount == paused, "Scrubbing failed to pause playback.");
    DataManager.BeginPlayback();
    DataManager.AdvancePlayback(TimeSpan.FromSeconds(1), 400);
    Assert(!DataManager.IsPlaybackRunning && DataManager.OutputTimeValue == 100 && DataManager.VisibleGenerationStepCount == 400, "Playback did not finish at the completed map.");
});

await CheckAsync("main-page settings select generation modes and cancel stale playback", async () =>
{
    DataManager.TrySetSetting(Setting.Template, "Coast");
    DataManager.TrySetSetting(Setting.Instructions, "Directional");
    DataManager.TrySetSetting(Setting.Collapse, "Sequential");
    DataManager.TrySetSetting(Setting.MaxSpeed, false);
    DataManager.TrySetSetting(Setting.Speed, 400);
    await WFCCore.GenerateAsync();
    Assert(DataManager.GetTileCount() == 400 && DataManager.VisibleGenerationStepCount < 400, "Slow mode must compute the complete map immediately.");
    await Task.Delay(150);
    Assert(DataManager.VisibleGenerationStepCount > 0, "Automatic replay never advanced.");
    DataManager.TrySetSetting(Setting.Replay, 25);
    int paused = DataManager.VisibleGenerationStepCount;
    await Task.Delay(100);
    Assert(DataManager.VisibleGenerationStepCount == paused, "The timer overwrote a manual slider position.");
    DataManager.TrySetSetting(Setting.MaxSpeed, true);
    Assert(DataManager.VisibleGenerationStepCount == 400, "Max did not reveal the finished map.");
    ValidateDirectional(DataManager.GetOutputViewport(0, 0, 20, 20), DataManager.InputTiles);
    DataManager.TrySetSetting(Setting.UseInput, false);
    DataManager.TrySetSetting(Setting.Biomes, true);
    DataManager.TrySetSetting(Setting.Instructions, "Weight");
    await WFCCore.GenerateAsync();
    Assert(WFCCore.GenerationError == null && DataManager.GetTileCount() == 400, "Biome configuration was not wired into generation without input.");
    DataManager.TrySetSetting(Setting.Biomes, false);
    DataManager.TrySetSetting(Setting.UseInput, true);
    DataManager.TrySetSetting(Setting.Instructions, "Tile by tile");
    DataManager.TrySetSetting(Setting.Collapse, "Entropy");
    DataManager.TrySetSetting(Setting.Template, "None");
});

await CheckAsync("configured rules work without input and are frozen until regeneration", async () =>
{
    var palette = DataManager.tilePalette.ToArray();
    var a = palette[0]; var b = palette.First(id => id != a);
    DataManager.tilePalette = new[] { a, b, a, b, a };
    WFCCore.UseInput = false;
    foreach (var id in new[] { a, b })
        RuleConfiguration.SaveTile(RuleConfiguration.Unrestricted(id, new[] { id }));
    try
    {
        await WFCCore.GenerateAsync();
        var output = DataManager.GetOutputViewport(0, 0, 20, 20);
        Assert(output.Count == 400 && output.Values.Distinct().Count() == 1, "The configured self-only rules were ignored.");
        foreach (var id in new[] { a, b }) RuleConfiguration.SaveTile(new RuleTile(id));
        await WFCCore.CheckOutputChangeAsync(20, 0, 20, 20);
        Assert(DataManager.GetOutputViewport(20, 0, 20, 20).Values.All(id => id == output.Values.First()), "Editing rules changed an existing world.");
        await WFCCore.GenerateAsync();
        Assert(WFCCore.GenerationError != null && DataManager.GetTileCount() == 0, "Regenerate ignored the new contradictory rules.");
    }
    finally
    {
        foreach (var id in new[] { a, b }) RuleConfiguration.ResetTile(id);
        DataManager.tilePalette = palette;
        WFCCore.UseInput = true;
    }
});

passed += await ThesisChecks.RunAsync();
passed += await WorkspaceChecks.RunAsync();
passed += await StudyChecks.RunAsync();
Console.WriteLine($"Passed {passed} checks in {timer.ElapsedMilliseconds} ms.");

Dictionary<(int, int), Guid> Pattern(params Guid[] types) => types.Select((type, x) => new KeyValuePair<(int, int), Guid>((x, 0), type)).ToDictionary();

void Fill(InfiniteMapGenerator map, int x, int y, int width, int height)
{
    var result = map.EnsureViewport(x, y, width, height);
    Assert(result.Error == null, result.Error ?? "Unexpected failure.");
    for (int row = 0; row < height; row++)
    for (int column = 0; column < width; column++)
        Assert(map.Tiles.ContainsKey((x + column, y + row)), $"Viewport hole at ({x + column}, {y + row}).");
}

void ValidateAdjacency(IReadOnlyDictionary<(int X, int Y), Guid> output, Dictionary<(int, int), Guid> input)
{
    var allowed = new HashSet<(Guid, Guid)>();
    foreach (var (position, type) in input)
    foreach (var (dx, dy) in new[] { (1, 0), (0, 1) })
        if (input.TryGetValue((position.Item1 + dx, position.Item2 + dy), out var neighbor))
        {
            allowed.Add((type, neighbor));
            allowed.Add((neighbor, type));
        }

    foreach (var (position, type) in output)
    foreach (var (dx, dy) in new[] { (1, 0), (0, 1) })
        if (output.TryGetValue((position.X + dx, position.Y + dy), out var neighbor))
            Assert(allowed.Contains((type, neighbor)), $"Disallowed adjacency at {position}.");
}

void ValidateDirectional(IReadOnlyDictionary<(int X, int Y), Guid> output, Dictionary<(int, int), Guid> input)
{
    var directions = new[] { (-1, 0), (1, 0), (0, -1), (0, 1) };
    var allowed = new HashSet<(Guid, Guid, int)>();
    foreach (var (position, type) in input)
    for (int d = 0; d < 4; d++)
        if (input.TryGetValue((position.Item1 + directions[d].Item1, position.Item2 + directions[d].Item2), out var neighbor))
            allowed.Add((type, neighbor, d));
    foreach (var (position, type) in output)
    for (int d = 0; d < 4; d++)
        if (output.TryGetValue((position.X + directions[d].Item1, position.Y + directions[d].Item2), out var neighbor))
            Assert(allowed.Contains((type, neighbor, d)), $"Directional mismatch at {position}, direction {d}.");
}

void Check(string name, Action check)
{
    check();
    Console.WriteLine($"PASS {name}");
    passed++;
}

async Task CheckAsync(string name, Func<Task> check)
{
    await check();
    Console.WriteLine($"PASS {name}");
    passed++;
}

void Assert(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}


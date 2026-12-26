using System.Text.Json.Nodes;
using WaveFunctionCollapseWeb.Algorithm;
using WaveFunctionCollapseWeb.Data;
using WaveFunctionCollapseWeb.Models;

internal static class WorkspaceChecks
{
    public static async Task<int> RunAsync()
    {
        await Check("restoring a world's own route preserves its chunks", RestoreOwnRoute);
        await Check("failed chunks count toward the same limit on screen and on disk", RouteBudget);
        await Check("project reconstruction keeps every request beyond 500 published chunks", LongRoute);
        await Check("missing project metadata and malformed tiles leave the workspace intact", InvalidProjects);
        await Check("canceling a project replay preserves the active workspace", CanceledLoad);
        await Check("painting or erasing an unchanged cell leaves undo history alone", UnchangedStroke);
        await Check("turning off a custom rule resets both ends of a border", ResetRules);
        await Check("tile edits preserve identity and invalidate stale images", EditTile);
        return 8;
    }

    private static async Task Check(string name, Func<Task> test)
    {
        await test();
        Console.WriteLine($"PASS {name}");
    }

    private static DataManager Workspace()
    {
        var state = new DataManager();
        state.Start(Path.Combine(AppContext.BaseDirectory, "wwwroot"));
        return state;
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static async Task RestoreOwnRoute()
    {
        using var state = Workspace();
        state.TrySetSetting(Setting.Template, "River");
        var generator = state.Generator;
        await generator.GenerateAsync();
        await generator.CheckOutputChangeAsync(-20, 0, 20, 20);
        var original = state.OutputTiles.ToDictionary();
        await generator.RestoreWorldAsync(generator.Recipe, generator.Route, 50);
        Assert(generator.Route.Count == 2 && state.OutputTiles.Count == original.Count &&
            original.All(p => state.OutputTiles[p.Key] == p.Value), "Restoring from the current route lost the world.");
    }

    private static async Task RouteBudget()
    {
        using var state = Workspace();
        state.PaintInput((0, 0), state.tilePalette[0]); // No legal contacts, so no tile is committed.
        await state.Generator.GenerateAsync();
        for (int i = 0; i < 15; ++i)
            await state.Generator.CheckOutputChangeAsync(i * 120, 0, 120, 120);
        await state.Generator.CheckOutputChangeAsync(-120, 0, 120, 120);
        await state.Generator.CheckOutputChangeAsync(-200, 0, 80, 120);
        Assert(state.Generator.Statistics!.FailedChunks == 600, "Unexpected number of requested chunks.");

        int count = state.Generator.Route.Count;
        await state.Generator.CheckOutputChangeAsync(-201, 0, 2, 1);
        Assert(state.Generator.Route.Count == count && state.Generator.Statistics.FailedChunks == 600,
            "An oversized view changed the exploration route.");
        using var copy = Workspace();
        await copy.LoadProjectAsync(state.SaveProject());
        Assert(copy.Generator.Statistics!.FailedChunks == 600, "A route at the budget could not be restored.");
        await copy.Generator.CheckOutputChangeAsync(-201, 0, 2, 1);
        Assert(copy.Generator.Route.Count == count, "Loading a project reset its budget.");
    }

    private static async Task LongRoute()
    {
        using var state = Workspace();
        var id = state.tilePalette[0];
        var recipe = new WorldRecipe("uniform", new(), [new(0, 0, id), new(1, 0, id)], null, null);
        var route = Enumerable.Range(0, 15).Select(i => new ViewportRequest(i * 120, 0, 120, 120)).ToArray();
        await state.Generator.RestoreWorldAsync(recipe, route, 100);
        Assert(state.Generator.Route.SequenceEqual(route) && state.GetTileCount() == 540 * 400,
            "Reconstruction silently skipped a valid part of the route.");
    }

    private static async Task InvalidProjects()
    {
        using var state = Workspace();
        state.TrySetSetting(Setting.Template, "Coast");
        await state.Generator.GenerateAsync();
        var original = state.SaveProject();
        async Task Reject(Action<JsonObject> change)
        {
            var json = JsonNode.Parse(original)!.AsObject();
            change(json);
            try { await state.LoadProjectAsync(json.ToJsonString()); }
            catch (ArgumentException)
            {
                Assert(state.SaveProject() == original, "A rejected import changed a valid workspace.");
                return;
            }
            throw new InvalidOperationException("An incomplete or malformed project was accepted.");
        }

        foreach (var key in new[] { "Schema", "AlgorithmVersion", "Runtime", "Route" })
            await Reject(json => json.Remove(key));
        await Reject(json => json["Tiles"]![0]!["TextColor"] = null);
        await Reject(json => json["Tiles"]![0]!["Background"] = "red;display:none");
        await Reject(json => json["Tiles"]![0]!["Image"]!["Data"] = "");
        await Reject(json => json["Settings"]![Setting.Seed.ToString()] = new JsonArray(1, 2));
        await Reject(json => json["PlaybackProgress"] = 0);
    }

    private static async Task CanceledLoad()
    {
        using var state = Workspace();
        state.TrySetSetting(Setting.Template, "Forest");
        await state.Generator.GenerateAsync();
        var original = state.SaveProject();

        using var other = Workspace();
        other.TrySetSetting(Setting.Template, "River");
        await other.Generator.GenerateAsync();
        var project = JsonNode.Parse(other.SaveProject())!.AsObject();
        project["Route"] = new JsonArray(new JsonObject { ["X"] = 0, ["Y"] = 0, ["Width"] = 120, ["Height"] = 120 });
        using var cancellation = new CancellationTokenSource();
        var load = state.LoadProjectAsync(project.ToJsonString(), cancellation.Token);
        cancellation.Cancel();
        try { await load; }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Assert(state.SaveProject() == original && state.CanUndo, "Canceling lost the current world or undo history.");
            return;
        }
        throw new InvalidOperationException("A canceled import replaced the active project.");
    }

    private static Task UnchangedStroke()
    {
        using var state = Workspace();
        var brush = state.paintingTile.ID;
        state.BeginStroke();
        state.Eraser = true;
        state.PaintInput((0, 0), brush);
        Assert(!state.CanUndo, "Erasing an empty cell added an undo step.");
        state.SelectBrush(brush);
        state.BeginStroke();
        state.PaintInput((0, 0), brush);
        state.BeginStroke();
        state.PaintInput((0, 0), brush);
        state.UndoInput();
        Assert(state.InputTiles.Count == 0 && !state.CanUndo, "Undo stopped on an unchanged cell.");
        return Task.CompletedTask;
    }

    private static Task ResetRules()
    {
        using var state = Workspace();
        var a = state.tilePalette[0];
        var b = state.tilePalette[1];
        var c = state.tilePalette[2];
        var rules = state.Rules;
        var reverse = rules.Unrestricted(b, [a, b]);
        reverse.Weight = 3;
        rules.SaveTile(reverse);

        rules.SetNeighborWeight(a, b, 2.5f, state.tilePalette);
        rules.SetDirection(a, b, 0, false, state.tilePalette);
        rules.SetDirection(a, a, 2, false, state.tilePalette);
        var first = rules.ReadTile(a, state.tilePalette);
        var second = rules.ReadTile(b, state.tilePalette);
        Assert(first.AllowedNeighborsWeighted.Contains((b, 2.5f)) && second.AllowedNeighborsWeighted.Contains((a, 2.5f)),
            "The two sides of a weighted border disagree.");
        Assert(!first.AllowedNeighborsDirectional[0].Contains(b) && !second.AllowedNeighborsDirectional[1].Contains(a) &&
            !first.AllowedNeighborsDirectional[2].Contains(a) && !first.AllowedNeighborsDirectional[3].Contains(a),
            "Direction edits did not update opposite sides.");
        rules.SetNeighborWeight(a, b, 0, state.tilePalette);
        rules.ResetTile(a);
        var neighbor = rules.SnapshotTiles([a, b, c]).Single(r => r.ID == b);
        Assert(!rules.HasTileRule(a) && neighbor.AllowedNeighbors.Contains(a) &&
            neighbor.AllowedNeighborsWeighted.Contains((a, 1f)) && neighbor.AllowedNeighborsDirectional.All(d => d.Contains(a)),
            "A reciprocal restriction survived a rule reset.");
        Assert(!neighbor.AllowedNeighbors.Contains(c) && neighbor.Weight == 3, "Reset changed an unrelated rule.");
        return Task.CompletedTask;
    }

    private static Task EditTile()
    {
        using var state = Workspace();
        var id = state.paintingTile.ID;
        var images = new TileImageRegistry();
        state.AttachImages(images);
        Assert(images.TryGet(state.WorkspaceId, id, out _), "The initial tile image was not published.");
        var oldUrl = state.ImageUrl(id);
        var replacement = new Tile { Name = "Meadow" };
        Assert(state.EditTileInDatabase(id, replacement) && replacement.ID == id && state.paintingTile.ID == id,
            "An edit changed the catalog key.");
        Assert(!images.TryGet(state.WorkspaceId, id, out _) && state.ImageUrl(id) != oldUrl,
            "The removed image was still available after editing.");
        try { state.AddTileToDatabase(new Tile { Name = "Duplicate" }, id); }
        catch (ArgumentException)
        {
            Assert(state.GetTileFromDb(id).Name == "Meadow", "A duplicate ID replaced another tile.");
            return Task.CompletedTask;
        }
        throw new InvalidOperationException("Adding a duplicate tile ID appeared to succeed.");
    }
}

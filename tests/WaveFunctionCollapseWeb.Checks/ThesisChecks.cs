using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using WaveFunctionCollapseWeb.Algorithm;
using WaveFunctionCollapseWeb.Controllers;
using WaveFunctionCollapseWeb.Data;
using WaveFunctionCollapseWeb.Models;

internal static class ThesisChecks
{
    private static DataManager Workspace()
    {
        var state = new DataManager();
        state.Start(Path.Combine(AppContext.BaseDirectory, "wwwroot"));
        return state;
    }
    private static void Assert(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    private static void Reject(Action action)
    {
        try { action(); } catch (ArgumentException) { return; }
        throw new InvalidOperationException("Invalid input was accepted.");
    }
    public static async Task<int> RunAsync()
    {
        int count = 0;
        async Task Check(string name, Func<Task> action)
        { await action(); Console.WriteLine($"PASS {name}"); count++; }

        await Check("workspaces isolate catalog, rules, generation, settings, and image capabilities", async () =>
        {
            using var first = Workspace(); using var second = Workspace();
            var images = new TileImageRegistry(); first.AttachImages(images); second.AttachImages(images);
            var a = first.tilePalette[0]; var b = second.tilePalette[0];
            first.EditTileInDatabase(a, first.GetTileFromDb(a)); second.EditTileInDatabase(b, second.GetTileFromDb(b));
            first.TrySetSetting(Setting.Seed, "private seed");
            first.TrySetSetting(Setting.Template, "Coast");
            first.Rules.SaveTile(new RuleTile(a));
            await first.Generator.GenerateAsync();
            Assert(second.Generator.Seed != first.Generator.Seed && second.InputTiles.Count == 0 && second.OutputTiles.Count == 0 && !second.Rules.HasTileRule(a), "Workspace state leaked.");
            var controller = new ApiController(images);
            Assert(controller.TileImage(first.WorkspaceId,a) is FileContentResult && controller.TileImage(second.WorkspaceId,a) is NotFoundResult, "Image ownership leaked.");
            first.Dispose();
            Assert(controller.TileImage(first.WorkspaceId,a) is NotFoundResult && controller.TileImage(second.WorkspaceId,b) is FileContentResult, "Workspace disposal removed the wrong images.");
        });
        await Check("tile names and actual image data are validated", () =>
        {
            using var state = Workspace();
            Reject(() => state.AddTileToDatabase(new Tile { Name=" grass " }));
            Reject(() => state.AddTileToDatabase(new Tile { Name="  " }));
            Reject(() => state.AddTileToDatabase(new Tile { Name=new string('x',81) }));
            Reject(() => TileImages.Validate("pretend PNG"u8.ToArray()));
            var bytes = state.GetTileFromDb(state.tilePalette[0]).Image.Data!;
            var valid = TileImages.Validate(bytes);
            Assert(valid.DataType == "image/png" && valid.Data is { Length: > 8 }, "Valid image rejected.");
            Reject(() => TileImages.Validate(bytes.Take(32).ToArray()));
            return Task.CompletedTask;
        });
        await Check("erase, clear, undo, and deletion repair all tile references", async () =>
        {
            using var state = Workspace(); var id = state.tilePalette[0];
            state.BeginStroke(); state.PaintInput((0,0),id); state.PaintInput((1,0),id);
            state.BeginStroke(); state.Eraser=true; state.PaintInput((0,0),id);
            Assert(state.InputTiles.Count == 1,"Eraser failed."); state.UndoInput();
            Assert(state.InputTiles.Count == 2,"Stroke undo failed."); state.ClearInput(); state.UndoInput();
            Assert(state.InputTiles.Count == 2,"Clear undo failed."); state.Eraser=false;
            state.Rules.SaveTile(state.Rules.Unrestricted(state.tilePalette[1], state.tilePalette));
            await state.Generator.GenerateAsync(); await state.DeleteTileAsync(id);
            Assert(!state.tileDatabase.ContainsKey(id) && !state.tilePalette.Contains(id) && state.paintingTile.ID != id && !state.InputTiles.Values.Contains(id),"Editor retains deleted tile.");
            Assert(state.Rules.CustomTiles().All(r=>!r.AllowedNeighbors.Contains(id) && r.AllowedNeighborsDirectional.All(d=>!d.Contains(id)) && r.AllowedNeighborsWeighted.All(p=>p.Item1!=id)),"Rules retain deleted tile.");
            Assert(state.Rules.SnapshotBiomes().All(b=>!b.Tiles.Contains(id)) && state.OutputTiles.Count==0 && state.Generator.Recipe==null,"Biome or world retains deleted tile.");
            Reject(() => state.CreateTemplate("Coast"));
            using var templated = Workspace();
            var retained = templated.tilePalette[1];
            templated.BeginStroke(); templated.PaintInput((2,2), retained);
            templated.TrySetSetting(Setting.Template, "Coast");
            await templated.DeleteTileAsync(templated.tileDatabase.Values.Single(t=>t.Name=="Grass").ID);
            templated.TrySetSetting(Setting.Template, "None");
            Assert(templated.InputTiles.Count==1 && templated.InputTiles[(2,2)]==retained,"Deleting another tile lost the saved manual drawing.");
        });
        await Check("template palettes survive deletion, small catalogs and project reload", async () =>
        {
            using var state = Workspace();
            using var restored = Workspace();
            foreach (string name in new[] { "Rock", "Tree", "Road", "Building" })
            {
                var removed = state.tileDatabase.Values.Single(t => t.Name == name).ID;
                await state.DeleteTileAsync(removed);
                Assert(state.TrySetSetting(Setting.Template, "River"), "Deleting an unrelated tile disabled River.");
                Assert(state.tilePalette.Length == 5 && state.tilePalette.All(id => state.GetTileFromDb(id).ID == id),
                    "Template left a dangling palette reference.");
                await restored.LoadProjectAsync(state.SaveProject());
                Assert(restored.tilePalette.SequenceEqual(state.tilePalette) && !restored.AvailableTemplates.Contains("Forest"),
                    "Reload lost the palette or reenabled a missing template.");
                Reject(() => restored.CreateTemplate("Forest"));
                state.TrySetSetting(Setting.Template, "None");
            }
        });
        await Check("undo retains the active template and previous manual workspace", async () =>
        {
            using var state = Workspace();
            state.offsetX = -2; state.offsetY = 3; state.width = 11; state.height = 9;
            var palette = state.tilePalette.ToArray();
            state.paintingTile = state.GetTileFromDb(palette[1]);
            state.BeginStroke(); state.PaintInput((-2,3), palette[1]);
            state.TrySetSetting(Setting.Template, "River");
            var river = state.InputTiles.ToDictionary();
            state.BeginStroke(); state.PaintInput((2,0), state.paintingTile.ID);
            state.UndoInput();
            Assert(Equals(state.settings[Setting.Template], "River") && river.All(p => state.InputTiles[p.Key] == p.Value),
                "Undo dropped template state.");
            using var copy = Workspace();
            await copy.LoadProjectAsync(state.SaveProject());
            foreach (var editor in new[] { state, copy })
            {
                editor.TrySetSetting(Setting.Template, "None");
                Assert(editor.InputTiles.Count == 1 && editor.InputTiles[(-2,3)] == palette[1] &&
                    (editor.offsetX,editor.offsetY,editor.width,editor.height) == (-2,3,11,9) &&
                    editor.tilePalette.SequenceEqual(palette) && editor.paintingTile.ID == palette[1],
                    "Returning to None lost the manual workspace.");
                editor.UndoInput();
                Assert(Equals(editor.settings[Setting.Template], "River") && editor.InputTiles.Count == 64, "Undo of template switch failed.");
            }
        });
        await Check("manual coastal input produces mixed biome chunks with the default seed", async () =>
        {
            using var state = Workspace();
            var ids = state.tileDatabase.Values.ToDictionary(t => t.Name, t => t.ID);
            var coast = new[] { ids["Grass"], ids["Grass"], ids["Sand"], ids["Sand"], ids["Water"], ids["Water"] };
            state.BeginStroke();
            for (int y = 0; y < 2; y++)
            for (int x = 0; x < coast.Length; x++)
                state.PaintInput((x, y), coast[x]);
            state.TrySetSetting(Setting.Biomes, true);
            await state.Generator.GenerateAsync();
            await state.Generator.CheckOutputChangeAsync(-20, -120, 60, 128);

            const int size = InfiniteMapGenerator.ChunkSize;
            var chunks = state.OutputTiles.GroupBy(t => (InfiniteMapGenerator.ChunkCoordinate(t.Key.Item1), InfiniteMapGenerator.ChunkCoordinate(t.Key.Item2))).ToArray();
            Assert(state.Generator.GenerationError == null && chunks.Length == 21 && chunks.All(c => c.Count() == size * size), "Coastal generation left holes.");
            int uniform = chunks.Count(c => c.Select(t => t.Value).Distinct().Count() == 1);
            Assert(uniform == 0, $"{uniform} of the {chunks.Length} coastal chunks contained only one terrain type.");
            Assert(state.OutputTiles.Values.ToHashSet().SetEquals(coast), "The coastal world lost a terrain type.");
            foreach (var ((x, y), _) in state.OutputTiles.Where(t => t.Value == ids["Grass"]))
                foreach (var neighbor in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
                    Assert(state.OutputTiles.GetValueOrDefault(neighbor) != ids["Water"], "Grass touched water across a tile or chunk border.");

            using var restored = Workspace();
            await restored.LoadProjectAsync(state.SaveProject());
            Assert(state.OutputTiles.Count == restored.OutputTiles.Count && state.OutputTiles.All(t => restored.OutputTiles[t.Key] == t.Value), "The saved biome map changed on load.");

            var explicitRecipe = state.Generator.Recipe! with { Biomes = state.Rules.SnapshotBiomes() };
            await restored.Generator.RestoreWorldAsync(explicitRecipe, state.Generator.Route, 100);
            // Algorithm 2.1 golden location for the explicit, unfiltered recipe.
            // Version 2.0 project imports are rejected, not silently regenerated.
            Assert(restored.OutputTiles.Where(t => InfiniteMapGenerator.ChunkCoordinate(t.Key.Item1) == 1 &&
                InfiniteMapGenerator.ChunkCoordinate(t.Key.Item2) == -4).Count(t => t.Value == ids["Grass"]) == size * size,
                "Replaying the explicit biome recipe changed its version 2.1 grass region.");
        });
        await Check("sample biome selection preserves authored terrain and biome borders", () =>
        {
            using var state = Workspace();
            var ids = state.tileDatabase.Values.ToDictionary(t => t.Name, t => t.ID);
            var rules = state.Rules;
            var forest = rules.SnapshotBiomes().Single(b => b.Name == "Forest");
            forest.Tiles = [ids["Grass"]];
            rules.SaveBiome(forest);
            var city = rules.SnapshotBiomes().Single(b => b.Name == "City");
            city.AllowedNeighbors = [city.ID];
            rules.SaveBiome(city);

            var coast = rules.BiomesForSample([ids["Grass"], ids["Sand"], ids["Water"]]);
            Assert(coast.Any(b => b.ID == forest.ID), "An explicitly single-tile biome was removed.");
            Assert(coast.Any(b => b.ID == city.ID), "A biome with unique border permissions was removed.");
            var water = rules.BiomesForSample([ids["Water"]]);
            Assert(water.Length == 1 && water[0].Tiles.SetEquals([ids["Water"]]), "A single-terrain sample became unusable.");
            Assert(rules.SnapshotBiomes().Single(b => b.ID == city.ID).Tiles.Count == 3, "Projection modified the editable biome catalog.");
            return Task.CompletedTask;
        });
        await Check("project round trip retains original recipe, route, edits, weights, and replay", async () =>
        {
            using var source = Workspace(); using var restored = Workspace();
            source.BeginStroke(); source.PaintInput((0,0), source.tilePalette[0]);
            source.TrySetSetting(Setting.Template, "Coast"); source.TrySetSetting(Setting.Seed, "round-trip");
            source.Generator.CaptureTrace = true; source.Generator.Recovery = RecoveryStrategy.Backtracking;
            await source.Generator.GenerateAsync();
            await source.Generator.CheckOutputChangeAsync(-20,0,20,20);
            await source.Generator.CheckOutputChangeAsync(20,20,20,20);
            source.SetOutputTimeValue(43);
            var original = source.OutputTiles.ToDictionary();
            source.TrySetSetting(Setting.Seed, "edited later");
            source.BeginStroke(); source.PaintInput((99,99),source.tilePalette[1]);
            var rule=source.Rules.Unrestricted(source.tilePalette[0],source.tilePalette);
            rule.Weight=3.5; rule.AllowedNeighborsWeighted=[(source.tilePalette[1],2.75f)]; source.Rules.SaveTile(rule);
            await restored.LoadProjectAsync(source.SaveProject());
            Assert(original.Count==restored.OutputTiles.Count && original.All(p=>restored.OutputTiles[p.Key]==p.Value),"Reconstruction changed generated tiles.");
            Assert(restored.Generator.Recipe!.Seed=="round-trip" && restored.Generator.Seed=="edited later" && restored.InputTiles.ContainsKey((99,99)),"Current edits replaced frozen generation settings.");
            Assert(restored.Generator.Route.SequenceEqual(source.Generator.Route) && restored.OutputTimeValue==43,"Route or replay changed.");
            Assert(restored.Rules.CustomTiles().Single().AllowedNeighborsWeighted.Single().Item2==2.75f,"Tuple weights did not round trip.");
            await source.Generator.CheckOutputChangeAsync(0,-20,20,20); await restored.Generator.CheckOutputChangeAsync(0,-20,20,20);
            Assert(source.OutputTiles.All(p=>restored.OutputTiles[p.Key]==p.Value),"Restored world extension diverged.");
            restored.TrySetSetting(Setting.Template, "None");
            Assert(restored.InputTiles.Count==1 && restored.InputTiles.ContainsKey((0,0)),"Original manual drawing was lost.");
        });
        await Check("reset and empty-world restore clear output, diagnostics, and stale errors", async () =>
        {
            using var state = Workspace();
            state.TrySetSetting(Setting.Template, "Coast");
            state.Generator.CaptureTrace = true;
            await state.Generator.GenerateAsync();
            Assert(state.OutputTiles.Count > 0 && state.Generator.Trace.Count > 0, "Test world was not generated.");

            await state.Generator.ResetAsync();
            Assert(state.OutputTiles.Count == 0 && !state.Generator.HasGeneratedMap && state.Generator.Recipe == null &&
                state.Generator.Route.Count == 0 && state.Generator.Trace.Count == 0 && !state.Generator.TraceTruncated &&
                state.GenerationStepCount == 0 && state.OutputTimeValue == 100, "Reset retained world state.");

            state.ClearInput();
            await state.Generator.GenerateAsync();
            Assert(state.Generator.GenerationError != null, "Empty input did not produce an error.");
            await state.Generator.RestoreWorldAsync(null, [], 43);
            Assert(state.Generator.GenerationError == null && state.OutputTimeValue == 43 && state.OutputTiles.Count == 0,
                "Restoring an empty world retained an old error or ignored the saved replay position.");
        });
        await Check("timed replay restores exact placements and imports legacy slider-only projects", async () =>
        {
            using var state = Workspace(); using var restored = Workspace();
            state.TrySetSetting(Setting.Template, "River"); state.TrySetSetting(Setting.Instructions, "Directional");
            await state.Generator.GenerateAsync();
            state.BeginPlayback(); state.AdvancePlayback(TimeSpan.FromSeconds(2), 100);
            Assert(state.VisibleGenerationStepCount == 200 && state.OutputTimeValue == 50, "Unexpected playback fixture.");
            var saved = state.SaveProject();
            await restored.LoadProjectAsync(saved);
            var visible = restored.GetOutputViewport(0,0,20,20);
            Assert(!restored.IsPlaybackRunning && restored.VisibleGenerationStepCount == 200 && visible.Count == 200 &&
                state.GetOutputViewport(0,0,20,20).All(p => visible[p.Key] == p.Value), "Replay lost placements during import.");
            var legacy = System.Text.Json.Nodes.JsonNode.Parse(saved)!.AsObject();
            legacy.Remove("PlaybackProgress"); legacy["AlgorithmVersion"] = "2.1";
            await restored.LoadProjectAsync(legacy.ToJsonString());
            Assert(restored.VisibleGenerationStepCount == 197 && restored.OutputTimeValue == 50,
                "Legacy slider position changed.");
        });
        await Check("invalid project imports are rejected before workspace mutation", async () =>
        {
            using var state=Workspace(); string original=state.SaveProject();
            async Task Invalid(Action<ProjectDocument> change)
            {
                var document=JsonSerializer.Deserialize<ProjectDocument>(original,WaveFunctionCollapseWeb.Data.DataManager.ProjectJson)!; change(document);
                try { await state.LoadProjectAsync(JsonSerializer.Serialize(document,WaveFunctionCollapseWeb.Data.DataManager.ProjectJson)); }
                catch(ArgumentException) { Assert(state.SaveProject()==original,"Rejected import changed the workspace."); return; }
                throw new InvalidOperationException("Invalid project accepted.");
            }
            await Invalid(d=>d.Input=d.Input with{Cells=[new(0,0,Guid.NewGuid())]});
            await Invalid(d=>d.Rules=[null!]);
            await Invalid(d=>d.Tiles[0].Image.Data="fake image"u8.ToArray());
            await Invalid(d=>d.Settings[10]=JsonSerializer.SerializeToElement("invalid"));
            await Invalid(d=>d.PlaybackProgress=1.01);
            await Invalid(d=>d.PlaybackProgress=-0.1);
            await Invalid(d=>d.Schema=999);
            await Invalid(d=>d.AlgorithmVersion="2.0");
            await Invalid(d=>d.Runtime="99.0.0");
            await Invalid(d=>d.Tiles[1].Name=d.Tiles[0].Name);
        });
        await Check("solver trace exposes domains, propagation, observation, and contradictions", () =>
        {
            using var state=Workspace();
            var sample=state.CreateTemplate("Coast").Tiles;
            var traced=new InfiniteMapGenerator(sample,"trace",new(CaptureTrace:true));
            var plain=new InfiniteMapGenerator(sample,"trace");
            var result=traced.EnsureViewport(0,0,20,20); plain.EnsureViewport(0,0,20,20);
            Assert(result.Error==null && traced.Tiles.All(p=>plain.Tiles[p.Key]==p.Value),"Tracing changed output.");
            foreach(string kind in new[]{"Initialize","Observe","Collapse","Propagate"}) Assert(traced.Trace.Any(s=>s.Kind==kind),$"Missing {kind} event.");
            Assert(traced.Trace.Where(s=>s.Kind=="Observe").All(s=>double.IsFinite(s.Entropy)&&s.Entropy>=0),"Invalid entropy.");
            var impossible=new InfiniteMapGenerator(new Dictionary<(int,int),Guid>{[(0,0)]=state.tilePalette[0]},"bad",new(CaptureTrace:true));
            impossible.EnsureViewport(0,0,20,20);
            Assert(impossible.Trace.Any(s=>s.Kind=="Contradiction"&&s.Possibilities.Length==0),"Missing contradiction event.");
            Assert(impossible.Statistics.Attempts == 1 && impossible.Statistics.Decisions == 0,
                "Initial propagation retried a fixed contradiction.");
            return Task.CompletedTask;
        });
        await Check("bounded backtracking recovers contradictions and preserves committed seams", () =>
        {
            var types=Enumerable.Range(1,5).Select(n=>new Guid(n,0,0,new byte[8])).ToArray();
            int[] fixture=[3,4,3,2,1,2,4,2,4,1,1,2,3,2,4,0];
            var sample=fixture.Select((n,i)=>new KeyValuePair<(int,int),Guid>((i%4,i/4),types[n])).ToDictionary();
            var options=new GenerationOptions(TileInstructionMode.Directional,CollapseStrategy.Entropy,RecoveryStrategy.Backtracking,100,true);
            var map=new InfiniteMapGenerator(sample,"recovery",options);
            var result=map.EnsureViewport(0,0,20,20);
            Assert(result.Error==null && map.Statistics.Backtracks>0 && map.Statistics.Attempts==1,"Fixture did not recover within its first attempt.");
            Assert(result.History.Count==400 && result.History.Select(p=>p.Position).Distinct().Count()==400 && result.History.All(p=>map.Tiles[p.Position]==p.TileId),"Rolled-back choices leaked into placement history.");
            Assert(map.Trace.Any(s=>s.Kind=="Backtrack") && map.Trace.Any(s=>s.Kind=="Contradiction"),"Recovery trace is incomplete.");
            Assert(!map.TraceTruncated && map.Trace.Count(s => s.Kind == "Backtrack") == map.Statistics.Backtracks,
                "Each rollback must produce one trace event.");
            foreach (var index in Enumerable.Range(0, map.Trace.Count).Where(i => map.Trace[i].Kind == "Backtrack"))
            {
                int prefix = map.Trace[index].RestorePrefixLength ?? throw new InvalidOperationException("Missing restore target.");
                var original = SolverStep.DomainsAt(map.Trace, prefix - 1);
                var restored = SolverStep.DomainsAt(map.Trace, index);
                Assert(original.Count == 400 && restored.Count == 400 &&
                    original.All(p => restored[p.Key].Possibilities.SequenceEqual(p.Value.Possibilities)),
                    "Rollback exposed a partially restored domain grid.");
            }
            var final = SolverStep.DomainsAt(map.Trace, map.Trace.Count - 1);
            Assert(map.Tiles.All(p => final[p.Key].Possibilities.Single() == p.Value), "Final trace disagrees with the map.");
            var before=map.Tiles.ToDictionary(); map.EnsureViewport(20,0,20,20);
            Assert(before.All(p=>map.Tiles[p.Key]==p.Value),"Backtracking rewrote a committed chunk.");
            Assert(Experiments.Measure(map.Tiles,map.DescribeRules(),TileInstructionMode.Directional).Violations==0,"Recovery produced invalid seams.");
            var bounded=new InfiniteMapGenerator(sample,"recovery",options with{BacktrackLimit=2}); bounded.EnsureViewport(0,0,20,20);
            Assert(bounded.Statistics.Backtracks<=2*bounded.Statistics.Attempts && bounded.Statistics.Attempts<=8,"Recovery exceeded its budget.");
            var disabled=new InfiniteMapGenerator(sample,"recovery",options with{BacktrackLimit=0}); disabled.EnsureViewport(0,0,20,20);
            Assert(disabled.Statistics.Backtracks==0,"Zero backtrack budget ignored.");
            return Task.CompletedTask;
        });
        await Check("experiment matrix exports metrics and visits every chunk after failures", async () =>
        {
            var id=Guid.Parse("00000000-0000-0000-0000-000000000001");
            var input=new[]{new MapCell(0,0,id),new MapCell(1,0,id),new MapCell(0,1,id),new MapCell(1,1,id)};
            var results=await Experiments.RunAsync([new("uniform",input)],new(1,[40]));
            Assert(results.Count==19 && results.All(r=>r.Success&&r.CachedTiles==1600&&r.AdjacencyViolations==0&&r.Regions==1&&r.LargestRegionFraction==1),"Experiment matrix or quality metrics incorrect.");
            Assert(results.All(r=>r.AllocatedBytes>0 && r.Milliseconds>=0),"Missing resource measurements.");
            var failed=await Experiments.RunAsync([new("isolated",[input[0]])],new(1,[40],false,false));
            Assert(failed.Count==9 && failed.All(r=>!r.Success&&r.Attempts==4&&r.Error!=null),"Failed runs skipped route chunks or retried a fixed contradiction.");
            var csv=Experiments.Csv(results);
            Assert(csv.Contains("algorithm_version,runtime,build")&&csv.Contains("allocated_bytes")&&csv.Split('\n',StringSplitOptions.RemoveEmptyEntries).Length==20,"CSV incomplete.");
            using var cancelled=new CancellationTokenSource(); cancelled.Cancel();
            try { await Experiments.RunAsync([new("cancel",input)],new(1,[20]),cancellation:cancelled.Token); }
            catch(OperationCanceledException) { return; }
            throw new InvalidOperationException("Experiment cancellation ignored.");
        });
        return count;
    }
}


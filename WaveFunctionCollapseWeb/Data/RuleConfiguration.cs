using WaveFunctionCollapseWeb.Models;

namespace WaveFunctionCollapseWeb.Data;

// Editable configuration is copied when generating, so edits cannot change a running world.
public class RuleConfiguration
{
    private readonly object sync = new();
    private readonly Dictionary<Guid, RuleTile> tileRules = new();
    private readonly List<BiomeDefinition> biomes = new();

    public RuleTile[] SnapshotTiles(IEnumerable<Guid> ids)
    {
        var types = ids.Distinct().ToArray();
        lock (sync)
            return types.Select(id => CopyRule(id, types)).ToArray();
    }

    public RuleTile Unrestricted(Guid id, IEnumerable<Guid> types)
    {
        var neighbors = types.ToHashSet();
        return new RuleTile(id)
        {
            AllowedNeighbors = neighbors,
            AllowedNeighborsWeighted = neighbors.Select(n => (n, 1f)).ToHashSet(),
            AllowedNeighborsDirectional = Enumerable.Range(0, 4).Select(_ => new HashSet<Guid>(neighbors)).ToArray()
        };
    }

    public RuleTile ReadTile(Guid id, IEnumerable<Guid> catalog)
    {
        lock (sync) return CopyRule(id, catalog);
    }

    private RuleTile CopyRule(Guid id, IEnumerable<Guid> catalog) =>
        tileRules.TryGetValue(id, out var rule) ? rule.Copy() : Unrestricted(id, catalog);

    public bool HasTileRule(Guid id) { lock (sync) return tileRules.ContainsKey(id); }
    public void SaveTile(RuleTile rule) { lock (sync) tileRules[rule.ID] = rule.Copy(); }

    // The editor treats a border as a single choice. Update both ends under
    // the same lock so generation always takes a consistent snapshot.
    public void SetNeighborWeight(Guid tile, Guid neighbor, float weight, IEnumerable<Guid> catalog)
    {
        if (!float.IsFinite(weight) || weight < 0) throw new ArgumentOutOfRangeException(nameof(weight));
        lock (sync)
        {
            SetWeight(EditRule(tile, catalog), neighbor, weight);
            if (tile != neighbor) SetWeight(EditRule(neighbor, catalog), tile, weight);
        }
    }

    public void SetDirection(Guid tile, Guid neighbor, int direction, bool allowed, IEnumerable<Guid> catalog)
    {
        lock (sync)
        {
            Set(EditRule(tile, catalog).AllowedNeighborsDirectional[direction], neighbor, allowed);
            Set(EditRule(neighbor, catalog).AllowedNeighborsDirectional[direction ^ 1], tile, allowed);
        }
    }

    private RuleTile EditRule(Guid id, IEnumerable<Guid> catalog)
    {
        if (!tileRules.TryGetValue(id, out var rule))
            tileRules[id] = rule = Unrestricted(id, catalog);
        return rule;
    }

    private static void SetWeight(RuleTile rule, Guid neighbor, float weight)
    {
        Set(rule.AllowedNeighbors, neighbor, weight > 0);
        rule.AllowedNeighborsWeighted.RemoveWhere(pair => pair.Item1 == neighbor);
        if (weight > 0) rule.AllowedNeighborsWeighted.Add((neighbor, weight));
    }

    private static void Set(HashSet<Guid> neighbors, Guid id, bool allowed)
    {
        if (allowed) neighbors.Add(id);
        else neighbors.Remove(id);
    }

    public void ResetTile(Guid id)
    {
        lock (sync)
        {
            if (!tileRules.Remove(id)) return;
            foreach (var neighbor in tileRules.Values)
            {
                SetWeight(neighbor, id, 1);
                foreach (var direction in neighbor.AllowedNeighborsDirectional)
                    direction.Add(id);
            }
        }
    }

    public RuleTile[] CustomTiles() { lock (sync) return tileRules.Values.Select(r => r.Copy()).ToArray(); }
    public void Replace(IEnumerable<RuleTile> rules, IEnumerable<BiomeDefinition> definitions)
    {
        lock (sync)
        {
            tileRules.Clear();
            foreach (var rule in rules) tileRules[rule.ID] = rule.Copy();
            biomes.Clear();
            biomes.AddRange(definitions.Select(b => b.Copy()));
        }
    }

    public void RemoveTile(Guid id)
    {
        lock (sync)
        {
            tileRules.Remove(id);
            foreach (var rule in tileRules.Values)
            {
                SetWeight(rule, id, 0);
                foreach (var direction in rule.AllowedNeighborsDirectional) direction.Remove(id);
            }
            foreach (var biome in biomes) biome.Tiles.Remove(id);
        }
    }

    public BiomeDefinition[] SnapshotBiomes() { lock (sync) return biomes.Select(b => b.Copy()).ToArray(); }
    public BiomeDefinition[] BiomesForSample(IEnumerable<Guid> tiles)
    {
        var sample = tiles.ToHashSet();
        var configured = SnapshotBiomes();
        var originallyMixed = configured.Where(b => b.Tiles.Count > 1).ToArray();
        foreach (var biome in configured)
            biome.Tiles.IntersectWith(sample);

        // A forest reduced to grass can be covered by plains. Keep deliberate single-tile
        // biomes and any region whose tile or permitted borders have no replacement.
        var mixed = configured.Where(b => b.Tiles.Count > 1 && b.AllowedNeighbors.Contains(b.ID)).ToArray();
        foreach (var biome in originallyMixed.Where(b => b.Tiles.Count == 1))
        {
            var neighbors = configured.Where(n => n.Tiles.Count > 0 && biome.AllowedNeighbors.Contains(n.ID) && n.AllowedNeighbors.Contains(biome.ID));
            if (mixed.Any(other => other.Tiles.IsSupersetOf(biome.Tiles) &&
                neighbors.All(n => other.AllowedNeighbors.Contains(n.ID) && n.AllowedNeighbors.Contains(other.ID))))
                biome.Tiles.Clear();
        }

        var active = configured.Where(b => b.Tiles.Count > 0).ToArray();
        var activeIds = active.Select(b => b.ID).ToHashSet();
        foreach (var biome in active)
            biome.AllowedNeighbors.IntersectWith(activeIds);
        return active;
    }

    public void SaveBiome(BiomeDefinition biome)
    {
        lock (sync)
        {
            int index = biomes.FindIndex(b => b.ID == biome.ID);
            if (index < 0) biomes.Add(biome.Copy());
            else biomes[index] = biome.Copy();
        }
    }

    public void SetBiomeNeighbor(Guid id, Guid neighbor, bool allowed)
    {
        lock (sync)
        {
            var selected = biomes.Single(b => b.ID == id);
            var other = biomes.Single(b => b.ID == neighbor);
            Set(selected.AllowedNeighbors, neighbor, allowed);
            Set(other.AllowedNeighbors, id, allowed);
        }
    }

    public void RemoveBiome(Guid id)
    {
        lock (sync)
        {
            biomes.RemoveAll(b => b.ID == id);
            foreach (var biome in biomes)
                biome.AllowedNeighbors.Remove(id);
        }
    }

    public void InitializeBiomes(IReadOnlyDictionary<string, Guid> ids)
    {
        lock (sync)
        {
            if (biomes.Count != 0) return;
            var plains = new BiomeDefinition { Name = "Plains", Tiles = new() { ids["Grass"], ids["Rock"], ids["Sand"] } };
            var forest = new BiomeDefinition { Name = "Forest", Tiles = new() { ids["Grass"], ids["Tree"], ids["Rock"] } };
            var water = new BiomeDefinition { Name = "Water", Tiles = new() { ids["Water"], ids["Sand"] } };
            var city = new BiomeDefinition { Name = "City", Tiles = new() { ids["Road"], ids["Building"], ids["Grass"] } };
            plains.AllowedNeighbors.UnionWith(new[] { plains.ID, forest.ID, water.ID, city.ID });
            forest.AllowedNeighbors.UnionWith(new[] { forest.ID, plains.ID });
            water.AllowedNeighbors.UnionWith(new[] { water.ID, plains.ID });
            city.AllowedNeighbors.UnionWith(new[] { city.ID, plains.ID });
            biomes.AddRange(new[] { plains, forest, water, city });
        }
    }
}

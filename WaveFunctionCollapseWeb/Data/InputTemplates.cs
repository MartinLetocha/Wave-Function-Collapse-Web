namespace WaveFunctionCollapseWeb.Data;

public sealed record InputTemplate(Dictionary<(int, int), Guid> Tiles, int Width, int Height);

public static class InputTemplates
{
    private static readonly Dictionary<string, string[]> Patterns = new()
    {
        ["City"] = ["DDDDDDDD", "DBBDGGGD", "DBBDGGGD", "DDDDDDDD", "DBBDBBBD", "DBBDBBBD", "DDDDDDDD", "DDDDDDDD"],
        ["Forest"] = ["GGGGGGGG", "GGTTTGGG", "GTTTTTGG", "GTTTTTGG", "GGTTTGGG", "GGGGRRGG", "GGGGRRGG", "GGGGGGGG"],
        ["Plains"] = ["GGGGGGGG", "GGGGGGGG", "GGRRGGGG", "GGRRGGGG", "GGGGGTTG", "GGGGGTTG", "SSGGGGGG", "SSGGGGGG"],
        ["Coast"] = ["GGSSWWWW", "GGSSWWWW", "GGGSSWWW", "GGGSSWWW", "GGGGSSWW", "GGGGSSWW", "GGSSWWWW", "GGSSWWWW"],
        ["River"] = ["GGSWWSGG", "GGSWWSGG", "GGSWWSGG", "GGSWWSGG", "GGSWWSGG", "GGSWWSGG", "GGSWWSGG", "GGSWWSGG"],
    };

    private static readonly Dictionary<char, string> Legend = new()
    {
        ['G'] = "Grass", ['R'] = "Rock", ['S'] = "Sand", ['W'] = "Water", ['T'] = "Tree",
        ['D'] = "Road", ['B'] = "Building"
    };

    public static IReadOnlyList<string> Names { get; } = Patterns.Keys.Prepend("None").ToList().AsReadOnly();

    public static bool CanCreate(string name, IReadOnlyDictionary<string, Guid> tileIds) =>
        Patterns.TryGetValue(name, out var rows) && rows.All(row => row.All(c => tileIds.ContainsKey(Legend[c])));

    public static InputTemplate Create(string name, IReadOnlyDictionary<string, Guid> tileIds)
    {
        if (!Patterns.TryGetValue(name, out var rows))
            throw new ArgumentException("Unknown input template.", nameof(name));

        var tiles = new Dictionary<(int, int), Guid>();
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
        {
            string tileName = Legend[rows[y][x]];
            if (!tileIds.TryGetValue(tileName, out var id))
                throw new ArgumentException($"The {name} template needs the deleted {tileName} tile.");
            tiles[(x, y)] = id;
        }
        return new InputTemplate(tiles, rows[0].Length, rows.Length);
    }
}

namespace WaveFunctionCollapseWeb.Data;

public sealed record InputTemplate(Dictionary<(int, int), Guid> Tiles, int Width, int Height);

public static class InputTemplates
{
    public static IReadOnlyList<string> Names { get; } = Array.AsReadOnly(new[] { "None", "City", "Forest", "Plains", "Coast", "River" });

    public static InputTemplate Create(string name, IReadOnlyDictionary<string, Guid> tileIds)
    {
        string[] rows = name switch
        {
            "City" => ["DDDDDDDD", "DBBDGGGD", "DBBDGGGD", "DDDDDDDD", "DBBDBBBD", "DBBDBBBD", "DDDDDDDD", "DDDDDDDD"],
            "Forest" => ["GGGGGGGG", "GGTTTGGG", "GTTTTTGG", "GTTTTTGG", "GGTTTGGG", "GGGGRRGG", "GGGGRRGG", "GGGGGGGG"],
            "Plains" => ["GGGGGGGG", "GGGGGGGG", "GGRRGGGG", "GGRRGGGG", "GGGGGTTG", "GGGGGTTG", "SSGGGGGG", "SSGGGGGG"],
            "Coast" => ["GGSSWWWW", "GGSSWWWW", "GGGSSWWW", "GGGSSWWW", "GGGGSSWW", "GGGGSSWW", "GGSSWWWW", "GGSSWWWW"],
            "River" => ["GGSWWSGG", "GGSWWSGG", "GGSWWSGG", "GGSWWSGG", "GGSWWSGG", "GGSWWSGG", "GGSWWSGG", "GGSWWSGG"],
            _ => throw new ArgumentException("Unknown input template.", nameof(name))
        };
        var legend = new Dictionary<char, string>
        {
            ['G'] = "Grass", ['R'] = "Rock", ['S'] = "Sand", ['W'] = "Water", ['T'] = "Tree",
            ['D'] = "Road", ['B'] = "Building"
        };
        var tiles = new Dictionary<(int, int), Guid>();
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
            tiles[(x, y)] = tileIds[legend[rows[y][x]]];
        return new InputTemplate(tiles, rows[0].Length, rows.Length);
    }
}

namespace WaveFunctionCollapseWeb.Models;

public sealed class BiomeDefinition
{
    public Guid ID { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public HashSet<Guid> Tiles { get; set; } = new();
    public HashSet<Guid> AllowedNeighbors { get; set; } = new();

    public BiomeDefinition Copy() => new() { ID = ID, Name = Name, Tiles = new(Tiles), AllowedNeighbors = new(AllowedNeighbors) };
}

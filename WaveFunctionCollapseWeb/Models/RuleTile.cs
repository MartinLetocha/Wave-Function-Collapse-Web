namespace WaveFunctionCollapseWeb.Models;

public class RuleTile
{
    public Guid ID { get; set; }
    public double Weight { get; set; } = 1;
    public HashSet<Guid> AllowedNeighbors { get; set; } = new();
    public HashSet<(Guid, float)> AllowedNeighborsWeighted { get; set; } = new();
    public HashSet<Guid>[] AllowedNeighborsDirectional { get; set; } = Enumerable.Range(0, 4).Select(_ => new HashSet<Guid>()).ToArray();
    public RuleTile(Guid id)
    {
        ID = id;
    }

    public RuleTile Copy() => new(ID)
    {
        Weight = Weight,
        AllowedNeighbors = new(AllowedNeighbors),
        AllowedNeighborsWeighted = new(AllowedNeighborsWeighted),
        AllowedNeighborsDirectional = AllowedNeighborsDirectional.Select(s => new HashSet<Guid>(s)).ToArray()
    };
}

namespace WaveFunctionCollapseWeb.Models;

public class DisplayTile
{
    public HashSet<Guid> Entropy { get; set; } = new();
    public bool Collapsed { get; set; } = false;
}
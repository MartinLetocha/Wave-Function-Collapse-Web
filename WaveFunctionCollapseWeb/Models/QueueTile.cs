namespace WaveFunctionCollapseWeb.Models;

public class QueueTile
{
    public int X { get; set; }
    public int Y { get; set; }
    public DisplayTile Tile { get; set; } = new();
}
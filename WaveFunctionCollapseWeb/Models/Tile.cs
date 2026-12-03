namespace WaveFunctionCollapseWeb.Models;

public class Tile
{
    public Guid ID { get; set; }
    public string Name { get; set; } = "";
    public string Background { get; set; } = "#444455";
    public string Text { get; set; } = "";
    public string TextColor { get; set; } = "#ffffff";
    public Image Image { get; set; } = new();
    public string Biome { get; set; } = "";
    public string Category { get; set; } = "";
    public ExceptionType ExceptionType { get; set; }

}

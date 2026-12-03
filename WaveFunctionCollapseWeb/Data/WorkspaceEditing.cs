using WaveFunctionCollapseWeb.Models;
namespace WaveFunctionCollapseWeb.Data;

public partial class DataManager
{
    public Guid WorkspaceId { get; } = Guid.NewGuid();
    private TileImageRegistry? imageRegistry;
    private int imageRevision;
    private readonly Stack<Dictionary<(int, int), Guid>> undo = new();
    public bool Eraser { get; set; }
    public bool CanUndo => undo.Count > 0;
    public event Action? OnEditorChange;
    public InputTemplate CreateTemplate(string name)
    {
        var template = InputTemplates.Create(name, templateTileIds);
        if (template.Tiles.Values.Any(id => !tileDatabase.ContainsKey(id)))
            throw new ArgumentException($"The {name} template needs a deleted tile. Use the current drawing or load a project with the original catalog.");
        return template;
    }
    public void AttachImages(TileImageRegistry registry) => imageRegistry = registry;
    public string ImageUrl(Guid id) => $"TileImage/{WorkspaceId}/{id}?v={imageRevision}";
    public void Dispose() { Generator.Dispose(); imageRegistry?.Clear(WorkspaceId); }
    private void PublishImage(Tile tile) { imageRegistry?.Set(WorkspaceId, tile); imageRevision++; }
    public void BeginStroke()
    {
        if (undo.Count >= 50)
        {
            var keep = undo.Take(49).Reverse().ToArray(); undo.Clear();
            foreach (var item in keep) undo.Push(item);
        }
        undo.Push(new(viewTiles));
        OnEditorChange?.Invoke();
    }
    public void PaintInput((int, int) position, Guid id)
    {
        if (Eraser) viewTiles.Remove(position);
        else if (tileDatabase.ContainsKey(id)) viewTiles[position] = id;
        Generator.ChangeInputTiles(viewTiles);
        OnEditorChange?.Invoke();
    }
    public void ClearInput()
    {
        BeginStroke(); viewTiles = new(); activeTemplate = "None"; settings[2] = "None"; manualInput = null;
        Generator.ChangeInputTiles(viewTiles); OnInputChange?.Invoke();
    }
    public void UndoInput()
    {
        if (!undo.TryPop(out var previous)) return;
        viewTiles = previous.Where(p => tileDatabase.ContainsKey(p.Value)).ToDictionary();
        activeTemplate = "None"; settings[2] = "None"; manualInput = null;
        Generator.ChangeInputTiles(viewTiles); OnInputChange?.Invoke();
    }
    public IReadOnlyList<string> AvailableTemplates => InputTemplates.Names.Where(name =>
    {
        if (name == "None" || name == activeTemplate) return true;
        try { return InputTemplates.Create(name, templateTileIds).Tiles.Values.All(tileDatabase.ContainsKey); }
        catch (KeyNotFoundException) { return false; }
    }).ToArray();
    public async Task DeleteTileAsync(Guid id)
    {
        if (!tileDatabase.ContainsKey(id)) throw new ArgumentException("The tile no longer exists.");
        if (tileDatabase.Count <= 1) throw new ArgumentException("Keep at least one tile in the catalog.");
        await Generator.ResetAsync();
        tileDatabase.Remove(id); imageRegistry?.Remove(WorkspaceId, id);
        var replacement = tileDatabase.Values.First();
        tilePalette = tilePalette.Select(value => value == id ? replacement.ID : value).ToArray();
        if (paintingTile.ID == id) paintingTile = replacement;
        if (selectedTileOverview == id) selectedTileOverview = replacement.ID;
        viewTiles = viewTiles.Where(p => p.Value != id).ToDictionary();
        if (manualInput is { } saved)
            manualInput = saved with
            {
                Tiles = saved.Tiles.Where(p => p.Value != id).ToDictionary(),
                Palette = saved.Palette.Select(value => value == id ? replacement.ID : value).ToArray(),
                Brush = saved.Brush == id ? replacement.ID : saved.Brush
            };
        undo.Clear();
        Rules.RemoveTile(id);
        Generator.ChangeInputTiles(viewTiles); OnInputChange?.Invoke(); NotifyOutputChanged();
    }
    public void ValidateTileName(string name, Guid? except = null)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80) throw new ArgumentException("Tile names must contain 1–80 characters.");
        if (tileDatabase.Values.Any(t => t.ID != except && string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("A tile with that name already exists. Choose a unique name.");
    }
}

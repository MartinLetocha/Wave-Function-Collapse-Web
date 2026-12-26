using WaveFunctionCollapseWeb.Models;

namespace WaveFunctionCollapseWeb.Data;

public partial class DataManager
{
    internal const int MaxInputCells = 10_000;
    private readonly Dictionary<string, Guid> templateTileIds = new();
    private string activeTemplate = "None";
    private InputSnapshot? manualInput;
    private sealed record InputSnapshot(Dictionary<(int, int), Guid> Tiles, int Width, int Height,
        int X, int Y, Guid[] Palette, Guid Brush);

    private readonly LinkedList<(InputSnapshot Input, string Template, InputSnapshot? Manual)> undo = new();
    private bool pendingStroke;
    public bool CanUndo => undo.Count > 0;
    public bool Eraser { get; set; }

    public Guid WorkspaceId { get; } = Guid.NewGuid();
    private TileImageRegistry? imageRegistry;
    private int imageRevision;

    public void AttachImages(TileImageRegistry registry)
    {
        imageRegistry = registry;
        foreach (var tile in tileDatabase.Values)
            PublishImage(tile);
    }

    public string ImageUrl(Guid id) => $"TileImage/{WorkspaceId}/{id}?v={imageRevision}";

    private void PublishImage(Tile tile)
    {
        imageRegistry?.Set(WorkspaceId, tile);
        imageRevision++;
    }

    public void Dispose()
    {
        Generator.Dispose();
        imageRegistry?.Clear(WorkspaceId);
    }

    public InputTemplate CreateTemplate(string name) => InputTemplates.Create(name, templateTileIds);

    public IReadOnlyList<string> AvailableTemplates => InputTemplates.Names
        .Where(name => name == "None" || name == activeTemplate || InputTemplates.CanCreate(name, templateTileIds))
        .ToArray();

    private InputSnapshot CaptureInput() =>
        new(new(InputTiles), width, height, offsetX, offsetY, tilePalette.ToArray(), paintingTile.ID);

    private void RestoreInput(InputSnapshot input)
    {
        InputTiles = new(input.Tiles);
        width = input.Width;
        height = input.Height;
        offsetX = input.X;
        offsetY = input.Y;
        tilePalette = input.Palette.ToArray();
        paintingTile = GetTileFromDb(input.Brush);
    }

    private void ApplyInputTemplate(string name)
    {
        if (name == activeTemplate)
            return;
        var previous = CaptureInput();
        RememberInput(previous);
        if (name == "None")
        {
            if (manualInput is { } saved)
                RestoreInput(saved);
            manualInput = null;
        }
        else
        {
            if (activeTemplate == "None")
                manualInput = previous;
            var template = CreateTemplate(name);
            InputTiles = template.Tiles;
            width = template.Width;
            height = template.Height;
            offsetX = offsetY = 0;
            // A small catalog can legitimately use the same tile in multiple slots.
            tilePalette = InputTiles.Values.Concat(tilePalette).Concat(tileDatabase.Keys)
                .Where(tileDatabase.ContainsKey).Distinct().Concat(tilePalette).Take(5).ToArray();
            paintingTile = GetTileFromDb(tilePalette[0]);
        }
        activeTemplate = name;
        OnInputChange?.Invoke();
    }

    // A stroke only needs an undo step once it actually changes a cell.
    public void BeginStroke() => pendingStroke = true;

    private void RememberInput(InputSnapshot input)
    {
        pendingStroke = false;
        if (undo.Count == 50) undo.RemoveFirst();
        undo.AddLast((input, activeTemplate, manualInput));
    }

    public bool PaintInput((int, int) position, Guid id)
    {
        bool occupied = InputTiles.TryGetValue(position, out var current);
        if (Eraser)
        {
            if (!occupied) return true;
        }
        else
        {
            if (occupied && current == id) return true;
            if (!tileDatabase.ContainsKey(id) || (!occupied && InputTiles.Count >= MaxInputCells)) return false;
        }

        if (pendingStroke) RememberInput(CaptureInput());
        if (Eraser) InputTiles.Remove(position);
        else InputTiles[position] = id;
        return true;
    }

    public void ClearInput()
    {
        if (InputTiles.Count == 0 && activeTemplate == "None") return;
        RememberInput(CaptureInput());
        InputTiles = new();
        activeTemplate = "None";
        settings[Setting.Template] = activeTemplate;
        manualInput = null;
        OnInputChange?.Invoke();
    }

    public void UndoInput()
    {
        pendingStroke = false;
        if (undo.Last == null) return;
        var previous = undo.Last.Value;
        undo.RemoveLast();
        RestoreInput(previous.Input);
        activeTemplate = previous.Template;
        settings[Setting.Template] = activeTemplate;
        manualInput = previous.Manual;
        OnInputChange?.Invoke();
    }

    public async Task DeleteTileAsync(Guid id)
    {
        if (!tileDatabase.ContainsKey(id)) throw new ArgumentException("The tile no longer exists.");
        if (tileDatabase.Count <= 1) throw new ArgumentException("Keep at least one tile in the catalog.");
        await Generator.ResetAsync();
        tileDatabase.Remove(id);
        imageRegistry?.Remove(WorkspaceId, id);
        foreach (var key in templateTileIds.Where(p => p.Value == id).Select(p => p.Key).ToArray())
            templateTileIds.Remove(key);

        var replacement = tileDatabase.Values.First();
        Guid ReplaceDeleted(Guid value) => value == id ? replacement.ID : value;

        tilePalette = tilePalette.Select(ReplaceDeleted).ToArray();
        if (paintingTile.ID == id) paintingTile = replacement;
        selectedTileOverview = ReplaceDeleted(selectedTileOverview);
        InputTiles = InputTiles.Where(p => p.Value != id).ToDictionary();
        if (manualInput is { } saved)
            manualInput = saved with
            {
                Tiles = saved.Tiles.Where(p => p.Value != id).ToDictionary(),
                Palette = saved.Palette.Select(ReplaceDeleted).ToArray(),
                Brush = ReplaceDeleted(saved.Brush)
            };
        pendingStroke = false;
        undo.Clear();
        Rules.RemoveTile(id);
        OnInputChange?.Invoke();
        NotifyWorldChanged();
    }
}

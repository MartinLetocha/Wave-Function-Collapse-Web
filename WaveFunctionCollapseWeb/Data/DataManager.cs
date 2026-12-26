using System.Diagnostics.CodeAnalysis;
using WaveFunctionCollapseWeb.Algorithm;
using WaveFunctionCollapseWeb.Models;

namespace WaveFunctionCollapseWeb.Data;

public partial class DataManager : IDisposable
{
    private readonly object _lock = new();
    private bool initialized;

    public RuleConfiguration Rules { get; } = new();
    public WFCCore Generator { get; }
    public Dictionary<Guid, Tile> tileDatabase = new();
    public Guid selectedTileOverview;
    public Guid[] tilePalette = new Guid[5];
    public Tile paintingTile = new();

    public Dictionary<(int X, int Y), Guid> InputTiles = new();
    public int width = 8;
    public int height = 8;
    public int offsetX;
    public int offsetY;

    public int widthOutput = 12;
    public int heightOutput = 12;
    public int offsetXOutput;
    public int offsetYOutput;

    public event Action? OnDisplayChange;
    public event Action? OnInputChange;
    public event Action? OnWorldChange;

    public DataManager() => Generator = new WFCCore(this);

    public void Start(string? webRootPath = null)
    {
        lock (_lock)
        {
            if (initialized) return;
            var pictures = Path.Combine(webRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"), "pics");
            var basicTiles = new[]
            {
                ("Grass", "grassTile.png"), ("Rock", "rockTile.png"), ("Sand", "sandTile.png"),
                ("Water", "seaTile.png"), ("Tree", "treeTile.png")
            };
            for (int i = 0; i < basicTiles.Length; i++)
            {
                var (name, file) = basicTiles[i];
                var image = new Image { Data = File.ReadAllBytes(Path.Combine(pictures, file)), DataType = "image/png" };
                tilePalette[i] = AddTileToDatabase(new Tile
                {
                    Name = name, Category = "Basic", TextColor = "#fff", Background = "#445", Image = image
                });
                templateTileIds[name] = tilePalette[i];
            }

            selectedTileOverview = tilePalette[0];
            paintingTile = tileDatabase[selectedTileOverview];
            templateTileIds["Road"] = AddTileToDatabase(new Tile { Name = "Road", Category = "City", Background = "#737782" });
            templateTileIds["Building"] = AddTileToDatabase(new Tile { Name = "Building", Category = "City", Background = "#bd7251", Text = "▦" });
            Rules.InitializeBiomes(templateTileIds);
            initialized = true;
        }
    }

    public void SetPalette(int number, Guid id)
    {
        if (!tileDatabase.ContainsKey(id)) throw new ArgumentException("Unknown tile.");
        tilePalette[number] = id;
    }

    public void SelectBrush(Guid id)
    {
        paintingTile = GetTileFromDb(id);
        Eraser = false;
    }

    public Tile GetTileFromDb(Guid id)
    {
        lock (_lock) return tileDatabase[id];
    }

    public bool TryGetTileFromDb(Guid id, [NotNullWhen(true)] out Tile? tile)
    {
        lock (_lock) return tileDatabase.TryGetValue(id, out tile);
    }

    public bool EditTileInDatabase(Guid id, Tile tile)
    {
        lock (_lock)
        {
            if (!tileDatabase.ContainsKey(id)) return false;
            ValidateTileName(tile.Name, id);
            tile.ID = id;
            tile.Name = tile.Name.Trim();
            tileDatabase[id] = tile;
            PublishImage(tile);
            if (paintingTile.ID == id) paintingTile = tile;
            return true;
        }
    }

    public Guid AddTileToDatabase(Tile tile, Guid? withId = null)
    {
        lock (_lock)
        {
            ValidateTileName(tile.Name);
            if (tileDatabase.Count >= 128)
                throw new ArgumentException("A project supports up to 128 tile types.");

            var id = withId ?? Guid.NewGuid();
            if (id == Guid.Empty || tileDatabase.ContainsKey(id))
                throw new ArgumentException("Tile IDs must be nonempty and unique.");
            tile.ID = id;
            tile.Name = tile.Name.Trim();
            tileDatabase.Add(id, tile);
            PublishImage(tile);
            return id;
        }
    }

    public void ValidateTileName(string name, Guid? except = null)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
            throw new ArgumentException("Tile names must contain 1–80 characters.");
        if (tileDatabase.Values.Any(t => t.ID != except && string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("A tile with that name already exists. Choose a unique name.");
    }
}

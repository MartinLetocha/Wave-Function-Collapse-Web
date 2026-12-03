using System.Collections.Concurrent;
using WaveFunctionCollapseWeb.Models;
namespace WaveFunctionCollapseWeb.Data;

// Only image resources cross circuits. Tokens are unguessable, never listed,
// and removed when the owning circuit is disposed.
public sealed class TileImageRegistry
{
    private readonly ConcurrentDictionary<(Guid Workspace, Guid Tile), Image> images = new();
    public void Set(Guid workspace, Tile tile)
    {
        if (tile.Image.Data is { Length: > 0 }) images[(workspace, tile.ID)] = tile.Image;
        else images.TryRemove((workspace, tile.ID), out _);
    }
    public bool TryGet(Guid workspace, Guid tile, out Image? image) => images.TryGetValue((workspace, tile), out image);
    public void Remove(Guid workspace, Guid tile) => images.TryRemove((workspace, tile), out _);
    public void Clear(Guid workspace)
    {
        foreach (var key in images.Keys.Where(k => k.Workspace == workspace)) images.TryRemove(key, out _);
    }
}

using Microsoft.AspNetCore.Mvc;
using WaveFunctionCollapseWeb.Data;

namespace WaveFunctionCollapseWeb.Controllers;

[ApiController]
public class ApiController(TileImageRegistry images) : Controller
{
    [HttpGet("TileImage/{workspace:guid}/{id:guid}")]
    public IActionResult TileImage(Guid workspace, Guid id)
    {
        if (!images.TryGet(workspace, id, out var image) || image?.Data is not { Length: > 0 } bytes)
            return NotFound();
        if (HttpContext != null) Response.Headers.CacheControl = "private, no-store";
        return File(bytes, image.DataType ?? "image/png");
    }
}

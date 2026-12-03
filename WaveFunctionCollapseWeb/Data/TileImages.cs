using SkiaSharp;
namespace WaveFunctionCollapseWeb.Data;

public static class TileImages
{
    public const int MaxBytes = 10 * 1024 * 1024;
    public static Models.Image Validate(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length > MaxBytes) throw new ArgumentException("Choose an image between 1 byte and 10 MB.");
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec == null || codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Gif or SKEncodedImageFormat.Webp))
            throw new ArgumentException("The file is not a valid PNG, JPEG, GIF, or WebP image.");
        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || info.Width > 4096 || info.Height > 4096 || (long)info.Width * info.Height > 16_000_000)
            throw new ArgumentException("Image dimensions must be at most 4096 × 4096 and 16 megapixels.");
        using var bitmap = new SKBitmap(new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
            throw new ArgumentException("The image is incomplete or corrupt. Choose another file.");
        double scale = Math.Min(1, 512.0 / Math.Max(info.Width, info.Height));
        using var resized = bitmap.Resize(new SKImageInfo(Math.Max(1,(int)(info.Width*scale)),Math.Max(1,(int)(info.Height*scale))), new SKSamplingOptions(SKFilterMode.Linear));
        if (resized == null) throw new ArgumentException("The image could not be resized.");
        using var image = SKImage.FromBitmap(resized);
        using var encoded = image.Encode(SKEncodedImageFormat.Png,100);
        return new Models.Image { Data = encoded.ToArray(), DataType = "image/png" };
    }
}

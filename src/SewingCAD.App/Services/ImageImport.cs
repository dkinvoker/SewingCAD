using SkiaSharp;

namespace SewingCAD.App.Services;

/// <summary>Prepares pictures for instructions: decodes any common format, limits the size and stores as JPEG.</summary>
public static class ImageImport
{
    public const int MaxSide = 1600;

    public static byte[] Prepare(byte[] file)
    {
        using var original = SKBitmap.Decode(file) ?? throw new InvalidDataException("Unsupported image");
        var scale = Math.Min(1.0, (double)MaxSide / Math.Max(original.Width, original.Height));
        var w = Math.Max(1, (int)Math.Round(original.Width * scale));
        var h = Math.Max(1, (int)Math.Round(original.Height * scale));
        using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White); // transparent areas become white (paper)
        using var paint = new SKPaint();
        using var img = SKImage.FromBitmap(original);
        canvas.DrawImage(img, new SKRect(0, 0, w, h), new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
        using var snapshot = surface.Snapshot();
        using var jpeg = snapshot.Encode(SKEncodedImageFormat.Jpeg, 88);
        return jpeg.ToArray();
    }
}

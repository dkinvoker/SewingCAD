using SewingCAD.App.Localization;
using SkiaSharp;

namespace SewingCAD.App.Services;

/// <summary>Prepares pictures for the project: decodes any common format, turns photos upright, limits the size and stores as JPEG.</summary>
public static class ImageImport
{
    public const int MaxSide = 1600;

    public static byte[] Prepare(byte[] file, int maxSide = MaxSide)
    {
        using var stored = Decode(file) ?? throw new InvalidDataException(Loc.T(file.Length == 0 ? "PictureEmpty" : "NotAPicture"));
        using var original = Upright(stored, file);
        var scale = Math.Min(1.0, (double)maxSide / Math.Max(original.Width, original.Height));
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

    /// <summary>Null when the file is no picture, is empty or of a kind that is not known (SKBitmap.Decode(byte[]) throws then).</summary>
    private static SKBitmap? Decode(byte[] file)
    {
        using var codec = SKCodec.Create(new MemoryStream(file));
        return codec == null ? null : SKBitmap.Decode(codec);
    }

    /// <summary>Phones store a photo as the sensor saw it, with a note which way is up.</summary>
    private static SKBitmap Upright(SKBitmap stored, byte[] file)
    {
        using var codec = SKCodec.Create(new MemoryStream(file));
        var turn = codec?.EncodedOrigin switch
        {
            SKEncodedOrigin.RightTop => 90,
            SKEncodedOrigin.BottomRight => 180,
            SKEncodedOrigin.LeftBottom => 270,
            _ => 0,
        };
        if (turn == 0) return stored.Copy();
        var upright = turn == 180 ? new SKBitmap(stored.Width, stored.Height) : new SKBitmap(stored.Height, stored.Width);
        using var canvas = new SKCanvas(upright);
        canvas.Translate(upright.Width / 2f, upright.Height / 2f);
        canvas.RotateDegrees(turn);
        canvas.DrawBitmap(stored, -stored.Width / 2f, -stored.Height / 2f);
        return upright;
    }
}

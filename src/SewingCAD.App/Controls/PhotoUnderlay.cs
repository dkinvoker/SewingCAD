using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SewingCAD.Core.Model;

namespace SewingCAD.App.Controls;

/// <summary>Draws the photo of an existing pattern under the drawing.</summary>
public sealed class PhotoUnderlay : IDisposable
{
    private Bitmap? _bitmap;
    /// <summary>The picture the bitmap was made from, also when it could not be read.</summary>
    private string? _data;

    /// <param name="toScreen">From canvas centimetres to the control.</param>
    public void Draw(DrawingContext ctx, Underlay underlay, ProjectImage image, Matrix toScreen)
    {
        if (underlay.Hidden || underlay.Opacity <= 0 || Picture(image) is not { } bitmap) return;
        var place = Matrix.CreateTranslation(-image.Width / 2.0, -image.Height / 2.0)
                    * Matrix.CreateScale(underlay.Scale, underlay.Scale)
                    * Matrix.CreateRotation(underlay.Rotation * Math.PI / 180)
                    * Matrix.CreateTranslation(underlay.X, underlay.Y)
                    * toScreen;
        using (ctx.PushOpacity(underlay.Opacity))
        using (ctx.PushTransform(place))
        using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.MediumQuality }))
            ctx.DrawImage(bitmap, new Rect(bitmap.Size), new Rect(0, 0, image.Width, image.Height));
    }

    private Bitmap? Picture(ProjectImage image)
    {
        if (ReferenceEquals(_data, image.Data)) return _bitmap;
        Dispose();
        _data = image.Data;
        try
        {
            using var stream = new MemoryStream(Convert.FromBase64String(image.Data));
            _bitmap = new Bitmap(stream);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // damaged picture: the drawing goes on without it
        }
        return _bitmap;
    }

    public void Dispose()
    {
        _bitmap?.Dispose();
        _bitmap = null;
        _data = null;
    }
}

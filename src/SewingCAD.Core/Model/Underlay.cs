using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Model;

/// <summary>A photo or scan of an existing pattern under the drawing, to be traced. It is never printed or exported.</summary>
public sealed class Underlay
{
    /// <summary>Id of the picture in <see cref="Project.Images"/>.</summary>
    public string ImageId { get; set; } = "";
    /// <summary>Where the middle of the picture lies on the canvas (cm).</summary>
    public double X { get; set; }
    public double Y { get; set; }
    /// <summary>Size of one pixel in cm.</summary>
    public double Scale { get; set; } = 0.05;
    /// <summary>Degrees, clockwise on the screen.</summary>
    public double Rotation { get; set; }
    /// <summary>0 (invisible) to 1.</summary>
    public double Opacity { get; set; } = 0.6;
    /// <summary>Cannot be moved, turned or scaled by accident.</summary>
    public bool Locked { get; set; }
    public bool Hidden { get; set; }

    /// <summary>A pixel of the picture (from its upper left corner) as a place on the canvas.</summary>
    public Vec2 ToCanvas(ProjectImage image, Vec2 pixel) =>
        new Vec2(X, Y) + Turn(pixel - new Vec2(image.Width, image.Height) / 2, Rotation) * Scale;

    public Vec2 ToPicture(ProjectImage image, Vec2 canvas) =>
        Turn(canvas - new Vec2(X, Y), -Rotation) / Scale + new Vec2(image.Width, image.Height) / 2;

    public bool Contains(ProjectImage image, Vec2 canvas) =>
        ToPicture(image, canvas) is var p && p.X >= 0 && p.Y >= 0 && p.X <= image.Width && p.Y <= image.Height;

    /// <summary>The corners on the canvas, clockwise from the upper left one.</summary>
    public Vec2[] Corners(ProjectImage image) =>
        [ToCanvas(image, default), ToCanvas(image, new Vec2(image.Width, 0)), ToCanvas(image, new Vec2(image.Width, image.Height)), ToCanvas(image, new Vec2(0, image.Height))];

    private static Vec2 Turn(Vec2 v, double degrees)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        return new Vec2(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }
}

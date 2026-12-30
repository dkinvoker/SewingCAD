using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>The photo under the drawing. Pixels are counted from the upper left corner of the picture.</summary>
public static partial class ProjectEditor
{
    /// <summary>Puts a JPEG or PNG picture under the drawing instead of the one that is there; its longer side is <paramref name="longSide"/> cm until the scale is set.</summary>
    public static Underlay SetUnderlay(Project p, byte[] picture, string name, Vec2 middle, double longSide = 80)
    {
        var image = AddImage(p, picture, name);
        p.Underlay = new Underlay { ImageId = image.Id, X = middle.X, Y = middle.Y, Scale = longSide / Math.Max(1, Math.Max(image.Width, image.Height)) };
        RemoveUnusedImages(p);
        return p.Underlay;
    }

    public static void RemoveUnderlay(Project p)
    {
        p.Underlay = null;
        RemoveUnusedImages(p);
    }

    private static (Underlay Underlay, ProjectImage Image) UnlockedUnderlay(Project p)
    {
        if (p.Underlay is not { } u || p.FindImage(u.ImageId) is not { } image) throw new EditException(CoreText.T("There is no photo under the pattern"));
        if (u.Locked) throw new EditException(CoreText.T("The photo is locked"));
        return (u, image);
    }

    /// <summary>Two points of the picture are <paramref name="distance"/> cm apart. The first one stays where it is.</summary>
    public static void ScaleUnderlay(Project p, Vec2 a, Vec2 b, double distance)
    {
        var (u, image) = UnlockedUnderlay(p);
        var pixels = Vec2.Distance(a, b);
        if (pixels < 1) throw new EditException(CoreText.T("The two points must lie apart"));
        if (!(distance > 0) || !double.IsFinite(distance)) throw new EditException(CoreText.T("The distance must be greater than 0"));
        KeepInPlace(u, image, a, () => u.Scale = distance / pixels);
    }

    /// <summary>Turns the picture so that the line between two of its points is level or upright, whichever is nearer.</summary>
    public static void StraightenUnderlay(Project p, Vec2 a, Vec2 b)
    {
        var (u, image) = UnlockedUnderlay(p);
        if (Vec2.Distance(a, b) < 1) throw new EditException(CoreText.T("The two points must lie apart"));
        var line = u.ToCanvas(image, b) - u.ToCanvas(image, a);
        var angle = Math.Atan2(line.Y, line.X) * 180 / Math.PI;
        KeepInPlace(u, image, a, () => u.Rotation = Angle(u.Rotation + Math.Round(angle / 90) * 90 - angle));
    }

    public static void TurnUnderlay(Project p, double rotation)
    {
        if (!double.IsFinite(rotation)) throw new EditException(CoreText.T("The angle must be a number"));
        UnlockedUnderlay(p).Underlay.Rotation = Angle(rotation);
    }

    public static void MoveUnderlay(Project p, double dx, double dy)
    {
        var (u, _) = UnlockedUnderlay(p);
        (u.X, u.Y) = (Math.Round(u.X + dx, 3), Math.Round(u.Y + dy, 3));
    }

    /// <summary>-180 to 180 degrees.</summary>
    private static double Angle(double degrees) => Math.Round(Math.IEEERemainder(degrees, 360), 3);

    private static void KeepInPlace(Underlay u, ProjectImage image, Vec2 pixel, Action change)
    {
        var before = u.ToCanvas(image, pixel);
        change();
        var shift = before - u.ToCanvas(image, pixel);
        (u.X, u.Y) = (Math.Round(u.X + shift.X, 3), Math.Round(u.Y + shift.Y, 3));
    }
}

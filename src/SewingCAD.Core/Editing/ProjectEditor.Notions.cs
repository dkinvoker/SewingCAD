using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>What of a notion is moved: all of it, or one end of a zip, a ribbon…</summary>
public enum NotionPart { Whole, Start, End }

/// <summary>Moving buttons, zips and other notions.</summary>
public static partial class ProjectEditor
{
    /// <summary>Moves a notion by (dx, dy) cm; its formulas stay and are only shifted.</summary>
    public static void MoveAccessory(Project p, string id, double dx, double dy, NotionPart part = NotionPart.Whole) =>
        Shift(p.Accessories.FirstOrDefault(a => a.Id == id) ?? throw new EditException(CoreText.F("No notion '{0}'", id)), dx, dy, part);

    internal static void Shift(Accessory a, double dx, double dy, NotionPart part)
    {
        if (part != NotionPart.End)
        {
            a.X = FormulaMath.Shift(a.X, dx);
            a.Y = FormulaMath.Shift(a.Y, dy);
        }
        if (part == NotionPart.Start) return;
        if (a.X2 != null) a.X2 = FormulaMath.Shift(a.X2, dx);
        if (a.Y2 != null) a.Y2 = FormulaMath.Shift(a.Y2, dy);
    }
}

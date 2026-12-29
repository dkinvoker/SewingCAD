using System.Globalization;
using SewingCAD.Core.Geometry;

namespace SewingCAD.Core.Editing;

/// <summary>The line being drawn with the pen: where it started, where it is now and the length typed for the next edge.</summary>
public sealed class PenDraft
{
    /// <summary>The last point placed; the next edge starts there.</summary>
    public string? Previous { get; set; }
    /// <summary>The first point of the line: clicking it closes the outline.</summary>
    public string? First { get; set; }
    /// <summary>The existing point pressed, if any.</summary>
    public string? Hit { get; set; }

    /// <summary>What has been typed for the next edge.</summary>
    public string Typed { get; private set; } = "";
    public double? Length =>
        double.TryParse(Typed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) && v is > 0 and <= 1000 ? v : null;

    /// <summary>Takes a digit or a decimal sign; false when there is no edge to give a length to or it does not fit the number.</summary>
    public bool Type(char c)
    {
        if (Previous == null || Typed.Length >= 7) return false;
        if (c == ',') c = '.';
        if (c == '.' ? Typed.Contains('.') : !char.IsAsciiDigit(c)) return false;
        Typed += c == '.' && Typed == "" ? "0." : c.ToString();
        return true;
    }

    /// <summary>Removes the last sign typed; false when nothing was typed.</summary>
    public bool Backspace()
    {
        if (Typed == "") return false;
        Typed = Typed[..^1];
        return true;
    }

    public bool ClearTyped()
    {
        var any = Typed != "";
        Typed = "";
        return any;
    }

    /// <summary>The point <paramref name="name"/> was placed. Returns true when it closed the outline.</summary>
    public bool Placed(string name)
    {
        Typed = "";
        if (Previous != null && Hit != null && Hit == First)
        {
            Previous = First = Hit = null;
            return true;
        }
        First ??= name;
        Previous = name;
        Hit = null;
        return false;
    }

    public void Reset()
    {
        Previous = First = Hit = null;
        Typed = "";
    }

    /// <summary>The curve handle pulled out of a point; kept level, upright or at 45 degrees when <paramref name="straight"/>.</summary>
    public static Vec2 Handle(Vec2 point, Vec2 pointer, bool straight) =>
        (straight ? new Snapper([], 0, Snapper.FineGrid).Snap(pointer, point, straight: true).At : pointer) - point;
}

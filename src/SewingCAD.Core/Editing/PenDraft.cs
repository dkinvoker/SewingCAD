using System.Globalization;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>The line being drawn with the pen: where it started, where it is now and the length typed for the next edge.</summary>
public sealed class PenDraft
{
    private readonly Stack<(string? Previous, Vec2? Outgoing, bool Created)> _steps = new();

    /// <summary>The last point placed; the next edge starts there.</summary>
    public string? Previous { get; private set; }
    /// <summary>The curve handle pulled out of the last point (relative to it): the next edge leaves in its direction.</summary>
    public Vec2? Outgoing { get; private set; }
    /// <summary>The first point of the line: clicking it closes the outline.</summary>
    public string? First { get; private set; }
    /// <summary>The handle pulled out of the first point; the closing edge arrives smoothly.</summary>
    public Vec2? FirstOutgoing { get; private set; }
    /// <summary>The existing point pressed, if any.</summary>
    public string? Hit { get; set; }

    /// <summary>The point pressed closes the outline.</summary>
    public bool Closes => Previous != null && Hit != null && Hit == First && Hit != Previous;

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

    /// <summary>Goes on from the end of an outline that is still open. False when the outline is closed or there is none.</summary>
    public bool Resume(EvaluatedPiece piece)
    {
        var outline = piece.Source.Outline;
        Reset();
        if (outline.Count == 0)
        {
            // only its first point has been placed so far
            if (piece.Source.Points is not [var only]) return false;
            Previous = First = only.Name;
            return true;
        }
        if (!piece.IsOpen) return false;
        (Previous, First) = (outline[^1].To, outline[0].From);
        if (outline[^1] is { Kind: SegmentKind.Cubic, Control2: { } handle } && piece.Points.TryGetValue(handle, out var h) && piece.Points.TryGetValue(Previous, out var end)
            && Vec2.Distance(h, end) > 1e-6) Outgoing = end - h;
        return true;
    }

    /// <summary>The point <paramref name="name"/> was placed. Returns true when it closed the outline.</summary>
    /// <param name="outgoing">The handle pulled out of it, if any.</param>
    public bool Placed(string name, Vec2? outgoing = null)
    {
        Typed = "";
        if (name == Previous)
        {
            // the last point pressed again: only its handle changes
            Outgoing = outgoing;
            Hit = null;
            return false;
        }
        if (Closes)
        {
            Reset();
            return true;
        }
        if (First == null) (First, FirstOutgoing) = (name, outgoing);
        _steps.Push((Previous, Outgoing, Hit == null));
        (Previous, Outgoing, Hit) = (name, outgoing, null);
        return false;
    }

    /// <summary>The pen placed the last point itself (it was not there before), as far as is known.</summary>
    public bool LastIsNew => !_steps.TryPeek(out var step) || step.Created;

    /// <summary>The last point was taken away; the line now ends at <paramref name="previous"/> (null: nothing is left).
    /// False when the pen has not drawn that part itself and does not know the handle there: <see cref="Resume"/>.</summary>
    public bool SteppedBack(string? previous)
    {
        Typed = "";
        Hit = null;
        var known = _steps.TryPop(out var step) && step.Previous == previous;
        if (previous == null) Reset();
        else (Previous, Outgoing) = (previous, known ? step.Outgoing : null);
        return known;
    }

    public void Reset()
    {
        Previous = First = Hit = null;
        Outgoing = FirstOutgoing = null;
        Typed = "";
        _steps.Clear();
    }

    /// <summary>The curve handle pulled out of a point; kept level, upright or at 45 degrees when <paramref name="straight"/>.</summary>
    public static Vec2 Handle(Vec2 point, Vec2 pointer, bool straight) =>
        (straight ? new Snapper([], 0, Snapper.FineGrid).Snap(pointer, point, straight: true).At : pointer) - point;

    /// <summary>
    /// The handles of an edge from <paramref name="a"/> to <paramref name="b"/>, given relative to their points; null when it is
    /// straight. A point without a handle of its own gets a short one towards the other: the curve still ends in the direction
    /// it would without it, and there is something to take hold of later.
    /// </summary>
    public static (Vec2 Control1, Vec2 Control2)? Curve(Vec2 a, Vec2? outgoing, Vec2 b, Vec2? incoming)
    {
        if (outgoing == null && incoming == null) return null;
        var c1 = a + (outgoing ?? (b + incoming!.Value - a) / 3);
        return (c1, b + (incoming ?? (c1 - b) / 3));
    }
}

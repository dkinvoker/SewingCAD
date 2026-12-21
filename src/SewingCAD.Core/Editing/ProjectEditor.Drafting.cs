using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Drafting helpers used by the interactive tools: splitting edges and turning lines into curves.
/// All new points are formulas of the existing ones, so the pattern stays parametric.</summary>
public static partial class ProjectEditor
{
    /// <summary>Returns a free point name based on <paramref name="prefix"/> (P1, P2, …).</summary>
    public static string NextPointName(Piece piece, string prefix = "P")
    {
        for (var i = 1; ; i++)
        {
            var n = prefix + i;
            if (piece.FindPoint(n) == null) return n;
        }
    }

    /// <summary>Splits an outline edge in two at parameter <paramref name="t"/> (0..1). The new point (and new curve
    /// handles) are formulas of the edge's points. Returns the new point name.</summary>
    public static string SplitEdge(Project p, string pieceIdOrName, int edgeIndex, double t = 0.5)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (edgeIndex < 0 || edgeIndex >= piece.Outline.Count) throw new EditException(CoreText.F("Edge index {0} out of range", edgeIndex));
        t = Math.Clamp(Math.Round(t, 3), 0.01, 0.99);
        var s = piece.Outline[edgeIndex];
        var name = NextPointName(piece);
        string T(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        string Lerp(string a, string b, string axis) => $"{a}.{axis} + ({b}.{axis} - {a}.{axis})*{T(t)}";
        var u = 1 - t;
        var second = new Segment { From = name, To = s.To, SeamAllowance = s.SeamAllowance, IsFold = s.IsFold, Label = s.Label };
        switch (s.Kind)
        {
            case SegmentKind.Line:
                SetPoint(p, piece.Id, name, Lerp(s.From, s.To, "x"), Lerp(s.From, s.To, "y"));
                break;
            case SegmentKind.Quadratic:
            {
                var (a, c, b) = (s.From, s.Control1!, s.To);
                string Q(string ax) => $"{T(u * u)}*{a}.{ax} + {T(2 * u * t)}*{c}.{ax} + {T(t * t)}*{b}.{ax}";
                SetPoint(p, piece.Id, name, Q("x"), Q("y"));
                var c1 = NextPointName(piece, "h");
                SetPoint(p, piece.Id, c1, Lerp(a, c, "x"), Lerp(a, c, "y"), construction: true);
                var c2 = NextPointName(piece, "h");
                SetPoint(p, piece.Id, c2, Lerp(c, b, "x"), Lerp(c, b, "y"), construction: true);
                s.Control1 = c1;
                second.Kind = SegmentKind.Quadratic;
                second.Control1 = c2;
                break;
            }
            case SegmentKind.Cubic:
            {
                var (a, c1, c2, b) = (s.From, s.Control1!, s.Control2!, s.To);
                string B(string ax) =>
                    $"{T(u * u * u)}*{a}.{ax} + {T(3 * u * u * t)}*{c1}.{ax} + {T(3 * u * t * t)}*{c2}.{ax} + {T(t * t * t)}*{b}.{ax}";
                SetPoint(p, piece.Id, name, B("x"), B("y"));
                // de Casteljau: left handles a→ab, ab→abc; right handles bcd, cd
                string L2(string x0, string x1, string x2, string ax) =>
                    $"{T(u * u)}*{x0}.{ax} + {T(2 * u * t)}*{x1}.{ax} + {T(t * t)}*{x2}.{ax}";
                var h1 = NextPointName(piece, "h");
                SetPoint(p, piece.Id, h1, Lerp(a, c1, "x"), Lerp(a, c1, "y"), construction: true);
                var h2 = NextPointName(piece, "h");
                SetPoint(p, piece.Id, h2, L2(a, c1, c2, "x"), L2(a, c1, c2, "y"), construction: true);
                var h3 = NextPointName(piece, "h");
                SetPoint(p, piece.Id, h3, L2(c1, c2, b, "x"), L2(c1, c2, b, "y"), construction: true);
                var h4 = NextPointName(piece, "h");
                SetPoint(p, piece.Id, h4, Lerp(c2, b, "x"), Lerp(c2, b, "y"), construction: true);
                s.Control1 = h1;
                s.Control2 = h2;
                second.Kind = SegmentKind.Cubic;
                second.Control1 = h3;
                second.Control2 = h4;
                break;
            }
        }
        // a formula using the length of the edge now needs both parts
        RewriteEdgeLength(p, piece, s.From, prefix => $"({prefix}{s.From}.len + {prefix}{name}.len)");
        s.To = name;
        EditOutline(p, piece, () =>
        {
            piece.Outline.Insert(edgeIndex + 1, second);
            return new() { [s] = [s, second] };
        });
        return name;
    }

    /// <summary>Turns a straight outline edge into a cubic curve with two handles placed on the line at ⅓ and ⅔
    /// (so the shape does not change until a handle is dragged). Returns the handle names.</summary>
    public static (string Control1, string Control2) MakeEdgeCurve(Project p, string pieceIdOrName, int edgeIndex, double bulge = 0)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (edgeIndex < 0 || edgeIndex >= piece.Outline.Count) throw new EditException(CoreText.F("Edge index {0} out of range", edgeIndex));
        var s = piece.Outline[edgeIndex];
        if (s.Kind != SegmentKind.Line) throw new EditException(CoreText.F("Edge {0} is already a curve", edgeIndex));
        string T(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        // perpendicular offset proportional to the edge length (bulge, may be 0)
        string P(string axis, double k)
        {
            var (a, b) = (s.From, s.To);
            var along = $"{a}.{axis} + ({b}.{axis} - {a}.{axis})*{T(k)}";
            if (bulge == 0) return along;
            var perp = axis == "x" ? $"-({b}.y - {a}.y)" : $"({b}.x - {a}.x)";
            return $"{along} + {perp}*{T(bulge)}";
        }
        var c1 = NextPointName(piece, "h");
        SetPoint(p, piece.Id, c1, P("x", 1.0 / 3), P("y", 1.0 / 3), construction: true);
        var c2 = NextPointName(piece, "h");
        SetPoint(p, piece.Id, c2, P("x", 2.0 / 3), P("y", 2.0 / 3), construction: true);
        s.Kind = SegmentKind.Cubic;
        s.Control1 = c1;
        s.Control2 = c2;
        return (c1, c2);
    }

    /// <summary>Turns a curved outline edge back into a straight line and removes handles no longer used.</summary>
    public static void MakeEdgeStraight(Project p, string pieceIdOrName, int edgeIndex)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (edgeIndex < 0 || edgeIndex >= piece.Outline.Count) throw new EditException(CoreText.F("Edge index {0} out of range", edgeIndex));
        var s = piece.Outline[edgeIndex];
        if (s.Kind == SegmentKind.Line) throw new EditException(CoreText.F("Edge {0} is not a curve", edgeIndex));
        var handles = new[] { s.Control1, s.Control2 }.Where(h => h != null).Cast<string>().ToList();
        s.Kind = SegmentKind.Line;
        s.Control1 = s.Control2 = null;
        foreach (var h in handles)
            if (!IsPointReferenced(p, piece, h)) piece.Points.RemoveAll(x => x.Name == h);
    }

    private static bool IsPointReferenced(Project p, Piece piece, string name)
    {
        bool InSeg(Segment s) => s.From == name || s.To == name || s.Control1 == name || s.Control2 == name;
        if (piece.Outline.Any(InSeg) || piece.InternalLines.Any(InSeg) || piece.Notches.Contains(name) || piece.Grainline.Contains(name)) return true;
        var rx = new System.Text.RegularExpressions.Regex($@"(?<![\p{{L}}\p{{Nd}}_.]){System.Text.RegularExpressions.Regex.Escape(name)}\.([xy]|len)\b");
        var rxOther = new System.Text.RegularExpressions.Regex($@"\b{System.Text.RegularExpressions.Regex.Escape(piece.Name)}\.{System.Text.RegularExpressions.Regex.Escape(name)}\.");
        if (piece.Points.Any(pt => pt.Name != name && (rx.IsMatch(pt.X) || rx.IsMatch(pt.Y)))) return true;
        return p.Pieces.Where(o => o != piece).SelectMany(o => o.Points).Any(pt => rxOther.IsMatch(pt.X) || rxOther.IsMatch(pt.Y));
    }
}

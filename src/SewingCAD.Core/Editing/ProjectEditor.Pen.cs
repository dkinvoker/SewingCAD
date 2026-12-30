using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Edges drawn with the pen, one after another.</summary>
public static partial class ProjectEditor
{
    /// <summary>Adds the edge from one point to another; with handles (see <see cref="PenDraft.Curve"/>) it is a curve.</summary>
    public static Segment AddPenEdge(Project p, string pieceIdOrName, string from, string to, (Vec2 Control1, Vec2 Control2)? curve)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (curve is not { } c) return AddSegment(p, piece.Id, from, to);
        string Handle(Vec2 at)
        {
            var name = NextPointName(piece, "h");
            SetPoint(p, piece.Id, name, Text(at.X), Text(at.Y), construction: true);
            return name;
        }
        return AddSegment(p, piece.Id, from, to, SegmentKind.Cubic, Handle(c.Control1), Handle(c.Control2));

        static string Text(double v) => Expression.FormatNumber(Math.Round(v, 2));
    }

    /// <summary>
    /// Takes back the last thing drawn: the edge that ends at <paramref name="last"/> with its handles, and that point when the pen
    /// made it and nothing else needs it. Returns the point the line ends at now, or null when nothing is left of it.
    /// </summary>
    public static string? StepBack(Project p, string pieceIdOrName, string last, bool removePoint = true)
    {
        var piece = GetPiece(p, pieceIdOrName);
        string? now = null;
        var loose = new List<string?>();
        if (piece.Outline.LastOrDefault() is { } edge && edge.To == last)
        {
            now = edge.From;
            loose.AddRange([edge.Control1, edge.Control2]);
            EditOutline(p, piece, () => { piece.Outline.Remove(edge); return null; });
        }
        if (removePoint) loose.Add(last);
        foreach (var name in loose.OfType<string>())
            if (!IsPointReferenced(p, piece, name)) piece.Points.RemoveAll(x => x.Name == name);
        return now;
    }

    /// <summary>Removes a line drawn inside the piece, and its points when nothing else uses them.</summary>
    public static void RemoveInternalLine(Project p, Piece piece, Segment line)
    {
        piece.InternalLines.Remove(line);
        foreach (var name in new[] { line.Control1, line.Control2, line.From, line.To }.OfType<string>().Distinct())
            if (!IsPointReferenced(p, piece, name)) piece.Points.RemoveAll(x => x.Name == name);
    }
}

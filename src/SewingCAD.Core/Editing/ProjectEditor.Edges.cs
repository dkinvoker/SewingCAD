using System.Globalization;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Setting the length of an edge and taking an edge out of the outline.</summary>
public static partial class ProjectEditor
{
    /// <summary>
    /// Gives a straight outline edge a length by moving one end along it. The end on the fold or the centre line stays,
    /// otherwise the first one. A number shifts the formulas of the moved end, a formula (<c>waist/4 + 2</c>) ties it to the
    /// other end so that the edge has this length in every size. Returns the moved point.
    /// </summary>
    public static string SetEdgeLength(Project p, string pieceIdOrName, int edgeIndex, string length)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (edgeIndex < 0 || edgeIndex >= piece.Outline.Count) throw new EditException(CoreText.F("Edge index {0} out of range", edgeIndex));
        var edge = piece.Outline[edgeIndex];
        if (edge.Kind != SegmentKind.Line) throw new EditException(CoreText.T("Only a straight edge can be given a length"));
        RequireFormula(length, CoreText.T("edge length"));
        var target = ProjectEvaluator.EvaluateFormula(p, length, piece);
        if (target is not (> 0 and <= 1000)) throw new EditException(CoreText.T("The length of an edge must be more than 0 cm"));
        var points = ProjectEvaluator.EvaluatePoints(p, piece);
        if (!points.TryGetValue(edge.From, out var a) || !points.TryGetValue(edge.To, out var b) || Vec2.Distance(a, b) < 1e-6)
            throw new EditException(CoreText.T("This edge has no direction yet: move one of its ends first"));

        var ends = KeepsPlace(edge.To, b) && !KeepsPlace(edge.From, a) ? new[] { edge.From, edge.To } : [edge.To, edge.From];
        var before = piece.Points.Select(x => (Point: x, x.X, x.Y)).ToList();
        foreach (var moved in ends)
        {
            var (still, from, at) = moved == edge.To ? (edge.From, a, b) : (edge.To, b, a);
            var direction = (at - from).Normalized;
            if (FormulaMath.IsNumber(length))
            {
                var d = from + direction * target - at;
                DragPoints(p, piece.Id, [moved], d.X, d.Y);
            }
            else
            {
                var point = piece.FindPoint(moved)!;
                if (Math.Abs(direction.X) > 1e-6) point.X = Along(still, "x", direction.X);
                if (Math.Abs(direction.Y) > 1e-6) point.Y = Along(still, "y", direction.Y);
            }
            var now = ProjectEvaluator.EvaluatePoints(p, piece);
            if (now.TryGetValue(edge.From, out var na) && now.TryGetValue(edge.To, out var nb) && Math.Abs(Vec2.Distance(na, nb) - target) < 0.02) return moved;
            foreach (var (point, x, y) in before) (point.X, point.Y) = (x, y);
        }
        throw new EditException(CoreText.F("The length between '{0}' and '{1}' follows from the formulas of other points: change those", edge.From, edge.To));

        bool KeepsPlace(string name, Vec2 at) =>
            piece.Outline.Any(s => s != edge && s.IsFold && (s.From == name || s.To == name)) || Math.Abs(at.X) < 1e-6 && Math.Abs(a.X - b.X) > 1e-6;

        string Along(string still, string axis, double part)
        {
            var amount = Expression.Parse(length).Identifiers.Contains(length.Trim()) ? length.Trim() : $"({length.Trim()})";
            var size = Math.Abs(part) > 1 - 1e-9 ? "" : "*" + Math.Abs(part).ToString("0.######", CultureInfo.InvariantCulture);
            return $"{still}.{axis} {(part > 0 ? "+" : "-")} {amount}{size}";
        }
    }

    /// <summary>
    /// Takes an edge out of a closed outline and joins its neighbours: the first end of the edge goes away and the edge
    /// before it ends where the removed edge ended (the other way round when formulas need the first end).
    /// </summary>
    public static void RemoveEdge(Project p, string pieceIdOrName, int edgeIndex)
    {
        var piece = GetPiece(p, pieceIdOrName);
        if (edgeIndex < 0 || edgeIndex >= piece.Outline.Count) throw new EditException(CoreText.F("Edge index {0} out of range", edgeIndex));
        var n = piece.Outline.Count;
        var (previous, edge, next) = (piece.Outline[(edgeIndex + n - 1) % n], piece.Outline[edgeIndex], piece.Outline[(edgeIndex + 1) % n]);
        if (previous.To != edge.From || edge.To != next.From)
        {
            // an open outline has nothing to join
            EditOutline(p, piece, () => { piece.Outline.Remove(edge); return null; });
            return;
        }
        var left = piece.Outline.Where(s => s != edge).ToList();
        if (left.Count < 2 || left.Count == 2 && left.All(s => s.Kind == SegmentKind.Line))
            throw new EditException(CoreText.T("The outline would have no area left: remove the piece instead"));

        var writeLengths = RememberEdgeLengths(p, piece);
        var dropLast = UsedInFormulas(p, piece, edge.From) && !UsedInFormulas(p, piece, edge.To);
        var (dropped, kept) = dropLast ? (edge.To, edge.From) : (edge.From, edge.To);
        var at = ProjectEvaluator.EvaluatePoints(p, piece);
        // the handle that belonged to the dropped point goes to the kept one
        var joined = dropLast ? next : previous;
        var handle = joined.Kind != SegmentKind.Cubic || joined.Control1 == joined.Control2 ? null : dropLast ? joined.Control1 : joined.Control2;
        if (handle != null && piece.FindPoint(handle) is { } h && at.TryGetValue(dropped, out var from) && at.TryGetValue(kept, out var to))
        {
            h.X = FormulaMath.Shift(h.X, to.X - from.X);
            h.Y = FormulaMath.Shift(h.Y, to.Y - from.Y);
        }
        EditOutline(p, piece, () =>
        {
            piece.Outline.Remove(edge);
            if (dropLast) next.From = kept;
            else previous.To = kept;
            return null;
        });
        writeLengths();
        piece.CutOnFold &= !edge.IsFold || piece.Outline.Any(s => s.IsFold);
        piece.Notches.Remove(dropped);
        foreach (var name in new[] { edge.Control1, edge.Control2, dropped }.OfType<string>().Distinct())
        {
            if (!IsPointReferenced(p, piece, name)) piece.Points.RemoveAll(x => x.Name == name);
            else if (name == dropped && piece.Outline.Concat(piece.InternalLines).All(s => s.From != name && s.To != name)) piece.FindPoint(name)!.IsConstruction = true;
        }
    }

    /// <summary>A formula anywhere in the project uses the point.</summary>
    private static bool UsedInFormulas(Project p, Piece piece, string name)
    {
        var used = false;
        var id = $"(?:{System.Text.RegularExpressions.Regex.Escape(piece.Id)}|{System.Text.RegularExpressions.Regex.Escape(piece.Name.Replace(" ", ""))})";
        var point = System.Text.RegularExpressions.Regex.Escape(name);
        var remote = new System.Text.RegularExpressions.Regex($@"(?<![\p{{L}}\p{{Nd}}_.]){id}\.{point}\.([xy]|len)\b");
        var local = new System.Text.RegularExpressions.Regex($@"(?<![\p{{L}}\p{{Nd}}_.]){point}\.([xy]|len)\b");
        Renaming.RewriteFormulas(p, f => { used |= remote.IsMatch(f); return f; });
        Renaming.RewritePieceFormulas(p, piece, f => { used |= local.IsMatch(f); return f; });
        return used;
    }
}

using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Drape;

/// <summary>
/// The facing of a slanted pocket fills the corner cut off the panel and reaches a few centimetres under it. Cloth lying double
/// there would push the panel away, so in 3D the facing ends at the opening and is joined to the panel along it.
/// </summary>
internal static class PocketOpenings
{
    /// <summary>The project as it is draped; the same object when it has no such pocket.</summary>
    public static Project Close(Project project)
    {
        var shown = project.Pieces.Where(p => p.Placement is { Hidden: false, Region: not ("flat" or "pocket") } && p.Outline.Count > 3)
            .GroupBy(p => p.Placement.Region).Where(g => g.Count() > 1).ToList();
        if (project.IsObject || shown.Count == 0) return project;
        var ev = ProjectEvaluator.Evaluate(project);
        Project? changed = null;
        foreach (var region in shown)
            foreach (var panel in region)
                foreach (var facing in region.Where(f => f != panel && GarmentLayout.IsHalf(f) && GarmentLayout.IsHalf(panel)))
                    if (Find(ev.Piece(panel.Id)!, ev.Piece(facing.Id)!) is var (edge, first, count))
                        End(changed ??= ProjectSerializer.Clone(project), ev.Piece(panel.Id)!, edge, ev.Piece(facing.Id)!, first, count);
        return changed ?? project;
    }

    /// <summary>
    /// An edge of the panel that runs across the facing from one of its corners to another: its number, and the edges of the
    /// facing that lie in the opening (the first and how many).
    /// </summary>
    private static (int Edge, int First, int Count)? Find(EvaluatedPiece panel, EvaluatedPiece facing)
    {
        if (!panel.IsValid || !facing.IsValid || Polygon.Contains(panel.SeamLine, facing.SeamLine[0]) && facing.SeamLine.All(q => Polygon.Contains(panel.SeamLine, q))) return null;
        var n = facing.Edges.Count;
        for (var e = 0; e < panel.Edges.Count; e++)
        {
            var line = panel.Edges[e].Points;
            int Corner(Vec2 at) => facing.Edges.FindIndex(x => Vec2.Distance(x.Points[0], at) < 0.05);
            var (a, b) = (Corner(line[0]), Corner(line[^1]));
            if (a < 0 || b < 0 || a == b || !Polygon.Contains(facing.SeamLine, (line[0] + line[^1]) / 2)) continue;
            foreach (var (from, to) in new[] { (a, b), (b, a) })
            {
                var count = ((to - from) % n + n) % n;
                if (count < 2 || count > n - 2) continue;
                // the part between the two corners lies outside the panel, the rest under it
                bool Under(int i) => facing.Edges[i % n].Points is var q && Polygon.Contains(panel.SeamLine, (q[q.Count / 2] + q[q.Count / 2 - 1]) / 2);
                if (!Enumerable.Range(from, count).Any(Under)) return (e, from, count);
            }
        }
        return null;
    }

    private static void End(Project p, EvaluatedPiece panel, int edge, EvaluatedPiece whole, int first, int count)
    {
        var facing = p.FindPiece(whole.Source.Id)!;
        var n = facing.Outline.Count;
        var kept = Enumerable.Range(first, count).Select(i => facing.Outline[i % n]).ToList();
        var line = new Segment { From = kept[^1].To, To = kept[0].From };
        // the line comes first: edges after a single one keep their numbers
        ProjectEditor.EditOutline(p, facing, () =>
        {
            facing.Outline = [line, .. kept];
            return null;
        });
        ProjectEditor.AddSeam(p, panel.Source.Id, edge, facing.Id, 0);
        // it stands beside the panel, as far from the centre as it is drawn
        var centre = 0.0;
        if (panel.Edges.FirstOrDefault(e => e.Source.IsFold) is { } fold) centre = fold.Points[0].X;
        else if (panel.Source.Placement.Region.StartsWith("leg", StringComparison.Ordinal))
            centre = Math.Max(0, panel.Edges[edge].Points.MinBy(q => q.Y) is var upper ? panel.SeamLine.Where(q => Math.Abs(q.Y - upper.Y) < 3).Min(q => q.X) : 0);
        facing.Placement.Offset = Enumerable.Range(first, count).SelectMany(i => whole.Edges[i % n].Points).Min(q => q.X) - centre;
    }
}

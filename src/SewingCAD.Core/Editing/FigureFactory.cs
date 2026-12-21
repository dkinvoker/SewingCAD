using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Builds instruction figures automatically from the pieces and seams of a step.</summary>
public static class FigureFactory
{
    /// <summary>
    /// Suggested figures for a step: one diagram per seam (pieces laid right sides together with the stitching line and
    /// pins), or the pieces of the step side by side when the step sews nothing.
    /// </summary>
    public static List<StepFigure> ForStep(Project p, InstructionStep step, int maxSeamFigures = 2)
    {
        var ev = ProjectEvaluator.Evaluate(p);
        var result = new List<StepFigure>();
        var seams = step.Seams.Select(id => p.Seams.FirstOrDefault(s => s.Id == id)).OfType<Seam>().ToList();
        // one figure per pair of pieces (e.g. left and right side seams share one drawing)
        foreach (var group in seams.GroupBy(s => (s.PieceA, s.PieceB)).Take(maxSeamFigures))
            result.Add(ForSeams(p, ev, [.. group]));
        if (result.Count == 0 && step.Pieces.Count > 0)
            result.Add(ForPieces(p, step.Pieces));
        return result;
    }

    public static StepFigure ForPieces(Project p, IEnumerable<string> pieceIds, string side = "right")
    {
        var fig = new StepFigure { Kind = FigureKinds.Diagram };
        foreach (var id in pieceIds.Distinct())
            if (p.FindPiece(id) != null) fig.Pieces.Add(new FigurePiece { PieceId = id, Side = side });
        return fig;
    }

    public static StepFigure ForSeam(Project p, Seam seam) => ForSeams(p, ProjectEvaluator.Evaluate(p), [seam]);

    /// <summary>Seams joining the same two pieces drawn in one figure.</summary>
    public static StepFigure ForSeams(Project p, EvaluatedProject ev, IReadOnlyList<Seam> seams)
    {
        var first = seams[0];
        var fig = new StepFigure { Kind = FigureKinds.Diagram, Pins = true };
        var a = ev.Piece(first.PieceA);
        var b = ev.Piece(first.PieceB);
        if (a == null || b == null) return fig;

        if (first.PieceA == first.PieceB)
        {
            // a piece sewn to itself (sleeve or leg seam): show it with both edges stitched
            fig.Pieces.Add(new FigurePiece { PieceId = a.Source.Id, Side = "wrong" });
            foreach (var s in seams)
            {
                fig.Stitches.Add(new FigureStitch { PieceId = a.Source.Id, Edge = s.EdgeA });
                fig.Stitches.Add(new FigureStitch { PieceId = a.Source.Id, Edge = s.EdgeB });
                // fold the piece so that the two edges meet
                var ma = Mid(a, s.EdgeA);
                var mb = Mid(a, s.EdgeB);
                fig.Marks.Add(new FigureMark { Type = "arrow", PieceId = a.Source.Id, X = ma.X + (mb.X - ma.X) * 0.2, Y = ma.Y + (mb.Y - ma.Y) * 0.2, X2 = ma.X + (mb.X - ma.X) * 0.8, Y2 = ma.Y + (mb.Y - ma.Y) * 0.8 });
            }
            fig.Pins = false;
            return fig;
        }

        var multi = seams.Any(s => s.MoreA is { Count: > 0 } || s.MoreB is { Count: > 0 });
        if (!multi && Stackable(a, first.EdgeA) && Stackable(b, first.EdgeB) && SimilarLength(a, first.EdgeA, b, first.EdgeB))
        {
            // right sides together: the larger piece right side up, the smaller on top wrong side up along the sewn edge
            var bottomIsA = a.Area >= b.Area;
            var (bottom, bottomEdge, top, topEdge) = bottomIsA ? (a, first.EdgeA, b, first.EdgeB) : (b, first.EdgeB, a, first.EdgeA);
            fig.Pieces.Add(new FigurePiece { PieceId = bottom.Source.Id, Side = "right" });
            fig.Pieces.Add(new FigurePiece { PieceId = top.Source.Id, Side = "wrong", AlignTo = $"{bottom.Source.Id}:{bottomEdge}", Edge = topEdge });
            foreach (var s in seams)
                fig.Stitches.Add(bottomIsA
                    ? new FigureStitch { PieceId = s.PieceB, Edge = s.EdgeB }
                    : new FigureStitch { PieceId = s.PieceA, Edge = s.EdgeA });
        }
        else
        {
            return SideBySide(ev, seams);
        }
        return fig;
    }

    /// <summary>Curved, eased or multi-piece seams: the pieces side by side with the matching edges marked.</summary>
    private static StepFigure SideBySide(EvaluatedProject ev, IReadOnlyList<Seam> seams)
    {
        var fig = new StepFigure { Kind = FigureKinds.Diagram, Pins = false };
        foreach (var id in seams.SelectMany(s => s.AllEdges()).Select(e => e.Piece).Distinct().Where(id => ev.Piece(id) != null))
            fig.Pieces.Add(new FigurePiece { PieceId = id, Side = "right" });
        foreach (var (piece, edge) in seams.SelectMany(s => s.AllEdges()).Distinct().Where(e => ev.Piece(e.Piece) != null))
            fig.Stitches.Add(new FigureStitch { PieceId = piece, Edge = edge });
        return fig;
    }

    private static Vec2 Mid(EvaluatedPiece piece, int edge)
    {
        if (edge < 0 || edge >= piece.Edges.Count) return default;
        var pts = piece.Edges[edge].Points;
        return (pts[0] + pts[^1]) / 2;
    }

    /// <summary>True when an edge is nearly straight (pieces can be drawn lying on top of each other).</summary>
    private static bool Stackable(EvaluatedPiece piece, int edge)
    {
        if (edge < 0 || edge >= piece.Edges.Count) return false;
        var pts = piece.Edges[edge].Points;
        var a = pts[0];
        var b = pts[^1];
        var chord = Vec2.Distance(a, b);
        if (chord < 1) return false;
        var dir = (b - a) / chord;
        var maxDev = pts.Max(p => Math.Abs(Vec2.Cross(dir, p - a)));
        return maxDev / chord < 0.06;
    }

    private static bool SimilarLength(EvaluatedPiece a, int ea, EvaluatedPiece b, int eb)
    {
        if (ea < 0 || ea >= a.Edges.Count || eb < 0 || eb >= b.Edges.Count) return false;
        var la = a.Edges[ea].Length;
        var lb = b.Edges[eb].Length;
        return Math.Abs(la - lb) <= 0.12 * Math.Max(la, lb);
    }

    public static StepFigure Section(string type, string caption = "") =>
        new() { Kind = FigureKinds.Section, Section = type, Caption = caption };

    public static StepFigure Machine(string stitch, double length, double width = 0, string needle = "", string foot = "", string thread = "", string notes = "", string caption = "") =>
        new()
        {
            Kind = FigureKinds.Machine,
            Caption = caption,
            Machine = new MachineSettings { Stitch = stitch, Length = length, Width = width, Needle = needle, Foot = foot, Thread = thread, Notes = notes },
        };

    public static StepFigure Cutting(string? materialId = null, string caption = "") =>
        new() { Kind = FigureKinds.Cutting, MaterialId = materialId, Caption = caption };
}

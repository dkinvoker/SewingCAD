using System.Text.RegularExpressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Evaluation;

internal enum FreeEdgeKind { Crotch, Inseam, Side, Shoulder, Armhole, Centre }

/// <summary>
/// Edges of the body of a garment that have to be sewn but are in no seam. Only what is certain from the shape is listed: a hem, a
/// neckline, a vent or a front that stays open is no mistake.
/// </summary>
internal static partial class FreeEdges
{
    /// <summary>Edges that stay open on purpose say so.</summary>
    [GeneratedRegex(@"\b(open|slit|vent|slot|zip|fly|placket|button|rozci|rozpor|otw[oó]r|otwart|zam[ek]|listw|guzik)", RegexOptions.IgnoreCase)]
    private static partial Regex OpenWords();

    [GeneratedRegex(@"\b(armhole|pach[ay]|podkrój)", RegexOptions.IgnoreCase)]
    private static partial Regex ArmholeWords();

    /// <summary>The free edges of each kind on each piece, by number.</summary>
    public static List<(Piece Piece, FreeEdgeKind Kind, List<int> Edges)> Find(EvaluatedProject ev, IEnumerable<Piece> pieces)
    {
        var result = new List<(Piece, FreeEdgeKind, List<int>)>();
        if (ev.Source.IsObject) return result;
        var sewn = ev.Source.Seams.SelectMany(s => s.AllEdges()).ToHashSet();
        var regions = ev.Source.Pieces.Where(p => !p.Placement.Hidden && p.Outline.Count > 0).Select(p => p.Placement.Region).ToHashSet();
        var sleeves = regions.Any(r => r.StartsWith("sleeve", StringComparison.Ordinal));
        foreach (var src in pieces)
        {
            if (ev.Piece(src.Id) is not { IsValid: true, IsOpen: false } piece || piece.Edges.Count != src.Outline.Count) continue;
            bool Free(int e) => !src.Outline[e].IsFold && !sewn.Contains((src.Id, e)) && !OpenWords().IsMatch(src.Outline[e].Label) && !Fastened(ev, piece, e);
            void Add(FreeEdgeKind kind, IEnumerable<int> edges)
            {
                if (edges.Distinct().Where(Free).Order().ToList() is { Count: > 0 } free) result.Add((src, kind, free));
            }

            var region = src.Placement.Region;
            if (region.StartsWith("leg", StringComparison.Ordinal))
            {
                if ((LegOutline.Of(piece) ?? LegOutline.Of(piece, shallow: true)) is not { } leg) continue;
                // the straight part above a sewn curve is taken for a part of the same seam
                if (Free(leg.Centre.MaxBy(e => piece.Edges[e].Points.Max(q => q.Y)))) Add(FreeEdgeKind.Crotch, leg.Centre);
                Add(FreeEdgeKind.Inseam, leg.Inseam);
                if (PieceShape.Of(piece) is { } shape) Add(FreeEdgeKind.Side, shape.PanelSide().Except(leg.Centre).Except(leg.Inseam));
            }
            else if (region is "front" or "back" && PieceShape.Of(piece) is { } shape)
            {
                var other = regions.Contains(region == "front" ? "back" : "front");
                if (shape.IsBodice)
                {
                    if (other)
                    {
                        Add(FreeEdgeKind.Shoulder, [shape.ShoulderEdge]);
                        Add(FreeEdgeKind.Side, shape.SideEdges);
                    }
                }
                else if (other && WaistEdge.IsPanel(piece)) Add(FreeEdgeKind.Side, FitReport.Ring(piece) == null ? shape.PanelSide() : Straight(piece));
                // below a yoke the shoulder is on another piece, and only the label tells
                if (sleeves) Add(FreeEdgeKind.Armhole, (shape.IsBodice ? Armhole(piece, shape) : []).Concat(Enumerable.Range(0, src.Outline.Count).Where(e => ArmholeWords().IsMatch(src.Outline[e].Label))));
                if (region == "back" && src.MirroredPair && shape.CentreEdge < 0 && src.Outline.All(s => !s.IsFold))
                    Add(FreeEdgeKind.Centre, Centre(piece, shape));
            }
        }
        return result;
    }

    /// <summary>The edges between the shoulder and the underarm.</summary>
    private static List<int> Armhole(EvaluatedPiece piece, PieceShape shape)
    {
        var outline = piece.Source.Outline;
        var n = outline.Count;
        var forward = outline[shape.ShoulderEdge].To == shape.Shoulder;
        var result = new List<int>();
        for (var k = 1; k < n; k++)
        {
            var e = ((shape.ShoulderEdge + (forward ? k : -k)) % n + n) % n;
            result.Add(e);
            if ((forward ? outline[e].To : outline[e].From) == shape.Underarm) return result;
        }
        return [];
    }

    /// <summary>The two ends of a circle skirt.</summary>
    private static IEnumerable<int> Straight(EvaluatedPiece piece) => Enumerable.Range(0, piece.Edges.Count).Where(i => piece.Edges[i].Source.Kind == SegmentKind.Line && piece.Edges[i].Length > 5);

    /// <summary>The upright edges along the centre line, from the top down.</summary>
    private static List<int> Centre(EvaluatedPiece piece, PieceShape shape) => Enumerable.Range(0, piece.Edges.Count)
        .Where(i => piece.Edges[i].Points is var line && line.All(q => Math.Abs(q.X - shape.Centre) < 2.5) && Math.Abs(line[0].Y - line[^1].Y) > 5)
        .OrderBy(i => piece.Edges[i].Points.Min(q => q.Y)).ToList();

    /// <summary>A zip, buttons or snaps run along most of the edge.</summary>
    private static bool Fastened(EvaluatedProject ev, EvaluatedPiece piece, int edge)
    {
        var line = piece.Edges[edge].Points;
        double Away(Vec2 q) => Enumerable.Range(0, line.Count - 1).Min(i =>
        {
            var d = line[i + 1] - line[i];
            var t = Vec2.Dot(d, d) is > 1e-12 and var l ? Math.Clamp(Vec2.Dot(q - line[i], d) / l, 0, 1) : 0;
            return Vec2.Distance(q, line[i] + d * t);
        });
        return ev.Source.Accessories.Any(a => a.PieceId == piece.Source.Id
            && a.Type is AccessoryTypes.Zipper or AccessoryTypes.Button or AccessoryTypes.Snap or AccessoryTypes.Clip or AccessoryTypes.Buckle
            && AccessoryGeometry.Line(ev.Source, a) is var (from, to) && Away(from) < 3 && Away(to) < 3 && Vec2.Distance(from, to) > 0.4 * piece.Edges[edge].Length);
    }
}

using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>A zip put into a seam.</summary>
/// <param name="End">Point of the piece where the zip ends and the closed seam begins.</param>
/// <param name="AtSide">In the left side seam; otherwise in the centre seam.</param>
public sealed record SeamZip(Piece Piece, string End, Accessory Zip, bool AtSide);

public static partial class ProjectEditor
{
    /// <summary>Why no zip can be put into this edge, null when one can.</summary>
    public static string? ZipProblem(Project p, EvaluatedPiece piece, int edge)
    {
        if (edge < 0 || edge >= piece.Edges.Count || !IsPanelRegion(piece.Source)) return CoreText.T("Choose the side or the centre edge of a front or a back");
        var line = piece.Edges[edge].Points;
        var (from, to) = (WaistEdge.Depth(piece, line[0]), WaistEdge.Depth(piece, line[^1]));
        var upper = from < to ? line[0] : line[^1];
        if (Math.Min(from, to) > 5 || Math.Abs(from - to) < 5 || WaistEdge.Is(piece, edge)) return CoreText.T("A zip needs an edge that runs down from the top of the piece");
        if (LegOutline.Of(piece) is { } leg && leg.Inseam.Contains(edge)) return CoreText.T("A zip needs an edge that runs down from the top of the piece");
        if (p.Accessories.Any(a => a.PieceId == piece.Source.Id && a.Type == AccessoryTypes.Zipper && ZipLine(p, a) is var (a0, a1) && Math.Min(Vec2.Distance(a0, upper), Vec2.Distance(a1, upper)) < 6))
            return CoreText.T("There is a zip here already");
        if (WaistEdge.IsNearCentre(piece, upper)) return null;
        var seam = p.Seams.FirstOrDefault(s => !s.IsSelfSeam() && s.AllEdges().Contains((piece.Source.Id, edge)));
        return seam == null ? CoreText.T("Sew this edge to the other piece first: the zip goes into the seam") : null;
    }

    private static bool IsPanelRegion(Piece piece) => piece.Placement.Region is "front" or "back" or "leg-front" or "leg-back";

    /// <summary>The zip opens the garment at the top of its panel, as the assistants for a zip and a fly make it; one of a pocket does not.</summary>
    internal static bool IsOpeningZip(EvaluatedProject ev, Accessory zip)
    {
        if (ev.Piece(zip.PieceId) is not { IsValid: true } piece || ZipLine(ev.Source, zip) is not var (a, b)) return false;
        var (from, to) = (WaistEdge.Depth(piece, a), WaistEdge.Depth(piece, b));
        return Math.Min(from, to) <= 6 && Math.Abs(from - to) >= 5;
    }

    private static (Vec2 A, Vec2 B)? ZipLine(Project p, Accessory a) => AccessoryGeometry.Line(p, a);

    /// <summary>
    /// Puts a concealed zip into the seam that starts at the top of a panel. At the centre the seam is divided: it stays below the
    /// zip only, and a piece cut on the fold becomes a pair with a centre seam. The two sides of a garment share one drawn edge, so a
    /// side seam stays whole; notches on both pieces show how far the left one is left open.
    /// </summary>
    /// <param name="length">Length of the opening (formula, cm). Null = to the hips.</param>
    public static SeamZip AddZip(Project p, string pieceIdOrName, int edge, string? length = null, bool step = true)
    {
        var piece = GetPiece(p, pieceIdOrName);
        RequireEdge(piece, edge);
        if (string.IsNullOrWhiteSpace(length)) length = null;
        if (length != null) RequireFormula(length, "edge length");
        var made = RequireEvaluated(p, piece);
        if (ZipProblem(p, made, edge) is { } problem) throw new EditException(problem);
        var segment = piece.Outline[edge];
        var line = made.Edges[edge].Points;
        var atEnd = WaistEdge.Depth(made, line[^1]) < WaistEdge.Depth(made, line[0]);
        var top = atEnd ? segment.To : segment.From;
        var atSide = !WaistEdge.IsNearCentre(made, atEnd ? line[^1] : line[0]);
        var seam = p.Seams.FirstOrDefault(s => s.AllEdges().Contains((piece.Id, edge)));

        // the panel on the other side of the seam, with its edge at the top
        (Piece Piece, Segment Edge, bool AtEnd)? partner = null;
        if (atSide)
        {
            var ev = ProjectEvaluator.Evaluate(p);
            var others = seam!.SideA().Contains((piece.Id, edge)) ? seam.SideB() : seam.SideA();
            var found = others.Select(e => (Made: ev.Piece(e.Piece)!, e.Edge)).Where(e => e.Edge < e.Made.Edges.Count)
                .Select(e => (e.Made, e.Edge, Ends: (First: WaistEdge.Depth(e.Made, e.Made.Edges[e.Edge].Points[0]), Last: WaistEdge.Depth(e.Made, e.Made.Edges[e.Edge].Points[^1]))))
                .MinBy(e => Math.Min(e.Ends.First, e.Ends.Last));
            if (p.Seams.Any(s => PocketOpening(p, s, piece.Id) || PocketOpening(p, s, found.Made.Source.Id)))
                throw new EditException(CoreText.T("There is a pocket in this side seam: put the zip into the centre seam of the back"));
            partner = (found.Made.Source, found.Made.Source.Outline[found.Edge], found.Ends.Last < found.Ends.First);
        }

        // down to the end of the edge when that is where the hips are
        var lengths = EverySize(p).Select(e => e.Piece(piece.Id)!.Edges[edge].Length).ToList();
        var whole = length == null && atSide && lengths.All(x => x is > 7 and < 26);
        string end;
        if (whole) end = atEnd ? segment.From : segment.To;
        else
        {
            length = Named(p, new Piece { Name = BlockLibrary.UsesPolishNames(p) ? "zamek" : "zip" }, length ?? DefaultZipLength(p, piece),
                BlockLibrary.UsesPolishNames(p) ? "_dł" : "_length", CoreText.T("Length of the zip opening"));
            RequireRoom(p, piece, segment, length);
            if (partner is { } other) RequireRoom(p, other.Piece, other.Edge, length);
            if (atSide)
            {
                end = MarkAt(piece, segment, atEnd);
                partner!.Value.Piece.Notches.Add(MarkAt(partner.Value.Piece, partner.Value.Edge, partner.Value.AtEnd));
            }
            else
            {
                if (segment.IsFold)
                {
                    var cut = InstructionDraft.CuttingLines(p, piece);
                    OpenFold(p, piece);
                    InstructionDraft.ReplaceCutting(p, cut, InstructionDraft.CuttingLines(p, piece));
                }
                end = DivideFrom(p, piece, segment, length, atEnd, out var upper);
                upper.Label = CoreText.T("zip");
                if (!p.Seams.Any(s => s.AllEdges().Contains((piece.Id, piece.Outline.IndexOf(segment)))))
                {
                    var i = piece.Outline.IndexOf(segment);
                    AddSeam(p, piece.Id, i, piece.Id, i, name: segment.Label.Length > 0 ? Capital(segment.Label) : CoreText.T("Centre seam"));
                }
            }
        }
        if (whole && partner is { } next)
        {
            var name = next.AtEnd ? next.Edge.From : next.Edge.To;
            if (!next.Piece.Notches.Contains(name)) next.Piece.Notches.Add(name);
        }
        if (!piece.Notches.Contains(end)) piece.Notches.Add(end);

        var zip = AddAccessory(p, AccessoryTypes.Zipper, piece.Id, $"{top}.x", $"{top}.y", $"{end}.x", $"{end}.y", size: 0.5,
            color: p.FindMaterial(piece.MaterialId)?.Color ?? "#444444", finish: "plastic", name: CoreText.T("Concealed zip"));
        RequireSound(p, piece);
        if (partner is { } panel) RequireSound(p, panel.Piece);
        var result = new SeamZip(piece, end, zip, atSide);
        if (step) AddZipStep(p, result, partner?.Piece, seam ?? p.Seams.FirstOrDefault(s => s.AllEdges().Contains((piece.Id, piece.Outline.IndexOf(segment)))));
        return result;

        string MarkAt(Piece target, Segment s, bool fromEnd)
        {
            var cut = CutEdge(target, s, target, length, fromEnd, "Z");
            foreach (var h in cut.Near.Handles().Concat(cut.Rest.Handles())) HideUnusedPoint(p, target, h);
            target.FindPoint(cut.Point)!.IsConstruction = true;
            return cut.Point;
        }
    }

    private static string Capital(string s) => char.ToUpper(s[0], System.Globalization.CultureInfo.CurrentCulture) + s[1..];

    /// <summary>Reaches the hips of a skirt or trousers, the waist and hips of a dress; shorter for children.</summary>
    private static string DefaultZipLength(Project p, Piece piece)
    {
        string? Name(string english) => p.Measurements.FirstOrDefault(m => NameLocalizer.Translate(m.Name, "en") == english)?.Name;
        if (piece.Placement.Top <= 15) return Name("height") is { } h ? $"round({h}*0.3)" : "50";
        var child = p.Audience == "kids";
        if (piece.Placement.Region.StartsWith("leg", StringComparison.Ordinal) && Name("rise") is { } rise) return child ? $"{rise}*0.6" : $"min(20; {rise}*0.75)";
        return child && Name("height") is { } height ? $"round({height}*0.13)" : "20";
    }

    /// <summary>A piece cut on the fold becomes two mirrored ones with a seam at the centre.</summary>
    private static void OpenFold(Project p, Piece piece)
    {
        var folds = Enumerable.Range(0, piece.Outline.Count).Where(i => piece.Outline[i].IsFold).ToList();
        piece.CutOnFold = false;
        piece.MirroredPair = true;
        piece.CutCount = Math.Max(1, piece.CutCount) * 2;
        foreach (var i in folds)
        {
            piece.Outline[i].IsFold = false;
            if (piece.Outline[i].Label.Length == 0) piece.Outline[i].Label = CoreText.T(piece.Placement.Region.EndsWith("back", StringComparison.Ordinal) ? "centre back" : "centre front");
            AddSeam(p, piece.Id, i, piece.Id, i, name: Capital(piece.Outline[i].Label));
        }
    }

    /// <summary>
    /// Divides an edge <paramref name="length"/> cm from its end (or start); its seam stays on the other part, which is still
    /// <paramref name="edge"/>. Returns the point of the division and the new open part.
    /// </summary>
    private static string DivideFrom(Project p, Piece piece, Segment edge, string length, bool atEnd, out Segment open)
    {
        var divided = CutEdge(piece, edge, piece, length, atEnd);
        var (near, rest) = (divided.Near, divided.Rest);
        var old = edge.Handles().ToList();
        var from = edge.From;
        RewriteEdgeLength(p, piece, from, prefix => $"({prefix}{from}.len + {prefix}{divided.Point}.len)");
        EditOutline(p, piece, () =>
        {
            var i = piece.Outline.IndexOf(edge);
            (edge.From, edge.To, edge.Control1, edge.Control2) = (rest.From, rest.To, rest.Control1, rest.Control2);
            piece.Outline.Insert(atEnd ? i + 1 : i, near);
            return null;
        });
        foreach (var name in old) HideUnusedPoint(p, piece, name);
        piece.Notches.Add(divided.Point);
        open = near;
        return divided.Point;
    }
}

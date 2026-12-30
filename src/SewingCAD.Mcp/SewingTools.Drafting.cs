using System.ComponentModel;
using ModelContextProtocol.Server;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Mcp;

/// <summary>Tools that turn a freely drawn outline into a pattern: place, grain, links to the body, the back and matching notches.</summary>
public sealed partial class SewingTools
{
    [McpServerTool(Name = "place_piece")]
    [Description("Says what part of the garment a closed piece is: sets its 3D region, hangs skirts, trousers and waistbands from the waist, cuts sleeves, cuffs and legs as a pair. Without region it is guessed from the name, the shape and the other pieces (a second front becomes the back). onFold puts the straight centre edge on the fold or takes it off; omitted, half of a front or back goes on the fold when nothing was said yet. Adds an upright grain line if there is none. Returns what the piece is now.")]
    public string PlacePiece(string piece, [Description("front, back, sleeve-left, leg-front, collar, waistband, …; omit to guess")] string? region = null, bool? onFold = null) =>
        Mutate(p =>
        {
            var target = ProjectEditor.GetPiece(p, piece);
            if (region != null) ProjectEditor.SetRegion(p, target.Id, region);
            else if (target.Placement is { Region: "front", Top: 0 }) ProjectEditor.FinishOutline(p, target.Id);
            else ProjectEditor.SetRegion(p, target.Id, ProjectEditor.SuggestRegion(p, target.Id));
            if (onFold is { } fold) ProjectEditor.SetHalfOnFold(p, target.Id, fold);
            if (target.Grainline.Count == 0) ProjectEditor.SetGrain(p, target.Id);
        }, p =>
        {
            var x = ProjectEditor.GetPiece(p, piece);
            return new { x.Id, x.Name, x.Placement.Region, x.Placement.Top, x.CutCount, x.CutOnFold, x.MirroredPair, x.Grainline };
        });

    [McpServerTool(Name = "set_grain")]
    [Description("Draws the grain line inside a piece, replacing the one it has: upright, or parallel to the outline edge alongEdge (0-based). Its ends are formulas of the corners, so it stays inside and parallel in every size. set_markings uses points of your own instead.")]
    public string SetGrain(string piece, int? alongEdge = null) =>
        Mutate(p => ProjectEditor.SetGrain(p, piece, alongEdge), p => new { ProjectEditor.GetPiece(p, piece).Grainline });

    [McpServerTool(Name = "suggest_links", ReadOnly = true)]
    [Description("Suggests formulas with body measurements for a piece drawn with plain numbers: its sizes (width, neck, shoulder, armhole, waist, cap, crotch, length – whatever the region has) or, with edge, the length of that straight edge. Every formula gives exactly the drawn size now. Use them in link_piece_to_measurements and link_edge_to_measurement.")]
    public string SuggestLinks(string piece, int? edge = null)
    {
        var p = session.Require();
        return edge is { } e
            ? Ok(new { edge = e, formulas = ProjectEditor.SuggestEdgeLinks(p, piece, e) })
            : Ok(new { links = ProjectEditor.SuggestLinks(p, piece).Select(LinkInfo) });
    }

    private static object LinkInfo(MeasureLink link) => new { size = link.Id, link.Label, drawn = Math.Round(link.Drawn, 2), link.Formula, link.Point };

    [McpServerTool(Name = "link_piece_to_measurements")]
    [Description("Makes a piece drawn with plain numbers follow the body. Its shape in the present size stays exactly as drawn; in other sizes the tied corners follow their formulas and all other points keep their place between them. formulas = the sizes to tie from suggest_links, e.g. {\"width\":\"chest/4\",\"length\":\"backLength\"}: the difference to the drawn size is added for you. Omit it to take all suggestions. Points that are formulas already stay. The piece must have its region (place_piece).")]
    public string LinkPieceToMeasurements(string piece, Dictionary<string, string>? formulas = null)
    {
        IReadOnlyList<MeasureLink>? made = null;
        return Mutate(p => made = ProjectEditor.LinkPiece(p, piece, formulas), _ => new { links = made!.Select(LinkInfo) });
    }

    [McpServerTool(Name = "link_edge_to_measurement")]
    [Description("Ties the length of one straight outline edge (0-based) to a formula with a body measurement. The drawn length stays now: the difference is added to the formula. Without formula the likeliest one is taken. Points in line with the moved end of a level or upright edge go with it, so a rectangle stays one. Returns the formula used.")]
    public string LinkEdgeToMeasurement(string piece, int edge, string? formula = null)
    {
        var used = "";
        return Mutate(p => used = ProjectEditor.LinkEdge(p, piece, edge, formula), _ => new { edge, formula = used });
    }

    [McpServerTool(Name = "make_back_from_front")]
    [Description("Makes the back of a front or of a trouser front. Its points refer to those of the front, so it follows every change; a bodice gets its own neckline 2 cm deep. Notions and bodice darts are left out. Sews shoulders and sides, of trousers also the inseam and the crotch, where the edges are free. note says what is left to do. Returns the piece, its edges and the seams.")]
    public string MakeBackFromFront(string piece, string? name = null)
    {
        BackMade? made = null;
        return Mutate(p => made = ProjectEditor.MakeBack(p, piece, name), p => new
        {
            back = Made(ProjectEvaluator.Evaluate(p), made!.Piece), seams = made.Seams.Select(s => new { s.Id, s.Name }), made.NeckRaised, made.Note,
        });
    }

    [McpServerTool(Name = "walk_seam", ReadOnly = true)]
    [Description("Walks the two sides of a seam (id or name) along each other as a tailor does with paper: lengths with darts closed, the drift left at the end (pieceA minus pieceB; ease = the intended part), and the notches of each side with the notch they meet and how far they miss it. Distances are cm from the start: the upper end, or the centre line for edges that run across. fromOtherEnd starts at the other end; turned lets the second side start at its other end. When one side runs over several pieces (a sleeve in front and back, a waistband) the single piece is pieceA, piecesB lists the others in the order of the walk and joints where they meet; round a garment drawn as a half they come twice, and turned starts on the opposite side. Then use add_seam_notches.")]
    public string WalkSeam(string seam, bool fromOtherEnd = false, bool turned = false) =>
        Ok(WalkInfo(session.Require(), seam, fromOtherEnd, turned));

    private static object WalkInfo(Project p, string seam, bool fromOtherEnd, bool turned)
    {
        var (walk, problem) = SeamWalk.Of(ProjectEvaluator.Evaluate(p), ProjectEditor.GetSeam(p, seam), fromOtherEnd, turned);
        if (walk == null) throw new EditException(problem!);
        static object Notch(WalkNotch n) => new { n.Name, at = Math.Round(n.At, 2), meets = n.Other, drift = Math.Round(n.Drift, 2), ok = n.Meets };
        return new
        {
            pieceA = walk.A.Source.Id, pieceB = walk.B.Source.Id, piecesB = walk.PiecesB.Select(x => x.Source.Id), joints = walk.Joints.Select(j => Math.Round(j, 2)), lengthA = Math.Round(walk.LengthA, 2), lengthB = Math.Round(walk.LengthB, 2),
            drift = Math.Round(walk.Drift, 2), ease = Math.Round(walk.Ease, 2), walk.Fits, notchesA = walk.NotchesA.Select(Notch), notchesB = walk.NotchesB.Select(Notch),
        };
    }

    [McpServerTool(Name = "add_seam_notches")]
    [Description("Puts matching notches on both sides of a seam at the given places, cm from the start as in walk_seam (same fromOtherEnd and turned). They are stored as a share of the edge, so they meet in every size; where ease is intended it is spread evenly. A notch that lies there already is used. Returns the walk afterwards.")]
    public string AddSeamNotches(string seam, [Description("e.g. [10, 25]")] List<double> at, bool fromOtherEnd = false, bool turned = false) =>
        Mutate(p =>
        {
            if (at.Count == 0) throw new EditException(CoreText.T("Give at least one place"));
            foreach (var place in at) ProjectEditor.AddSeamNotches(p, seam, place, fromOtherEnd, turned);
        }, p => WalkInfo(p, seam, fromOtherEnd, turned));
}

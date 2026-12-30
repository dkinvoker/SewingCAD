using System.ComponentModel;
using ModelContextProtocol.Server;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Model;

namespace SewingCAD.Mcp;

/// <summary>Tools that make several pieces, points and seams at once: sizes, waistbands, pockets, a fly.</summary>
public sealed partial class SewingTools
{
    private static object Made(EvaluatedProject ev, Piece piece) => new { piece.Id, piece.Name, edges = EdgeInfo(ev.Piece(piece.Id)!) };

    private static IEnumerable<string> InterfacingOf(Project p, Piece piece) => ProjectEditor.InterfacingOf(p, piece).Select(x => x.Id);

    [McpServerTool(Name = "add_sizes")]
    [Description("Adds standard sizes as measurement profiles with every body measurement of the project: table women (34-52), men (XS, S, M, L, XL, XXL, 3XL) or children (height 80-164 in steps of 6). The values are those the samples are graded with. Without sizes the whole table is added. A size the project already has is kept (listed in kept). unmatched lists project measurements the table does not know.")]
    public string AddSizes([Description("women, men or children")] string table, [Description("e.g. [\"36\",\"38\",\"40\"]")] List<string>? sizes = null)
    {
        SizesAdded? added = null;
        return Mutate(p => added = SizeTables.Add(p, OneOf(table, "table", SizeTables.All), sizes), _ => added);
    }

    [McpServerTool(Name = "add_waistband")]
    [Description("Drafts a straight folded waistband for the waist edges of the drawn half (front and back, e.g. [\"front:0\",\"back:0\"]; with a slanted pocket also the pocket facing) and sews it on. One edge is enough when the sides are sewn: the band goes on round the whole waist (waist lists the edges used). Its length follows the edges with darts closed, in every size. height = finished height, overlap = extension for the button (formulas, cm). opening: Front, Back, Side, or None for a closed pull-on ring without overlap; default: where the zip or fly is, else Side. Adds notches at the centres and sides, a fold line, the seam, a button, a piece of interfacing with its material and an illustrated instruction step. warning says when the garment does not open there or a panel is not sewn to the others yet, so that the band is too short. Returns the piece and its edges.")]
    public string AddWaistband(List<string> edges, string height = "4", string overlap = "3", string? opening = null, string? name = null, string? materialId = null)
    {
        Piece? band = null;
        string? warning = null, opens = null;
        List<(string Piece, int Edge)> waist = [];
        return Mutate(p =>
        {
            waist = ProjectEditor.WholeWaist(p, Edges(p, edges), out var missing);
            var at = opening == null ? ProjectEditor.OpeningOf(p, waist) ?? WaistbandOpening.Side : Enum.Parse<WaistbandOpening>(OneOf(opening, "opening", Enum.GetNames<WaistbandOpening>()));
            opens = at.ToString();
            warning = ProjectEditor.OpeningWarning(p, waist, at);
            if (missing.Count > 0)
                warning = $"The waistband is too short for the garment: {string.Join(", ", missing)} also has a waist, but is not sewn to these pieces. Sew the sides first (add_seam) or list all waist edges{(warning == null ? "" : ". " + warning)}";
            band = ProjectEditor.AddWaistband(p, waist, new WaistbandSpec(height, overlap) { Opening = at }, name, materialId);
        }, p =>
        {
            var ev = ProjectEvaluator.Evaluate(p);
            return new { band!.Id, band.Name, opening = opens, warning, waist = waist.Select(e => $"{e.Piece}:{e.Edge}"), interfacing = p.Pieces.FirstOrDefault(x => x != band && x.Name.StartsWith(band.Name + " – ", StringComparison.Ordinal))?.Id, edges = EdgeInfo(ev.Piece(band.Id)!), seam = SeamResult(p, p.Seams.First(s => s.PieceA == band.Id && s.EdgeA == 2)) };
        });
    }

    [McpServerTool(Name = "add_slant_pocket")]
    [Description("Makes a slanted (trouser) front pocket at the corner point where waist and side meet: cuts the corner off the front, drafts the facing that shows in the opening and the two pocket bags, adds a strip of interfacing for the opening, and lets the side and waist seams go on over the facing. across = distance of the opening from the side along the waist, down = its end along the side, bagWidth and bagDepth from the waist (formulas, cm; default 3.5, 17, 16, 29, less for children; stored as project variables). Sew side and waist seams before or after; afterwards include the facing: side [\"front:…\"] with moreA [\"pocketfacing:…\"]. Edge indexes of the front change. Adds an illustrated instruction step. Returns all pieces with their edges.")]
    public string AddSlantPocket(string piece, [Description("Corner point, e.g. WS of the trouser blocks")] string corner, string? across = null, string? down = null,
        string? bagWidth = null, string? bagDepth = null, string? bagMaterialId = null)
    {
        SlantPocket? made = null;
        return Mutate(p =>
        {
            var usual = SlantPocketSpec.For(p);
            made = ProjectEditor.AddSlantPocket(p, piece, corner, new SlantPocketSpec(across ?? usual.Across, down ?? usual.Down, bagWidth ?? usual.BagWidth, bagDepth ?? usual.BagDepth) { BagMaterial = bagMaterialId });
        }, p =>
        {
            var ev = ProjectEvaluator.Evaluate(p);
            return new { front = Made(ev, made!.Front), openingEdge = made.Opening, facing = Made(ev, made.Facing), upperBag = Made(ev, made.UpperBag), underBag = Made(ev, made.UnderBag), interfacing = InterfacingOf(p, made.Front) };
        });
    }

    [McpServerTool(Name = "add_fly")]
    [Description("Adds a zip fly to a front cut as a mirrored pair. edge = centre front edge that ends at the waist. Divides it where the fly ends (the centre seam stays below), draws the topstitching, adds the zip and drafts the facing and the shield with their interfacing. length along the edge (default 16, less for children) and width of the facing are formulas (cm). Refuses side seams, inseams and a second fly. Edge indexes of the front change. Adds an illustrated instruction step. Returns the pieces with their edges.")]
    public string AddFly(string piece, int edge, string? length = null, string width = "4")
    {
        ZipFly? made = null;
        return Mutate(p => made = ProjectEditor.AddZipFly(p, piece, edge, length, width), p =>
        {
            var ev = ProjectEvaluator.Evaluate(p);
            return new { front = Made(ev, made!.Front), end = made.End, facing = Made(ev, made.Facing), shield = Made(ev, made.Shield), zipId = made.Zip.Id, interfacing = InterfacingOf(p, made.Facing).Concat(InterfacingOf(p, made.Shield)) };
        });
    }

    [McpServerTool(Name = "add_zip")]
    [Description("Puts a concealed zip into the seam that starts at the top of a front or back panel. edge = the side seam edge at the waist (sewn already) or the centre edge. At the centre the seam is divided and stays only below the zip; a piece cut on the fold becomes a mirrored pair with a centre seam. A side seam stays one seam (both sides of the garment share it): notches on both pieces show how far the left side stays open. length = formula in cm, default down to the hips. Adds the zip, the notches and an illustrated instruction step. Edge indexes of the piece can change. Add the waistband afterwards.")]
    public string AddZip(string piece, int edge, string? length = null)
    {
        SeamZip? made = null;
        return Mutate(p => made = ProjectEditor.AddZip(p, piece, edge, length), p =>
            new { piece = Made(ProjectEvaluator.Evaluate(p), made!.Piece), end = made.End, atSide = made.AtSide, zipId = made.Zip.Id });
    }

    [McpServerTool(Name = "cut_corner")]
    [Description("Cuts a corner of the outline off with a straight edge. before / after = distances (formulas, cm) from the corner point back along the edge that ends there and on along the edge that starts there; both may be curves. Seams stay on what is left of the two edges. Returns the index of the new edge and all edges; curve_edge rounds it.")]
    public string CutCorner(string piece, string point, string before, string after, string? label = null, string? seamAllowance = null)
    {
        var index = -1;
        return Mutate(p => index = ProjectEditor.CutCorner(p, piece, point, before, after, label, seamAllowance),
            p => new { index, edges = EdgeInfo(ProjectEvaluator.Evaluate(p).Piece(ProjectEditor.GetPiece(p, piece).Id)!) });
    }
}

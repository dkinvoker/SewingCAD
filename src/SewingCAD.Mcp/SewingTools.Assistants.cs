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

    [McpServerTool(Name = "add_sizes")]
    [Description("Adds standard sizes as measurement profiles with every body measurement of the project: table women (34-52), men (XS, S, M, L, XL, XXL, 3XL) or children (height 80-164 in steps of 6). The values are those the samples are graded with. Without sizes the whole table is added. A size the project already has is kept (listed in kept). unmatched lists project measurements the table does not know.")]
    public string AddSizes([Description("women, men or children")] string table, [Description("e.g. [\"36\",\"38\",\"40\"]")] List<string>? sizes = null)
    {
        SizesAdded? added = null;
        return Mutate(p => added = SizeTables.Add(p, OneOf(table, "table", SizeTables.All), sizes), _ => added);
    }

    [McpServerTool(Name = "add_waistband")]
    [Description("Drafts a straight folded waistband for the waist edges of the drawn half (front and back, e.g. [\"front:0\",\"back:0\"]; with a slanted pocket also the pocket facing) and sews it on. Its length follows the edges with darts closed, in every size. height = finished height, overlap = extension for the button (formulas, cm). opening: Front, Back, Side, or None for a closed pull-on ring without overlap. Adds notches at the centres and sides, a fold line, the seam and a button. Returns the piece and its edges.")]
    public string AddWaistband(List<string> edges, string height = "4", string overlap = "3", string opening = "Front", string? name = null, string? materialId = null)
    {
        Piece? band = null;
        return Mutate(p => band = ProjectEditor.AddWaistband(p, Edges(p, edges), new WaistbandSpec(height, overlap)
        {
            Opening = Enum.Parse<WaistbandOpening>(OneOf(opening, "opening", Enum.GetNames<WaistbandOpening>())),
        }, name, materialId), p =>
        {
            var ev = ProjectEvaluator.Evaluate(p);
            return new { band!.Id, band.Name, edges = EdgeInfo(ev.Piece(band.Id)!), seam = SeamResult(p, p.Seams.First(s => s.PieceA == band.Id && s.EdgeA == 2)) };
        });
    }

    [McpServerTool(Name = "add_slant_pocket")]
    [Description("Makes a slanted (trouser) front pocket at the corner point where waist and side meet: cuts the corner off the front, drafts the facing that shows in the opening and the two pocket bags, and lets the side and waist seams go on over the facing. across = distance of the opening from the side along the waist, down = its end along the side, bagWidth and bagDepth from the waist (formulas, cm; stored as project variables). Sew side and waist seams before or after; afterwards include the facing: side [\"front:…\"] with moreA [\"pocketfacing:…\"]. Edge indexes of the front change. Returns all pieces with their edges.")]
    public string AddSlantPocket(string piece, [Description("Corner point, e.g. WS of the trouser blocks")] string corner, string across = "3.5", string down = "17",
        string bagWidth = "16", string bagDepth = "29", string? bagMaterialId = null)
    {
        SlantPocket? made = null;
        return Mutate(p => made = ProjectEditor.AddSlantPocket(p, piece, corner, new SlantPocketSpec(across, down, bagWidth, bagDepth) { BagMaterial = bagMaterialId }), p =>
        {
            var ev = ProjectEvaluator.Evaluate(p);
            return new { front = Made(ev, made!.Front), openingEdge = made.Opening, facing = Made(ev, made.Facing), upperBag = Made(ev, made.UpperBag), underBag = Made(ev, made.UnderBag) };
        });
    }

    [McpServerTool(Name = "add_fly")]
    [Description("Adds a zip fly to a front cut as a mirrored pair. edge = centre front edge that ends at the waist. Divides it where the fly ends (the centre seam stays below), draws the topstitching, adds the zip and drafts the facing and the shield. length along the edge and width of the facing are formulas (cm). Edge indexes of the front change. Returns the pieces with their edges.")]
    public string AddFly(string piece, int edge, string length = "16", string width = "4")
    {
        ZipFly? made = null;
        return Mutate(p => made = ProjectEditor.AddZipFly(p, piece, edge, length, width), p =>
        {
            var ev = ProjectEvaluator.Evaluate(p);
            return new { front = Made(ev, made!.Front), end = made.End, facing = Made(ev, made.Facing), shield = Made(ev, made.Shield), zipId = made.Zip.Id };
        });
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

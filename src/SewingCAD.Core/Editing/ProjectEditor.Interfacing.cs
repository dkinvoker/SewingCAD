using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Pieces of interfacing for what the assistants make, so that what their steps ask for is cut out and on the shopping list.</summary>
public static partial class ProjectEditor
{
    /// <summary>The interfacing of the project, added when there is none.</summary>
    private static Material InterfacingMaterial(Project p)
    {
        if (p.Materials.FirstOrDefault(m => InstructionDraft.IsInterfacing(m)) is { } known) return known;
        var material = AddMaterial(p, CoreText.T("Interfacing"), FabricTypes.Interfacing, "#FFFFFF", 40);
        material.Notes = CoreText.T("Fusible");
        return material;
    }

    /// <summary>Interfacing of the shape of a whole piece: its points are those of the piece, without allowances.</summary>
    private static Piece AddInterfacingLike(Project p, Piece of)
    {
        var piece = AddPiece(p, FreeName(p, CoreText.F("{0} – interfacing", of.Name)), InterfacingMaterial(p).Id);
        var name = NameInFormulas(of);
        foreach (var point in of.Outline.SelectMany(s => s.Handles().Append(s.From)).Concat(of.Grainline).Distinct())
            SetPoint(p, piece.Id, point, $"{name}.{point}.x", $"{name}.{point}.y", of.FindPoint(point)!.IsConstruction);
        piece.Outline = of.Outline.Select(s => new Segment { Kind = s.Kind, From = s.From, To = s.To, Control1 = s.Control1, Control2 = s.Control2 }).ToList();
        piece.Grainline = [.. of.Grainline];
        (piece.CutCount, piece.MirroredPair) = (of.CutCount, of.MirroredPair);
        piece.Notes = CoreText.F("Fuse it to the wrong side of {0}. It has no seam allowance.", of.Name);
        return Lay(p, piece, of);
    }

    /// <summary>A strip 1.5 cm wide that keeps a slanted edge from stretching, one for each side of the garment.</summary>
    private static Piece AddStripInterfacing(Project p, Piece of, Segment edge, Piece beside, string name)
    {
        var piece = AddPiece(p, FreeName(p, CoreText.F("{0} – interfacing", name)), InterfacingMaterial(p).Id);
        foreach (var (point, x, y) in new[] { ("A", "0", "0"), ("B", "1.5", "0"), ("C", "B.x", $"{NameInFormulas(of)}.{edge.From}.len"), ("D", "0", "C.y") }) SetPoint(p, piece.Id, point, x, y);
        SetOutlineFromPoints(p, piece.Id, ["A", "B", "C", "D"]);
        // lengthwise it does not give
        SetPoint(p, piece.Id, "G1", "B.x/2", "C.y*0.25", true);
        SetPoint(p, piece.Id, "G2", "B.x/2", "C.y*0.75", true);
        piece.Grainline = ["G1", "G2"];
        piece.CutCount = 2;
        piece.Notes = CoreText.T("Fuse it to the wrong side along the slanted opening. It has no seam allowance.");
        return Lay(p, piece, beside);
    }

    private static Piece Lay(Project p, Piece piece, Piece beside)
    {
        piece.SeamAllowance = "0";
        piece.Placement.Region = "flat";
        piece.Placement.Hidden = true;
        (piece.LayoutX, piece.LayoutY) = (beside.LayoutX, beside.LayoutY);
        PlaceFreely(p, piece);
        RequireSound(p, piece);
        return piece;
    }
}

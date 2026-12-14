using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

internal static class TestProjects
{
    /// <summary>A simple skirt panel: rectangle waist/4+ease wide, length tall, with a curved hem.</summary>
    public static Project Skirt()
    {
        var p = new Project { Name = "Test skirt" };
        ProjectEditor.SetMeasurement(p, "waist", 80);
        ProjectEditor.SetMeasurement(p, "length", 60);
        ProjectEditor.SetVariable(p, "ease", "2");
        ProjectEditor.SetVariable(p, "panel", "waist/4 + ease");
        var cotton = ProjectEditor.AddMaterial(p, "Blue cotton", FabricTypes.Cotton, "#2244AA", 140, "m1");
        var piece = ProjectEditor.AddPiece(p, "Front", cotton.Id, "front");
        ProjectEditor.SetPoint(p, "front", "A", "0", "0");
        ProjectEditor.SetPoint(p, "front", "B", "panel", "0");
        ProjectEditor.SetPoint(p, "front", "C", "B.x", "length");
        ProjectEditor.SetPoint(p, "front", "D", "0", "length");
        ProjectEditor.SetOutlineFromPoints(p, "front", ["A", "B", "C", "D"]);
        piece.CutOnFold = false;
        piece.Grainline.AddRange(["A", "D"]);
        return p;
    }
}

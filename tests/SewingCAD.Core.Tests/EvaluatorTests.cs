using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

public class EvaluatorTests
{
    [Fact]
    public void EvaluatesParametricRectangle()
    {
        var ev = ProjectEvaluator.Evaluate(TestProjects.Skirt());
        Assert.Empty(ev.AllErrors);
        var front = ev.Piece("front")!;
        Assert.Equal(new Vec2(22, 60), front.Points["C"]);
        Assert.Equal(22 * 60, front.Area, 6);
        // 1 cm allowance on all sides
        Assert.Equal(24 * 62, front.CutArea, 4);
        Assert.Equal(22, ev.Values["panel"], 6);
    }

    [Fact]
    public void MeasurementOverridesAndProfilesChangeGeometry()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.SetProfile(p, "Jan", new Dictionary<string, double> { ["waist"] = 100 }, activate: true);
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Equal(27, ev.Piece("front")!.Points["B"].X, 6);

        var ev2 = ProjectEvaluator.Evaluate(p, new Dictionary<string, double> { ["waist"] = 60 });
        Assert.Equal(17, ev2.Piece("front")!.Points["B"].X, 6);
    }

    [Fact]
    public void PerEdgeAllowanceAndFold()
    {
        var p = TestProjects.Skirt();
        var piece = p.Pieces[0];
        piece.Outline[3].IsFold = true;          // D -> A on fold: no allowance
        piece.Outline[2].SeamAllowance = "3";    // hem 3 cm
        var ev = ProjectEvaluator.Evaluate(p).Piece("front")!;
        var b = Rect.FromPoints(ev.CutLine);
        Assert.Equal(0, b.X, 6);
        Assert.Equal(23, b.Right, 6);
        Assert.Equal(-1, b.Y, 6);
        Assert.Equal(63, b.Bottom, 6);
    }

    [Fact]
    public void DetectsCircularReferences()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.SetPoint(p, "front", "A", "B.x", "0");
        ProjectEditor.SetPoint(p, "front", "B", "A.x + 1", "0");
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Contains(ev.AllErrors, e => e.Message.Contains("Circular"));
    }

    [Fact]
    public void ReportsOpenOutline()
    {
        var p = TestProjects.Skirt();
        p.Pieces[0].Outline.RemoveAt(3);
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Contains(ev.AllErrors, e => e.Message.Contains("closed loop"));
    }

    [Fact]
    public void CrossPieceReferences()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.AddPiece(p, "Back", id: "back");
        ProjectEditor.SetPoint(p, "back", "A", "0", "0");
        ProjectEditor.SetPoint(p, "back", "B", "front.B.x + 1", "0");
        ProjectEditor.SetPoint(p, "back", "C", "B.x", "Front.C.y");
        ProjectEditor.SetOutlineFromPoints(p, "back", ["A", "B", "C"]);
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Empty(ev.AllErrors);
        Assert.Equal(new Vec2(23, 60), ev.Piece("back")!.Points["C"]);
    }

    [Fact]
    public void CurvesAreFlattened()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.SetPoint(p, "front", "H", "11", "66", construction: true);
        ProjectEditor.SetEdgeCurve(p, "front", 2, SegmentKind.Quadratic, "H", null);
        var ev = ProjectEvaluator.Evaluate(p).Piece("front")!;
        Assert.True(ev.Edges[2].Points.Count > 4);
        Assert.True(ev.Area > 22 * 60);
        Assert.True(ev.Edges[2].Length > 22);
    }

    [Fact]
    public void FabricAreaAccountsForCutCount()
    {
        var p = TestProjects.Skirt();
        p.Pieces[0].CutCount = 2;
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Equal(2 * 24 * 62, ev.FabricAreaByMaterial()["m1"], 3);
    }
}

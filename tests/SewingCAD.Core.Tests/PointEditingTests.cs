using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

public class PointEditingTests
{
    private static Project Linked()
    {
        var p = new Project();
        p.Materials.Add(new Material { Id = "m" });
        var piece = ProjectEditor.AddPiece(p, "front");
        ProjectEditor.SetPoint(p, piece.Id, "B", "A.x + 20", "A.y"); // refers to a point defined later
        ProjectEditor.SetPoint(p, piece.Id, "H", "B.x", "B.y + 1"); // not selected
        ProjectEditor.SetPoint(p, piece.Id, "C", "H.x + 2", "30");
        ProjectEditor.SetPoint(p, piece.Id, "A", "5", "C.y - 30"); // A.y uses C while C.x uses A
        return p;
    }

    [Fact]
    public void MovedGroupKeepsItsShapeAndFormulas()
    {
        var p = Linked();
        var before = ProjectEvaluator.Evaluate(p).Pieces[0].Points;
        ProjectEditor.MovePoints(p, "front", ["A", "B", "C"], 3, -2);
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Empty(ev.AllErrors);
        foreach (var n in new[] { "A", "B", "C" })
            Assert.True(Vec2.Distance(before[n] + new Vec2(3, -2), ev.Pieces[0].Points[n]) < 1e-6, n);
        var piece = p.Pieces[0];
        Assert.Equal("8", piece.FindPoint("A")!.X);
        Assert.Equal("A.x + 20", piece.FindPoint("B")!.X);
        Assert.Equal("H.x + 2", piece.FindPoint("C")!.X);
        Assert.Equal("C.y - 30", piece.FindPoint("A")!.Y);
    }

    [Fact]
    public void AlignedPointsFollowTheReference()
    {
        var p = Linked();
        ProjectEditor.AlignPoints(p, "front", ["A", "B"], "A", vertical: true);
        Assert.Equal("A.x", p.Pieces[0].FindPoint("B")!.X);
        Assert.Empty(ProjectEvaluator.Evaluate(p).AllErrors);
        // C is calculated from B, so B cannot follow C
        Assert.Throws<EditException>(() => ProjectEditor.AlignPoints(p, "front", ["B", "C"], "C", vertical: true));
    }

    [Fact]
    public void TapeMeasuresStraightAndAlongTheOutline()
    {
        var p = new Project();
        p.Materials.Add(new Material { Id = "m" });
        Blocks.Rect(p, "r", "R", "m", "40", "30");
        var piece = ProjectEvaluator.Evaluate(p).Pieces[0];
        var m = PatternMeasure.Between(piece, new Vec2(0, 0), new Vec2(40, 30));
        Assert.Equal((50.0, 40.0, 30.0, 70.0, 70.0), (m.Straight, m.Dx, m.Dy, m.Along!.Value, m.AlongOther!.Value));
        m = PatternMeasure.Between(piece, new Vec2(10, 0), new Vec2(0, 5));
        Assert.Equal(15, m.Along!.Value, 6);
        Assert.Equal(125, m.AlongOther!.Value, 6);
        Assert.Null(PatternMeasure.Between(piece, new Vec2(10, 10), new Vec2(0, 5)).Along);
    }
}

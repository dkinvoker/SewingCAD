using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

public class DraftingTests
{
    private static Vec2 Pt(Project p, string name) => ProjectEvaluator.Evaluate(p).Piece("front")!.Points[name];

    [Fact]
    public void SplitLineKeepsPointOnEdgeWhenMeasurementsChange()
    {
        var p = TestProjects.Skirt();
        var name = ProjectEditor.SplitEdge(p, "front", 0, 0.25);
        Assert.Equal(5, p.FindPiece("front")!.Outline.Count);
        var b = Pt(p, "B");
        Assert.Equal(b.X * 0.25, Pt(p, name).X, 6);
        ProjectEditor.SetMeasurement(p, "waist", 100);
        Assert.Equal(Pt(p, "B").X * 0.25, Pt(p, name).X, 6);
        Assert.Empty(ProjectEvaluator.Evaluate(p).AllErrors);
    }

    [Fact]
    public void CurveThenSplitPreservesShape()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.MakeEdgeCurve(p, "front", 1, bulge: 0.2);
        var before = ProjectEvaluator.Evaluate(p).Piece("front")!.Edges[1].Points;
        var mid = ProjectEditor.SplitEdge(p, "front", 1, 0.5);
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Empty(ev.AllErrors);
        var piece = ev.Piece("front")!;
        // the new point lies on the original curve and both halves are cubic
        Assert.Equal(before[before.Count / 2].X, piece.Points[mid].X, 1);
        Assert.Equal(before[before.Count / 2].Y, piece.Points[mid].Y, 1);
        Assert.All(p.FindPiece("front")!.Outline.Skip(1).Take(2), s => Assert.Equal(SegmentKind.Cubic, s.Kind));
        var endOfFirstHalf = piece.Edges[2].Points[^1];
        Assert.Equal(before[^1].X, endOfFirstHalf.X, 6);
    }

    [Fact]
    public void StraightenRemovesUnusedHandles()
    {
        var p = TestProjects.Skirt();
        var (c1, c2) = ProjectEditor.MakeEdgeCurve(p, "front", 1);
        ProjectEditor.MakeEdgeStraight(p, "front", 1);
        var piece = p.FindPiece("front")!;
        Assert.Null(piece.FindPoint(c1));
        Assert.Null(piece.FindPoint(c2));
        Assert.Equal(SegmentKind.Line, piece.Outline[1].Kind);
    }

    [Theory]
    [MemberData(nameof(BlockIds))]
    public void EveryBlockInsertsWithoutErrors(string id)
    {
        var p = ProjectTemplates.Blank(polish: false);
        var piece = BlockLibrary.Insert(p, id);
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Empty(ev.AllErrors);
        Assert.True(ev.Piece(piece.Id)!.SeamLine.Count >= 3);
    }

    [Fact]
    public void BlocksUsePolishNamesInPolishProjects()
    {
        var p = ProjectTemplates.Blank(polish: true);
        BlockLibrary.Insert(p, "bodice-front");
        BlockLibrary.Insert(p, "sleeve");
        BlockLibrary.Insert(p, "trouser-back");
        Assert.Empty(ProjectEvaluator.Evaluate(p).AllErrors);
        Assert.Contains(p.Variables, v => v.Name == "luz");
        Assert.DoesNotContain(p.Variables, v => v.Name == "ease");
        Assert.DoesNotContain(p.Measurements, m => m.Name == "chest");
        Assert.Equal(3, p.Pieces.Select(x => x.Id).Distinct().Count());
    }

    public static TheoryData<string> BlockIds()
    {
        var d = new TheoryData<string>();
        foreach (var b in BlockLibrary.All) d.Add(b.Id);
        return d;
    }
}

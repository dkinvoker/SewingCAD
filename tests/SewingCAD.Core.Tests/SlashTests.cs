using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>Darts and slash-and-spread: geometry, seams and formulas survive in every size.</summary>
public class SlashTests
{
    private static Project Rectangle()
    {
        var p = new Project();
        p.Materials.Add(new Material { Id = "m" });
        p.Measurements.Add(new Measurement { Name = "width", Value = 40 });
        Blocks.Rect(p, "r", "R", "m", "width", "30"); // edges: A→B top, B→C right, C→D bottom, D→A left
        return p;
    }

    private static double SewnArea(EvaluatedPiece e) => e.Area - Darts.Find(e).Sum(d =>
        Math.Abs(Vec2.Cross(e.Points[d.LegA] - e.Points[d.Tip], e.Points[d.LegB] - e.Points[d.Tip])) / 2);

    [Theory]
    [InlineData(1, 0.5)] // to the right side
    [InlineData(3, 0.4)] // to the left side
    [InlineData(2, 0.7)]
    [InlineData(0, 0.9)] // along the same edge
    [InlineData(1, 1.0)] // into a corner
    public void TransferredDartKeepsAreaAndSewnLengths(int edge, double t)
    {
        var p = Rectangle();
        var tip = ProjectEditor.AddDart(p, "r", new OutlineSpot(0, 0.4), "3", "12");
        var before = ProjectEvaluator.Evaluate(p).Piece("r")!;
        var dart = Assert.Single(Darts.Find(before));
        Assert.Equal((3, 12), (Math.Round(dart.Width, 6), Math.Round(dart.Depth, 6)));
        var area = SewnArea(before);
        var sewn = Darts.SewnLength(before, 0);
        ProjectEditor.AddSeam(p, "r", 0, "r", 2);
        ProjectEditor.TransferDart(p, "r", tip, new OutlineSpot(edge, t));

        foreach (var width in new[] { 40.0, 50.0 })
        {
            var ev = ProjectEvaluator.Evaluate(p, new Dictionary<string, double> { ["width"] = width });
            Assert.Empty(ev.AllErrors);
            var piece = ev.Piece("r")!;
            Assert.Single(Darts.Find(piece));
            Assert.Equal(area + (width - 40) * 30, SewnArea(piece), 1);
            // what was the top edge is as long as before once its dart is sewn
            var top = p.Seams[0].SideA().Sum(e => Darts.SewnLength(piece, e.Edge));
            Assert.Equal(sewn + width - 40, top, 1);
        }
    }

    [Fact]
    public void CutOpensLikeAFan()
    {
        var p = Rectangle();
        var variable = ProjectEditor.SlashAndSpread(p, "r", new OutlineSpot(2, 0.5), new OutlineSpot(0, 0.5), "6");
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Empty(ev.AllErrors);
        var piece = ev.Piece("r")!;
        Assert.Equal(40 + 40 + 60 + 6, piece.Edges.Sum(e => e.Length), 2);
        Assert.Equal(40 * 30 + 6 * 30 / 2.0, piece.Area, 0);
        // the amount can be changed later
        p.Variables.First(v => v.Name == variable).Formula = "width/4";
        Assert.Equal(40 + 40 + 60 + 10, ProjectEvaluator.Evaluate(p).Piece("r")!.Edges.Sum(e => e.Length), 2);
    }

    [Fact]
    public void ParallelSpreadAddsTheAmountToBothEdges()
    {
        var p = Rectangle();
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, "r", "A.x + 5", "10");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, "r", "B.x - 3", "10");
        ProjectEditor.AddPiece(p, "other");
        ProjectEditor.SetPoint(p, "other", "L", "r.A.len + r.C.len", "r.B.x"); // built from the original
        ProjectEditor.SlashAndSpread(p, "r", new OutlineSpot(2, 0.4), new OutlineSpot(0, 0.6), "5", parallel: true);
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Empty(ev.AllErrors);
        var piece = ev.Piece("r")!;
        Assert.Equal(45 * 30, piece.Area, 3);
        Assert.Equal(45, piece.Bounds.Width - 2, 3);
        var x = p.Accessories.Select(a => ProjectEvaluator.EvaluateFormula(p, a.X, p.Pieces[0])).ToList();
        Assert.Equal(32 + 5, x[1] - x[0], 3); // the button on the moved side went along
        Assert.Equal(new Vec2(80, 40), ev.Piece("other")!.Points["L"]);
    }

    [Fact]
    public void FoldStaysOnTheFold()
    {
        var p = Rectangle();
        p.Pieces[0].Outline[3].IsFold = true;
        ProjectEditor.SlashAndSpread(p, "r", new OutlineSpot(2, 0.9), new OutlineSpot(0, 0.1), "4");
        var fold = ProjectEvaluator.Evaluate(p).Piece("r")!.Edges.Single(e => e.Source.IsFold);
        Assert.All(fold.Points, v => Assert.Equal(0, v.X, 6));
        Assert.Throws<EditException>(() => ProjectEditor.SlashAndSpread(p, "r", new OutlineSpot(0, 0.5), new OutlineSpot(p.Pieces[0].Outline.FindIndex(s => s.IsFold), 0.5), "4"));
        Assert.Throws<EditException>(() => ProjectEditor.AddDart(p, "r", new OutlineSpot(p.Pieces[0].Outline.FindIndex(s => s.IsFold), 0.5), "2", "9"));
    }

    [Theory]
    [InlineData("womens-silk-blouse")]
    [InlineData("womens-a-line-skirt")]
    public void SampleDartsMoveToEveryEdgeAndStillFit(string sample)
    {
        var original = SampleLibrary.Load(sample);
        var evaluated = ProjectEvaluator.Evaluate(original);
        var tried = 0;
        foreach (var piece in evaluated.Pieces)
        foreach (var dart in Darts.Find(piece))
            for (var edge = 0; edge < piece.Source.Outline.Count; edge++)
            {
                if (piece.Source.Outline[edge].IsFold) continue;
                var p = ProjectSerializer.Clone(original);
                var at = edge == dart.Edge ? 0.95 : 0.5;
                ProjectEditor.TransferDart(p, piece.Source.Id, dart.Tip, new OutlineSpot(edge, at));
                var ev = ProjectEvaluator.Evaluate(p);
                Assert.Empty(ev.AllErrors);
                // legs drawn slightly off the edge or of unequal length are evened out, hence 1 %
                Assert.InRange(SewnArea(ev.Piece(piece.Source.Id)!) / SewnArea(piece), 0.99, 1.01);
                var seams = original.Seams.Zip(p.Seams).ToList();
                foreach (var (was, now) in seams.Where(s => !s.First.IsSelfSeam()))
                    Assert.True(Math.Abs(SeamCheck.Measure(evaluated, was).Excess - SeamCheck.Measure(ev, now).Excess) < 0.3, $"{piece.Source.Name} edge {edge}: {now.Name}");
                foreach (var other in evaluated.Pieces.Where(x => x != piece))
                    Assert.InRange(ev.Piece(other.Source.Id)!.Area - other.Area, -0.5, 0.5); // a band calculated from the edge length
                tried++;
            }
        Assert.True(tried > 5);
    }
}

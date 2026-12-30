using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;

namespace SewingCAD.Core.Tests;

/// <summary>Files for projectors and cutting machines.</summary>
public class ExportTests
{
    public static TheoryData<string> Samples => new(SampleLibrary.List().Select(s => s.Id));

    [Theory, MemberData(nameof(Samples))]
    public void PiecesOnTheFoldOpenToOneWholeOutline(string id)
    {
        foreach (var piece in ProjectEvaluator.Evaluate(SampleLibrary.Load(id)).Pieces.Where(p => p.CutLine.Count >= 3))
        {
            var whole = WholePiece.Of(piece);
            var cut = Assert.Single(whole.Cut);
            // every notch starts on the cutting line and goes inwards
            Assert.All(whole.Notches, n =>
            {
                Assert.True(Vec2.Distance(PatternRenderer.ClosestOnPolygon(cut, n.From).Point, n.From) < 0.05, $"{piece.Source.Id}: notch at {n.From}");
                Assert.True(Polygon.Contains(cut, n.From + (n.To - n.From) * 0.5), $"{piece.Source.Id}: notch {n.From} to {n.To}");
            });
            Assert.Equal(piece.CutArea * (piece.Source.CutOnFold ? 2 : 1), Polygon.Area(cut), 0.5);
        }
    }

    [Theory, MemberData(nameof(Samples))]
    public void ProjectorPagesShowTheFabricAtFullSize(string id)
    {
        var ev = ProjectEvaluator.Evaluate(SampleLibrary.Load(id));
        var layouts = CuttingLayout.Compute(ev);
        var doc = ProjectorExporter.Export(ev, new ProjectorOptions { Dark = true, Language = "pl" });
        Assert.Equal(1 + layouts.Count, doc.Pages.Count);
        for (var i = 0; i < layouts.Count; i++)
        {
            Assert.Equal((layouts[i].FabricWidth + 6) * PrintExporter.PtPerCm, doc.Pages[i + 1].Width, 0.01);
            Assert.True(doc.Pages[i + 1].Height <= 14400);
            // everything of a placed piece stays inside its box
            foreach (var p in layouts[i].Pieces)
                Assert.All(p.Whole.Seam.SelectMany(o => o).Select(p.Place), q => Assert.True(
                    q.X > p.Box.X - 0.05 && q.X < p.Box.Right + 0.05 && q.Y > p.Box.Y - 0.05 && q.Y < p.Box.Bottom + 0.05));
        }
    }

    [Fact]
    public void DxfHasEveryPieceInMillimetres()
    {
        var ev = ProjectEvaluator.Evaluate(SampleLibrary.Load("mens-tshirt"));
        var pairs = Pairs(DxfExporter.ToDxf(ev));
        Assert.Equal(("0", "EOF"), pairs[^1]);
        var blocks = pairs.Count(p => p == ("0", "BLOCK"));
        Assert.Equal(ev.Pieces.Count, blocks);
        Assert.Equal(blocks, pairs.Count(p => p == ("0", "INSERT")));
        Assert.Equal(pairs.Count(p => p == ("0", "POLYLINE")), pairs.Count(p => p == ("0", "SEQEND")));

        // the first block's cutting line has the size of the whole piece
        var start = pairs.IndexOf(("0", "POLYLINE"));
        Assert.Equal(("8", DxfExporter.CutLayer), pairs[start + 1]);
        var xs = new List<double>();
        for (var i = pairs.IndexOf(("0", "VERTEX")); pairs[i] != ("0", "SEQEND"); i++)
            if (pairs[i].Code == "10") xs.Add(double.Parse(pairs[i].Value, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(WholePiece.Of(ev.Pieces[0]).Bounds.Width * 10, xs.Max() - xs.Min(), 0.01);
        Assert.All(pairs, p => Assert.All(p.Value, c => Assert.InRange(c, ' ', '~')));
    }

    [Fact]
    public void DxfOfAllSizesHasABlockPerPieceAndSize()
    {
        var project = SampleLibrary.Load("mens-tshirt");
        var sizes = NestedSizes.Evaluate(project);
        var names = new List<string>();
        var pairs = Pairs(DxfExporter.ToDxf(sizes));
        for (var i = 0; i < pairs.Count; i++) if (pairs[i] == ("0", "BLOCK")) names.Add(pairs[i + 2].Value);
        Assert.Equal(sizes.Sum(s => s.Project.Pieces.Count), names.Distinct().Count());
        Assert.All(sizes, s => Assert.Contains(names, n => n.EndsWith("-" + s.Name)));
    }

    private static List<(string Code, string Value)> Pairs(string dxf)
    {
        var lines = dxf.TrimEnd().Split("\r\n");
        return lines.Chunk(2).Select(c => (c[0], c[1])).ToList();
    }
}

public sealed class ShrinkageTests
{
    [Fact]
    public void ShrinkageLengthensWhatToBuyAndIsSavedOnlyWhenSet()
    {
        var project = SampleLibrary.Load("tote-bag");
        Assert.DoesNotContain("shrinkage", ProjectSerializer.Serialize(project));
        var plain = CuttingLayout.Compute(ProjectEvaluator.Evaluate(project))[0];
        var plainToBuy = plain.BuyLength;
        project.Materials[0].Shrinkage = 20;
        var shrunk = CuttingLayout.Compute(ProjectEvaluator.Evaluate(project))[0];
        Assert.Equal(plain.Length, shrunk.Length, 6);
        // what is left of the bought length after the wash still holds the layout
        Assert.True(shrunk.BuyLength * 0.8 >= shrunk.Length);
        Assert.True(shrunk.BuyLength > plainToBuy, $"{plainToBuy} -> {shrunk.BuyLength}");
        Assert.Equal(20, ProjectSerializer.Deserialize(ProjectSerializer.Serialize(project)).Materials[0].Shrinkage);
    }
}

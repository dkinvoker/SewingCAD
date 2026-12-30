using System.Text.RegularExpressions;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>Folded cutting plans, the length to buy, zips on the shopping list and the fabric table of the booklet.</summary>
public class CuttingPlanTests
{
    private static IEnumerable<(string Id, Project Project, Material Material)> FoldedSamples() =>
        SampleLibrary.List().Select(s => (s.Id, Project: SampleLibrary.Load(s.Id))).SelectMany(s => s.Project.Materials.Where(m => m.CutFolded).Select(m => (s.Id, s.Project, m)));

    private static double Total(Project p, Material m, string? way)
    {
        var was = m.FoldLayout;
        m.FoldLayout = way;
        var sum = p.Profiles.Cast<MeasurementProfile?>().DefaultIfEmpty(null).Sum(s => CuttingLayout.Compute(PatternCheck.EvaluateSize(p, s)).First(l => l.Material == m).BuyLength);
        m.FoldLayout = was;
        return sum;
    }

    [Fact]
    public void TheCuttingStepFoldsTheFabricTheWayThatSavesFabric()
    {
        foreach (var (id, p, m) in FoldedSamples())
        {
            var middle = m.FoldLayout == FoldLayouts.Middle;
            // two folds are worth describing when they save fabric, and only when the same pieces lie on them in every size
            if (middle)
            {
                Assert.True(Total(p, m, FoldLayouts.Middle) < 0.95 * Total(p, m, FoldLayouts.Half), $"{id}: {m.Name}");
                Assert.Single(p.Profiles.Select(s => string.Join(",", CuttingLayout.Compute(PatternCheck.EvaluateSize(p, s)).First(l => l.Material == m)
                    .Pieces.Where(x => x.Yields == 2 || x.OnFabricFold).Select(x => x.Piece.Source.Id).Order())).Distinct());
            }
            var step = p.Instructions.First(s => s.Figures.Any(f => f.Kind == FigureKinds.Cutting));
            Assert.True(Regex.IsMatch(step.Body, "dwa złożenia") == middle, $"{id}: the text and the plan differ");
            foreach (var f in step.Figures.Where(f => f.Kind == FigureKinds.Cutting && f.MaterialId == m.Id && f.Caption.Contains("złoże")))
                Assert.Equal(middle, f.Caption.Contains("dwoma złożeniami"));
        }
    }

    [Theory]
    [InlineData("mens-tshirt", 120)]
    [InlineData("kids-rocket-tee", 80)]
    [InlineData("mens-tank-top", 100)]
    [InlineData("mens-polo", 120)]
    public void FoldedPlansDoNotWasteFabric(string id, double most)
    {
        var p = SampleLibrary.Load(id);
        foreach (var size in p.Profiles)
        {
            var layout = CuttingLayout.Compute(PatternCheck.EvaluateSize(p, size)).First(l => l.Folded);
            Assert.True(layout.BuyLength <= most, $"{size.Name}: {layout.BuyLength}");
            Assert.Equal(layout.FabricWidth / 4, layout.SelvedgesMeetAt);
            // the pieces lie in one half each; on the selvedges in the middle there is nothing
            foreach (var x in layout.Pieces.Where(x => x.Box.Bottom < layout.FoldedLength))
                Assert.True(x.AtRightFold ? x.Box.X >= layout.SelvedgesMeetAt + CuttingLayout.Selvedge - 0.05 : x.Box.Right <= layout.SelvedgesMeetAt - CuttingLayout.Selvedge + 0.05, $"{x.Piece.Source.Name} {x.Box}");
            Assert.Contains(layout.Pieces, x => x is { AtRightFold: true, OnFabricFold: true });
        }
    }

    [Theory]
    [InlineData("womens-a-line-skirt", 140)] // 80 up to size 44, checked below; above it the two halves no longer fit side by side
    [InlineData("mens-hoodie", 170)]
    [InlineData("mens-linen-kurta", 230)]
    [InlineData("wizard-robe", 330)]
    public void GarmentsThatDoNotFitOnTwoFoldsAreCutFromOneLayer(string id, double most)
    {
        var p = SampleLibrary.Load(id);
        var main = p.Materials[0];
        Assert.False(main.CutFolded);
        Assert.Contains("w jednej warstwie", p.Instructions.First(s => s.Figures.Any(f => f.MaterialId == main.Id)).Body);
        foreach (var size in p.Profiles)
            Assert.InRange(CuttingLayout.Compute(PatternCheck.EvaluateSize(p, size)).First(l => l.Material == main).BuyLength, 40, most);
        if (id == "womens-a-line-skirt")
            foreach (var size in p.Profiles.Where(x => int.Parse(x.Name) <= 44))
                Assert.InRange(CuttingLayout.Compute(PatternCheck.EvaluateSize(p, size)).First(l => l.Material == main).BuyLength, 40, 80);
        // folded anyway, without saying how: never a "fold" on which nothing lies
        main.CutFolded = true;
        foreach (var size in p.Profiles)
            Assert.True(CuttingLayout.Compute(PatternCheck.EvaluateSize(p, size)).First(l => l.Material == main).FoldedLength > 0);
    }

    [Fact]
    public void WithoutAChoiceTheShorterFoldIsTakenAndTheFlatLengthIsTold()
    {
        var p = SampleLibrary.Load("kids-rocket-tee");
        var jersey = p.Materials.First(m => m.CutFolded);
        var ev = ProjectEvaluator.Evaluate(p);
        double Buy(string? way)
        {
            jersey.FoldLayout = way;
            return CuttingLayout.Compute(ev).First(l => l.Material == jersey).BuyLength;
        }
        Assert.Equal(Math.Min(Buy(FoldLayouts.Half), Buy(FoldLayouts.Middle)), Buy(null));
        var layout = CuttingLayout.Compute(ev).First(l => l.Material == jersey);
        Assert.Equal(CuttingLayout.Compute(ev, allowFold: false).First(l => l.Material == jersey).BuyLength, layout.FlatBuyLength);
        Assert.True(layout.FlatBuyLength < layout.BuyLength);
        var figure = FigureRenderer.Render(ev, FigureFactory.Cutting(jersey.Id), new FigureStyle { Language = "pl" });
        Assert.Contains(figure.Items.OfType<TextPrimitive>(), t => t.Text.Contains("z rozłożonej tkaniny"));
        Assert.Contains(figure.Items.OfType<TextPrimitive>(), t => t.Text.Contains("dwa złożenia"));
        // survives saving
        jersey.FoldLayout = FoldLayouts.Middle;
        Assert.Equal(FoldLayouts.Middle, ProjectSerializer.Clone(p).FindMaterial(jersey.Id)!.FoldLayout);
    }

    [Fact]
    public void PiecesOnTheFoldCountTwiceInTheUseOfTheFabric()
    {
        foreach (var (id, p, m) in FoldedSamples())
        {
            var ev = ProjectEvaluator.Evaluate(p);
            var folded = CuttingLayout.Compute(ev).First(l => l.Material == m);
            var flat = CuttingLayout.Compute(ev, allowFold: false).First(l => l.Material == m);
            // the same pieces: the area covered does not depend on how the fabric lies
            Assert.True(Math.Abs(folded.Efficiency * folded.Length - flat.Efficiency * flat.Length) < 0.01 * flat.Length, id);
        }
    }

    [Theory]
    [InlineData(16, 16)]
    [InlineData(20.4, 20)]
    [InlineData(20.6, 22)]
    [InlineData(17.5, 18)]
    [InlineData(5, 10)]
    [InlineData(112, 120)]
    public void ZipsAreBoughtInShopLengths(double opening, double length) => Assert.Equal(length, BillOfMaterials.ShopZipLength(opening));

    [Theory]
    [InlineData("womens-half-circle-skirt", "20 cm", 20)]
    [InlineData("womens-shift-dress", "55 cm", 55)]
    [InlineData("womens-a-line-skirt", "20 cm", 20)]
    [InlineData("womens-wide-trousers", "20 cm", 20)]
    [InlineData("mens-bomber", "12 cm", 12)]
    [InlineData("mens-chinos", "18 cm", 18)]
    [InlineData("mens-bomber", "65 cm", 65)]
    public void TheZipOnTheListIsTheOneInTheDescription(string id, string phrase, double length)
    {
        var p = SampleLibrary.Load(id);
        Assert.Contains(p.Description.Split('\n'), l => l.Contains("zamek") && l.Contains(phrase));
        var zips = BillOfMaterials.Compute(ProjectEvaluator.Evaluate(p)).Notions.Where(n => n.Type == AccessoryTypes.Zipper).ToList();
        Assert.Contains(length, zips.Select(z => z.Size));
        Assert.Contains($"długość {length} cm", BookletExporter.NotionText("zipper", "Zamek", "metal", length, 1, true));
    }

    [Theory]
    [InlineData("mens-tshirt")] // a column per size
    [InlineData("kids-hoodie")] // a row per size
    public void TheFabricTableHasThePersonOfTheBooklet(string id)
    {
        var p = SampleLibrary.Load(id);
        var size = p.Profiles[^1];
        ProjectEditor.SetProfile(p, "Anna", size.Values.ToDictionary(v => v.Key, v => v.Value));
        List<BookletExporter.Line> Table(string profile)
        {
            ProjectEditor.SetActiveProfile(p, profile);
            return FabricTable.ForProfile(BookletExporter.MarkdownLines(p.Description), p, CuttingLayout.Compute(ProjectEvaluator.Evaluate(p)), profile, true).Where(l => l.Marked != null).ToList();
        }
        // the lengths of a person with the measurements of a size are those of the size
        string Lengths(List<BookletExporter.Line> marked) => string.Join(" ", marked.Select(l => l.Marked == FabricTable.WholeRow ? string.Join(" ", l.Cells!.Skip(1)) : l.Cells![l.Marked!.Value]).Where(c => c != "Anna" && c != size.Name));
        var anna = Table("Anna");
        Assert.NotEmpty(anna);
        Assert.Contains("Anna", anna[0].Cells!);
        Assert.Contains(" m", Lengths(anna));
        Assert.Equal(Lengths(Table(size.Name)), Lengths(anna));
        // the table of the sample already agrees with the plan
        var plain = BookletExporter.MarkdownLines(p.Description).Where(l => l.Cells != null).SelectMany(l => l.Cells!).ToList();
        Assert.All(Table(size.Name).SelectMany(l => l.Cells!), c => Assert.Contains(c, plain));
    }
}

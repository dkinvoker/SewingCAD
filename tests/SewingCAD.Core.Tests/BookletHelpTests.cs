using System.Text.RegularExpressions;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>Figures, lists and the booklet's help pages agree with the text of the instructions.</summary>
public class BookletHelpTests
{
    private static IEnumerable<(string Id, Project Project)> Samples() => SampleLibrary.List().Select(s => (s.Id, SampleLibrary.Load(s.Id)));

    private static string AllText(Project p) =>
        string.Join("\n", p.Instructions.SelectMany(s => new[] { s.Title, s.Body }.Concat(s.Figures.Select(f => f.Caption))).Append(p.Description));

    [Fact]
    public void CuttingFiguresAreFoldedExactlyWhereTheStepFoldsTheFabric()
    {
        foreach (var (id, p) in Samples())
        foreach (var step in p.Instructions.Where(s => s.Figures.Any(f => f.Kind == FigureKinds.Cutting)))
        {
            var says = Regex.IsMatch(step.Body, @"złóż[^.]*?(wzdłuż|prawą stroną do środka)|do złożenia|na złożeniu|dwa złożenia", RegexOptions.IgnoreCase);
            var materials = step.Figures.Where(f => f.Kind == FigureKinds.Cutting).Select(f => p.FindMaterial(f.MaterialId!)!).ToList();
            Assert.True(says == materials.Any(m => m.CutFolded), $"{id}: the step says folded={says}");
            foreach (var f in step.Figures.Where(f => f.Kind == FigureKinds.Cutting && f.Caption.Contains("złożon")))
                Assert.True(p.FindMaterial(f.MaterialId!)!.CutFolded, $"{id}: {f.Caption}");
        }
    }

    [Fact]
    public void FoldedLayoutCutsEveryPieceAndPutsFoldEdgesOnTheFold()
    {
        foreach (var (id, p) in Samples())
        {
            var ev = ProjectEvaluator.Evaluate(p);
            foreach (var layout in CuttingLayout.Compute(ev).Where(l => l.Folded))
            {
                foreach (var group in layout.Pieces.GroupBy(x => x.Piece.Source.Id))
                    Assert.True(group.Sum(x => x.Yields) == Math.Max(1, group.First().Piece.Source.CutCount), $"{id}: {group.Key}");
                var outlines = layout.Pieces.Select(x => x.Outlines()).ToList();
                for (var i = 0; i < outlines.Count; i++)
                    for (var j = 0; j < outlines.Count; j++)
                        if (i != j)
                            Assert.DoesNotContain(outlines[i].SelectMany(o => o), pt => outlines[j].Any(o => Geometry.Polygon.Contains(o, pt)));
                foreach (var piece in layout.Pieces)
                {
                    Assert.True(piece.Box.Right <= layout.WidthAt(piece.Box.Y) + 0.05 && piece.Box.X >= -0.05, $"{id}: {piece.Piece.Source.Name} {piece.Box}");
                    if (!piece.OnFabricFold) continue;
                    var fold = piece.Piece.Edges.First(e => e.Source.IsFold);
                    // at the left fold, or at the second one when both selvedges are folded in
                    var x = piece.AtRightFold ? layout.FabricWidth / 2 : 0;
                    Assert.True(x == 0 || layout.SelvedgesMeetAt != null);
                    Assert.All(fold.Points, q => Assert.True(Math.Abs(piece.Place(q).X - x) < 0.1, $"{id}: {piece.Piece.Source.Name} {piece.Place(q).X}"));
                }
            }
            // the projector still cuts from one layer
            Assert.All(CuttingLayout.Compute(ev, allowFold: false), l => Assert.False(l.Folded));
        }
    }

    [Fact]
    public void SectionLabelsOnlyNameThingsTheProjectHas()
    {
        // word on a label -> what the project must mention
        (string Label, string Needs)[] rules =
        [
            ("ściągacz", "ściągacz"), ("mankiet", "mankiet"), ("pasek", "pas(ek|k)|uchwyt"), ("listwa", "list(wa|wę|wy|ew)"),
            ("flizelin", "flizelin"), ("skos", "skos"), ("odszycie", "odsz|obłoż|podkrój"),
        ];
        foreach (var (id, p) in Samples())
        {
            var ev = ProjectEvaluator.Evaluate(p);
            var has = string.Join("\n", p.Pieces.Select(x => x.Name).Append(AllText(p)));
            foreach (var figure in p.Instructions.SelectMany(s => s.Figures).Where(f => f.Kind == FigureKinds.Section))
            {
                var labels = FigureRenderer.Render(ev, figure, new FigureStyle { Language = "pl" }).Items.OfType<TextPrimitive>().Select(t => t.Text).ToList();
                foreach (var (word, needs) in rules)
                    if (labels.Any(l => l.Contains(word)))
                        Assert.True(Regex.IsMatch(has, needs, RegexOptions.IgnoreCase), $"{id} {figure.Section}: label '{word}'");
                Assert.DoesNotContain(labels, l => l.Contains("zapas") || l.Contains("flat-felled"));
            }
        }
    }

    [Theory]
    [InlineData("mens-shirt", "button", "10 szt.", 10)]
    [InlineData("mens-chinos", "button", "3 guziki", 3)]
    [InlineData("mens-jeans", "rivet", "6 nitów", 6)]
    [InlineData("mens-hoodie", "rivet", "2 przelotki", 2)]
    [InlineData("mens-waistcoat", "button", "5 guzików", 5)]
    [InlineData("mens-linen-kurta", "button", "3 drewniane guziki", 3)]
    [InlineData("mens-polo", "button", "3 guziki", 3)]
    [InlineData("workshop-apron", "rivet", "12 nitów", 12)]
    public void ShoppingListCountsWhatTheTextAsksFor(string id, string type, string phrase, int count)
    {
        var p = SampleLibrary.Load(id);
        Assert.Contains(phrase, p.Description);
        var bom = BillOfMaterials.Compute(ProjectEvaluator.Evaluate(p));
        Assert.Equal(count, bom.Notions.Where(n => n.Type == type).Sum(n => n.Quantity));
    }

    [Fact]
    public void GlossaryExplainsTheWordsTheInstructionsUse()
    {
        var keys = HelpSheets.Glossary(SampleLibrary.Load("womens-half-circle-skirt"), "pl").Select(t => t.Key).ToList();
        Assert.Contains("ditch", keys);
        Assert.Contains("grain", HelpSheets.Glossary(SampleLibrary.Load("mens-tshirt"), "pl").Select(t => t.Key));
        Assert.Empty(HelpSheets.Glossary(ProjectTemplates.Blank(polish: true), "pl"));
        Assert.All(HelpSheets.Glossary(SampleLibrary.Load("mens-shirt"), "en"), t => Assert.DoesNotContain("ł", t.Term + t.Meaning));
    }

    [Fact]
    public void PracticeSheetAndLegendHaveAOneCentimetreAllowance()
    {
        Assert.Single(HelpSheets.PracticeSheet("pl").Pages);
        var lines = HelpSheets.PracticeDrawing("en").Items.OfType<PolylinePrimitive>().ToList();
        Assert.Equal(1, lines[1].Points[0].Y - lines[0].Points[0].Y, 3);
        var allowances = HelpSheets.Allowances(ProjectEvaluator.Evaluate(SampleLibrary.Load("mens-tshirt")));
        Assert.Contains(1.0, allowances);
        Assert.Contains(2.5, allowances);
    }
}

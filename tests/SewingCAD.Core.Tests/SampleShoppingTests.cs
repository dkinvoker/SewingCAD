using System.Text.RegularExpressions;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>That what the instructions of a sample ask for is on its shopping list.</summary>
public sealed partial class SampleShoppingTests
{
    // "gumowym młotkiem" (a rubber mallet) is not elastic
    [GeneratedRegex(@"\b(gum(a|y|ie|ę|ą|ce|k[aiąęo])|gumie)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Elastic();

    // embroidery stabilisers (torn off or washed out) are not interfacing
    [GeneratedRegex(@"flizelin\w* (zrywaln|rozpuszczaln)\w*|(zrywaln|rozpuszczaln)\w* flizelin\w*|(zerwij|oderwij) flizelin\w*", RegexOptions.IgnoreCase)]
    private static partial Regex Stabiliser();

    private static string Text(Project p) => string.Join("\n",
        p.Instructions.SelectMany(s => new[] { s.Title, s.Body }).Append(p.Description).Concat(p.Pieces.Select(x => x.Notes)));

    [Fact]
    public void EveryElasticAndInterfacingNamedInASampleIsOnItsShoppingList()
    {
        var missing = new List<string>();
        foreach (var info in SampleLibrary.List())
        {
            var p = SampleLibrary.Load(info.Id);
            var text = Text(p);
            var bom = BillOfMaterials.Compute(ProjectEvaluator.Evaluate(p));
            if (Elastic().IsMatch(text) && !bom.Notions.Any(n => n.Type == AccessoryTypes.Elastic && n.Size > 1))
                missing.Add($"{info.Id}: elastic");
            if (Stabiliser().Replace(text, "").Contains("flizelin", StringComparison.OrdinalIgnoreCase)
                && !bom.Fabrics.Any(f => f.Material.Fabric == FabricTypes.Interfacing && f.LengthCm > 0))
                missing.Add($"{info.Id}: interfacing");
        }
        Assert.Empty(missing);
    }

    [Fact]
    public void AStabiliserAskedForIsListedInTheSizeOfTheEmbroidery()
    {
        IReadOnlyList<(string Kind, double Width, double Height, int Quantity)> Of(string id) =>
            BillOfMaterials.Compute(ProjectEvaluator.Evaluate(SampleLibrary.Load(id))).Stabilisers;
        var missing = SampleLibrary.List().Where(i => Stabiliser().IsMatch(Text(SampleLibrary.Load(i.Id))) && Of(i.Id).Count == 0).Select(i => i.Id);
        Assert.Empty(missing);
        var tote = Assert.Single(Of("tote-bag"));
        Assert.Equal((BillOfMaterials.TearAway, 1), (tote.Kind, tote.Quantity));
        Assert.InRange(tote.Width, 26, 30);
        Assert.Equal(BillOfMaterials.WaterSoluble, Assert.Single(Of("fringed-scarf")).Kind);
        Assert.Equal(2, Of("mens-polo").Count);
        // embroidered by hand, or an appliqué: none is asked for
        Assert.Empty(Of("womens-shift-dress"));
        Assert.Empty(Of("mens-jeans"));
        Assert.Empty(Of("wizard-robe").Where(s => s.Kind == BillOfMaterials.WaterSoluble)); // only soluble paper
    }

    [Fact]
    public void AnElasticIsListedWithTheLengthToCutInEverySize()
    {
        var p = SampleLibrary.Load("mens-joggers");
        foreach (var size in p.Profiles)
        {
            p.ActiveProfile = size.Name;
            var ev = ProjectEvaluator.Evaluate(p);
            var elastic = BillOfMaterials.Compute(ev).Notions.Single(n => n.Type == AccessoryTypes.Elastic);
            Assert.Equal(Math.Round(ev.Values["talia"] - 5), elastic.Size);
        }
    }

    [Theory]
    [InlineData("mens-hoodie", "drawstring", "1 × sznurek, szerokość 0,8 cm, długość 140 cm")]
    [InlineData("mens-shorts", "drawstring", "1 × sznurek, szerokość 0,6 cm, długość 120 cm")]
    [InlineData("mens-joggers", "drawstring", "1 × sznurek, szerokość 0,7 cm, długość 130 cm")]
    [InlineData("mens-joggers", "elastic", "1 × guma 3 cm, długość 81 cm")]
    public void ACordIsListedWithTheLengthToBuy(string id, string type, string expected)
    {
        var p = SampleLibrary.Load(id);
        var n = BillOfMaterials.Compute(ProjectEvaluator.Evaluate(p)).Notions.Single(x => x.Type == type);
        Assert.Equal(expected, BookletExporter.NotionText(n.Type, n.Name, n.Finish, n.Size, n.Quantity, true, (n.Width, n.Length)));
        if (type == "drawstring") Assert.Contains($"sznurek {n.Length} cm", p.Description);
    }

    [Fact]
    public void WhatIsMadeOfTheFabricIsNotBought()
    {
        foreach (var (id, type) in new[] { ("womens-silk-blouse", AccessoryTypes.Ribbon), ("fringed-scarf", AccessoryTypes.Fringe) })
        {
            var p = SampleLibrary.Load(id);
            Assert.Contains(p.Accessories, a => a.Type == type);
            Assert.DoesNotContain(BillOfMaterials.Compute(ProjectEvaluator.Evaluate(p)).Notions, n => n.Type == type);
        }
    }

    /// <summary>1.2 cm is the width of the elastic, whatever else is known.</summary>
    [Fact]
    public void AWidthIsNeverPrintedAsALength()
    {
        var p = new Project();
        p.Materials.Add(new Material { Id = "m" });
        Editing.Blocks.Rect(p, "a", "A", "m", "30", "12");
        p.Variables.Add(new Variable { Name = "belt", Formula = "70" });
        var a = Editing.ProjectEditor.AddAccessory(p, AccessoryTypes.Elastic, "a", "1", "1", size: 1.2, finish: "fabric");
        string Listed()
        {
            var n = Assert.Single(BillOfMaterials.Compute(ProjectEvaluator.Evaluate(p)).Notions);
            return BookletExporter.NotionText(n.Type, n.Name, n.Finish, n.Size, n.Quantity, false, (n.Width, n.Length));
        }
        Assert.Equal("1 × elastic, 1.2 cm wide", Listed());
        (a.X2, a.Y2) = ("16", "1");
        Assert.Equal("1 × elastic, 1.2 cm wide, 15 cm long", Listed());
        a.Sets = 2;
        a.CutLength = "belt - 5";
        Assert.Equal("2 × elastic, 1.2 cm wide, 65 cm each (130 cm in all)", Listed());
        // the formula follows a rename like every other
        Editing.Renaming.RenameName(p, "belt", "girth");
        Assert.Equal("girth - 5", a.CutLength);
        a.CutLength = "nowhere";
        Assert.Contains(PatternCheck.Run(p), i => i.Kind == IssueKind.Formula && i.Message.Contains("nowhere"));
    }

    [Fact]
    public void ABiggerSizeNeverNeedsLessFabric()
    {
        var wrong = new List<string>();
        foreach (var info in SampleLibrary.List())
        {
            var p = SampleLibrary.Load(info.Id);
            var sizes = p.Profiles.Select(s => CuttingLayout.Compute(PatternCheck.EvaluateSize(p, s))).ToList();
            for (var i = 1; i < sizes.Count; i++)
                foreach (var (small, big) in sizes[i - 1].Zip(sizes[i]))
                    if (big.BuyLength < small.BuyLength - 0.1) wrong.Add($"{info.Id} {p.Profiles[i].Name} {big.Material.Name}: {small.BuyLength} > {big.BuyLength}");
        }
        Assert.Empty(wrong);
    }

    [Fact]
    public void StepsWithABlindHemOrAnInvisibleZipShowIt()
    {
        var missing = new List<string>();
        foreach (var info in SampleLibrary.List())
            foreach (var step in SampleLibrary.Load(info.Id).Instructions)
            {
                bool Shows(string section) => step.Figures.Any(f => f.Section == section);
                if (step.Title.Contains("kryty zamek", StringComparison.OrdinalIgnoreCase) && !Shows(SectionTypes.InvisibleZip)) missing.Add($"{info.Id}: {step.Title}");
                if (step.Figures.Any(f => f.Caption.Contains("ściegiem krytym")) && !Shows(SectionTypes.BlindHem)) missing.Add($"{info.Id}: {step.Title}");
            }
        Assert.Empty(missing);
    }

    [Fact]
    public void ShirtCuffsHaveAButtonEach()
    {
        foreach (var id in new[] { "mens-shirt", "mens-flannel-overshirt" })
        {
            var p = SampleLibrary.Load(id);
            Assert.Equal(2, p.Accessories.Single(a => a.PieceId == "cuff" && a.Type == AccessoryTypes.Button).Sets);
        }
    }

    [Theory]
    [InlineData("pl")]
    [InlineData("en")]
    public void EveryLabelEmblemAndBowIsSewnOnInSomeStep(string language)
    {
        string[] Words(string type) => (type, language) switch
        {
            (AccessoryTypes.Label, "pl") => ["metk"],
            (AccessoryTypes.Label, _) => ["the label"],
            (AccessoryTypes.Patch, "pl") => ["naszywk", "znacz", "łat"],
            (AccessoryTypes.Patch, _) => ["patch", "emblem"],
            (AccessoryTypes.Ribbon, "pl") => ["kokard", "wstążk", "taśm", "lamówk"],
            (AccessoryTypes.Ribbon, _) => ["a bow", "ribbon", "tape", "trim", "braid"],
            _ => [],
        };
        var missing = new List<string>();
        foreach (var info in SampleLibrary.List())
        {
            var p = SampleLibrary.Load(info.Id, language);
            var steps = string.Join("\n", p.Instructions.Select(s => s.Body));
            missing.AddRange(p.Accessories.Where(a => Words(a.Type) is { Length: > 0 } words && !words.Any(w => steps.Contains(w, StringComparison.OrdinalIgnoreCase)))
                .Select(a => $"{info.Id}: {a.Name}"));
        }
        Assert.Empty(missing);
    }

    [Fact]
    public void TheShiftDressIsTurnedThroughBeforeItsBackIsClosed()
    {
        var steps = SampleLibrary.Load("womens-shift-dress").Instructions.Select(s => s.Body).ToList();
        var turned = steps.FindIndex(b => b.Contains("Wywróć sukienkę"));
        var closed = steps.FindIndex(b => b.Contains("szwu środkowego tyłu"));
        Assert.InRange(turned, 0, closed - 1);
    }
}

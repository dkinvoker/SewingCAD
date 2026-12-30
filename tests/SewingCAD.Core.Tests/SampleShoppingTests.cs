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

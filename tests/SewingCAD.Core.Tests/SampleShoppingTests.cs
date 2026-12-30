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
}

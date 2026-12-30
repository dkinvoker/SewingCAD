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
}

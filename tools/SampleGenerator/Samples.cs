using System.Text.RegularExpressions;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SampleGenerator;

public static partial class Samples
{
    /// <summary>Replaces random ids with stable ones so regenerating the samples gives identical files.</summary>
    private static void StableIds(Project p)
    {
        for (var i = 0; i < p.Seams.Count; i++)
        {
            var old = p.Seams[i].Id;
            var id = $"seam{i + 1}";
            p.Seams[i].Id = id;
            foreach (var step in p.Instructions)
                for (var k = 0; k < step.Seams.Count; k++)
                    if (step.Seams[k] == old) step.Seams[k] = id;
        }
        for (var i = 0; i < p.Accessories.Count; i++) p.Accessories[i].Id = $"acc{i + 1}";
        for (var i = 0; i < p.Embroideries.Count; i++) p.Embroideries[i].Id = $"emb{i + 1}";
    }

    /// <summary>Pieces made by the assistants get random ids; in a sample they are named after what they are.</summary>
    private static Project StablePieceIds(Project p)
    {
        foreach (var piece in p.Pieces.Where(x => RandomId().IsMatch(x.Id)).ToList())
        {
            var name = piece.Placement.Region;
            var id = name;
            for (var n = 2; p.FindPiece(id) != null; n++) id = name + n;
            // the id stands in seams, steps, notions and formulas alike
            p = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(p).Replace(piece.Id, id));
        }
        return p;
    }

    [GeneratedRegex("^pc[0-9a-f]{6}$")]
    private static partial Regex RandomId();

    /// <summary>All sample projects: 16 menswear, 7 womenswear, 3 kids, 3 accessories.</summary>
    public static IEnumerable<(string Id, Project Project, string Prose)> All()
    {
        (string, Func<Project>)[] list =
        [
            ("mens-tshirt", TShirt), ("mens-shirt", Shirt), ("mens-polo", Polo), ("mens-hoodie", Hoodie),
            ("mens-bomber", Bomber), ("mens-flannel-overshirt", Flannel), ("mens-waistcoat", Waistcoat), ("mens-tank-top", TankTop),
            ("mens-chinos", Chinos), ("mens-jeans", Jeans), ("mens-shorts", Shorts), ("mens-joggers", Joggers),
            ("mens-pajama-pants", PajamaPants), ("workshop-apron", Apron),
            ("womens-a-line-skirt", Skirt), ("womens-silk-blouse", Blouse), ("womens-shift-dress", ShiftDress),
            ("kids-rocket-tee", KidsTee), ("tote-bag", ToteBag), ("fringed-scarf", Scarf),
            ("wizard-robe", WizardRobe), ("mens-linen-kurta", Kurta), ("womens-half-circle-skirt", HalfCircleSkirt),
            ("kids-superhero-cape", SuperheroCape), ("christmas-stocking", ChristmasStocking),
            ("womens-wide-trousers", WideTrousers), ("womens-leggings", Leggings), ("womens-knit-dress", KnitDress),
            ("kids-hoodie", KidsHoodie),
        ];
        foreach (var (id, make) in list)
        {
            var p = StablePieceIds(make());
            var prose = p.Description;
            Kit.FabricTable(p);
            Kit.Layout(p);
            StableIds(p);
            // samples are written in Polish, so their measurement and variable names are Polish too
            SewingCAD.Core.Editing.NameLocalizer.Localize(p, "pl");
            yield return (id, p, prose);
        }
    }
}

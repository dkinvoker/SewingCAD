using SewingCAD.Core.Model;

namespace SampleGenerator;

public static partial class Samples
{
    /// <summary>All sample projects: 14 menswear (70%), 3 womenswear, 1 kids, 2 accessories.</summary>
    public static IEnumerable<(string Id, Project Project)> All()
    {
        (string, Func<Project>)[] list =
        [
            ("mens-tshirt", TShirt), ("mens-shirt", Shirt), ("mens-polo", Polo), ("mens-hoodie", Hoodie),
            ("mens-bomber", Bomber), ("mens-flannel-overshirt", Flannel), ("mens-waistcoat", Waistcoat), ("mens-tank-top", TankTop),
            ("mens-chinos", Chinos), ("mens-jeans", Jeans), ("mens-shorts", Shorts), ("mens-joggers", Joggers),
            ("mens-pajama-pants", PajamaPants), ("workshop-apron", Apron),
            ("womens-a-line-skirt", Skirt), ("womens-silk-blouse", Blouse), ("womens-shift-dress", ShiftDress),
            ("kids-rocket-tee", KidsTee), ("tote-bag", ToteBag), ("fringed-scarf", Scarf),
        ];
        foreach (var (id, make) in list)
        {
            var p = make();
            Kit.Layout(p);
            yield return (id, p);
        }
    }
}

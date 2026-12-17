using SewingCAD.Core.Drape;
using SewingCAD.Core.Editing;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Core.Tests;

/// <summary>Sewn objects (bags, pillows…) are shown on their own, not on the mannequin.</summary>
public class ObjectTests
{
    private static Project Pouch(bool closed)
    {
        var p = ProjectTemplates.Blank(true);
        p.Kind = ProjectKinds.Object;
        var piece = Blocks.Rect(p, "p", "Saszetka", p.Materials[0].Id, "22", "15", "front").Cut(2);
        foreach (var e in closed ? new[] { 0, 1, 2, 3 } : [1, 2, 3])
            ProjectEditor.AddSeam(p, piece.Id, e, piece.Id, e, null, 0, "s" + e);
        return p;
    }

    [Fact]
    public void KindIsSavedAndLoaded()
    {
        var p = Pouch(false);
        var back = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(p));
        Assert.True(back.IsObject);
        Assert.DoesNotContain("isObject", ProjectSerializer.Serialize(p));
        // older files without the field are garments
        Assert.False(ProjectSerializer.Deserialize(ProjectSerializer.Serialize(ProjectTemplates.Blank(true))).IsObject);
    }

    [Fact]
    public void ObjectIsSewnFilledAndStandsOnTheFloor()
    {
        var p = Pouch(true);
        var drape = GarmentDrape.Simulate(p);
        Assert.True(drape.IsObject);
        Assert.Equal(2, drape.Pieces.Count);
        var all = drape.Pieces.SelectMany(x => x.Positions).ToList();
        // resting on the floor
        Assert.InRange(all.Min(v => v.Y), 0, 1);
        // the closed pouch is filled out: front and back are apart in the middle
        var depth = all.Max(v => v.Z) - all.Min(v => v.Z);
        Assert.True(depth > 4, $"depth {depth:0.0} cm");
        // it keeps standing (the 15 cm side stays vertical) instead of lying down or tumbling
        var height = all.Max(v => v.Y) - all.Min(v => v.Y);
        Assert.InRange(height, 11, 17);
        // no mannequin in the picture
        var scene = GarmentScene.Build(p, drape);
        Assert.DoesNotContain(scene.Objects, o => o.Name == "mannequin");
    }

    [Fact]
    public void ToteBagHasHandlesAndOpenTop()
    {
        var p = SampleLibrary.Load("tote-bag");
        Assert.True(p.IsObject);
        var drape = GarmentDrape.GetOrSimulate(p);
        Assert.Equal(2, drape.Straps.Count);
        var bag = drape.Pieces.SelectMany(x => x.Positions).ToList();
        var bagTop = bag.Max(v => v.Y);
        // handles rise above the opening
        Assert.All(drape.Straps, s => Assert.True(s.Positions.Max(v => v.Y) > bagTop + 15));
        // stands upright: taller than wide and deep, bottom on the floor
        Assert.InRange(bag.Min(v => v.Y), 0, 1);
        Assert.True(bagTop > 30, $"bag height {bagTop:0}");
    }

    [Fact]
    public void LoosePieceLiesFlat()
    {
        var p = ProjectTemplates.Blank(true);
        p.Kind = ProjectKinds.Object;
        Blocks.Rect(p, "b", "Koc", p.Materials[0].Id, "60", "40", "front");
        var drape = GarmentDrape.Simulate(p, new DrapeOptions { Frames = 20 });
        var all = drape.Pieces.SelectMany(x => x.Positions).ToList();
        Assert.True(all.Max(v => v.Y) - all.Min(v => v.Y) < 1);
    }
}

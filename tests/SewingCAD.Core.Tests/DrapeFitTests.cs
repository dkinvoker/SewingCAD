using SewingCAD.Core.Drape;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Core.Tests;

/// <summary>How garments are put on the mannequin in the 3D preview.</summary>
public class DrapeFitTests
{
    [Fact]
    public void MannequinUsesPolishMeasurementNames()
    {
        var body = new BodyModel(new Dictionary<string, double> { ["wzrost"] = 128, ["klatka"] = 64 }, false);
        Assert.Equal(128, body.Height, 3);
        var en = new BodyModel(new Dictionary<string, double> { ["height"] = 128, ["chest"] = 64 }, false);
        Assert.Equal(en.Key, body.Key);
    }

    [Fact]
    public void KidsSampleIsShownOnAChild()
    {
        var p = SampleLibrary.Load("kids-rocket-tee");
        var body = new BodyModel(ProjectEvaluator.Evaluate(p).Values, false);
        Assert.InRange(body.Height, 120, 140);
    }

    [Fact]
    public void PlacingAPieceKeepsItFolded()
    {
        var p = ProjectTemplates.Blank(true);
        var band = Blocks.Rect(p, "b", "Ściągacz", p.Materials[0].Id, "80", "16");
        band.Piece.Placement.Folded = true;
        band.Place("waistband", top: 60);
        Assert.True(band.Piece.Placement.Folded);
        Assert.Equal(60, band.Piece.Placement.Top);
    }

    [Fact]
    public void TrouserInseamIsSewnFrontToBackUpToTheCrotch()
    {
        var drape = GarmentDrape.Simulate(SampleLibrary.Load("mens-chinos"), new DrapeOptions { Frames = 2 });
        // the upper inseam (knee point to crotch point) joins the front and back of the same leg, never the two fronts
        Assert.Contains(drape.Log, l => l.Contains("Przód nogawki+[6]") && l.Contains("Tył nogawki+[6]"));
        Assert.DoesNotContain(drape.Log, l => l.Contains("Przód nogawki+[6]") && l.Contains("Przód nogawki-[6]"));
    }

    [Fact]
    public void HoodCanBeShownDown()
    {
        var p = SampleLibrary.Load("mens-hoodie");
        double HoodTop(bool down)
        {
            p.Preview.HoodDown = down;
            var d = GarmentDrape.Simulate(p, new DrapeOptions { Frames = 20 });
            return d.Pieces.Where(x => x.Instance.Region == "hood").SelectMany(x => x.Positions).Max(q => q.Y);
        }
        var up = HoodTop(false);
        var down = HoodTop(true);
        var body = new BodyModel(ProjectEvaluator.Evaluate(p).Values, false);
        Assert.True(up > body.NeckBaseY + 15, $"hood up top {up}");
        Assert.True(down < body.NeckBaseY + 8, $"hood down top {down}");
        Assert.NotEqual(GarmentDrape.CacheKey(p), GarmentDrape.CacheKey(SampleLibrary.Load("mens-hoodie")));
    }
}

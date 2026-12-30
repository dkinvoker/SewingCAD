using SewingCAD.Core.Drape;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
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
    public void CapeHangsEvenlyOnBothSides()
    {
        var d = GarmentDrape.Simulate(SampleLibrary.Load("kids-superhero-cape"), new DrapeOptions { Frames = 40 });
        var x = d.Pieces.SelectMany(q => q.Positions).Select(q => (double)q.X).ToList();
        Assert.InRange(x.Max() + x.Min(), -4, 4);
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

    [Fact]
    public void PressedCollarFallsOverItsRollLineAndEvenlyOnBothSides()
    {
        foreach (var id in new[] { "mens-flannel-overshirt", "mens-polo" })
        {
            var d = GarmentDrape.Simulate(SampleLibrary.Load(id), new DrapeOptions { Frames = 20 });
            var collar = d.Pieces.First(x => x.Instance.Region == "collar").Positions;
            var top = collar.Max(q => q.Y);
            // the points at the front lie well below the roll line, one on each side of the centre
            var front = collar.OrderByDescending(q => q.Z).Take(collar.Length / 10).ToList();
            Assert.True(front.Average(q => q.Y) < top - 4, $"{id}: front {front.Average(q => q.Y)}, top {top}");
            Assert.Contains(front, q => q.X > 1);
            Assert.Contains(front, q => q.X < -1);
        }
    }

    [Fact]
    public void PatchPocketLiesFlatOnTheFrontAndTheFrontsOverlap()
    {
        var d = GarmentDrape.Simulate(SampleLibrary.Load("mens-shirt"), new DrapeOptions { Frames = 20 });
        var fronts = d.Pieces.Where(x => x.Instance.Region == "front").ToList();
        var cloth = fronts.SelectMany(x => x.Positions).ToList();
        var pocket = d.Pieces.First(x => x.Instance.Region == "pocket");
        Assert.All(pocket.Positions, q => Assert.True(cloth.Min(c => System.Numerics.Vector3.Distance(c, q)) < 2.5f));

        // the button stand of one front lies on the other: same place, a cloth's thickness apart
        Assert.Equal(2, fronts.Count);
        var other = fronts[1].Positions;
        var uv = fronts[0].Mesh.Uv;
        var edge = uv.Min(u => u.X);
        for (var i = 0; i < uv.Length; i++)
            if (uv[i].X < edge + 0.1f)
                Assert.True(other.Min(c => System.Numerics.Vector3.Distance(c, fronts[0].Positions[i])) < 2.5f, $"front edge at {uv[i]}");
    }

    [Fact]
    public void MirroredPaintLandsOnTheOtherSideOfTheFold()
    {
        static float[] Row(float? mirror)
        {
            var c = new OverlayCanvas(-5, 0, 10, 2, 10) { MirrorAt = mirror };
            c.FillCircle(new System.Numerics.Vector2(3, 1), 0.5f, System.Numerics.Vector3.One, 1);
            var pixels = c.ToTextures().Color;
            return [Alpha(pixels, 20), Alpha(pixels, 80)];
        }
        static float Alpha(Texture2D t, int x) => t.Levels[0].Data[(10 * t.Width + x) * 4 + 3];
        var plain = Row(null);
        var mirrored = Row(0);
        Assert.True(plain[0] == 0 && plain[1] > 0);
        Assert.True(mirrored[0] > 0 && mirrored[1] == 0);
    }

    [Fact]
    public void MannequinHasTheMeasuredWaistAndHipAndSeparateLegs()
    {
        foreach (var female in new[] { false, true })
        {
            var body = new BodyModel(new Dictionary<string, double> { ["waist"] = 80, ["hip"] = 100 }, female);
            var man = Mannequin.For(body);
            Assert.InRange(man.Girth((float)body.WaistY), 77, 83);
            Assert.InRange(man.Girth((float)body.HipY), 96, 105);
            // the thighs leave room for the cloth (0.5 cm) at the inseams
            var between = man.Distance(new System.Numerics.Vector3(0, (float)body.CrotchY - 6, -0.6f));
            Assert.True(between > 0.6f, $"{between} cm");
        }
    }

    [Fact]
    public void ElasticAndFittedWaistsLieOnTheBody()
    {
        foreach (var id in new[] { "mens-shorts", "mens-chinos" })
        {
            var d = GarmentDrape.Simulate(SampleLibrary.Load(id));
            var top = d.Pieces.SelectMany(p => p.Positions).Max(q => q.Y);
            var waist = d.Pieces.SelectMany(p => p.Positions).Where(q => q.Y > top - 2).ToList();
            Assert.True(waist.Average(q => d.Mannequin.Distance(q)) < 0.8f, $"{id}: {waist.Average(q => d.Mannequin.Distance(q))} cm off the waist");
            Assert.True(waist.Max(q => d.Mannequin.Distance(q)) < 1.6f, $"{id}: {waist.Max(q => d.Mannequin.Distance(q))} cm off the waist");

            // the crotch is not crumpled: hardly any cloth folded back on itself
            var crotch = d.Mannequin.Body.CrotchY;
            int folded = 0, all = 0;
            foreach (var p in d.Pieces)
                for (var t = 0; t < p.Indices.Length; t += 3)
                {
                    int a = p.Indices[t], b = p.Indices[t + 1], c = p.Indices[t + 2];
                    if (Math.Abs(p.Positions[a].Y - crotch) > 10 || Math.Abs(p.Positions[a].X) > 6) continue;
                    var n = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(p.Positions[b] - p.Positions[a], p.Positions[c] - p.Positions[a]));
                    all++;
                    if (new[] { a, b, c }.Any(v => System.Numerics.Vector3.Dot(n, p.Normals[v]) < 0.5f)) folded++;
                }
            Assert.True(all > 50 && folded < 0.03 * all, $"{id}: {folded} of {all} triangles creased at the crotch");
        }
    }

    [Fact]
    public void SleeveStartsLevelWithTheArmhole()
    {
        var p = SampleLibrary.Load("mens-shirt");
        var d = GarmentDrape.Simulate(p, new DrapeOptions { Frames = 0 });
        double Armpit(string region) => d.Pieces.Where(x => x.Instance.Region.StartsWith(region))
            .Average(x => x.Positions[x.Mesh.Rest.Select((r, i) => (r, i)).MaxBy(t => region == "sleeve" ? t.r.X : t.r.X - t.r.Y * 0.05f).i].Y);
        Assert.InRange(Armpit("sleeve") - Armpit("front"), -6, 6);
    }

    /// <summary>A curtain or a slip of the pen must not block the program for half a minute.</summary>
    [Fact]
    public void VeryLargePiecesAreMeshedMoreCoarsely()
    {
        var p = new Project { Audience = "women" };
        p.Materials.Add(new Material { Id = "m" });
        Blocks.Rect(p, "a", "Curtain", "m", "300", "280");
        Blocks.Rect(p, "b", "Tape", "m", "10000", "1");
        p.Pieces[0].Placement = new Placement { Region = "front", Top = 1e6 };
        p.Pieces[1].Placement = new Placement { Region = "waistband", Top = 40, Offset = -1e9 };
        var drape = GarmentDrape.Simulate(p, new DrapeOptions { Frames = 1, Substeps = 1 });
        Assert.InRange(drape.Particles, 5000, 24000);
        Assert.All(drape.Pieces.SelectMany(x => x.Positions), q => Assert.True(float.IsFinite(q.X + q.Y + q.Z)));
        Assert.Equal(1e6, p.Pieces[0].Placement.Top);

        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.False(GarmentDrape.Simulate(p, new DrapeOptions { Cancel = stop.Token }).Complete);
        Assert.Throws<OperationCanceledException>(() => { GarmentRenderer.Render(p, new GarmentRenderOptions { Cancel = stop.Token }); });
    }
}

using System.Numerics;
using SewingCAD.Core.Drape;
using SewingCAD.Core.Editing;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Core.Tests;

/// <summary>Shape of the finished garment: openings stay open, bands close, waists hang level, cords are real.</summary>
public class DrapeShapeTests
{
    private static DrapeResult Drape(string id, int frames = 2) => GarmentDrape.Simulate(SampleLibrary.Load(id), new DrapeOptions { Frames = frames });

    private static Scene SceneOf(string id, int frames = 2)
    {
        var p = SampleLibrary.Load(id);
        return GarmentScene.Build(p, GarmentDrape.Simulate(p, new DrapeOptions { Frames = frames }));
    }

    private static Vector3[] Edge(DrapedPiece p, int e) => p.Mesh.EdgeVertices[e].Select(v => p.Positions[v]).ToArray();

    [Theory]
    [InlineData("mens-waistcoat")]
    [InlineData("womens-shift-dress")]
    [InlineData("mens-tank-top")]
    public void ArmholesWithoutSleevesStayOpen(string id)
    {
        var d = Drape(id);
        Assert.DoesNotContain(d.Log, l => l.TrimStart().StartsWith("zip") || l.TrimStart().StartsWith("touch") && l.Contains("[2]"));
        // the armhole joins the end of the shoulder seam to the top of the side seam: wide open half way down
        var front = d.Pieces.First(p => p.Instance is { Region: "front", Side: > 0 });
        var back = d.Pieces.First(p => p.Instance is { Region: "back", Side: > 0 });
        var a = Edge(front, 2);
        var b = Edge(back, 2);
        Assert.True(a.Max(q => b.Min(r => Vector3.Distance(q, r))) > 6, "armhole closed");
    }

    [Theory]
    [InlineData("womens-half-circle-skirt")]
    [InlineData("womens-a-line-skirt")]
    [InlineData("mens-chinos")]
    public void WaistbandIsClosedAndLevel(string id)
    {
        var band = Drape(id, 60).Pieces.First(p => p.Instance.Region == "waistband");
        var top = Edge(band, 0);
        Assert.True(Vector3.Distance(top[0], top[^1]) < 1, $"gap {Vector3.Distance(top[0], top[^1])}");
        Assert.True(top.Max(q => q.Y) - top.Min(q => q.Y) < 2.5f, $"uneven by {top.Max(q => q.Y) - top.Min(q => q.Y)}");
    }

    [Fact]
    public void ArmsAreHeldAwayFromAFlaredSkirtOnly()
    {
        var skirt = Drape("womens-half-circle-skirt").Mannequin.Body;
        Assert.True(skirt.ArmAngle > BodyModel.RestArmAngle + 4, $"angle {skirt.ArmAngle}");
        Assert.Equal(BodyModel.RestArmAngle, Drape("mens-tshirt").Mannequin.Body.ArmAngle);
        Assert.Equal(BodyModel.RestArmAngle, Drape("kids-superhero-cape").Mannequin.Body.ArmAngle);
    }

    [Fact]
    public void ClothStaysWholeAndTrouserLegsApart()
    {
        // long full robes used to wind themselves up into a knot round the arm
        var robe = Drape("wizard-robe", 150);
        Assert.True(robe.Pieces.Where(p => p.Instance.Region == "back").SelectMany(p => p.Positions).Min(q => q.Y) < 30);
        var trousers = Drape("mens-shorts", 40);
        var crotch = trousers.Mannequin.Body.CrotchY - 2;
        foreach (var p in trousers.Pieces.Where(p => p.Instance.Region.StartsWith("leg")))
            Assert.All(p.Positions.Where(q => q.Y < crotch), q => Assert.True(q.X * p.Instance.Side > -0.6f, $"{q}"));
    }

    [Fact]
    public void DrawstringIsTwoCordsAtTheFront()
    {
        foreach (var id in new[] { "mens-joggers", "mens-hoodie", "mens-shorts" })
        {
            var cords = SceneOf(id, 40).Objects.Where(o => o.Name == "Sznurek" && o.Material.Metallic == 0).SelectMany(o => o.Mesh.Positions).ToList();
            Assert.Contains(cords, q => q.X > 0.5f);
            Assert.Contains(cords, q => q.X < -0.5f);
            Assert.All(cords, q => Assert.True(q.Z > 0, $"{id}: {q}"));
        }
    }

    [Fact]
    public void FringeAndStrapsReachBeyondTheCloth()
    {
        var scarf = SceneOf("fringed-scarf");
        var hem = scarf.Objects.First(o => o.Name == "Szalik").Mesh.Positions.Min(q => q.Y);
        Assert.True(scarf.Objects.Where(o => o.Name.StartsWith("Frędzle")).SelectMany(o => o.Mesh.Positions).Min(q => q.Y) < hem - 4);
        var strap = SceneOf("workshop-apron").Objects.First(o => o.Name.StartsWith("Pasek na szyję")).Mesh.Positions;
        // round the back of the neck, from one side of the bib to the other
        Assert.True(strap.Min(q => q.Z) < -4);
        Assert.True(strap.Min(q => q.X) < -5 && strap.Max(q => q.X) > 5);
    }

    [Fact]
    public void ASidewaysRibbonIsTiedBehindTheBack()
    {
        var p = SampleLibrary.Load("workshop-apron");
        foreach (var side in new[] { "-1", "1" })
            p.Accessories.Add(new Accessory { Type = AccessoryTypes.Ribbon, Name = "Troki", PieceId = "apron", X = $"{side}*20", Y = "45", X2 = $"{side}*80", Y2 = "45", Size = 2.5 });
        var ties = GarmentScene.Build(p, GarmentDrape.Simulate(p, new DrapeOptions { Frames = 2 })).Objects.Where(o => o.Name == "Troki").SelectMany(o => o.Mesh.Positions).ToList();
        Assert.True(ties.Min(q => q.Z) < -8 && ties.Min(q => q.X) < -10 && ties.Max(q => q.X) > 10);
    }

    [Fact]
    public void PocketButtonsSitOnBothTrouserLegsAndFlyButtonsOnOne()
    {
        var p = SampleLibrary.Load("mens-chinos");
        p.Accessories.Clear();
        Accessory On(string piece, string name, Func<Vector3, bool> where)
        {
            var d = GarmentDrape.Simulate(p, new DrapeOptions { Frames = 0 }).Pieces.First(x => x.Instance.Piece.Source.Id == piece && x.Instance.Primary);
            var at = d.Mesh.Uv[Enumerable.Range(0, d.Positions.Length).Where(i => where(d.Positions[i])).MaxBy(i => d.Positions[i].Y)];
            return new Accessory { Name = name, PieceId = piece, X = FormattableString.Invariant($"{at.X:0.##}"), Y = FormattableString.Invariant($"{at.Y + 4:0.##}") };
        }
        p.Accessories.Add(On("back", "tył", q => MathF.Abs(q.X) is > 7 and < 10));
        p.Accessories.Add(On("front", "bok", q => MathF.Abs(q.X) is > 9 and < 12));
        p.Accessories.Add(On("front", "rozporek", q => MathF.Abs(q.X) is > 1 and < 3));
        var scene = GarmentScene.Build(p, GarmentDrape.Simulate(p, new DrapeOptions { Frames = 2 }));
        List<float> X(string name) => scene.Objects.Where(o => o.Name == name).Select(o => o.Mesh.Positions.Average(q => q.X)).ToList();
        foreach (var pocket in new[] { "tył", "bok" })
            Assert.True(X(pocket) is [var a, var b] && a * b < 0, $"{pocket}: {string.Join(", ", X(pocket))}");
        Assert.Single(X("rozporek"));
    }

    [Fact]
    public void BackPocketsStayApartAtTheCentreBack()
    {
        var pockets = Drape("mens-jeans").Pieces.Where(x => x.Instance.Piece.Source.Id == "backPocket").ToList();
        Assert.Equal(2, pockets.Count);
        foreach (var p in pockets) Assert.True(p.Positions.Min(q => q.X * p.Instance.Side) > 0.5f);
    }

    [Fact]
    public void TextReadsTheRightWayOnMirroredPieces()
    {
        var p = SampleLibrary.Load("mens-bomber");
        var d = GarmentDrape.Simulate(p, new DrapeOptions { Frames = 2 });
        var sleeve = d.Pieces.First(x => x.Instance.Piece.Source.Id == "sleeve" && x.Instance.Primary);
        var front = d.Pieces.First(x => x.Instance.Piece.Source.Id == "front" && x.Instance.Side > 0);
        Assert.True(GarmentScene.SeenMirrored(sleeve, d));
        Assert.False(GarmentScene.SeenMirrored(front, d));
        Assert.True(GarmentScene.SeenMirrored(d.Pieces.First(x => x.Instance.Piece.Source.Id == "front" && x.Instance.Side < 0), d));

        // the patch is painted turned round its own middle: a letter whose stem is on the left ends up on the right of the texture
        float[] Column(string text)
        {
            p.Accessories.RemoveAll(a => a.PieceId == "sleeve");
            p.Accessories.Add(new Accessory { Type = AccessoryTypes.Label, PieceId = "sleeve", X = "szerRękawa/2", Y = "30", Size = 7, Color = "#FFFFFF", Text = text });
            var o = GarmentScene.Build(p, d).Objects.First(q => q.Name == sleeve.Instance.Piece.Source.Name).Material;
            var t = o.Overlay!.Levels[0];
            var dark = new List<float>();
            var (w, h) = (t.W, t.H);
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                    if (t.Data[(y * w + x) * 4 + 3] > 200 && t.Data[(y * w + x) * 4] < 90) dark.Add(x);
            return [.. dark];
        }
        var letter = Column("L");
        Assert.NotEmpty(letter);
        Assert.True(letter.Average() > (letter.Min() + letter.Max()) / 2, "the stem of the L is on the left of the drawing");
    }

    [Fact]
    public void PocketStitchingIsOnBothPockets()
    {
        var p = SampleLibrary.Load("mens-jeans");
        var d = GarmentDrape.Simulate(p, new DrapeOptions { Frames = 2 });
        int Painted(GarmentSceneOptions o) => GarmentScene.Build(p, d, o).Objects.Count(q => q.Name == "Kieszeń tylna" && q.Material.Overlay != null);
        Assert.Equal(2, Painted(new GarmentSceneOptions { ShowSeams = false }));
    }

    [Fact]
    public void SkirtsAndTrousersAreFramedFromTheWaist()
    {
        double Top(string id)
        {
            var p = SampleLibrary.Load(id);
            var d = GarmentDrape.Simulate(p, new DrapeOptions { Frames = 2 });
            var o = new GarmentRenderOptions { Width = 420, Height = 560 };
            var cam = GarmentRenderer.FrameCamera(GarmentScene.Build(p, d), d, o);
            var visible = (cam.Distance - 25) * Math.Tan(cam.FovY * Math.PI / 360);
            return cam.Target.Y + visible - (d.Mannequin.Body.HeadCenter.Y + d.Mannequin.Body.HeadRadius);
        }
        Assert.True(Top("mens-chinos") < 0, "the head is outside the picture");
        Assert.True(Top("mens-tshirt") > 0, "the head is in the picture");
    }
}

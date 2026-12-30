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

    [Theory]
    [InlineData("mens-waistcoat")]
    [InlineData("womens-shift-dress")]
    [InlineData("mens-tank-top")]
    public void OpenArmholesLieOnTheShoulder(string id)
    {
        var d = Drape(id, 150);
        var shoulder = d.Mannequin.Body.ShoulderY - 2;
        foreach (var p in d.Pieces.Where(p => p.Instance.Region is "front" or "back"))
        {
            var near = Edge(p, 2).Where(q => q.Y > shoulder).ToList();
            Assert.NotEmpty(near);
            // the visible body lies 0.4 cm inside this surface
            Assert.All(near, q => Assert.InRange(d.Mannequin.Distance(q), -0.25f, 0.3f));
        }
    }

    [Theory]
    [InlineData("mens-shirt")]
    [InlineData("mens-flannel-overshirt")]
    public void CuffsShowTheirRightSide(string id)
    {
        foreach (var p in Drape(id, 60).Pieces.Where(p => p.Instance.Region.StartsWith("cuff")))
        {
            var mesh = p.ToMesh();
            var centre = mesh.Positions.Aggregate(Vector3.Zero, (a, b) => a + b) / mesh.Positions.Length;
            Assert.True(mesh.Positions.Zip(mesh.Normals).Average(q => Vector3.Dot(q.First - centre, q.Second)) > 0, "inside out, its button is hidden");
        }
    }

    [Fact]
    public void LeggingsEndInAnEvenLineAboveTheFoot()
    {
        foreach (var p in Drape("womens-leggings", 150).Pieces.Where(p => p.Instance.Region.StartsWith("leg")))
            Assert.All(Edge(p, 4), q => Assert.InRange(q.Y, 8, 9));
    }

    [Fact]
    public void TheKneeIsNoWiderThanTheThighAboveIt()
    {
        var man = Drape("womens-leggings").Mannequin;
        var hip = man.Body.HipJoint(1);
        // the outer side of the leg, measured from the hip downwards past the knee
        float Outer(double y)
        {
            var x = 30f;
            while (man.Distance(new Vector3(x, (float)y, (float)hip.Z + 0.2f)) > 0) x -= 0.05f;
            return x - (float)(hip.X + (hip.Y - y) * 0.03);
        }
        var last = float.MaxValue;
        for (var s = 0.3; s < 0.75; s += 0.05)
        {
            var r = Outer(hip.Y * (1 - s));
            Assert.True(r < last + 0.05f, $"swells to {r:0.0} from {last:0.0} at {s:0.00} of the leg");
            last = r;
        }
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

    [Theory]
    [InlineData("kids-rocket-tee")]
    [InlineData("womens-shift-dress")]
    public void RoundNecklinesStayRound(string id)
    {
        var d = Drape(id, 150);
        var front = d.Pieces.Where(p => p.Instance.Region == "front").ToList();
        var half = Edge(front[0], 0);
        var other = Edge(front[1], 0);
        // measured from the centre (the first point): a point would leave it steeply on both sides
        for (var k = 1; k < 4; k++)
        {
            var (a, b) = (half[k] - half[0], other[k] - other[0]);
            Assert.True(MathF.Abs(a.X - b.X) > 0.1f, "both halves");
            foreach (var v in new[] { a, b }) Assert.True(v.Y < 0.3f * MathF.Abs(v.X), $"rises {v.Y:0.00} over {v.X:0.00}");
        }
    }

    [Theory]
    [InlineData("kids-hoodie")]
    [InlineData("mens-hoodie")]
    [InlineData("wizard-robe")]
    public void HoodEdgesRunInAnEvenLine(string id)
    {
        foreach (var hood in Drape(id, 150).Pieces.Where(p => p.Instance.Region == "hood"))
        {
            var e = Edge(hood, 0);
            for (var k = 1; k + 1 < e.Length; k++)
                Assert.True(Vector3.Dot(Vector3.Normalize(e[k] - e[k - 1]), Vector3.Normalize(e[k + 1] - e[k])) > 0.75f, $"{id}: corner at {e[k]}");
        }
    }

    [Theory]
    [InlineData("kids-hoodie")]
    [InlineData("wizard-robe")]
    public void AHoodThatIsDownHangsOnTheBack(string id)
    {
        var p = SampleLibrary.Load(id);
        p.Preview.HoodDown = true;
        var d = GarmentDrape.Simulate(p, new DrapeOptions { Frames = 150 });
        var hood = d.Pieces.Where(x => x.Instance.Region == "hood").SelectMany(x => x.Positions).Min(q => q.Z);
        var back = d.Pieces.Where(x => x.Instance.Region == "back").SelectMany(x => x.Positions).Min(q => q.Z);
        Assert.True(back - hood < 3, $"{id}: stands {back - hood:0.0} cm off the back");
    }

    [Theory]
    [InlineData("womens-wide-trousers", "back", 0)]
    [InlineData("mens-chinos", "back", 0)]
    [InlineData("womens-shift-dress", "front", 3)]
    [InlineData("womens-shift-dress", "back", -1)]
    public void DartsAreSewnShut(string id, string piece, int edge)
    {
        var d = Drape(id, 60);
        var p = d.Pieces.First(x => x.Instance.Piece.Source.Id == piece);
        var dart = Assert.Single(p.Mesh.Darts);
        Assert.All(dart, q => Assert.True(Vector3.Distance(p.Positions[q.A], p.Positions[q.B]) < 0.15f));
        // the wedge is cut out of the mesh and nothing else is
        double area = 0;
        for (var t = 0; t < p.Indices.Length; t += 3)
        {
            Vector2 a = p.Mesh.Rest[p.Indices[t]], b = p.Mesh.Rest[p.Indices[t + 1]], c = p.Mesh.Rest[p.Indices[t + 2]];
            area += Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) / 2;
        }
        double wedge = 0;
        for (var k = 0; k + 1 < dart.Length; k++)
        {
            Vector2 a = p.Mesh.Rest[dart[k].A], b = p.Mesh.Rest[dart[k].B], a2 = p.Mesh.Rest[dart[k + 1].A], b2 = p.Mesh.Rest[dart[k + 1].B];
            wedge += (Vector2.Distance(a, b) + Vector2.Distance(a2, b2)) / 2 * Vector2.Distance((a + b) / 2, (a2 + b2) / 2);
        }
        Assert.InRange(area + wedge, p.Instance.Piece.Area * 0.99, p.Instance.Piece.Area * 1.01);
        // the edge with the mouth is as long as the seam it goes into
        if (edge >= 0) Assert.Equal(SewingCAD.Core.Evaluation.Darts.SewnLength(p.Instance.Piece, edge), p.Mesh.EdgeArc[edge][^1], 0.3);
    }

    [Fact]
    public void WeltPocketsAreDrawnOnBothSides()
    {
        foreach (var (id, piece) in new[] { ("mens-chinos", "back"), ("mens-waistcoat", "front") })
        {
            var p = SampleLibrary.Load(id);
            var d = GarmentDrape.Simulate(p, new DrapeOptions { Frames = 1 });
            var name = p.FindPiece(piece)!.Name;
            int[] Dark() => GarmentScene.Build(p, d, new GarmentSceneOptions { ShowAccessories = false }).Objects.Where(o => o.Name == name)
                .Select(o => o.Material.Overlay is { } t ? Enumerable.Range(0, t.Width * t.Height).Count(i => t.Levels[0].Data[i * 4 + 3] > 200) : 0).ToArray();
            var with = Dark();
            p.FindPiece(piece)!.InternalLines.RemoveAll(l => l.Label.Contains("kiesze"));
            d.Pieces.ForEach(x => x.Instance.Piece.InternalLines.RemoveAll(l => l.Source.Label.Contains("kiesze")));
            var without = Dark();
            Assert.Equal(2, with.Length);
            for (var k = 0; k < 2; k++) Assert.True(with[k] > without[k] + 200, $"{id}: {with[k]} / {without[k]}");
        }
    }

    [Fact]
    public void AScarfHasVolumeRoundTheNeck()
    {
        var d = Drape("fringed-scarf");
        var body = d.Mannequin.Body;
        var neck = d.Pieces.Single().Positions.Where(q => q.Z < -2 && MathF.Abs(q.X) < 3).ToList();
        // the folds at the back stand off the neck by several centimetres
        Assert.True(neck.Min(q => q.Z) < -body.NeckRadius - 3.5, $"{neck.Min(q => q.Z)}");
        Assert.All(d.Pieces.Single().Positions, q => Assert.True(d.Mannequin.Distance(q) > 0.2f, $"{q} in the body"));
        // gathered: its ends are much narrower than the cloth
        var low = d.Pieces.Single().Positions.Where(q => q.X > 0 && q.Y < body.ChestY - 10).ToList();
        Assert.InRange(low.Max(q => q.X) - low.Min(q => q.X), 10, 22);
    }

    [Fact]
    public void ACollarLiesOnTheShirtAllRound()
    {
        var d = Drape("mens-shirt", 60);
        var cloth = d.Pieces.Where(p => p.Instance.Region is "front" or "back").SelectMany(p => p.Positions).ToList();
        var collar = d.Pieces.Where(p => p.Instance.Region == "collar").MaxBy(p => p.Layer)!;
        var edge = Enumerable.Range(0, collar.Mesh.EdgeVertices.Length).Select(e => Edge(collar, e)).MinBy(e => e.Average(q => q.Y))!;
        Assert.All(edge.Where(q => q.Z < 0), q => Assert.True(cloth.Min(c => Vector3.Distance(c, q)) < 1.4f, $"{q}: {cloth.Min(c => Vector3.Distance(c, q))}"));
    }

    [Fact]
    public void TheDrapeIsTheSameEveryTime()
    {
        var a = Drape("mens-hoodie", 40);
        var b = Drape("mens-hoodie", 40);
        for (var k = 0; k < a.Pieces.Count; k++) Assert.Equal(a.Pieces[k].Positions, b.Pieces[k].Positions);
    }
}

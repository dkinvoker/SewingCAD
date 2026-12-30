using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>Drafting rules measured on the samples and blocks in every size: does it go over the head and hips, do the seams meet smoothly.</summary>
public class GarmentFitTests
{
    private static IEnumerable<(string Size, EvaluatedProject Ev)> Sizes(Project p) =>
        p.Profiles.Select(s => (s.Name, PatternCheck.EvaluateSize(p, s))).Append(("default", ProjectEvaluator.Evaluate(p)));

    private static IEnumerable<(string Size, EvaluatedProject Ev)> Sizes(string sample) => Sizes(SampleLibrary.Load(sample));

    private static int EdgeIndex(EvaluatedPiece p, string from) => p.Edges.FindIndex(e => e.Source.From == from);

    private static double Len(EvaluatedProject ev, string piece, string from)
    {
        var p = ev.Piece(piece)!;
        return p.Edges[EdgeIndex(p, from)].Length;
    }

    /// <summary>Interior angle (degrees) of the outline at a corner point.</summary>
    private static double Angle(EvaluatedPiece p, string point)
    {
        var i = EdgeIndex(p, point);
        var at = p.Points[point];
        var next = p.Edges[i].Points[1] - at;
        var before = p.Edges[(i + p.Edges.Count - 1) % p.Edges.Count].Points[^2] - at;
        var angle = Math.Atan2(Vec2.Cross(next, before), Vec2.Dot(next, before)) * 180 / Math.PI;
        return angle < 0 ? angle + 360 : angle; // every sample outline runs clockwise on the screen
    }

    private static void InRange(double value, double low, double high, string what) =>
        Assert.True(value >= low && value <= high, $"{what}: {value:0.0} is not within {low}–{high}");

    // the ribbing may be stretched 1.4 times, sweatshirt fleece 1.3 times, linen not at all; a slit of n cm adds 2n
    [Theory]
    [InlineData("kids-rocket-tee", "band", 1.4, 0)]
    [InlineData("mens-tshirt", "band", 1.4, 0)]
    [InlineData("mens-tank-top", "binding", 1.4, 0)]
    [InlineData("mens-hoodie", null, 1.3, 0)]
    [InlineData("kids-hoodie", null, 1.3, 0)]
    [InlineData("womens-knit-dress", "band", 1.35, 0)]
    [InlineData("mens-polo", null, 1, 14)]
    [InlineData("mens-linen-kurta", null, 1, 22)]
    [InlineData("womens-silk-blouse", null, 1, 12)]
    public void PullOnTopsGoOverTheHead(string sample, string? band, double stretch, double slit)
    {
        foreach (var (size, ev) in Sizes(sample))
        {
            var opening = band != null ? Len(ev, band, "A") : 2 * (Len(ev, "front", "CN") + Len(ev, "back", "CN")) + 2 * slit;
            InRange(opening * stretch, ev.Values["głowa"], 200, $"{sample} {size}, stretched neckline against the head");
        }
    }

    [Theory]
    [InlineData("mens-chinos")]
    [InlineData("mens-jeans")]
    [InlineData("mens-shorts")]
    [InlineData("mens-joggers")]
    [InlineData("mens-pajama-pants")]
    [InlineData("womens-wide-trousers")]
    public void TrouserLegsMeetSmoothlyAndGrade(string sample)
    {
        var hems = new List<double>();
        foreach (var (size, ev) in Sizes(sample))
        {
            CheckTrousers(ev, ev.Piece("front")!, ev.Piece("back")!, $"{sample} {size}");
            hems.Add(Len(ev, "front", "HO") + Len(ev, "back", "HO"));
            Assert.All(ev.Pieces.Where(p => p.Source.Id is "front" or "back"), p => Assert.Equal(sample == "mens-shorts", EdgeIndex(p, "KI") < 0));
        }
        hems.RemoveAt(hems.Count - 1); // the default measurements are one of the sizes
        for (var i = 1; i < hems.Count; i++) InRange(hems[i] - hems[i - 1], 1, 5, $"{sample}: hem grade {i}");
    }

    private static void CheckTrousers(EvaluatedProject ev, EvaluatedPiece front, EvaluatedPiece back, string what)
    {
        InRange(Angle(front, "CX"), 82, 95, $"{what}, front crotch corner");
        InRange(Angle(back, "CX"), 74, 88, $"{what}, back crotch corner");
        var (f, b) = (front.Edges[EdgeIndex(front, "HO")].Length, back.Edges[EdgeIndex(back, "HO")].Length);
        InRange(b - f, 1, 6, $"{what}, back leg wider at the hem");
        var hip = ev.Values.TryGetValue("biodra", out var h) ? h : ev.Values["hip"];
        InRange(2 * (front.Points["H"].X + back.Points["H"].X) - hip, 5, 9, $"{what}, hip ease");
    }

    [Theory]
    [InlineData("mens-tshirt")]
    [InlineData("mens-polo")]
    [InlineData("mens-hoodie")]
    [InlineData("mens-bomber")]
    [InlineData("mens-tank-top")]
    [InlineData("mens-linen-kurta")]
    [InlineData("womens-silk-blouse")]
    [InlineData("womens-shift-dress")]
    [InlineData("kids-rocket-tee")]
    [InlineData("kids-hoodie")]
    [InlineData("womens-knit-dress")]
    [InlineData("mens-shirt")]
    [InlineData("mens-flannel-overshirt")]
    public void NecklineArmholeAndHemRunOnOverTheirSeams(string sample)
    {
        foreach (var (size, ev) in Sizes(sample))
        {
            var front = ev.Piece("front")!;
            var back = ev.Piece("back")!;
            CheckBodice(front, ev.Piece("yoke") ?? back, back, $"{sample} {size}");
        }
    }

    private static void CheckBodice(EvaluatedPiece front, EvaluatedPiece shoulder, EvaluatedPiece back, string what)
    {
        InRange(Angle(front, "NS") + Angle(shoulder, "NS"), 170, 190, $"{what}, neckline at the shoulder seam");
        InRange(Angle(front, "SH") + Angle(shoulder, "SH"), 172, 190, $"{what}, armhole at the shoulder seam");
        InRange(Angle(front, "HS") + Angle(back, "HS"), 170, 190, $"{what}, hem at the side seam");
        // a real shoulder slopes 16–19° on average
        foreach (var (p, low, high) in new[] { (front, 17, 22), (shoulder, 14, 18) })
        {
            var s = p.Points["SH"] - p.Points["NS"];
            InRange(Math.Atan2(s.Y, s.X) * 180 / Math.PI, low, high, $"{what}, shoulder slope");
        }
    }

    [Theory]
    [InlineData("mens-tshirt", "SH")]
    [InlineData("mens-hoodie", "SH")]
    [InlineData("mens-linen-kurta", "SH")]
    [InlineData("womens-silk-blouse", "SH")]
    [InlineData("kids-rocket-tee", "SH")]
    [InlineData("kids-hoodie", "SH")]
    [InlineData("womens-knit-dress", "SH")]
    [InlineData("wizard-robe", "SH")]
    [InlineData("mens-shirt", "YA")]
    public void FrontArmholeIsScoopedAndTheNotchesMatchTheSleeve(string sample, string backFrom)
    {
        foreach (var (size, ev) in Sizes(sample))
        {
            var (front, back, sleeve) = (ev.Piece("front")!, ev.Piece("back")!, ev.Piece("sleeve")!);
            var frontIn = front.Edges[EdgeIndex(front, "SH")].Points.Min(q => q.X);
            var backIn = back.Edges[EdgeIndex(back, backFrom)].Points.Min(q => q.X);
            InRange(backIn - frontIn, 0.6, 2, $"{sample} {size}, front armhole deeper than the back one");

            Assert.Equal(["AP", "N1"], front.Source.Notches.Where(n => n is "AP" or "N1"));
            foreach (var (body, from, cap, name) in new[] { (front, "SH", "CT", "N1"), (back, backFrom, "L", "N2"), (back, backFrom, "L", "N3") })
            {
                Assert.Contains(name, body.Source.Notches);
                Assert.Contains(name, sleeve.Source.Notches);
                var onBody = FromUnderarm(body.Edges[EdgeIndex(body, from)].Points, body.Points[name], fromEnd: true);
                var onCap = FromUnderarm(sleeve.Edges[EdgeIndex(sleeve, cap)].Points, sleeve.Points[name], fromEnd: cap == "CT");
                InRange(onCap - onBody, -0.4, 0.4, $"{sample} {size}, notch {name}");
            }
        }
    }

    private static double FromUnderarm(List<Vec2> curve, Vec2 notch, bool fromEnd)
    {
        var points = fromEnd ? Enumerable.Reverse(curve).ToList() : curve;
        var (best, nearest, length) = (0.0, double.MaxValue, 0.0);
        for (var i = 1; i < points.Count; i++)
        {
            var (a, side) = (points[i - 1], points[i] - points[i - 1]);
            var t = Math.Clamp(Vec2.Dot(notch - a, side) / Vec2.Dot(side, side), 0, 1);
            var away = Vec2.Distance(notch, a + side * t);
            var step = Vec2.Distance(points[i - 1], points[i]);
            if (away < nearest) (nearest, best) = (away, length + step * t);
            length += step;
        }
        Assert.True(nearest < 0.1, $"the notch is {nearest:0.00} cm off the curve");
        return best;
    }

    [Fact]
    public void WovenDressAndSkirtsHaveHipEase()
    {
        foreach (var (size, ev) in Sizes("womens-shift-dress"))
        {
            var (front, back) = (ev.Piece("front")!, ev.Piece("back")!);
            // the hip point is 20 cm below the waist (the front side is longer by the bust dart)
            Assert.Equal(ev.Values["długośćPleców"] + 20, back.Points["HP"].Y, 3);
            InRange(2 * (front.Points["HP"].X + back.Points["HP"].X) - ev.Values["biodra"], 5, 8, $"dress {size}, hip ease");
        }
        foreach (var (size, ev) in Sizes("womens-a-line-skirt"))
        {
            InRange(2 * (ev.Piece("front")!.Points["H"].X + ev.Piece("back")!.Points["H"].X) - ev.Values["biodra"], 4, 6, $"skirt {size}, hip ease");
            InRange(Angle(ev.Piece("front")!, "HM") + Angle(ev.Piece("back")!, "HM"), 170, 190, $"skirt {size}, hem at the side seam");
        }
    }

    [Fact]
    public void JeansWaistbandFitsTheWaist()
    {
        foreach (var (size, ev) in Sizes("mens-jeans"))
            InRange(Len(ev, "waistband", "A") - 4 - ev.Values["talia"], 1, 3, $"jeans {size}, waist ease");
    }

    [Fact]
    public void KangarooPocketTakesAHand()
    {
        foreach (var (size, ev) in Sizes("mens-hoodie"))
        {
            InRange(Len(ev, "pocket", "F"), 15, 20, $"hoodie {size}, pocket opening");
            InRange(Len(ev, "pocket", "D"), 28, 42, $"hoodie {size}, pocket width");
        }
    }

    [Fact]
    public void EdgesSewnTogetherHaveTheSameAllowance()
    {
        foreach (var info in SampleLibrary.List())
        {
            var p = SampleLibrary.Load(info.Id);
            var ev = ProjectEvaluator.Evaluate(p);
            foreach (var seam in p.Seams)
            {
                var allowances = seam.AllEdges().Select(e => ev.Piece(e.Piece)!.Edges[e.Edge].SeamAllowance).Distinct().ToList();
                Assert.True(allowances.Count == 1, $"{info.Id}, {seam.Name}: {string.Join(" / ", allowances)} cm");
            }
        }
    }

    [Fact]
    public void LibraryBlocksFollowTheSameRules()
    {
        var p = ProjectTemplates.Blank(polish: false);
        var names = new[] { "bodice-front", "bodice-back", "sleeve", "trouser-front", "trouser-back", "skirt", "skirt-back" };
        var ids = names.ToDictionary(n => n, n => BlockLibrary.Insert(p, n).Id);
        var ev = ProjectEvaluator.Evaluate(p);
        EvaluatedPiece Get(string block) => ev.Piece(ids[block])!;
        CheckBodice(Get("bodice-front"), Get("bodice-back"), Get("bodice-back"), "bodice blocks");
        CheckTrousers(ev, Get("trouser-front"), Get("trouser-back"), "trouser blocks");
        InRange(2 * (Get("skirt").Points["H"].X + Get("skirt-back").Points["H"].X) - ev.Values["hip"], 4, 6, "skirt blocks, hip ease");
        Assert.Contains("N1", Get("sleeve").Source.Notches);
        Assert.Contains("N3", Get("sleeve").Source.Notches);
        foreach (var (cap, body) in new[] { ("CT", "bodice-front"), ("L", "bodice-back") })
            InRange(Len(ev, ids["sleeve"], cap) - Len(ev, ids[body], "SH"), -0.4, 0.4, $"sleeve block, {cap} half of the cap against the armhole");
        // alone in a project a sleeve block is symmetric and has no notches to match
        var alone = ProjectTemplates.Blank(polish: true);
        Assert.Equal(["CT"], BlockLibrary.Insert(alone, "sleeve").Notches);
        Assert.Empty(ProjectEvaluator.Evaluate(alone).AllErrors);
    }
}

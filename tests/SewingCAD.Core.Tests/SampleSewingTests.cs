using System.Globalization;
using System.Text.RegularExpressions;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>That the instructions and the pieces of the samples can be sewn the way they are written.</summary>
public sealed partial class SampleSewingTests
{
    [GeneratedRegex(@"(\d+(?:,\d+)?) \+ (\d+(?:,\d+)?) cm")]
    private static partial Regex DoubleFold();

    private static double Number(string text) => double.Parse(text.Replace(',', '.'), CultureInfo.InvariantCulture);

    private static double Value(Project p, Piece piece, string formula) => ProjectEvaluator.EvaluateFormula(p, formula, piece);

    [Fact]
    public void EveryDoubleFoldHasItsAllowanceOnAPieceOfTheStep()
    {
        var wrong = new List<string>();
        foreach (var info in SampleLibrary.List())
        {
            var p = SampleLibrary.Load(info.Id);
            foreach (var step in p.Instructions)
            {
                var allowances = step.Pieces.Select(id => p.FindPiece(id)!)
                    .SelectMany(piece => piece.Outline.Select(e => Value(p, piece, e.SeamAllowance ?? piece.SeamAllowance))).ToList();
                foreach (Match m in DoubleFold().Matches(step.Body))
                {
                    var sum = Number(m.Groups[1].Value) + Number(m.Groups[2].Value);
                    if (!allowances.Any(a => Math.Abs(a - sum) < 0.01)) wrong.Add($"{info.Id} {step.Title}: {m.Value}");
                }
            }
        }
        Assert.Empty(wrong);
    }

    [Fact]
    public void ShirtButtonsSitInTheMiddleOfThePlacket()
    {
        var p = SampleLibrary.Load("mens-shirt");
        var front = p.FindPiece("front")!;
        var evaluated = ProjectEvaluator.Evaluate(p).Piece("front")!;
        var edge = evaluated.Points.Values.Min(q => q.X);
        var allowance = Value(p, front, front.Outline.Single(e => e.SeamAllowance == "4.5").SeamAllowance!);
        // 1 cm is turned in first, the rest is the band
        var middle = edge + (allowance - 1) / 2;
        var buttons = p.Accessories.Single(a => a.PieceId == front.Id && a.Type == AccessoryTypes.Button);
        Assert.Equal(Value(p, front, buttons.X), middle, 0.01);
    }

    [Theory]
    [InlineData("mens-hoodie")]
    [InlineData("mens-bomber")]
    public void RibCuffsFitTheWristInEverySize(string id)
    {
        var p = SampleLibrary.Load(id);
        foreach (var size in p.Profiles)
        {
            var sized = PatternCheck.EvaluateSize(p, size);
            var points = sized.Piece("cuff")!.Points;
            var length = points["B"].X - points["A"].X;
            var wrist = size.Values[p.Measurements.Single(m => m.Name == "nadgarstek").Name];
            Assert.InRange(length, wrist - 1, wrist);
        }
    }

    [Theory]
    [InlineData("mens-tshirt", "band")]
    [InlineData("mens-hoodie", "band")]
    [InlineData("mens-hoodie", "cuff")]
    [InlineData("mens-bomber", "band")]
    [InlineData("mens-bomber", "collar")]
    [InlineData("mens-polo", "collar")]
    [InlineData("mens-flannel-overshirt", "collar")]
    [InlineData("mens-shirt", "stand")]
    [InlineData("mens-shirt", "collar")]
    [InlineData("mens-linen-kurta", "collar")]
    [InlineData("mens-chinos", "waistband")]
    [InlineData("mens-jeans", "waistband")]
    [InlineData("mens-joggers", "waistband")]
    [InlineData("womens-a-line-skirt", "waistband")]
    [InlineData("womens-half-circle-skirt", "waistband")]
    [InlineData("womens-leggings", "waistband")]
    [InlineData("womens-knit-dress", "band")]
    [InlineData("kids-rocket-tee", "band")]
    [InlineData("kids-hoodie", "band")]
    public void BandsAndCollarsHaveNotchesOnTheirSewnEdge(string id, string piece)
    {
        var p = SampleLibrary.Load(id);
        foreach (var ev in p.Profiles.Select(s => PatternCheck.EvaluateSize(p, s)))
        {
            var band = ev.Piece(piece)!;
            Assert.NotEmpty(band.Source.Notches);
            foreach (var at in band.Source.Notches.Select(n => band.Points[n]))
                Assert.True(band.SeamLine.Zip(band.SeamLine.Skip(1).Append(band.SeamLine[0])).Min(e => Away(e.First, e.Second, at)) < 0.1, $"{id}, {piece}: a notch is off the outline");
        }

        static double Away(Geometry.Vec2 a, Geometry.Vec2 b, Geometry.Vec2 q)
        {
            var d = b - a;
            var t = Geometry.Vec2.Dot(d, d) is var l && l < 1e-12 ? 0 : Math.Clamp(Geometry.Vec2.Dot(q - a, d) / l, 0, 1);
            return Geometry.Vec2.Distance(q, a + d * t);
        }
    }

    [Fact]
    public void ShirtCollarIsPointedAndFitsItsCurvedStand()
    {
        var p = SampleLibrary.Load("mens-shirt");
        foreach (var ev in p.Profiles.Select(s => PatternCheck.EvaluateSize(p, s)))
        {
            var (stand, collar) = (ev.Piece("stand")!, ev.Piece("collar")!);
            double Length(EvaluatedPiece piece, string from) => piece.Edges.Single(e => e.Source.From == from).Length;
            Assert.Equal(Length(stand, "T1") + Length(stand, "TM"), Length(collar, "K2") + Length(collar, "KM"), 0.1);
            Assert.Equal(Length(ev.Piece("front")!, "CN") + Length(ev.Piece("yoke")!, "CN") + 1.75, Length(stand, "BM"), 0.1);
            Assert.True(stand.Points["BL"].Y < stand.Points["BM"].Y - 1, "the ends of the stand rise");
            Assert.True(Length(collar, "K1") > collar.Points["KM"].Y - collar.Points["PM"].Y + 1.5, "the points are longer than the middle");
        }
    }

    [Fact]
    public void ChildrensHoodHasNoCord() =>
        Assert.DoesNotContain(SampleLibrary.Load("kids-hoodie").Accessories, a => a.Type is AccessoryTypes.Drawstring or AccessoryTypes.Ribbon);

    [Fact]
    public void ChinosHaveBagsAndButtonsForTheBackPockets()
    {
        var p = SampleLibrary.Load("mens-chinos");
        Assert.NotNull(p.FindPiece("backPocketBag"));
        Assert.Equal(3, p.Accessories.Where(a => a.Type == AccessoryTypes.Button).Sum(a => a.Count));
    }
}

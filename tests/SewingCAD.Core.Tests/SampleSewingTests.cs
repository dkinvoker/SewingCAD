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

    [Fact]
    public void ChinosHaveBagsAndButtonsForTheBackPockets()
    {
        var p = SampleLibrary.Load("mens-chinos");
        Assert.NotNull(p.FindPiece("backPocketBag"));
        Assert.Equal(3, p.Accessories.Where(a => a.Type == AccessoryTypes.Button).Sum(a => a.Count));
    }
}

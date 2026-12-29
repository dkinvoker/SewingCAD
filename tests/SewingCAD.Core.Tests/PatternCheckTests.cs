using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.Core.Tests;

public class PatternCheckTests
{
    private static Project TwoRects(string widthB = "20")
    {
        var p = new Project();
        p.Materials.Add(new Material { Id = "m" });
        foreach (var (id, w) in new[] { ("a", "40"), ("b", widthB), ("c", "20") })
            Blocks.Rect(p, id, id.ToUpperInvariant(), "m", w, "30");
        return p;
    }

    [Fact]
    public void EverySampleFitsInEverySize()
    {
        foreach (var info in SampleLibrary.List())
        {
            var issues = PatternCheck.Run(SampleLibrary.Load(info.Id));
            Assert.True(issues.Count == 0, info.Id + ": " + string.Join("; ", issues.Select(i => $"{i.Message} [{string.Join(",", i.Sizes)}]")));
        }
    }

    [Fact]
    public void SeamOfSeveralEdgesAddsThemUp()
    {
        var p = TwoRects();
        var s = ProjectEditor.AddSeam(p, "a", 0, "b", 0);
        Assert.Equal(20, SeamCheck.Measure(ProjectEvaluator.Evaluate(p), s).Excess, 3);
        ProjectEditor.AddSeamEdge(p, s.Id, false, "c", 0);
        var m = SeamCheck.Measure(ProjectEvaluator.Evaluate(p), s);
        Assert.True(m.Ok);
        Assert.Equal(40, m.B, 3);
        Assert.Throws<EditException>(() => ProjectEditor.AddSeamEdge(p, s.Id, true, "c", 0));
    }

    [Fact]
    public void FoldedHalvesCountTwiceAgainstAWholeBand()
    {
        var p = TwoRects();
        p.FindPiece("b")!.CutOnFold = true;
        var s = ProjectEditor.AddSeam(p, "a", 0, "b", 0);
        var m = SeamCheck.Measure(ProjectEvaluator.Evaluate(p), s);
        Assert.True(m.Ok);
        Assert.True(m.Whole);
    }

    [Theory]
    [InlineData("4", 44)]
    [InlineData("-50%", 80)]
    public void IntendedDifferenceIsAccepted(string ease, double other)
    {
        // a (40) is shorter or longer than b on purpose
        var p = TwoRects(ease == "4" ? "36" : other.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var s = ProjectEditor.AddSeam(p, "a", 0, "b", 0);
        Assert.False(SeamCheck.Measure(ProjectEvaluator.Evaluate(p), s).Ok);
        ProjectEditor.SetSeamEase(p, s.Id, ease);
        Assert.True(SeamCheck.Measure(ProjectEvaluator.Evaluate(p), s).Ok);
    }

    [Fact]
    public void DartsAreTakenOffTheSeam()
    {
        var p = TwoRects("43");
        ProjectEditor.SetPoint(p, "b", "D1", "10", "0");
        ProjectEditor.SetPoint(p, "b", "D2", "11.5", "12");
        ProjectEditor.SetPoint(p, "b", "D3", "13", "0");
        ProjectEditor.AddSegment(p, "b", "D1", "D2", isInternal: true);
        ProjectEditor.AddSegment(p, "b", "D2", "D3", isInternal: true);
        var s = ProjectEditor.AddSeam(p, "a", 0, "b", 0);
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Equal(3, Assert.Single(Darts.Find(ev.Piece("b")!)).Width, 3);
        Assert.True(SeamCheck.Measure(ev, s).Ok);
    }

    [Fact]
    public void ProblemIsReportedOnlyForTheSizesThatHaveIt()
    {
        var p = TwoRects();
        ProjectEditor.SetMeasurement(p, "w", 40);
        ProjectEditor.SetPoint(p, "b", "B", "w", "0");
        ProjectEditor.SetProfile(p, "S", new Dictionary<string, double> { ["w"] = 40 });
        ProjectEditor.SetProfile(p, "XL", new Dictionary<string, double> { ["w"] = 48 });
        ProjectEditor.AddSeam(p, "a", 0, "b", 0);
        var issue = Assert.Single(PatternCheck.Run(p));
        Assert.Equal(IssueKind.SeamLength, issue.Kind);
        Assert.Equal(["XL"], issue.Sizes);
    }

    [Fact]
    public void ReportsSizesThatLackAMeasurement()
    {
        var p = TwoRects();
        ProjectEditor.SetMeasurement(p, "w", 20);
        ProjectEditor.SetMeasurement(p, "h", 20);
        ProjectEditor.SetVariable(p, "half", "h/2");
        ProjectEditor.SetPoint(p, "b", "B", "w + half", "0");
        ProjectEditor.SetProfile(p, "S", new Dictionary<string, double> { ["w"] = 18 });
        Assert.Contains(PatternCheck.Run(p), i => i.Kind == IssueKind.SizeMeasurements && i.Message.EndsWith(": h"));
    }

    [Fact]
    public void ReportsCrossedOutline()
    {
        var p = TwoRects();
        ProjectEditor.SetOutlineFromPoints(p, "a", ["A", "C", "B", "D"]);
        Assert.Contains(PatternCheck.Run(p), i => i is { Kind: IssueKind.Outline, PieceId: "a" });
    }

    [Fact]
    public void EdgeLengthCanBeUsedInFormulas()
    {
        var p = TwoRects();
        ProjectEditor.SetPoint(p, "b", "B", "a.A.len/2", "0");
        Assert.Equal(20, ProjectEvaluator.Evaluate(p).Piece("b")!.Edges[0].Length, 6);
        ProjectEditor.RenamePoint(p, "a", "A", "Start");
        Assert.Equal("a.Start.len/2", p.FindPiece("b")!.FindPoint("B")!.X);
        // an edge cannot depend on its own length
        ProjectEditor.SetPoint(p, "a", "B", "Start.len + 1", "0");
        Assert.NotEmpty(ProjectEvaluator.Evaluate(p).AllErrors);
    }

    [Fact]
    public void SplittingAnEdgeKeepsSeamsAndDrawings()
    {
        var p = TwoRects("40");
        var top = ProjectEditor.AddSeam(p, "a", 0, "b", 0);
        var bottom = ProjectEditor.AddSeam(p, "a", 2, "b", 2);
        var step = ProjectEditor.AddInstruction(p, "s", "", ["a", "b"], [top.Id]);
        step.Figures.Add(FigureFactory.ForSeam(p, bottom));
        ProjectEditor.SplitEdge(p, "a", 0);
        Assert.Equal([("a", 0), ("a", 1)], top.SideA());
        Assert.Equal([("a", 3)], bottom.SideA());
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.True(SeamCheck.Measure(ev, top).Ok);
        Assert.True(SeamCheck.Measure(ev, bottom).Ok);
        Assert.DoesNotContain(step.Figures[0].Pieces, f => f.PieceId == "a" && f.AlignTo != null && f.Edge == 2);
    }

    [Fact]
    public void SplittingACentreSeamMakesTwoCentreSeams()
    {
        var p = TwoRects();
        p.FindPiece("a")!.MirroredPair = true;
        ProjectEditor.AddSeam(p, "a", 3, "a", 3, name: "centre");
        ProjectEditor.SplitEdge(p, "a", 3);
        Assert.Equal(2, p.Seams.Count);
        Assert.All(p.Seams, s => Assert.True(s.IsSelfSeam()));
        Assert.Equal([3, 4], p.Seams.Select(s => s.EdgeA).Order());
    }

    [Fact]
    public void RemovingAPieceKeepsTheRestOfALongSeam()
    {
        var p = TwoRects();
        var s = ProjectEditor.AddSeam(p, "a", 0, "b", 0);
        ProjectEditor.AddSeamEdge(p, s.Id, false, "c", 0);
        ProjectEditor.RemovePiece(p, "b");
        Assert.Equal([("c", 0)], Assert.Single(p.Seams).SideB());
        ProjectEditor.RemovePiece(p, "c");
        Assert.Empty(p.Seams);
    }

    private static List<PatternIssue> Formulas(Project p) => PatternCheck.Run(p).Where(i => i.Kind == IssueKind.Formula).ToList();

    [Fact]
    public void OneBrokenVariableIsOneIssue()
    {
        var p = ProjectTemplates.Blank(polish: false);
        foreach (var block in BlockLibrary.All) BlockLibrary.Insert(p, block.Id);
        Assert.Empty(ProjectEvaluator.Evaluate(p).AllErrors);
        ProjectEditor.SetVariable(p, p.Variables[0].Name, "nothing + 1");
        var issue = Assert.Single(Formulas(p));
        Assert.Contains(p.Variables[0].Name, issue.Message);
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Equal(FormulaKey.Variable(p.Variables[0].Name), Assert.Single(ev.AllErrors).Key);
        // the pieces using it are known to be broken all the same
        Assert.Contains(ev.Pieces, x => x is { IsValid: false, Errors.Count: 0, DerivedErrors.Count: > 0 });
        // (the loose blocks of this project have no seams, which is a finding of its own)
        Assert.All(PatternCheck.Run(p).Where(i => i.Kind != IssueKind.Unsewn), i => Assert.Equal(IssueKind.Formula, i.Kind));
    }

    [Fact]
    public void MissingNameUsedInManyPlacesIsOneIssue()
    {
        var p = TwoRects();
        foreach (var id in new[] { "a", "b", "c" }) ProjectEditor.SetPoint(p, id, "B", "gone/2", "0");
        var issue = Assert.Single(Formulas(p));
        Assert.Contains("used in 3 places: A.B.x, B.B.x, C.B.x", issue.Message);
    }

    [Fact]
    public void EveryIndependentMistakeAndCircleIsReportedOnce()
    {
        var p = TwoRects();
        ProjectEditor.SetVariable(p, "u", "v + 1");
        ProjectEditor.SetVariable(p, "v", "w + 1");
        ProjectEditor.SetVariable(p, "w", "v + 1");
        ProjectEditor.SetPoint(p, "a", "B", "1/0", "sqrt(0 - 1)");
        Assert.Equal(["Division by zero", "sqrt of negative number"], Formulas(p).Where(i => i.PieceId == "a").Select(i => i.Message.Split(": ")[1]).Order());
        Assert.StartsWith("Variable v: Circular", Assert.Single(Formulas(p), i => i.PieceId == null).Message);
        // through the length of an edge, which is not a formula itself
        p = TwoRects();
        ProjectEditor.SetPoint(p, "a", "B", "A.len + 1", "0");
        Assert.Contains("A.B.x", Assert.Single(Formulas(p)).Message);
        ProjectEditor.SetVariable(p, "first", "a.A.len");
        Assert.NotEmpty(Formulas(p));
    }

    [Fact]
    public void ImplausibleMeasurementsAreFlagged()
    {
        var p = TwoRects();
        ProjectEditor.SetMeasurement(p, "talia", 86);
        Assert.DoesNotContain(PatternCheck.Run(p), i => i.Kind is IssueKind.MeasurementRange or IssueKind.MeasurementValue);
        ProjectEditor.SetMeasurement(p, "talia", 860);
        ProjectEditor.SetProfile(p, "S", new Dictionary<string, double> { ["talia"] = 70 });
        var issue = Assert.Single(PatternCheck.Run(p), i => i.Kind == IssueKind.MeasurementRange);
        Assert.False(issue.IsError);
        Assert.Equal(["Default"], issue.Sizes);
        // a file can still contain anything
        p.Measurements[0].Value = 0;
        Assert.True(Assert.Single(PatternCheck.Run(p), i => i.Kind == IssueKind.MeasurementValue).IsError);
        // a bag may well have a "waist" of 20 cm
        p.Kind = ProjectKinds.Object;
        p.Measurements[0].Value = 20;
        Assert.DoesNotContain(PatternCheck.Run(p), i => i.Kind is IssueKind.MeasurementRange or IssueKind.MeasurementValue);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ImpossibleMeasurementsAreRefused(double value)
    {
        var p = ProjectTemplates.Blank(polish: false);
        Assert.Throws<EditException>(() => ProjectEditor.SetMeasurement(p, "chest", value));
        Assert.Throws<EditException>(() => ProjectEditor.SetProfile(p, "S", new Dictionary<string, double> { ["chest"] = value }));
        Assert.Empty(p.Profiles);
    }

    [Fact]
    public void SleeveBlockFitsTheBodiceBlocks()
    {
        var p = ProjectTemplates.Blank(polish: true);
        var front = BlockLibrary.Insert(p, "bodice-front");
        BlockLibrary.Insert(p, "bodice-back");
        var sleeve = BlockLibrary.Insert(p, "sleeve");
        var s = ProjectEditor.AddSeam(p, sleeve.Id, 1, front.Id, 2);
        Assert.True(SeamCheck.Measure(ProjectEvaluator.Evaluate(p), s).Ok);
    }
}

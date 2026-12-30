using SewingCAD.Core.Geometry;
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

    [Theory]
    [InlineData("asin(2)")]
    [InlineData("round(1; 40)")]
    public void AnAllowanceThatIsNoNumberIsReportedAndTheFileStillOpens(string allowance)
    {
        var p = new Project();
        p.Materials.Add(new Material { Id = "m" });
        Blocks.Rect(p, "a", "A", "m", "30", "12");
        p.Pieces[0].Outline[0].SeamAllowance = allowance;
        p.Pieces[0].SeamAllowance = allowance;
        p = IO.ProjectSerializer.Deserialize(IO.ProjectSerializer.Serialize(p));
        var piece = Assert.Single(ProjectEvaluator.Evaluate(p).Pieces);
        Assert.Equal(2, piece.Errors.Count);
        Assert.All(piece.CutLine, q => Assert.True(double.IsFinite(q.X) && double.IsFinite(q.Y)));
    }

    [Fact]
    public void AnUnsewnWaistbandIsReported()
    {
        var p = IO.SampleLibrary.Load("mens-chinos");
        var band = p.Pieces.First(x => x.Placement.Region == "waistband").Id;
        Assert.DoesNotContain(PatternCheck.Run(p), i => i.Kind == IssueKind.Unsewn);
        p.Seams.RemoveAll(s => s.AllEdges().Any(e => e.Piece == band));
        Assert.Contains(PatternCheck.Run(p), i => i.Kind == IssueKind.Unsewn && i.PieceId == band);
    }

    /// <summary>A circle skirt or a facing cut open: the hole stays a hole, however narrow the slit.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(3, false)]
    public void ARingWithASlitKeepsItsHole(double slit, bool overlaps)
    {
        const double inner = 12, outer = 40, allowance = 1;
        var p = new Project();
        p.Materials.Add(new Material { Id = "m" });
        var ring = new Piece { Id = "ring", Name = "Ring", MaterialId = "m", SeamAllowance = "1" };
        p.Pieces.Add(ring);
        // two circles of 72 points, open at the top
        string At(double r, int i, double from, double to) => FormattableString.Invariant($"{r * Math.Sin(from + (to - from) * i / 71)}|{-r * Math.Cos(from + (to - from) * i / 71)}");
        foreach (var (name, r, back) in new[] { ("O", outer, false), ("I", inner, true) })
            for (var i = 0; i < 72; i++)
            {
                var half = Math.Asin(slit / 2 / r);
                var at = (back ? At(r, i, 2 * Math.PI - half, half) : At(r, i, half, 2 * Math.PI - half)).Split('|');
                ring.Points.Add(new PatternPoint { Name = name + i, X = decimal.Parse(at[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture), Y = decimal.Parse(at[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) });
            }
        ProjectEditor.SetOutlineFromPoints(p, "ring", ring.Points.Select(x => x.Name).ToList());

        var piece = Assert.Single(ProjectEvaluator.Evaluate(p).Pieces);
        // cut line: both circles moved by the allowance, only a slit that is wide enough stays open
        var expected = Math.PI * ((outer + allowance) * (outer + allowance) - (inner - allowance) * (inner - allowance)) - (slit > 2 ? (slit - 2) * (outer - inner + 2) : 0);
        Assert.InRange(piece.CutArea, expected * 0.99, expected * 1.01);
        Assert.False(Polygon.Contains(piece.CutLine, new Vec2(0.01, 0.02)));
        Assert.False(Polygon.Contains(piece.CutLine, new Vec2(5, 8)));
        Assert.True(Polygon.Contains(piece.CutLine, new Vec2(5, 20)));
        Assert.True(Polygon.Contains(piece.SeamLine, Export.PatternRenderer.LabelPoint(piece)));
        Assert.Equal(overlaps, PatternCheck.Run(p).Any(i => i.Kind == IssueKind.Allowance));
        Assert.DoesNotContain(PatternCheck.Run(p), i => i.IsError);
    }

    /// <summary>A slash that ends inside the piece has no allowance: it is cut along its line, and the check says so.</summary>
    [Fact]
    public void ASlitWithoutAHoleStaysOnTheCutLine()
    {
        var p = new Project();
        ProjectEditor.AddMaterial(p, "Cotton", FabricTypes.Cotton, "#224466", 140, "m");
        ProjectEditor.AddPiece(p, "Front", "m", "f").SeamAllowance = "1";
        foreach (var (name, x, y) in new[] { ("A", "0", "0"), ("S1", "19.9", "0"), ("S", "20", "15"), ("S2", "20.1", "0"), ("B", "40", "0"), ("C", "40", "50"), ("D", "0", "50") }) ProjectEditor.SetPoint(p, "f", name, x, y);
        ProjectEditor.SetOutlineFromPoints(p, "f", ["A", "S1", "S", "S2", "B", "C", "D"]);
        var piece = Assert.Single(ProjectEvaluator.Evaluate(p).Pieces);
        Assert.Contains(piece.CutLine, q => Vec2.Distance(q, new Vec2(20, 15)) < 0.3);
        Assert.Equal(42 * 52, piece.CutArea, 10.0);
        Assert.Contains(PatternCheck.Run(p), i => i.Kind == IssueKind.Allowance && i.PieceId == "f");
    }

    [Fact]
    public void ACrotchSewnFromFrontToBackIsAnError()
    {
        var p = IO.SampleLibrary.Load("mens-pajama-pants");
        p.Seams.RemoveAll(s => s.PieceA == s.PieceB);
        ProjectEditor.AddSeam(p, "front", 7, "back", 7);
        var issue = Assert.Single(PatternCheck.Run(p), i => i.Kind == IssueKind.Crotch);
        Assert.True(issue.IsError);
        // the usual way: each edge to its mirror image, even when it was entered as one seam of two edges
        p.Seams.RemoveAt(p.Seams.Count - 1);
        var seam = ProjectEditor.AddSeam(p, "front", 7, "back", 7);
        seam.SetEdges([("front", 7), ("back", 7)], [("back", 7), ("front", 7)]);
        Assert.Equal(2, ProjectEditor.SplitMirrorSeam(p, seam).Count);
        Assert.DoesNotContain(PatternCheck.Run(p), i => i.Kind == IssueKind.Crotch);
        Assert.Equal([("front", 7), ("back", 7)], p.Seams.TakeLast(2).Select(s => (s.PieceA, s.EdgeA)));
        Assert.All(p.Seams.TakeLast(2), s => Assert.True(s.IsSelfSeam()));
    }

    /// <summary>A seam that was forgotten between the main parts is named, though both pieces are sewn somewhere else.</summary>
    [Theory]
    [InlineData("mens-pajama-pants", "front", "krok", "krawędź 8, 9|krawędzie 8, 9")]
    [InlineData("mens-tshirt", "back", "ramię", "")]
    [InlineData("mens-tshirt", "front", "bok", "")]
    [InlineData("mens-tshirt", "front", "pachy", "")]
    [InlineData("mens-shirt", "yoke", "pachy", "")]
    [InlineData("womens-half-circle-skirt", "back", "bok", "")]
    public void AForgottenSeamOfTheBodyIsReported(string sample, string piece, string word, string edges)
    {
        using var _ = Localization.CoreText.Use("pl");
        var p = IO.SampleLibrary.Load(sample);
        Assert.DoesNotContain(PatternCheck.Run(p), i => i.Kind == IssueKind.Unsewn);
        var reported = new List<string>();
        foreach (var seam in p.Seams.Where(s => s.AllEdges().Any(e => e.Piece == piece)).ToList())
        {
            var at = p.Seams.IndexOf(seam);
            p.Seams.RemoveAt(at);
            reported.AddRange(PatternCheck.Run(p).Where(i => i.Kind == IssueKind.Unsewn && i.PieceId == piece && !i.IsError).Select(i => i.Message));
            p.Seams.Insert(at, seam);
        }
        var message = Assert.Single(reported, m => m.Contains(word));
        if (edges.Length > 0) Assert.Contains(edges.Split('|'), message.Contains);
    }

    [Fact]
    public void AVentAndAnOpenCentreFrontAreNoMistake()
    {
        var p = ProjectTemplates.Blank(false, "women");
        var front = BlockLibrary.Insert(p, "skirt");
        var back = BlockLibrary.Insert(p, "skirt-back");
        ProjectEditor.AddSeam(p, front.Id, 1, back.Id, 1);
        List<string> Free() => PatternCheck.Run(p).Where(i => i.Kind == IssueKind.Unsewn).Select(i => i.Message).ToList();
        // the side below the hips was forgotten on both
        Assert.Equal(["Skirt front: the side (edge 3) is not sewn", "Skirt back: the side (edge 3) is not sewn"], Free());
        front.Outline[2].Label = back.Outline[2].Label = "side vent";
        Assert.Empty(Free());

        // a back cut in two halves needs its centre seam, or a zip all the way down; a front may stay open
        foreach (var x in p.Pieces)
        {
            foreach (var s in x.Outline) s.IsFold = false;
            (x.CutOnFold, x.MirroredPair, x.CutCount) = (false, true, 2);
        }
        Assert.Contains("Skirt back: the centre back", Assert.Single(Free()));
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, back.Id, "0", "W0.y", "0", "C0.y");
        Assert.Empty(Free());
    }

    [Fact]
    public void ANotionThatHasToEndSomewhereIsReportedWithoutItsEnd()
    {
        var p = new Project();
        p.Materials.Add(new Material { Id = "m" });
        Blocks.Rect(p, "a", "A", "m", "30", "12");
        foreach (var type in AccessoryTypes.All) ProjectEditor.AddAccessory(p, type, "a", "1", "1");
        List<PatternIssue> Endless() => PatternCheck.Run(p).Where(i => i.Kind == IssueKind.Notion).ToList();
        Assert.Equal(["zipper", "ribbon", "fringe", "drawstring", "lace", "elastic"], Endless().Select(i => i.Message.Split(' ')[0]));
        Assert.All(Endless(), i => Assert.Equal("a", i.PieceId));
        foreach (var a in p.Accessories) (a.X2, a.Y2) = ("20", "1");
        Assert.Empty(Endless());
    }
}

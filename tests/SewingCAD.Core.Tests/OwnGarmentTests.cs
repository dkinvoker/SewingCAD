using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>Drafting an own garment: what a drawn piece is, its grain, its links to the body, its back and walking its seams.</summary>
public class OwnGarmentTests
{
    /// <summary>Half of a loose top as the pen leaves it: numbers only, the centre at x = 0.</summary>
    private static Piece Top(Project p, double dx = 0, double dy = 0, double mirror = 1, string name = "Przód")
    {
        var piece = ProjectEditor.AddPiece(p, name);
        (string, double, double)[] points = [("A", 0, 8), ("B", 7, 0), ("C", 19, 4), ("D", 25, 23), ("E", 26, 60), ("F", 0, 60)];
        foreach (var (n, x, y) in points) ProjectEditor.SetPoint(p, piece.Id, n, Expression.FormatNumber(mirror * x + dx), Expression.FormatNumber(y + dy));
        ProjectEditor.SetPoint(p, piece.Id, "h1", Expression.FormatNumber(mirror * 5 + dx), Expression.FormatNumber(8 + dy), construction: true);
        ProjectEditor.SetPoint(p, piece.Id, "h2", Expression.FormatNumber(mirror * 7 + dx), Expression.FormatNumber(5 + dy), construction: true);
        ProjectEditor.SetPoint(p, piece.Id, "h3", Expression.FormatNumber(mirror * 17 + dx), Expression.FormatNumber(14 + dy), construction: true);
        ProjectEditor.SetPoint(p, piece.Id, "h4", Expression.FormatNumber(mirror * 18 + dx), Expression.FormatNumber(23 + dy), construction: true);
        ProjectEditor.SetOutlineFromPoints(p, piece.Id, ["A", "B", "C", "D", "E", "F"]);
        (piece.Outline[0].Kind, piece.Outline[0].Control1, piece.Outline[0].Control2) = (SegmentKind.Cubic, "h1", "h2");
        (piece.Outline[2].Kind, piece.Outline[2].Control1, piece.Outline[2].Control2) = (SegmentKind.Cubic, "h3", "h4");
        return piece;
    }

    private static Project Empty() => ProjectTemplates.Blank(polish: true);

    private static void Bigger(Project p) => ProjectEditor.SetProfile(p, "Duży", new Dictionary<string, double> { ["klatka"] = 116, ["ramię"] = 16.5, ["szyja"] = 42, ["długośćPleców"] = 46, ["biodra"] = 120, ["talia"] = 100 }, activate: true);

    private static List<Vec2> World(Project p, Piece piece) =>
        ProjectEvaluator.Evaluate(p).Piece(piece.Id)!.SeamLine.Select(q => q + new Vec2(piece.LayoutX, piece.LayoutY)).ToList();

    private static void Same(List<Vec2> a, List<Vec2> b)
    {
        Assert.Equal(a.Count, b.Count);
        for (var i = 0; i < a.Count; i++) Assert.True(Vec2.Distance(a[i], b[i]) < 0.01, $"{a[i]} became {b[i]}");
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(40, -12.5, 1)]
    [InlineData(33, 5, -1)]
    public void ADrawnTopIsTiedToTheBodyAndKeepsItsShape(double dx, double dy, double mirror)
    {
        var p = Empty();
        var piece = Top(p, dx, dy, mirror);
        ProjectEditor.FinishOutline(p, piece.Id);
        Assert.True(piece.CutOnFold);
        Assert.Equal(2, piece.Grainline.Count);
        var before = World(p, piece);
        var links = ProjectEditor.LinkPiece(p, piece.Id);
        Same(before, World(p, piece));
        Assert.Equal(["neck", "shoulder", "width", "armhole", "length"], links.Select(l => l.Id));
        Assert.StartsWith("klatka/4", links[2].Formula);

        var chest = p.Measurements.First(m => m.Name == "klatka").Value;
        Bigger(p);
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Empty(ev.Errors);
        var made = ev.Piece(piece.Id)!;
        Assert.True(made.IsValid);
        Assert.Equal(25 + (116 - chest) / 4, mirror * made.Points["D"].X, 2);
        // the hem corner keeps its centimetre past the underarm, the handles their share
        Assert.Equal(1, mirror * (made.Points["E"].X - made.Points["D"].X), 2);
        Assert.True(mirror * made.Points["h4"].X > mirror * made.Points["C"].X - 2);
        // everything is a formula now or stands on the base line
        Assert.Empty(ProjectEditor.SuggestLinks(p, piece.Id));
    }

    [Theory]
    [InlineData("bodice-back")]
    [InlineData("shirt-front")]
    [InlineData("sleeve")]
    [InlineData("trouser-front")]
    [InlineData("trouser-back")]
    [InlineData("skirt")]
    [InlineData("skirt-back")]
    public void ABlockTurnedIntoNumbersGrowsAgain(string block)
    {
        var p = Empty();
        var piece = BlockLibrary.Insert(p, block);
        var at = ProjectEvaluator.EvaluatePoints(p, piece);
        foreach (var point in piece.Points) (point.X, point.Y) = (Expression.FormatNumber(at[point.Name].X), Expression.FormatNumber(at[point.Name].Y));
        var before = World(p, piece);
        var links = ProjectEditor.LinkPiece(p, piece.Id);
        Assert.Contains(links, l => l.Id == "width");
        Assert.Contains(links, l => l.Id == "length");
        Same(before, World(p, piece));
        var width = Rect.FromPoints(before).Width;
        ProjectEditor.SetProfile(p, "Duży", p.Measurements.ToDictionary(m => m.Name, m => m.Value * 1.12), activate: true);
        var made = ProjectEvaluator.Evaluate(p).Piece(piece.Id)!;
        Assert.True(made.IsValid, string.Join("; ", made.Errors));
        Assert.InRange(Rect.FromPoints(made.SeamLine).Width / width, 1.05, 1.15);
    }

    [Fact]
    public void OnlyTheChosenSizesAreTied()
    {
        var p = Empty();
        var piece = Top(p);
        ProjectEditor.FinishOutline(p, piece.Id);
        var before = World(p, piece);
        var made = Assert.Single(ProjectEditor.LinkPiece(p, piece.Id, new Dictionary<string, string> { ["width"] = "klatka/5", ["length"] = " " }));
        Same(before, World(p, piece));
        Assert.Matches(@"^klatka/5 [+-] ", made.Formula);
        Assert.Equal("60", piece.FindPoint("F")!.Y);
        Assert.Throws<EditException>(() => ProjectEditor.LinkPiece(p, piece.Id, new Dictionary<string, string> { ["length"] = "60" }));
        Assert.Throws<EditException>(() => ProjectEditor.LinkPiece(p, piece.Id, new Dictionary<string, string> { ["sleeve"] = "klatka" }));
    }

    [Fact]
    public void AnEdgeIsTiedAndTheRectangleStaysOne()
    {
        var p = Empty();
        var piece = ProjectEditor.AddPiece(p, "Pasek");
        foreach (var (n, x, y) in new[] { ("A", 3, 2), ("B", 80, 2), ("C", 80, 10), ("D", 3, 10) }) ProjectEditor.SetPoint(p, piece.Id, n, $"{x}", $"{y}");
        ProjectEditor.SetOutlineFromPoints(p, piece.Id, ["A", "B", "C", "D"]);
        ProjectEditor.FinishOutline(p, piece.Id);
        Assert.Equal("waistband", piece.Placement.Region);
        Assert.True(piece.Placement.Top > 15);
        var before = World(p, piece);
        var formula = ProjectEditor.LinkEdge(p, piece.Id, 0);
        Assert.StartsWith("talia", formula);
        Same(before, World(p, piece));
        Bigger(p);
        var made = ProjectEvaluator.Evaluate(p).Piece(piece.Id)!;
        Assert.Equal(made.Edges[0].Length, made.Edges[2].Length, 3);
        Assert.Equal(made.Points["B"].X, made.Points["C"].X, 3);
        Assert.True(made.Edges[0].Length > 78);
        Assert.Throws<EditException>(() => ProjectEditor.LinkEdge(p, piece.Id, 1, "7 + 1"));
    }

    [Theory]
    [InlineData("Przód", "front")]
    [InlineData("Tył", "back")]
    [InlineData("Kieszeń tylna", "pocket")]
    [InlineData("Rękaw lewy", "sleeve-left")]
    [InlineData("Element 1", null)]
    public void ANameSaysWhatThePieceIs(string name, string? region) => Assert.Equal(region, ProjectEditor.RegionOfName(name));

    [Fact]
    public void TheBlocksAreRecognisedByTheirShape()
    {
        var wrong = new List<string>();
        foreach (var block in BlockLibrary.All.Where(b => b.Id is not ("rectangle" or "circle") && !b.Id.StartsWith("circle-")))
        {
            var p = Empty();
            var piece = BlockLibrary.Insert(p, block.Id);
            var region = piece.Placement.Region;
            piece.Name = "X";
            // as the pen leaves it: nothing said yet
            piece.Placement.Region = "front";
            piece.Placement.Top = 0;
            piece.CutOnFold = piece.MirroredPair = false;
            foreach (var edge in piece.Outline) edge.IsFold = false;
            if (region.StartsWith("sleeve") || region.StartsWith("cuff")) BlockLibrary.Insert(p, "bodice-front");
            if (region.EndsWith("back")) BlockLibrary.Insert(p, block.Id.Replace("skirt-back", "skirt").Replace("back", "front"));
            var guess = ProjectEditor.SuggestRegion(p, piece.Id);
            if (guess != region.Replace("-right", "-left")) wrong.Add($"{block.Id}: {region}, guessed {guess}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void GrainLinesStayInsideAndParallelInEverySize()
    {
        var p = Empty();
        var piece = Top(p);
        ProjectEditor.FinishOutline(p, piece.Id);
        ProjectEditor.LinkPiece(p, piece.Id);
        ProjectEditor.SetGrain(p, piece.Id, 1);
        Assert.Equal(2, piece.Grainline.Count);
        for (var i = 0; i < 2; i++)
        {
            var made = ProjectEvaluator.Evaluate(p).Piece(piece.Id)!;
            var (a, b) = (made.Points[piece.Grainline[0]], made.Points[piece.Grainline[1]]);
            Assert.All([a, b], q => Assert.True(Polygon.Contains(made.SeamLine, q)));
            Assert.Equal(0, Vec2.Cross((b - a).Normalized, (made.Points["C"] - made.Points["B"]).Normalized), 3);
            Bigger(p);
        }
        ProjectEditor.SetGrain(p, piece.Id);
        Assert.Equal(2, piece.Points.Count(x => x.Name.StartsWith('G')));
    }

    [Fact]
    public void TheBackFollowsTheFrontAndIsSewnToIt()
    {
        var p = Empty();
        var front = Top(p);
        ProjectEditor.FinishOutline(p, front.Id);
        ProjectEditor.LinkPiece(p, front.Id);
        var made = ProjectEditor.MakeBack(p, front.Id);
        var back = made.Piece;
        Assert.Equal(("Tył", "back", true), (back.Name, back.Placement.Region, back.CutOnFold));
        Assert.True(made.NeckRaised);
        // readable, and it stays so when the front gets another name
        Assert.Equal("Przód.C.x", back.FindPoint("C")!.X);
        Renaming.RenamePiece(p, front, "Przód topu");
        Assert.Equal("Przódtopu.C.x", back.FindPoint("C")!.X);
        Assert.Equal(2, made.Seams.Count);
        for (var i = 0; i < 2; i++)
        {
            var ev = ProjectEvaluator.Evaluate(p);
            Assert.Empty(ev.Errors);
            var (f, b) = (ev.Piece(front.Id)!, ev.Piece(back.Id)!);
            Assert.True(b.IsValid);
            Assert.Equal(f.Edges[1].Length, b.Edges[1].Length, 3);
            Assert.Equal(f.Edges[3].Length, b.Edges[3].Length, 3);
            Assert.Equal(b.Points["B"].Y + 2, b.Points["A"].Y, 3);
            Assert.All(p.Seams, s => Assert.True(SeamCheck.Measure(ev, s).Error == null));
            Bigger(p);
        }
        Assert.Empty(PatternCheck.Run(p));
        Assert.Throws<EditException>(() => ProjectEditor.MakeBack(p, back.Id));
    }

    [Fact]
    public void ATrouserFrontGivesABackWithAllItsSeams()
    {
        var p = Empty();
        var front = BlockLibrary.Insert(p, "trouser-front");
        var made = ProjectEditor.MakeBack(p, front.Id);
        Assert.Equal("leg-back", made.Piece.Placement.Region);
        Assert.All(new[] { front, made.Piece }, x => Assert.Equal(2, Enumerable.Range(0, x.Outline.Count).Count(e => !p.Seams.Any(s => s.AllEdges().Contains((x.Id, e)))))); // the waist and the hem
        Assert.NotNull(made.Note);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WalkingASeamPlacesNotchesThatMeetInEverySize(bool fromOtherEnd)
    {
        var p = Empty();
        var front = Top(p);
        ProjectEditor.FinishOutline(p, front.Id);
        ProjectEditor.LinkPiece(p, front.Id);
        // an independent back, drawn towards the other side, 1 cm shorter at the side
        var back = Top(p, mirror: -1, name: "Tył");
        ProjectEditor.SetPoint(p, back.Id, "E", "-26", "59");
        ProjectEditor.FinishOutline(p, back.Id);
        var seam = ProjectEditor.AddSeam(p, front.Id, 3, back.Id, 3);
        var walk = SeamWalk.Of(ProjectEvaluator.Evaluate(p), seam, fromOtherEnd).Walk!;
        Assert.Equal(1, walk.Drift, 1);
        Assert.Empty(walk.NotchesA);
        // where they touch the back lies outside the front
        var start = walk.TouchA(10);
        var carry = walk.Carry(10);
        Assert.True(Vec2.Distance(start.At, carry(walk.TouchB(10).At)) < 0.001);
        Assert.False(Polygon.Contains(walk.A.SeamLine, carry(walk.B.SeamLine.Aggregate((a, b) => a + b) / walk.B.SeamLine.Count)));

        var (a, b) = ProjectEditor.AddSeamNotches(p, seam.Id, 10, fromOtherEnd);
        Assert.Contains(a, front.Notches);
        Assert.Contains(b, back.Notches);
        walk = SeamWalk.Of(ProjectEvaluator.Evaluate(p), seam, fromOtherEnd).Walk!;
        var notch = Assert.Single(walk.NotchesA);
        Assert.True(notch.Meets);
        Assert.Equal(10, notch.At, 1);
        // a second time nothing new appears
        Assert.Equal((a, b), ProjectEditor.AddSeamNotches(p, seam.Id, 10, fromOtherEnd));
        Assert.Single(front.Notches);

        Bigger(p);
        walk = SeamWalk.Of(ProjectEvaluator.Evaluate(p), seam, fromOtherEnd).Walk!;
        Assert.InRange(Assert.Single(walk.NotchesA).Drift, -0.05, 0.05);
        Assert.InRange(Assert.Single(walk.NotchesB).Drift, -0.05, 0.05);
        Assert.Throws<EditException>(() => ProjectEditor.AddSeamNotches(p, seam.Id, 0.1));
        Assert.Throws<EditException>(() => ProjectEditor.AddSeamNotches(p, seam.Id, 500));
    }

    [Fact]
    public void IntendedEaseIsSpreadBetweenTheNotches()
    {
        var p = Empty();
        var front = Top(p);
        ProjectEditor.FinishOutline(p, front.Id);
        var back = Top(p, name: "Tył");
        ProjectEditor.SetPoint(p, back.Id, "E", "26", "57");
        ProjectEditor.FinishOutline(p, back.Id);
        ProjectEditor.LinkPiece(p, back.Id);
        var seam = ProjectEditor.AddSeam(p, front.Id, 3, back.Id, 3);
        ProjectEditor.SetSeamEase(p, seam.Id, "3");
        ProjectEditor.AddSeamNotches(p, seam.Id, 18.5);
        for (var i = 0; i < 2; i++)
        {
            var walk = SeamWalk.Of(ProjectEvaluator.Evaluate(p), seam).Walk!;
            Assert.True(walk.Eased);
            var (a, b) = (Assert.Single(walk.NotchesA), Assert.Single(walk.NotchesB));
            Assert.True(a.Meets && b.Meets);
            Assert.Equal(a.At / walk.LengthA, b.At / walk.LengthB, 3);
            Bigger(p);
        }
    }

    /// <summary>Seams over several pieces and bands round the garment: all of them are walked, and new notches meet in every size.</summary>
    [Fact]
    public void EverySampleSeamCanBeWalkedAndNotched()
    {
        var (wrong, chains) = (new List<string>(), 0);
        foreach (var info in SampleLibrary.List())
        {
            var p = SampleLibrary.Load(info.Id);
            foreach (var seam in p.Seams.Where(s => !s.IsSelfSeam()).ToList())
            {
                var where = $"{info.Id}, {seam.Name}";
                var (walk, problem) = SeamWalk.Of(ProjectEvaluator.Evaluate(p), seam);
                if (walk is not { Fits: true }) wrong.Add($"{where}: {problem ?? "does not fit"}");
                if (walk is null or { Joints.Count: 0 }) continue;
                chains++;
                foreach (var end in new[] { false, true })
                foreach (var share in new[] { 0.13, 0.44 })
                {
                    var copy = ProjectSerializer.Clone(p);
                    var (a, b) = ProjectEditor.AddSeamNotches(copy, seam.Id, share * walk.LengthA, end);
                    foreach (var size in copy.Profiles.Append(new MeasurementProfile()))
                    {
                        if (size.Name.Length > 0) ProjectEditor.SetActiveProfile(copy, size.Name);
                        var now = SeamWalk.Of(ProjectEvaluator.Evaluate(copy), copy.Seams.Single(s => s.Id == seam.Id), end).Walk!;
                        var own = now.NotchesA.Where(n => n.Name == a).ToList();
                        if (own.Count != 1 || own[0].Other == null || Math.Abs(own[0].Drift) > 0.06) wrong.Add($"{where} at {share}, {size.Name}: {string.Join(", ", own)} / {b}");
                        // the band is marked for both halves
                        if (now.NotchesB.Where(n => n.Name == b).Any(n => n.Other == null || Math.Abs(n.Drift) > 0.06)) wrong.Add($"{where} at {share}, {size.Name}: {b} meets nothing on one half");
                    }
                }
            }
        }
        Assert.True(chains >= 25, $"{chains}");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void ABandIsWalkedRoundTheWholeGarment()
    {
        var p = SampleLibrary.Load("mens-chinos");
        var seam = p.Seams.Single(s => s.Name == "Pasek");
        var walk = SeamWalk.Of(ProjectEvaluator.Evaluate(p), seam).Walk!;
        Assert.Equal("waistband", walk.A.Source.Id);
        Assert.Equal(["front", "back"], walk.PiecesB.Select(x => x.Source.Id));
        Assert.True(walk.HasOverlap);
        Assert.Equal(4, walk.OnFirst(0), 2);
        Assert.All(walk.NotchesA, n => Assert.True(n.Meets, $"{n}"));
        // past the side seam the back touches, outside the band
        Assert.Equal("front", walk.TouchingB(walk.Joints[0] - 1).Source.Id);
        Assert.Equal("back", walk.TouchingB(walk.Joints[0] + 1).Source.Id);
        foreach (var at in new[] { 10.0, 35, 60, 85 })
        {
            var (carry, touching) = (walk.Carry(at), walk.TouchingB(at));
            Assert.True(Vec2.Distance(walk.TouchA(at).At, carry(walk.TouchB(at).At)) < 0.001);
            Assert.False(Polygon.Contains(walk.A.SeamLine, carry(touching.SeamLine.Aggregate((a, b) => a + b) / touching.SeamLine.Count)));
        }
        // the opposite side: the opening at the back
        Assert.Equal(["back", "front"], SeamWalk.Of(ProjectEvaluator.Evaluate(p), seam, turned: true).Walk!.PiecesB.Select(x => x.Source.Id));
    }

    private static Piece Drawn(Project p, string name, params (double X, double Y)[] corners)
    {
        var piece = ProjectEditor.AddPiece(p, name);
        for (var i = 0; i < corners.Length; i++) ProjectEditor.SetPoint(p, piece.Id, $"P{i}", Expression.FormatNumber(corners[i].X), Expression.FormatNumber(corners[i].Y));
        ProjectEditor.SetOutlineFromPoints(p, piece.Id, corners.Select((_, i) => $"P{i}").ToList());
        return piece;
    }

    [Theory]
    [InlineData("X")]
    [InlineData("Przód spodni")]
    public void ADrawnTrouserFrontIsNoBodice(string name)
    {
        var p = Empty();
        var front = Drawn(p, name, (6, 0), (30, 0), (31, 25), (26, 100), (8, 100), (0, 27));
        ProjectEditor.FinishOutline(p, front.Id);
        Assert.Equal("leg-front", front.Placement.Region);
        Assert.False(ProjectEditor.ShapeOf(p, front)!.IsBodice);
        var made = ProjectEditor.MakeBack(p, front.Id);
        Assert.Equal("leg-back", made.Piece.Placement.Region);
        Assert.False(made.NeckRaised);
        // the waist and the hem stay open
        foreach (var piece in new[] { front, made.Piece })
            Assert.Equal([0, 3], Enumerable.Range(0, 6).Where(e => !p.Seams.Any(s => s.AllEdges().Contains((piece.Id, e)))));
        Assert.DoesNotContain(ProjectEditor.SuggestLinks(p, front.Id), l => l.Id is "neck" or "shoulder" or "armhole");
    }

    [Fact]
    public void ADrawnSkirtWithAHighHipIsNoBodice()
    {
        var p = Empty();
        var front = Drawn(p, "X", (0, 0), (19, 0), (24, 12), (28, 60), (0, 60));
        ProjectEditor.FinishOutline(p, front.Id);
        Assert.False(ProjectEditor.ShapeOf(p, front)!.IsBodice);
        Assert.True(front.Placement.Top > 15);
        Assert.True(front.CutOnFold);
        Assert.DoesNotContain(ProjectEditor.SuggestLinks(p, front.Id), l => l.Id is "neck" or "shoulder" or "armhole");
        var made = ProjectEditor.MakeBack(p, front.Id);
        Assert.Equal([1, 2], Assert.Single(made.Seams).SideA().Select(e => e.Edge));
        Assert.False(made.NeckRaised);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(-1, true)]
    [InlineData(2.5, false)]
    public void ACentreDrawnALittleAskewIsStraightened(double lean, bool taken)
    {
        var p = Empty();
        var piece = Top(p);
        ProjectEditor.SetPoint(p, piece.Id, "A", Expression.FormatNumber(lean), "8");
        ProjectEditor.FinishOutline(p, piece.Id);
        Assert.Equal(taken, piece.CutOnFold);
        Assert.Equal(taken, piece.Outline[5].IsFold);
        Assert.Equal(taken ? "0" : Expression.FormatNumber(lean), piece.FindPoint("A")!.X);
        Assert.DoesNotContain(piece.Outline.Take(5), s => s.IsFold);
        if (taken) Assert.True(ProjectEditor.ShapeOf(p, piece)!.IsBodice);
    }

    /// <summary>A side seam that leans a little is no centre when there is an upright edge.</summary>
    [Fact]
    public void AnUprightCentreWinsOverALeaningSide()
    {
        var p = Empty();
        var piece = Drawn(p, "Przód spódnicy", (0, 1.5), (24, 0), (25.2, 60), (0, 60));
        ProjectEditor.FinishOutline(p, piece.Id);
        Assert.Equal([3], Enumerable.Range(0, 4).Where(i => piece.Outline[i].IsFold));
    }

    [Theory]
    [InlineData(78, 8, "waistband")]
    [InlineData(41, 8, "collar")]
    public void ALongStripIsAWaistbandAlsoWhenItIsDrawnFirst(double width, double height, string region)
    {
        var p = Empty();
        var piece = Drawn(p, "Element 1", (0, 0), (width, 0), (width, height), (0, height));
        ProjectEditor.FinishOutline(p, piece.Id);
        Assert.Equal(region, piece.Placement.Region);
    }

    [Fact]
    public void SeamsThatCannotBeWalkedSayWhy()
    {
        var p = Empty();
        var front = Top(p);
        var self = ProjectEditor.AddSeam(p, front.Id, 3, front.Id, 3);
        var (walk, problem) = SeamWalk.Of(ProjectEvaluator.Evaluate(p), self);
        Assert.Null(walk);
        Assert.NotNull(problem);
        // a front and a back that are not sewn to each other do not follow each other
        var (back, band) = (Top(p, name: "Tył"), Drawn(p, "Pasek", (0, 0), (80, 0), (80, 8), (0, 8)));
        var seam = ProjectEditor.AddSeam(p, band.Id, 0, front.Id, 4);
        ProjectEditor.AddSeamEdge(p, seam.Id, false, back.Id, 4);
        (walk, problem) = SeamWalk.Of(ProjectEvaluator.Evaluate(p), seam);
        Assert.Null(walk);
        Assert.NotNull(problem);
    }
}

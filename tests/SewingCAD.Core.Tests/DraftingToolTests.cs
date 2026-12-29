using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>What the drafting canvas uses: snapping, the pen, dragging with a live preview, edges and shapes.</summary>
public class DraftingToolTests
{
    private static void Near(Vec2 expected, Vec2 actual, double tolerance = 0.011) =>
        Assert.True(Vec2.Distance(expected, actual) <= tolerance, $"expected {expected}, got {actual}");

    // ---------------------------------------------------------------- snapping

    [Fact]
    public void SnapsToOtherPointsThenToHalfCentimetres()
    {
        var snapper = new Snapper([new(12.3, 40), new(0, 7.7)], reach: 0.4);
        var place = snapper.Snap(new Vec2(12.5, 7.5));
        Assert.Equal(new Vec2(12.3, 7.7), place.At);
        Assert.Equal((new Vec2(12.3, 40), new Vec2(0, 7.7)), (place.AlignedX!.Value, place.AlignedY!.Value));

        place = snapper.Snap(new Vec2(20.2, 3.3));
        Assert.Equal(new Vec2(20, 3.5), place.At);
        Assert.Null(place.AlignedX);
        Assert.Null(place.AlignedY);

        // free: only rounded to the millimetre, even beside a point
        Assert.Equal(new Vec2(12.5, 7.6), snapper.Snap(new Vec2(12.48, 7.61), free: true).At);
    }

    [Fact]
    public void ShiftKeepsTheLineStraightAndStillLinesUp()
    {
        var snapper = new Snapper([new(30, 13.2)], reach: 0.4);
        Assert.Equal(new Vec2(8.5, 2), snapper.Snap(new Vec2(8.4, 2.9), from: new Vec2(0, 2), straight: true).At);
        // down the side until level with the other point
        var place = snapper.Snap(new Vec2(0.7, 13), from: new Vec2(0, 0), straight: true);
        Near(new Vec2(0, 13.2), place.At);
        Assert.Equal(new Vec2(30, 13.2), place.AlignedY);
        var diagonal = snapper.Snap(new Vec2(-5, 5.6), from: new Vec2(0, 0), straight: true).At;
        Assert.Equal(-diagonal.X, diagonal.Y, 6);
        Assert.Equal(45, Snapper.Slope(default, diagonal), 6);
    }

    [Fact]
    public void TypedLengthKeepsTheDirection()
    {
        var snapper = new Snapper([], 0.4);
        Near(new Vec2(1, 13.7), snapper.Snap(new Vec2(1.1, 5), from: new Vec2(1, 0), straight: true, length: 13.7).At);
        Near(new Vec2(6, 8), snapper.Snap(new Vec2(3, 4), from: new Vec2(0, 0), length: 10).At);
    }

    [Fact]
    public void PenTakesTypedLengthsAndClosesTheOutline()
    {
        var pen = new PenDraft();
        Assert.False(pen.Type('5')); // nothing to give a length to yet
        Assert.False(pen.Placed("A"));
        foreach (var c in "12,5") Assert.True(pen.Type(c));
        Assert.False(pen.Type(',')); // one decimal sign is enough
        Assert.False(pen.Type('x'));
        Assert.Equal(12.5, pen.Length);
        Assert.True(pen.Backspace());
        Assert.True(pen.Backspace());
        Assert.Equal(12, pen.Length);
        Assert.False(pen.Placed("B"));
        Assert.Null(pen.Length);
        pen.Placed("C");
        pen.Hit = "A";
        Assert.True(pen.Placed("A"));
        Assert.Equal((null, null), (pen.Previous, pen.First));
    }

    // ---------------------------------------------------------------- dragging

    /// <summary>Two smooth curves A–N–B with numeric handles, closed by straight lines through C; D follows N.</summary>
    private static (Project, Piece) Curved(string nx = "20")
    {
        var p = new Project { Variables = { new Variable { Name = "q", Formula = "20" } } };
        var piece = ProjectEditor.AddPiece(p, "front");
        void Pt(string n, string x, string y, bool c = false) => ProjectEditor.SetPoint(p, piece.Id, n, x, y, c);
        Pt("A", "0", "0");
        Pt("N", nx, "10");
        Pt("B", "40", "0");
        Pt("C", "20", "40");
        Pt("D", "N.x + 1", "N.y + 5");
        Pt("a1", "5", "5", true);
        Pt("a2", "15", "10", true);
        Pt("b1", "27", "10", true);
        Pt("b2", "35", "5", true);
        ProjectEditor.AddSegment(p, piece.Id, "A", "N", SegmentKind.Cubic, "a1", "a2");
        ProjectEditor.AddSegment(p, piece.Id, "N", "B", SegmentKind.Cubic, "b1", "b2");
        ProjectEditor.AddSegment(p, piece.Id, "B", "C");
        ProjectEditor.AddSegment(p, piece.Id, "C", "A");
        return (p, piece);
    }

    private static Dictionary<string, Vec2> Points(Project p) => ProjectEvaluator.EvaluatePoints(p, p.Pieces[0]);

    [Fact]
    public void HandlesFollowTheirPoint()
    {
        var (p, piece) = Curved();
        ProjectEditor.DragPoints(p, piece.Id, ["N"], 2, -3);
        var at = Points(p);
        Near(new Vec2(22, 7), at["N"]);
        Near(new Vec2(17, 7), at["a2"]);
        Near(new Vec2(29, 7), at["b1"]);
        Near(new Vec2(5, 5), at["a1"]); // belongs to A
        // a handle that is a formula of its point does not move twice
        piece.FindPoint("b1")!.X = "N.x + 7";
        ProjectEditor.DragPoints(p, piece.Id, ["N"], 1, 0);
        Assert.Equal("N.x + 7", piece.FindPoint("b1")!.X);
        Near(new Vec2(30, 7), Points(p)["b1"]);
    }

    [Fact]
    public void SmoothJointStaysSmoothUnlessBroken()
    {
        var (p, piece) = Curved();
        ProjectEditor.DragPoints(p, piece.Id, ["a2"], 0, 5);
        var at = Points(p);
        var (u, v) = ((at["N"] - at["a2"]).Normalized, (at["b1"] - at["N"]).Normalized);
        Assert.True(Vec2.Dot(u, v) > 0.9999);
        Assert.Equal(7, Vec2.Distance(at["b1"], at["N"]), 1); // its own length is kept
        Assert.True(at["b1"].Y < 9);

        (p, piece) = Curved();
        ProjectEditor.DragPoints(p, piece.Id, ["a2"], 0, 5, breakHandles: true);
        Near(new Vec2(27, 10), Points(p)["b1"]);
        // a joint that is a corner already stays as it is
        ProjectEditor.DragPoints(p, piece.Id, ["a2"], 1, 0);
        Near(new Vec2(27, 10), Points(p)["b1"]);
    }

    [Fact]
    public void PreviewShowsTheResultWithoutTouchingTheProject()
    {
        var (p, piece) = Curved("q");
        var before = ProjectSerializer.Serialize(p);
        var drag = new PointDrag(p, piece.Id, ["N"], "N");
        drag.MoveTo(new Vec2(1.9, 0.1), 0.3, Snapper.Grid, straight: false, free: false);
        // the formula gets a round correction, the height is that of the start
        Near(new Vec2(22, 10), drag.Place.At);
        var live = drag.Current()!.Piece(piece.Id)!;
        Near(new Vec2(23, 15), live.Points["D"]); // dependent points come along
        Assert.Contains(live.Edges[0].Points, v => Vec2.Distance(v, new Vec2(22, 10)) < 0.01);
        Assert.Same(drag.Current(), drag.Current());
        Assert.Equal(before, ProjectSerializer.Serialize(p));

        ProjectEditor.DragPoints(p, piece.Id, ["N"], drag.Delta.X, drag.Delta.Y);
        Assert.Equal("q + 2", piece.FindPoint("N")!.X);
        Assert.Equal(ProjectEvaluator.Evaluate(p).Pieces[0].CutLine, live.CutLine);
    }

    [Fact]
    public void DragIgnoresPointsThatComeAlong()
    {
        var (p, piece) = Curved();
        var drag = new PointDrag(p, piece.Id, ["N"], "N");
        drag.MoveTo(new Vec2(1.1, 0), 0.3, Snapper.Grid, false, false); // D was at 21
        Assert.Null(drag.Place.AlignedX);
        drag.MoveTo(new Vec2(20.2, 0), 0.3, Snapper.Grid, false, false);
        Assert.Equal(new Vec2(40, 0), drag.Place.AlignedX);
        Assert.Equal(20, drag.Delta.X);
    }

    [Theory]
    [InlineData("q + 0", 0.8, "q + 0.8")]
    [InlineData("0 + A.x + 0", 1, "A.x + 1")]
    [InlineData("max(a + 0; b) + 2", -2, "max(a; b)")]
    [InlineData("a + 0.5", 1, "a + 1.5")]
    [InlineData("a + 0*b", 1, "a + 0*b + 1")]
    [InlineData("10 + b", 1, "10 + b + 1")]
    public void ShiftedFormulasCarryNoZeros(string formula, double by, string expected) => Assert.Equal(expected, FormulaMath.Shift(formula, by));

    [Fact]
    public void ReferencedPointsAreFoundInBothPieces()
    {
        var (p, piece) = Curved();
        var back = ProjectEditor.AddPiece(p, "Tył 1");
        ProjectEditor.SetPoint(p, back.Id, "X", "front.C.x + q", "0");
        ProjectEditor.SetPoint(p, back.Id, "Y", "X.x", "front.C.len");
        Assert.Equal([(piece.Id, "N")], ProjectEditor.ReferencedPoints(p, piece, "D"));
        Assert.Equal([(back.Id, "X"), (piece.Id, "C"), (piece.Id, "A")], ProjectEditor.ReferencedPoints(p, back, "Y"));
    }

    // ---------------------------------------------------------------- edges

    private static (Project, Piece) Rectangle(string width = "30", string height = "40")
    {
        var p = new Project { Measurements = { new Measurement { Name = "waist", Value = 80 } } };
        return (p, ProjectTemplates.AddRectangle(p, "front", width, height));
    }

    private static double Length(Project p, int edge) => ProjectEvaluator.Evaluate(p).Pieces[0].Edges[edge].Length;

    [Fact]
    public void EdgeLengthByNumberAndByFormula()
    {
        var (p, piece) = Rectangle("waist/2");
        Assert.Equal("B", ProjectEditor.SetEdgeLength(p, piece.Id, 0, "35,5"));
        Assert.Equal("waist/2 - 4.5", piece.FindPoint("B")!.X);
        Assert.Equal(35.5, Length(p, 0), 3);
        Assert.Equal(35.5, Length(p, 2), 3); // C.x = B.x follows
        ProjectEditor.SetEdgeLength(p, piece.Id, 0, "waist/4 + 2");
        Assert.Equal(22, Length(p, 0), 6);
        p.Measurements[0].Value = 100;
        Assert.Equal(27, Length(p, 0), 6);

        // D at the centre line stays, C moves
        Assert.Equal("C", ProjectEditor.SetEdgeLength(p, piece.Id, 2, "20"));
        Assert.Equal("0", piece.FindPoint("D")!.X);
        Assert.Throws<EditException>(() => ProjectEditor.SetEdgeLength(p, piece.Id, 0, "-3"));
        Assert.ThrowsAny<Exception>(() => ProjectEditor.SetEdgeLength(p, piece.Id, 0, "waste"));
    }

    [Fact]
    public void SlantedEdgeKeepsItsDirection()
    {
        var (p, piece) = Curved(); // B(40,0) to C(20,40)
        ProjectEditor.SetEdgeLength(p, piece.Id, 2, "q");
        Assert.Equal(20, Length(p, 2), 3);
        var at = Points(p);
        Assert.Equal(-2, (at["C"].Y - at["B"].Y) / (at["C"].X - at["B"].X), 4);
        Assert.Throws<EditException>(() => ProjectEditor.SetEdgeLength(p, piece.Id, 0, "20")); // a curve
    }

    [Fact]
    public void DependentEndStaysAndALengthOfItselfIsRefused()
    {
        var (p, piece) = Rectangle();
        piece.FindPoint("A")!.X = "B.x - 30";
        ProjectEditor.SetEdgeLength(p, piece.Id, 0, "35"); // moves A instead of B
        Assert.Equal(35, Length(p, 0), 3);
        var before = ProjectSerializer.Serialize(p);
        Assert.Throws<EditException>(() => ProjectEditor.SetEdgeLength(p, piece.Id, 3, "D.len*2"));
        Assert.Equal(before, ProjectSerializer.Serialize(p));
    }

    [Fact]
    public void RemovedEdgeJoinsItsNeighbours()
    {
        var (p, piece) = Rectangle();
        var other = ProjectTemplates.AddRectangle(p, "back", "30", "40");
        ProjectEditor.AddSeam(p, piece.Id, 3, other.Id, 3);
        ProjectEditor.AddSeam(p, piece.Id, 1, other.Id, 1);
        ProjectEditor.RemoveEdge(p, piece.Id, 1); // B–C: formulas need both, so B stays for them but not in the outline
        Assert.Equal(["A-C", "C-D", "D-A"], piece.Outline.Select(s => $"{s.From}-{s.To}"));
        Assert.True(piece.FindPoint("B")!.IsConstruction);
        Assert.Empty(ProjectEvaluator.Evaluate(p).AllErrors);
        // the seam of the last edge follows it, the seam of the removed one is gone
        Assert.Equal(2, Assert.Single(p.Seams).EdgeA);
        Assert.Throws<EditException>(() => ProjectEditor.RemoveEdge(p, piece.Id, 0));
        Assert.Equal(3, piece.Outline.Count);
    }

    [Fact]
    public void RemovedCurveTakesItsHandlesAndLengthsAlong()
    {
        var (p, piece) = Curved();
        piece.Id = "7d12abcd"; // as in older files: cannot be written in a formula
        ProjectEditor.SetVariable(p, "l", "front.A.len");
        var length = ProjectEvaluator.Evaluate(p).Values["l"];
        ProjectEditor.RemoveEdge(p, piece.Id, 0);
        Assert.Equal(["N-B", "B-C", "C-N"], piece.Outline.Select(s => $"{s.From}-{s.To}"));
        Assert.Null(piece.FindPoint("a1"));
        Assert.Null(piece.FindPoint("a2"));
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Empty(ev.AllErrors);
        Assert.InRange(ev.Values["l"], length * 0.8, length);
    }

    // ---------------------------------------------------------------- shapes

    [Theory]
    [InlineData(ShapeBottom.Straight, false, 14 * 16)]
    [InlineData(ShapeBottom.Pointed, false, 14 * 13 + 14 * 3 / 2.0)]
    [InlineData(ShapeBottom.Rounded, false, 14 * 16 - 2 * 9 * (1 - Math.PI / 4))]
    [InlineData(ShapeBottom.Straight, true, 7 * 16)]
    [InlineData(ShapeBottom.Pointed, true, 7 * 13 + 7 * 3 / 2.0)]
    [InlineData(ShapeBottom.Rounded, true, 7 * 16 - 9 * (1 - Math.PI / 4))]
    public void ShapesHaveTheirFinishedSize(ShapeBottom bottom, bool half, double area)
    {
        var p = new Project();
        var piece = ProjectEditor.AddShape(p, "Pocket 1", new ShapeSpec("14", "16") { Bottom = bottom, HalfOnFold = half });
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Empty(ev.AllErrors);
        Assert.Equal(area, ev.Pieces[0].Area, 0.15);
        var box = Rect.FromPoints(ev.Pieces[0].SeamLine);
        Assert.Equal((half ? 7 : 14, 16), (box.Width, box.Height));
        Assert.Equal(half, piece.CutOnFold);
        Assert.Equal(half ? 1 : 0, piece.Outline.Count(s => s.IsFold));
        Assert.Equal(["pocket1_width", "pocket1_height"], p.Variables.Select(v => v.Name));
        // every point follows the variables
        ProjectEditor.SetVariable(p, "pocket1_width", "20");
        ProjectEditor.SetVariable(p, "pocket1_height", "18");
        box = Rect.FromPoints(ProjectEvaluator.Evaluate(p).Pieces[0].SeamLine);
        Assert.Equal((half ? 10 : 20, 18), (box.Width, box.Height));
        Assert.DoesNotContain(PatternCheck.Run(p), i => i.Kind is IssueKind.Outline);
    }

    [Fact]
    public void ShapeUsesExistingNamesAndRefusesImpossibleSizes()
    {
        var p = new Project { Measurements = { new Measurement { Name = "talia", Value = 80 } }, Variables = { new Variable { Name = "wys", Formula = "9" } } };
        var piece = ProjectEditor.AddShape(p, "Klapka kieszeni", new ShapeSpec("talia/5 + 1", "wys"));
        Assert.Equal(["wys", "klapkakieszeni_szer"], p.Variables.Select(v => v.Name));
        Assert.Equal("wys", piece.FindPoint("C")!.Y);
        piece = ProjectEditor.AddShape(p, "x", new ShapeSpec("talia/5 + 1", "9") { NamedVariables = false, HalfOnFold = true });
        Assert.Equal("(talia/5 + 1)/2", piece.FindPoint("B")!.X);
        Assert.Equal(2, p.Variables.Count);
        // as round as it gets: a semicircle
        piece = ProjectEditor.AddShape(p, "tab", new ShapeSpec("6", "9") { Bottom = ShapeBottom.Rounded });
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Empty(ev.AllErrors);
        Assert.Equal(6 * 6 + Math.PI * 9 / 2, ev.Piece(piece.Id)!.Area, 0.15);
        Assert.Throws<EditException>(() => ProjectEditor.AddShape(p, "y", new ShapeSpec("0", "9")));
        Assert.Throws<EditException>(() => ProjectEditor.AddShape(p, "y", new ShapeSpec("5", "9") { Bottom = ShapeBottom.Rounded }));
        Assert.Throws<EditException>(() => ProjectEditor.AddShape(p, "y", new ShapeSpec("5", "3") { Bottom = ShapeBottom.Pointed, BottomSize = "4" }));
    }

    [Fact]
    public void NotchesOfFiguresLieOnTheCuttingLine()
    {
        var (p, piece) = Rectangle();
        piece.Outline[0].SeamAllowance = "4";
        piece.Notches.Add("C");
        var ev = ProjectEvaluator.Evaluate(p);
        var lines = FigureRenderer.Render(ev, FigureFactory.ForPieces(p, [piece.Id])).Items.OfType<PolylinePrimitive>().ToList();
        var cut = lines.First(l => l.Closed && l.Fill == null && l.Points.Count >= 4).Points;
        var notch = Assert.Single(lines, l => !l.Closed && l.Points.Count == 2 && l.WidthMm == 0.35);
        Assert.Equal(0, Vec2.Distance(PatternRenderer.ClosestOnPolygon(cut, notch.Points[0]).Point, notch.Points[0]), 3);
    }
}

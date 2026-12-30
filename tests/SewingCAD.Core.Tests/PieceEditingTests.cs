using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>Turning, copying and checking whole pieces, and the edges of the pen.</summary>
public class PieceEditingTests
{
    private static Vec2 Turned(Vec2 v, PieceTurn turn) => turn switch
    {
        PieceTurn.FlipHorizontal => new Vec2(-v.X, v.Y),
        PieceTurn.FlipVertical => new Vec2(v.X, -v.Y),
        PieceTurn.RotateRight => new Vec2(-v.Y, v.X),
        _ => new Vec2(v.Y, -v.X),
    };

    /// <summary>Every piece of every sample, in two sizes: the shape is turned, nothing else moves.</summary>
    [Theory]
    [InlineData(PieceTurn.FlipHorizontal)]
    [InlineData(PieceTurn.FlipVertical)]
    [InlineData(PieceTurn.RotateRight)]
    [InlineData(PieceTurn.RotateLeft)]
    public void TurnedPieceKeepsItsShapeInEverySizeAndMovesNoOtherPiece(PieceTurn turn)
    {
        foreach (var sample in SampleLibrary.List())
        {
            var original = SampleLibrary.Load(sample.Id);
            var sizes = new[] { null, original.Profiles.LastOrDefault() };
            var before = sizes.Select(s => PatternCheck.EvaluateSize(original, s)).ToList();
            foreach (var id in original.Pieces.Select(x => x.Id).ToList())
            {
                var p = ProjectSerializer.Clone(original);
                ProjectEditor.TurnPiece(p, id, turn);
                for (var i = 0; i < sizes.Length; i++)
                {
                    var after = PatternCheck.EvaluateSize(p, sizes[i] == null ? null : p.FindProfile(sizes[i]!.Name));
                    Assert.Empty(after.AllErrors);
                    foreach (var (old, now) in before[i].Pieces.Zip(after.Pieces))
                    {
                        foreach (var (name, at) in old.Points)
                            Assert.True(Vec2.Distance(old.Source.Id == id ? Turned(at, turn) : at, now.Points[name]) < 1e-6, $"{sample.Id} {old.Source.Name}.{name}: {now.Source.FindPoint(name)!.X}; {now.Source.FindPoint(name)!.Y}");
                        Assert.Equal(old.CutArea, now.CutArea, 0.05);
                    }
                    foreach (var (a, b) in original.Accessories.Zip(p.Accessories))
                        if (a.PieceId == id)
                            Assert.All(AccessoryGeometry.Positions(original, a).Zip(AccessoryGeometry.Positions(p, b)), z => Assert.True(Vec2.Distance(Turned(z.First, turn), z.Second) < 1e-6));
                }
            }
        }
    }

    [Theory]
    [InlineData("A.x + 5", "A.x - 5")]
    [InlineData("A.x + (B.x - A.x)*0.4 + 2", "A.x + (B.x - A.x)*0.4 - 2")]
    [InlineData("waist/4 + 2", "-waist/4 - 2")]
    [InlineData("0", "0")]
    [InlineData("3 - A.x", "-3 - A.x")]
    [InlineData("max(A.x, 3)", "-max(-A.x; 3)")]
    [InlineData("A.x + (B.y - A.y)/2", "A.x - (B.y - A.y)/2")]
    [InlineData("A.x - B.len", "A.x + B.len")]
    public void FlippedFormulasStayReadable(string formula, string expected)
    {
        var p = new Project();
        ProjectEditor.SetMeasurement(p, "waist", 80);
        var piece = ProjectEditor.AddPiece(p, "Front");
        ProjectEditor.SetPoint(p, piece.Id, "A", "1", "2");
        ProjectEditor.SetPoint(p, piece.Id, "B", "4", "9");
        ProjectEditor.SetPoint(p, piece.Id, "C", formula, "0");
        ProjectEditor.AddSegment(p, piece.Id, "B", "A");
        var before = ProjectEvaluator.Evaluate(p).Pieces[0].Points["C"].X;
        ProjectEditor.TurnPiece(p, piece.Id, PieceTurn.FlipHorizontal);
        Assert.Equal(expected, piece.FindPoint("C")!.X);
        Assert.Equal(-before, ProjectEvaluator.Evaluate(p).Pieces[0].Points["C"].X, 9);
    }

    [Fact]
    public void FourQuarterTurnsBringEverythingBack()
    {
        var p = SampleLibrary.Load("mens-shirt");
        var before = ProjectEvaluator.Evaluate(p);
        for (var i = 0; i < 4; i++) ProjectEditor.TurnPiece(p, p.Pieces[0].Id, PieceTurn.RotateRight);
        var after = ProjectEvaluator.Evaluate(p);
        foreach (var (name, at) in before.Pieces[0].Points) Assert.True(Vec2.Distance(at, after.Pieces[0].Points[name]) < 1e-6, name);
    }

    [Fact]
    public void CopyBringsNotionsAndLiesBesideTheOriginal()
    {
        var p = TestProjects.Skirt();
        ProjectEditor.AddAccessory(p, "button", "front", "B.x - 2", "3");
        ProjectEditor.SetPoint(p, "front", "E", "Front.B.x/2", "10"); // the piece names itself
        var copy = ProjectEditor.PastePiece(p, ProjectEditor.CopyPiece(p, "front"));
        Assert.Equal("Front (2)", copy.Name);
        Assert.Equal("Front (3)", ProjectEditor.PastePiece(p, ProjectEditor.CopyPiece(p, copy.Id)).Name);
        Assert.Equal(3, p.Accessories.Count);
        ProjectEditor.SetPoint(p, copy.Id, "B", "40", "0");
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Equal(20, ev.Piece(copy.Id)!.Points["E"].X);
        Assert.Equal(11, ev.Piece("front")!.Points["E"].X);
        Rect On(EvaluatedPiece x) => new(x.Bounds.X + x.Source.LayoutX, x.Bounds.Y + x.Source.LayoutY, x.Bounds.Width, x.Bounds.Height);
        var (first, third) = (On(ev.Pieces[0]), On(ev.Pieces[2]));
        Assert.True(third.X > first.Right);
    }

    [Fact]
    public void PieceCanBePastedIntoAnotherProject()
    {
        var from = TestProjects.Skirt();
        var pocket = ProjectEditor.AddPiece(from, "Pocket");
        ProjectEditor.SetPoint(from, pocket.Id, "A", "0", "0");
        ProjectEditor.SetPoint(from, pocket.Id, "B", "panel/2", "0");
        ProjectEditor.SetPoint(from, pocket.Id, "C", "B.x", "Front.C.y/4");
        ProjectEditor.SetOutlineFromPoints(from, pocket.Id, ["A", "B", "C"]);
        var clip = ProjectEditor.CopyPiece(from, pocket.Id);

        var to = new Project();
        var pasted = ProjectEditor.PastePiece(to, clip);
        var ev = ProjectEvaluator.Evaluate(to);
        Assert.Empty(ev.AllErrors);
        Assert.Equal(new Vec2(11, 15), ev.Pieces[0].Points["C"]);
        Assert.Equal(["ease", "panel"], to.Variables.Select(v => v.Name).Order());
        Assert.Equal(["waist"], to.Measurements.Select(m => m.Name)); // "length" was only used by the other piece
        Assert.Equal("Blue cotton", Assert.Single(to.Materials).Name);
        Assert.Equal("Pocket", pasted.Name);
    }

    [Fact]
    public void TiltedFoldIsReportedAndItsEndSlidesAlongIt()
    {
        var p = SampleLibrary.Load("mens-tshirt");
        Assert.DoesNotContain(PatternCheck.Run(p), i => i.Kind == IssueKind.Grainline);
        var piece = p.Pieces.First(x => x.Outline.Any(s => s.IsFold));
        var fold = piece.Outline.First(s => s.IsFold);
        var at = ProjectEvaluator.EvaluatePoints(p, piece);

        var drag = new PointDrag(p, piece.Id, [fold.To], fold.To);
        drag.MoveTo(new Vec2(2, 3), 0.2, 0.5, straight: false, free: true);
        Assert.True(drag.KeptOnFold);
        Assert.Equal(0, drag.Delta.X);
        Assert.Equal(3, drag.Delta.Y, 0.05); // a whole millimetre on the piece
        drag.MoveTo(new Vec2(2, 3), 0.2, 0.5, straight: false, free: true, offFold: true);
        Assert.Equal(2, drag.Delta.X, 0.05);
        Assert.Null(ProjectEditor.FoldSlide(piece, at, [fold.From, fold.To]));

        ProjectEditor.DragPoints(p, piece.Id, [fold.To], 2, 0);
        var issue = Assert.Single(PatternCheck.Run(p), i => i.Kind == IssueKind.Grainline);
        Assert.Contains("not parallel to the grain", issue.Message);
        Assert.Equal(piece.Id, issue.PieceId);
        // the whole fold moved: still straight
        ProjectEditor.DragPoints(p, piece.Id, [fold.From], 2, 0);
        Assert.DoesNotContain(PatternCheck.Run(p), i => i.Kind == IssueKind.Grainline);
    }

    [Fact]
    public void PenRemembersTheHandleOfTheLastPoint()
    {
        var pen = new PenDraft();
        pen.Placed("A", new Vec2(0, -5));
        Assert.Equal(new Vec2(0, -5), pen.Outgoing);
        // a click after a smooth point still gives a curve that leaves along the handle
        var (c1, c2) = PenDraft.Curve(new Vec2(0, 0), pen.Outgoing, new Vec2(10, 0), null)!.Value;
        Assert.Equal(new Vec2(0, -5), c1);
        Assert.True(Vec2.Cross(c1 - new Vec2(10, 0), c2 - new Vec2(10, 0)) is > -1e-9 and < 1e-9); // arrives as if there were no second handle
        Assert.Null(PenDraft.Curve(default, null, new Vec2(10, 0), null));
        pen.Placed("B");
        Assert.Null(pen.Outgoing);
        pen.Placed("C", new Vec2(1, 1));
        pen.SteppedBack("B");
        Assert.Null(pen.Outgoing);
        pen.SteppedBack("A");
        Assert.Equal(new Vec2(0, -5), pen.Outgoing);
        pen.SteppedBack(null);
        Assert.Null(pen.First);
    }

    [Fact]
    public void PartnerOfASewnEdgeIsMeasured()
    {
        var p = SampleLibrary.Load("mens-tshirt");
        var ev = ProjectEvaluator.Evaluate(p);
        var seam = p.Seams.First(s => !s.IsSelfSeam() && s.AllEdges().Count() == 2 && s.PieceA != s.PieceB);
        var partner = SeamCheck.Partner(ev, seam.PieceA, seam.EdgeA)!;
        Assert.Equal(p.FindPiece(seam.PieceB)!.Name, partner.Partner);
        var m = SeamCheck.Measure(ev, seam);
        Assert.Equal((m.A, m.B), (partner.Own, partner.Other));
        Assert.Equal((m.B, m.A), (SeamCheck.Partner(ev, seam.PieceB, seam.EdgeB)!.Own, SeamCheck.Partner(ev, seam.PieceB, seam.EdgeB)!.Other));
    }
}

using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

public class FitReportTests
{
    private static FitRow Row(Project p, FitPoint point, string? size = null)
    {
        var report = FitReport.Run(p, "en");
        return (size == null ? report[^1] : report.Single(s => s.Size == size)).Rows.Single(r => r.Point == point);
    }

    public static TheoryData<string> Garments => new(SampleLibrary.List().Select(s => s.Id));

    [Theory]
    [MemberData(nameof(Garments))]
    public void EverySampleFitsInEverySize(string id)
    {
        var p = SampleLibrary.Load(id);
        var report = FitReport.Run(p, "en");
        Assert.Equal(Math.Max(1, p.Profiles.Count), report.Count);
        foreach (var size in report)
        {
            Assert.DoesNotContain(size.Rows, r => r.IsProblem || r.Verdict == FitVerdict.CannotTell);
            var points = size.Rows.Select(r => r.Point).ToList();
            FitPoint[] expected = id switch
            {
                "tote-bag" or "christmas-stocking" or "fringed-scarf" or "workshop-apron" => [],
                "kids-superhero-cape" => [FitPoint.Head],
                _ when p.Pieces.Any(x => x.Placement.Region == "leg-front") || id.EndsWith("skirt") => [FitPoint.Waist, FitPoint.Hip, FitPoint.WaistOpening],
                _ => [FitPoint.Chest, FitPoint.Waist, FitPoint.Head],
            };
            Assert.All(expected, e => Assert.Contains(e, points));
            Assert.Equal(expected.Length == 0 || id == "kids-superhero-cape", size.Note.Length > 0);
        }
    }

    [Theory]
    [InlineData("mens-tshirt", 10)] // luz 2,5 on a quarter
    [InlineData("mens-shirt", 16)] // the button stand overlaps
    [InlineData("womens-shift-dress", 8)] // darts in front, a zip at the back
    [InlineData("mens-bomber", 24)]
    [InlineData("wizard-robe", 28)] // two panels in front
    public void ChestEaseIsTheOneDrafted(string id, double ease)
    {
        foreach (var size in FitReport.Run(SampleLibrary.Load(id)))
            Assert.Equal(ease, size.Rows.Single(r => r.Point == FitPoint.Chest).Ease!.Value, 0.3);
    }

    [Fact]
    public void ADressWithACurvedWaistSeamIsMeasuredAboveIt()
    {
        // the bodice ends 0.5 cm a quarter wider than the waist; the skirt below is a ring sector of 28 degrees
        var p = SampleLibrary.Load("womens-knit-dress");
        foreach (var size in FitReport.Run(p))
        {
            Assert.InRange(size.Rows.Single(r => r.Point == FitPoint.Waist).Ease!.Value, 0, 6);
            Assert.InRange(size.Rows.Single(r => r.Point == FitPoint.Hip).Ease!.Value, 12, 30);
        }
    }

    [Fact]
    public void TheDressWaistHasItsDartsClosed()
    {
        // each quarter is 0.5 narrower than the chest line, and each back half has a dart of 2.4 cm at the waist
        var p = SampleLibrary.Load("womens-shift-dress");
        var row = Row(p, FitPoint.Waist, "40");
        Assert.Equal(92 + 8 - 2 - 4.8, row.Garment!.Value, 0.3);
    }

    [Fact]
    public void ATightGarmentIsTooTightAndAKnitMayBeSmaller()
    {
        var p = SampleLibrary.Load("mens-tshirt");
        ProjectEditor.SetVariable(p, "luz", "-1.5");
        Assert.Equal(FitVerdict.Fitted, Row(p, FitPoint.Chest).Verdict);
        foreach (var m in p.Materials) m.Fabric = FabricTypes.Linen;
        Assert.Equal(FitVerdict.TooTight, Row(p, FitPoint.Chest).Verdict);
        // linen does not stretch over the head either
        Assert.Equal(FitVerdict.TooSmall, Row(p, FitPoint.Head).Verdict);
    }

    [Fact]
    public void OpeningsCountForTheHeadAndTheHips()
    {
        var kurta = SampleLibrary.Load("mens-linen-kurta");
        var row = Row(kurta, FitPoint.Head, "M");
        Assert.Equal(row.Garment!.Value + 44, row.Opened!.Value, 0.1);
        kurta.FindPiece("front")!.InternalLines.Clear();
        kurta.Accessories.Clear();
        Assert.Equal(FitVerdict.TooSmall, Row(kurta, FitPoint.Head, "M").Verdict);

        var skirt = SampleLibrary.Load("womens-a-line-skirt");
        skirt.Accessories.RemoveAll(a => a.Type == AccessoryTypes.Zipper);
        // the button in the waistband shows an opening, but not how deep it is
        var waist = Row(skirt, FitPoint.WaistOpening);
        Assert.Equal(FitVerdict.CannotTell, waist.Verdict);
        Assert.Contains("zip", waist.Note);
        skirt.Accessories.Clear();
        Assert.Equal(FitVerdict.TooSmall, Row(skirt, FitPoint.WaistOpening).Verdict);
    }

    [Fact]
    public void SaysSoWhenItCannotTell()
    {
        var p = SampleLibrary.Load("mens-tshirt");
        p.Seams.RemoveAll(s => s.Name == "Boki");
        var report = FitReport.Run(p, "en")[0];
        Assert.DoesNotContain(report.Rows, r => r.Point is FitPoint.Chest or FitPoint.Waist or FitPoint.Hip);
        Assert.Contains("side seam", report.Note);

        p = SampleLibrary.Load("mens-tshirt");
        p.Measurements.RemoveAll(m => m.Name == "głowa");
        foreach (var profile in p.Profiles) profile.Values.Remove("głowa");
        var head = Row(p, FitPoint.Head);
        Assert.Equal(FitVerdict.CannotTell, head.Verdict);
        Assert.Null(head.Garment);
        Assert.Contains("head", head.Note);

        // fronts that neither meet in a seam nor close
        p = SampleLibrary.Load("mens-bomber");
        p.Accessories.Clear();
        Assert.Equal(FitVerdict.CannotTell, Row(p, FitPoint.Chest).Verdict);
        Assert.Equal(FitVerdict.CannotTell, Row(p, FitPoint.Head).Verdict);

        Assert.Empty(FitReport.Run(ProjectTemplates.Blank(false))[0].Rows);
    }

    [Theory]
    [InlineData("circle-skirt-full", 1)]
    [InlineData("circle-skirt-three-quarter", 0.75)]
    [InlineData("circle-skirt-half", 0.5)]
    [InlineData("circle-skirt-quarter", 0.25)]
    public void CircleSkirtIsARingAroundTheWaist(string block, double part)
    {
        foreach (var polish in new[] { false, true })
        {
            var p = ProjectTemplates.Blank(polish, "women");
            var front = BlockLibrary.Insert(p, block);
            Assert.Equal(2, p.Pieces.Count);
            Assert.Empty(PatternCheck.Run(p));
            var ev = ProjectEvaluator.Evaluate(p);
            var piece = ev.Piece(front.Id)!;
            Assert.Equal((74 + 1) / 4.0, piece.Edges[0].Length, 0.05);
            var radius = 75 / (2 * Math.PI * part);
            Assert.All(piece.Edges[2].Points, q => Assert.Equal(radius + 58, q.Length, 0.05));
            // the hips lie 20 cm lower on the ring
            Assert.Equal(2 * Math.PI * part * (radius + 20), Row(p, FitPoint.Hip).Garment!.Value, 0.5);
        }
    }

    [Fact]
    public void ASecondCircleSkirtKeepsTheFirstOne()
    {
        var p = ProjectTemplates.Blank(true, "women");
        var first = BlockLibrary.Insert(p, "circle-skirt-half");
        var width = ProjectEvaluator.Evaluate(p).Piece(first.Id)!.Bounds.Width;
        BlockLibrary.Insert(p, "circle-skirt-full");
        Assert.Equal(width, ProjectEvaluator.Evaluate(p).Piece(first.Id)!.Bounds.Width, 6);
        Assert.Equal(4, p.Pieces.Select(x => x.Id).Distinct().Count());
        Assert.Empty(PatternCheck.Run(p));
    }

    [Fact]
    public void SkirtBlockWaistIsSquareAndItsSideSmooth()
    {
        var p = ProjectTemplates.Blank(false, "women");
        foreach (var block in new[] { "skirt", "skirt-back" }) BlockLibrary.Insert(p, block);
        foreach (var (hip, ease) in new[] { (100, 4.0), (96, 8.0) })
        {
            ProjectEditor.SetMeasurement(p, "hip", hip);
            ProjectEditor.SetVariable(p, "hipEase", ease.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var ev = ProjectEvaluator.Evaluate(p);
            Assert.Equal(hip + ease, 2 * ev.Pieces.Sum(x => x.Points["H"].X), 3);
            foreach (var piece in ev.Pieces)
            {
                Vec2 Start(int e) => (piece.Edges[e].Points[1] - piece.Edges[e].Points[0]).Normalized;
                Vec2 End(int e) => (piece.Edges[e].Points[^1] - piece.Edges[e].Points[^2]).Normalized;
                Assert.True(Math.Abs(Start(0).Y) < 0.03, "the waist leaves the fold at a right angle");
                Assert.True(Math.Abs(Vec2.Dot(End(0), Start(1))) < 0.05, "the waist meets the side at a right angle");
                Assert.True(Vec2.Dot(End(1), Start(2)) > 0.998, "the side runs through the hip point without a bend");
                Assert.Equal(0, Assert.Single(Darts.Find(piece)).Edge);
            }
        }
    }

    [Fact]
    public void FacingFollowsThePieceInEverySize()
    {
        var p = SampleLibrary.Load("womens-shift-dress");
        var neck = ProjectEditor.FacingFromEdges(p, "front", [0], "5");
        var armhole = ProjectEditor.FacingFromEdges(p, "front", [2], "4");
        var allInOne = ProjectEditor.FacingFromEdges(p, "back", [0, 1, 2], "5", "Odszycie");
        Assert.True(neck.CutOnFold);
        Assert.Contains(neck.Outline, s => s.IsFold);
        Assert.True(allInOne.MirroredPair);
        foreach (var profile in p.Profiles)
        {
            var ev = PatternCheck.EvaluateSize(p, profile);
            Assert.Empty(ev.AllErrors);
            foreach (var (facing, source, edges, width) in new[] { (neck, "front", new[] { 0 }, 5.0), (armhole, "front", [2], 4.0), (allInOne, "back", [0, 1, 2], 5.0) })
            {
                var (made, src) = (ev.Piece(facing.Id)!, ev.Piece(source)!);
                for (var i = 0; i < edges.Length; i++) Assert.Equal(src.Edges[edges[i]].Length, made.Edges[i].Length, 6);
                // the free edge runs at the width of the facing from the faced edge
                var faced = edges.SelectMany(e => src.Edges[e].Points).ToList();
                foreach (var free in made.Edges.Skip(edges.Length + 1).Take(edges.Length))
                    foreach (var q in free.Points)
                        Assert.InRange(Enumerable.Range(0, faced.Count - 1).Min(i => Away(q, faced[i], faced[i + 1])), width - 0.6, width + 0.6);
                // the ends lie on the piece, so the shoulders of front and back meet
                Assert.Equal(0, Away(made.Edges[edges.Length].Points[^1], src.Edges[edges[^1] + 1].Points[0], src.Edges[edges[^1] + 1].Points[^1]), 3);
            }
        }
        Assert.Empty(PatternCheck.Run(p));
    }

    private static double Away(Vec2 p, Vec2 a, Vec2 b)
    {
        var d = b - a;
        var t = Math.Clamp(Vec2.Dot(p - a, d) / Math.Max(1e-12, Vec2.Dot(d, d)), 0, 1);
        return Vec2.Distance(p, a + d * t);
    }

    [Fact]
    public void ImpossibleFacingsAreRefused()
    {
        var p = SampleLibrary.Load("womens-shift-dress");
        foreach (var (edges, width) in new[] { (new[] { 7 }, "4"), ([0, 2], "4"), ([], "4"), ([0], "0"), ([0], "14"), ([0, 1, 2, 3, 4, 5, 6], "4"), ([99], "4"), ([0], "5 +") })
            Assert.Throws<EditException>(() => ProjectEditor.FacingFromEdges(SampleLibrary.Load("womens-shift-dress"), "front", edges, width));
        Assert.Empty(PatternCheck.Run(p));
    }

    [Fact]
    public void DifferentAllowancesOnASeamAreReported()
    {
        var p = SampleLibrary.Load("mens-tshirt");
        p.FindPiece("back")!.Outline[3].SeamAllowance = "1.5";
        var issue = Assert.Single(PatternCheck.Run(p));
        Assert.Equal(IssueKind.SeamAllowance, issue.Kind);
        Assert.False(issue.IsError);
        Assert.True(issue.AllSizes);
        Assert.Contains("1.5", issue.Message);
        Assert.Equal(p.Seams.Single(s => s.Name == "Boki").Id, issue.SeamId);
    }

    [Fact]
    public void BookletHasTheFitTable()
    {
        var p = SampleLibrary.Load("mens-tshirt");
        var ev = PatternCheck.EvaluateSize(p, p.FindProfile("M"));
        var without = BookletExporter.Export(ev, new BookletOptions { Language = "pl", Illustrations = false }).ToBytes().Length;
        p.Seams.Clear();
        Assert.True(without > BookletExporter.Export(PatternCheck.EvaluateSize(p, p.FindProfile("M")), new BookletOptions { Language = "pl", Illustrations = false }).ToBytes().Length);
    }

    // ---------------- dresses with a waist seam, trousers with pockets

    /// <summary>A dress of four panels: bodice to the waist, skirt below it. The side is one long seam or one seam per part.</summary>
    private static Project Dress(bool oneSideSeam)
    {
        var p = ProjectTemplates.Blank(false, "women");
        ProjectEditor.AddMaterial(p, "Linen", FabricTypes.Linen, "#224466", 200, "m");
        foreach (var (block, id) in new[] { ("bodice-front", "bf"), ("bodice-back", "bb"), ("skirt", "sf"), ("skirt-back", "sb") }) BlockLibrary.Insert(p, block).Id = id;
        ProjectEditor.SetVariable(p, "length", "backLength + 1");
        var ev = ProjectEvaluator.Evaluate(p);
        // side edges by their label-free geometry: the ones that run down along the greatest x
        int Side(string id, double from)
        {
            var piece = ev.Piece(id)!;
            var x = piece.SeamLine.Max(q => q.X);
            return Enumerable.Range(0, piece.Edges.Count).First(i => piece.Edges[i].Points is var q && !piece.Edges[i].Source.IsFold && q[^1].Y - q[0].Y > 12 && Math.Min(q[0].X, q[^1].X) > x * 0.6 && q[0].Y > from);
        }
        int Lowest(string id) => ev.Piece(id)!.Edges.Select((e, i) => (Y: e.Points.Average(q => q.Y), i)).Max().i;
        var (bodice, skirt) = (Side("bf", 5), Side("sf", -5));
        var side = ProjectEditor.AddSeam(p, "bf", bodice, "bb", Side("bb", 5));
        if (oneSideSeam)
        {
            ProjectEditor.AddSeamEdge(p, side.Id, true, "sf", skirt);
            ProjectEditor.AddSeamEdge(p, side.Id, false, "sb", skirt);
        }
        else ProjectEditor.AddSeam(p, "sf", skirt, "sb", skirt);
        var hip = ProjectEditor.AddSeam(p, "sf", skirt + 1, "sb", skirt + 1);
        ProjectEditor.AddSeam(p, "bf", Lowest("bf"), "sf", 0);
        ProjectEditor.AddSeam(p, "bb", Lowest("bb"), "sb", 0);
        return p;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADressWithAWaistSeamIsMeasuredInItsOwnPlaces(bool oneSideSeam)
    {
        var p = Dress(oneSideSeam);
        var ev = ProjectEvaluator.Evaluate(p);
        var rows = FitReport.Run(p, "en")[^1].Rows;
        var chest = rows.Single(r => r.Point == FitPoint.Chest);
        var hips = rows.Single(r => r.Point == FitPoint.Hip);
        // the chest belongs to the bodice and the hips to the skirt
        var quarter = ProjectEvaluator.EvaluateFormula(p, "chest/4 + ease");
        Assert.Equal(4 * quarter, chest.Garment!.Value, 1.0);
        Assert.Equal(2 * (ev.Piece("sf")!.Points["H"].X + ev.Piece("sb")!.Points["H"].X), hips.Garment!.Value, 3.0);
        Assert.Contains(rows, r => r.Point == FitPoint.Waist && r.Garment is > 60 and < 110);
    }

    [Fact]
    public void ThePlaceWithoutASideSeamIsNamed()
    {
        var p = Dress(false);
        // the skirt is not sewn at the side yet
        p.Seams.RemoveAll(s => s.PieceA == "sf" && s.PieceB == "sb");
        var hips = FitReport.Run(p, "en")[^1].Rows.Single(r => r.Point == FitPoint.Hip);
        Assert.Equal(FitVerdict.CannotTell, hips.Verdict);
        Assert.Contains("side seam", hips.Note);
    }

    [Fact]
    public void TheInseamIsNeverTheSideSeam()
    {
        var p = SampleLibrary.Load("mens-chinos");
        var before = FitReport.Run(p, "en")[^1].Rows.Single(r => r.Point == FitPoint.Hip);
        Assert.NotNull(before.Garment);
        var legs = p.Pieces.Where(x => x.Placement.Region.StartsWith("leg")).Select(x => x.Id).ToHashSet();
        var ev = ProjectEvaluator.Evaluate(p);
        // only the inseam is left between front and back
        p.Seams.RemoveAll(s => s.PieceA != s.PieceB && legs.Contains(s.PieceA) && legs.Contains(s.PieceB) && !LegOutline.Of(ev.Piece(s.PieceA)!)!.Value.Inseam.Contains(s.EdgeA));
        Assert.Contains(p.Seams, s => s.PieceA != s.PieceB && legs.Contains(s.PieceA) && legs.Contains(s.PieceB));
        var after = FitReport.Run(p, "en")[^1];
        Assert.DoesNotContain(after.Rows, r => r.Point is FitPoint.Hip or FitPoint.Waist && r.Garment != null);
        Assert.Contains("side seam", after.Note);
    }

    // ---------------- facings

    [Fact]
    public void AnArmholeFacingOfAPieceOnTheFoldIsCutTwice()
    {
        var p = SampleLibrary.Load("womens-shift-dress");
        Assert.Contains(p.FindPiece("front")!.Outline, s => s.IsFold);
        var armhole = ProjectEditor.FacingFromEdges(p, "front", [2], "4");
        Assert.Equal((2, true, false), (armhole.CutCount, armhole.MirroredPair, armhole.CutOnFold));
        var neck = ProjectEditor.FacingFromEdges(p, "front", [0], "5");
        Assert.Equal((1, false, true), (neck.CutCount, neck.MirroredPair, neck.CutOnFold));
    }

    [Fact]
    public void AFacingBesideAStraightContinuationEndsSquare()
    {
        // the edge beside the faced one goes on almost straight
        var p = new Project();
        ProjectEditor.AddMaterial(p, "Cotton", FabricTypes.Cotton, "#224466", 140, "m");
        ProjectEditor.AddPiece(p, "Panel", "m", "panel");
        foreach (var (name, x, y) in new[] { ("A", "0", "0"), ("B", "20", "0"), ("C", "40", "1"), ("D", "40", "40"), ("E", "0", "40") }) ProjectEditor.SetPoint(p, "panel", name, x, y);
        ProjectEditor.SetOutlineFromPoints(p, "panel", ["A", "B", "C", "D", "E"]);
        var facing = ProjectEditor.FacingFromEdges(p, "panel", [0], "4");
        var line = ProjectEvaluator.Evaluate(p).Piece(facing.Id)!.SeamLine;
        Assert.InRange(line.Max(q => q.X), 19.9, 20.5);
        Assert.Equal(80, Math.Abs(Polygon.SignedArea(line)), 2.0);
    }
}

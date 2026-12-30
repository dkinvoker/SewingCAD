using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Geometry;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>Size tables, waistbands, slanted pockets, flies and cut corners.</summary>
public static class AssistantTests
{
    private static Project New(string language, string audience = "men", params string[] blocks)
    {
        var p = ProjectTemplates.Blank(language == "pl", audience);
        foreach (var b in blocks) BlockLibrary.Insert(p, b);
        SizeTables.Add(p, SizeTables.For(p));
        return p;
    }

    /// <summary>Trousers from the blocks, with their four seams.</summary>
    private static (Project P, Piece Front, Piece Back) Trousers(string language = "en")
    {
        var p = New(language, "men", "trouser-front", "trouser-back");
        var (front, back) = (p.Pieces[0], p.Pieces[1]);
        var ev = ProjectEvaluator.Evaluate(p);
        var (cf, inseam) = LegOutline.Of(ev.Piece(front.Id)!)!.Value;
        var n = front.Outline.Count;
        var sides = Enumerable.Range(0, n).Where(i => !cf.Contains(i) && !inseam.Contains(i) && Steep(ev.Piece(front.Id)!, i)).ToList();
        Sew(sides, front, back, "side");
        Sew([.. inseam], front, back, "inseam");
        Sew([.. cf], front, front, "front crotch");
        Sew([.. cf], back, back, "back crotch");
        return (p, front, back);

        static bool Steep(EvaluatedPiece x, int i) => x.Edges[i].Points is var q && Math.Abs(q[^1].Y - q[0].Y) > Math.Abs(q[^1].X - q[0].X);
        void Sew(List<int> edges, Piece a, Piece b, string name)
        {
            if (a == b)
            {
                foreach (var e in edges) ProjectEditor.AddSeam(p, a.Id, e, a.Id, e, name: name);
                return;
            }
            var seam = ProjectEditor.AddSeam(p, a.Id, edges[0], b.Id, edges[0], name: name);
            foreach (var e in edges.Skip(1))
            {
                ProjectEditor.AddSeamEdge(p, seam.Id, true, a.Id, e);
                ProjectEditor.AddSeamEdge(p, seam.Id, false, b.Id, e);
            }
        }
    }

    private static int Waist(Project p, Piece piece)
    {
        var made = ProjectEvaluator.Evaluate(p).Piece(piece.Id)!;
        return Enumerable.Range(0, made.Edges.Count).MinBy(i => made.Edges[i].Points.Average(q => q.Y));
    }

    private static string SideCorner(Project p, Piece piece) => ProjectEditor.PocketCorner(ProjectEvaluator.Evaluate(p).Piece(piece.Id)!, Waist(p, piece))!;

    private static (double Width, double Height) Size(this List<Vec2> line) => (line.Max(q => q.X) - line.Min(q => q.X), line.Max(q => q.Y) - line.Min(q => q.Y));

    private static IEnumerable<EvaluatedProject> Sizes(Project p) => p.Profiles.Select(x => PatternCheck.EvaluateSize(p, x));

    private static void NoIssues(Project p) => Assert.Empty(PatternCheck.Run(p).Select(i => $"{string.Join(' ', i.Sizes)}: {i.Message}"));

    // ---------------- sizes

    [Theory]
    [InlineData("womens-shift-dress", SizeTables.Women)]
    [InlineData("womens-a-line-skirt", SizeTables.Women)]
    [InlineData("mens-shirt", SizeTables.Men)]
    [InlineData("mens-chinos", SizeTables.Men)]
    [InlineData("kids-rocket-tee", SizeTables.Children)]
    public static void TheTablesHaveTheSizesOfTheSamples(string id, string table)
    {
        var p = SampleLibrary.Load(id);
        Assert.Equal(table, SizeTables.For(p));
        var checkedSizes = 0;
        foreach (var profile in p.Profiles.Where(x => SizeTables.SizesOf(table).Contains(x.Name)))
        {
            var values = SizeTables.Values(table, profile.Name);
            foreach (var (name, value) in profile.Values)
                if (values.TryGetValue(NameLocalizer.Translate(name, "en"), out var expected)) Assert.Equal(expected, value, 6);
            checkedSizes++;
        }
        Assert.True(checkedSizes > 1);
    }

    [Theory]
    [InlineData("en", "women", 10)]
    [InlineData("pl", "men", 7)]
    [InlineData("pl", "kids", 15)]
    public static void EveryMeasurementOfANewProjectIsGraded(string language, string audience, int count)
    {
        var p = New(language, audience);
        Assert.Equal(count, p.Profiles.Count);
        Assert.All(p.Profiles, x => Assert.Equal(p.Measurements.Count, x.Values.Count));
        // bodies grow from size to size
        var chest = p.Profiles.Select(x => x.Values.Single(v => NameLocalizer.Translate(v.Key, "en") == "chest").Value).ToList();
        Assert.Equal(chest.Order(), chest);
        NoIssues(p);
    }

    [Fact]
    public static void AddingSizesKeepsWhatIsThere()
    {
        var p = ProjectTemplates.Blank(false, "women");
        ProjectEditor.SetMeasurement(p, "elbow", 30);
        ProjectEditor.SetProfile(p, "40", new Dictionary<string, double> { ["chest"] = 93 });
        ProjectEditor.SetProfile(p, "Anna", new Dictionary<string, double> { ["chest"] = 91 });
        var done = SizeTables.Add(p, SizeTables.Women, ["42", "40", "36"]);
        Assert.Equal(["36", "42"], done.Added);
        Assert.Equal(["40"], done.Kept);
        Assert.Equal(["elbow"], done.Unmatched);
        Assert.Equal(93, p.FindProfile("40")!.Values["chest"]);
        Assert.Equal(["36", "40", "42"], p.Profiles.Select(x => x.Name).Where(x => x != "Anna"));
        Assert.Contains("3XL", Assert.Throws<EditException>(() => { SizeTables.Add(p, SizeTables.Men, ["40"]); }).Message);
        Assert.Equal(["XXL"], SizeTables.Add(p, SizeTables.Men, ["2xl"]).Added);
    }

    // ---------------- cut corners, set_outline, add_segment

    [Fact]
    public static void ACornerIsCutAtTheSameDistancesInEverySize()
    {
        var p = SampleLibrary.Load("mens-tshirt");
        var before = p.Seams.Select(s => s.AllEdges().Select(e => p.FindPiece(e.Piece)!.Outline[e.Edge]).ToList()).ToList();
        var front = p.FindPiece("front")!;
        // between a curve and a straight edge
        var at = front.Outline.FindIndex(s => s.Kind != SegmentKind.Line && !front.Outline[(front.Outline.IndexOf(s) + front.Outline.Count - 1) % front.Outline.Count].IsFold);
        var corner = front.Outline[at].From;
        var edge = ProjectEditor.CutCorner(p, "front", corner, "2", "3.5", "slanted");
        var old = SampleLibrary.Load("mens-tshirt");
        foreach (var profile in p.Profiles)
        {
            var (now, was) = (PatternCheck.EvaluateSize(p, profile).Piece("front")!, PatternCheck.EvaluateSize(old, profile).Piece("front")!);
            Assert.Equal(was.Edges[at].Length - 3.5, now.Edges[edge + 1].Length, 0.02);
            Assert.Equal(was.Edges[(at + was.Edges.Count - 1) % was.Edges.Count].Length - 2, now.Edges[(edge + now.Edges.Count - 1) % now.Edges.Count].Length, 0.02);
            // the curve that is left lies on the old one
            Assert.All(now.Edges[edge + 1].Points, q => Assert.True(was.Edges[at].Points.Zip(was.Edges[at].Points.Skip(1)).Min(s => Distance(q, s.First, s.Second)) < 0.02));
        }
        Assert.Equal(before, p.Seams.Select(s => s.AllEdges().Select(e => p.FindPiece(e.Piece)!.Outline[e.Edge]).ToList()).ToList());
        Assert.Throws<EditException>(() => { ProjectEditor.CutCorner(p, "front", corner, "2", "2"); });
        Assert.Throws<EditException>(() => { ProjectEditor.CutCorner(p, "front", front.Outline[edge].From, "500", "1"); });

        static double Distance(Vec2 q, Vec2 a, Vec2 b)
        {
            var d = b - a;
            var t = d.Length < 1e-9 ? 0 : Math.Clamp(Vec2.Dot(q - a, d) / Vec2.Dot(d, d), 0, 1);
            return Vec2.Distance(q, a + d * t);
        }
    }

    [Fact]
    public static void ANewOutlineKeepsTheEdgesThatStay()
    {
        var p = SampleLibrary.Load("mens-tshirt");
        var front = p.FindPiece("front")!;
        var curves = front.Outline.Where(s => s.Kind != SegmentKind.Line).ToList();
        var sewn = p.Seams.Select(s => s.AllEdges().Select(e => p.FindPiece(e.Piece)!.Outline[e.Edge]).ToList()).ToList();
        var names = front.Outline.Select(s => s.From).ToList();
        var last = front.Outline[^2];
        ProjectEditor.SetPoint(p, "front", "X", $"({last.From}.x + {last.To}.x)/2", $"({last.From}.y + {last.To}.y)/2 + 1");
        names.Insert(names.IndexOf(last.To), "X");
        ProjectEditor.SetOutlineFromPoints(p, "front", names);
        Assert.All(curves.Where(s => s != last), s => Assert.Contains(s, front.Outline));
        foreach (var (seam, was) in p.Seams.Zip(sewn))
            foreach (var (now, then) in seam.AllEdges().Select(e => p.FindPiece(e.Piece)!.Outline[e.Edge]).Zip(was))
                if (then != last) Assert.Same(then, now);
        // the other way round the curves are the same curves
        var shape = ProjectEvaluator.Evaluate(p).Piece("front")!.SeamLine;
        ProjectEditor.SetOutlineFromPoints(p, "front", Enumerable.Reverse(names).ToList());
        var turned = ProjectEvaluator.Evaluate(p).Piece("front")!.SeamLine;
        Assert.Equal(Math.Abs(Polygon.SignedArea(shape)), Math.Abs(Polygon.SignedArea(turned)), 3);
    }

    [Fact]
    public static void AnEdgeIsInsertedBetweenTwoOthers()
    {
        var p = TestProjects.Skirt();
        var seam = ProjectEditor.AddSeam(p, "front", 1, "front", 3);
        ProjectEditor.SetPoint(p, "front", "B1", "B.x - 4", "0");
        ProjectEditor.SetPoint(p, "front", "B2", "B.x", "15");
        ProjectEditor.AddSegment(p, "front", "B1", "B2", index: 1);
        Assert.Equal(["A-B1", "B1-B2", "B2-C", "C-D", "D-A"], p.Pieces[0].Outline.Select(s => $"{s.From}-{s.To}"));
        Assert.Equal((2, 4), (seam.EdgeA, seam.EdgeB));
        Assert.Throws<EditException>(() => ProjectEditor.AddSegment(p, "front", "B1", "B2", index: 9));
    }

    // ---------------- waistband

    [Theory]
    [InlineData(WaistbandOpening.Front, "en")]
    [InlineData(WaistbandOpening.Back, "pl")]
    [InlineData(WaistbandOpening.Side, "en")]
    [InlineData(WaistbandOpening.None, "pl")]
    public static void AWaistbandIsAsLongAsTheWaistWithItsDartsClosed(WaistbandOpening opening, string language)
    {
        var p = New(language, "women", "skirt", "skirt-back");
        var (front, back) = (p.Pieces[0], p.Pieces[1]);
        var made = ProjectEvaluator.Evaluate(p);
        var side = Enumerable.Range(0, front.Outline.Count).First(i => i != Waist(p, front) && made.Piece(front.Id)!.Edges[i].Points[0] is var a && a.X > 5 && a.Y < 3 && made.Piece(front.Id)!.Edges[i].Points[^1].X > 5);
        ProjectEditor.AddSeam(p, front.Id, side, back.Id, side);
        ProjectEditor.AddSeam(p, front.Id, side + 1, back.Id, side + 1); // the side below the hips
        var edges = ProjectEditor.EdgesAround(p, front.Id, Waist(p, front));
        Assert.Equal([(front.Id, Waist(p, front)), (back.Id, Waist(p, back))], edges.OrderBy(e => e.Piece != front.Id));

        var closed = opening == WaistbandOpening.None;
        var band = ProjectEditor.AddWaistband(p, edges, new WaistbandSpec("3.5", "3") { Opening = opening });
        foreach (var ev in Sizes(p))
        {
            double Sewn(Piece x) => Darts.SewnLength(ev.Piece(x.Id)!, Waist(p, x));
            var width = ev.Piece(band.Id)!.SeamLine.Size().Width;
            Assert.Equal(2 * (Sewn(front) + Sewn(back)) + (closed ? 0 : 3), width, 0.05);
            Assert.Equal(7, ev.Piece(band.Id)!.SeamLine.Size().Height, 0.001);
            // the notch of the first side seam
            var notch = ev.Piece(band.Id)!.Points["N1"].X;
            Assert.Equal(opening switch { WaistbandOpening.Front => 3 + Sewn(front), WaistbandOpening.Back => 3 + Sewn(back), WaistbandOpening.Side => 3 + Sewn(front), _ => Sewn(back) }, notch, 0.05);
        }
        Assert.Empty(PatternCheck.Run(p).Select(i => i.Message));
        // higher later on
        var height = p.Variables.Last(v => v.Name.EndsWith(language == "pl" ? "_wys" : "_height"));
        ProjectEditor.SetVariable(p, height.Name, "5");
        Assert.Equal(10, ProjectEvaluator.Evaluate(p).Piece(band.Id)!.SeamLine.Size().Height, 0.001);
    }

    // ---------------- pocket and fly

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public static void ASlantedPocketFollowsTheFrontInEverySize(string language)
    {
        var (p, front, back) = Trousers(language);
        var was = Sizes(p).Select(ev => (Area: Math.Abs(Polygon.SignedArea(ev.Piece(front.Id)!.SeamLine)), Fit: FitReport.Run(p, "en")[0].Rows.Count)).ToList();
        var fit = FitReport.Run(p, "en").SelectMany(s => s.Rows.Select(r => (s.Size, r.Point, r.Garment))).ToList();
        var issues = PatternCheck.Run(p).Count;
        var made = ProjectEditor.AddSlantPocket(p, front.Id, SideCorner(p, front), new SlantPocketSpec());
        Assert.Empty(PatternCheck.Run(p).Skip(issues).Select(i => i.Message));
        var n = 0;
        foreach (var ev in Sizes(p))
        {
            Assert.Empty(ev.AllErrors);
            var (f, facing, upper, under) = (ev.Piece(front.Id)!, ev.Piece(made.Facing.Id)!, ev.Piece(made.UpperBag.Id)!, ev.Piece(made.UnderBag.Id)!);
            // the opening matches the bag; the facing brings back the corner and reaches 3 cm under the front
            Assert.Equal(f.Edges[made.Opening].Length, upper.Edges[1].Length, 0.02);
            var area = Math.Abs(Polygon.SignedArea(facing.SeamLine));
            var missing = was[n++].Area - Math.Abs(Polygon.SignedArea(f.SeamLine));
            Assert.InRange(missing, 25, 45);
            Assert.InRange(area, missing + 40, missing + 90);
            Assert.InRange(under.SeamLine.Size().Height, 26, 33);
            Assert.InRange(under.SeamLine.Size().Width, 9.5, 25);
        }
        // the garment is as wide as it was
        var after = FitReport.Run(p, "en").SelectMany(s => s.Rows.Select(r => (s.Size, r.Point, r.Garment))).ToList();
        Assert.Equal(fit.Count, after.Count);
        Assert.All(fit.Zip(after), x => Assert.Equal(x.First.Garment!.Value, x.Second.Garment!.Value, 0.3));
        // a waistband made afterwards goes on over the facing
        var around = ProjectEditor.EdgesAround(p, front.Id, Waist(p, front));
        Assert.Equal([front.Id, made.Facing.Id, back.Id], around.Select(e => e.Piece).OrderBy(x => x == front.Id ? 0 : x == back.Id ? 2 : 1));
        // deeper later on
        ProjectEditor.SetVariable(p, language == "pl" ? "kieszeń_wejście" : "pocket_opening", "15");
        Assert.All(Sizes(p), ev => Assert.Empty(ev.AllErrors));
        Assert.Empty(PatternCheck.Run(p).Skip(issues).Select(i => i.Message));
    }

    /// <summary>The facing reaches under the front; in 3D it ends at the opening, so that no cloth lies double there.</summary>
    [Fact]
    public static void ThePocketFacingFillsTheOpeningIn3D()
    {
        var (p, front, _) = Trousers();
        var made = ProjectEditor.AddSlantPocket(p, front.Id, SideCorner(p, front), new SlantPocketSpec());
        var drape = Drape.GarmentDrape.Simulate(p);
        var pieces = drape.Pieces.Where(x => x.Instance.Piece.Source.Id == made.Facing.Id).ToList();
        Assert.Equal(2, pieces.Count);
        foreach (var facing in pieces)
        {
            // at the side of the body, not at the centre front, and as large as the corner that was cut off
            Assert.All(facing.Positions, q => Assert.True(q.X * facing.Instance.Side > 8, $"{q}"));
            Assert.InRange(Math.Abs(Polygon.SignedArea(facing.Instance.Piece.SeamLine)), 20, 45);
        }
        Assert.Equal(6, p.FindPiece(made.Facing.Id)!.Outline.Count);
    }

    [Fact]
    public static void ImpossiblePocketsAreRefused()
    {
        var (p, front, _) = Trousers();
        var corner = SideCorner(p, front);
        foreach (var spec in new[] { new SlantPocketSpec("30"), new SlantPocketSpec(Down: "200"), new SlantPocketSpec(BagDepth: "18"), new SlantPocketSpec(BagWidth: "5") })
            Assert.Throws<EditException>(() => { ProjectEditor.AddSlantPocket(ProjectSerializer.Clone(p), front.Id, corner, spec); });
        Assert.Throws<EditException>(() => { ProjectEditor.AddSlantPocket(ProjectSerializer.Clone(p), front.Id, "nowhere", new SlantPocketSpec()); });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public static void AFlyEndsWhereTheCentreSeamBegins(string language)
    {
        var (p, front, _) = Trousers(language);
        var ev0 = ProjectEvaluator.Evaluate(p);
        var crotch = LegOutline.Of(ev0.Piece(front.Id)!)!.Value.Centre;
        var edge = crotch.MinBy(i => ev0.Piece(front.Id)!.Edges[i].Points.Average(q => q.Y));
        var was = Sizes(p).Select(ev => crotch.Sum(i => ev.Piece(front.Id)!.Edges[i].Length)).ToList();
        var made = ProjectEditor.AddZipFly(p, front.Id, edge, "14", "4");
        var n = 0;
        foreach (var ev in Sizes(p))
        {
            Assert.Empty(ev.AllErrors);
            var f = ev.Piece(front.Id)!;
            var sewn = p.Seams.Where(s => s.IsSelfSeam() && s.PieceA == front.Id).SelectMany(s => s.SideA()).Sum(e => f.Edges[e.Edge].Length);
            Assert.Equal(was[n++] - 14, sewn, 0.03);
            // the facing lies on the front, 1.5 cm longer than the opening
            Assert.InRange(ev.Piece(made.Facing.Id)!.SeamLine.Size().Height, 15, 17);
            Assert.Equal((9.0, 16.0), (Math.Round(ev.Piece(made.Shield.Id)!.SeamLine.Size().Width, 3), Math.Round(ev.Piece(made.Shield.Id)!.SeamLine.Size().Height, 3)));
        }
        Assert.Contains(FitReport.Run(p, "en")[0].Rows, r => r.Point == FitPoint.WaistOpening && !r.IsProblem);
        Assert.Throws<EditException>(() => ProjectEditor.AddZipFly(p, front.Id, 0));
    }
}

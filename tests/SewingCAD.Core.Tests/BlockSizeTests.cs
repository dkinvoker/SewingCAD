using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>Every block in every size of the tables, and zips, flies and waistbands made on them.</summary>
public static class BlockSizeTests
{
    private static readonly string[] Audiences = ["women", "men", "kids"];
    private static readonly string[] Bottoms = ["skirt", "trouser", "circle-skirt-full", "circle-skirt-three-quarter", "circle-skirt-half", "circle-skirt-quarter"];

    public static TheoryData<string, string> Garments()
    {
        var data = new TheoryData<string, string>();
        foreach (var a in Audiences)
            foreach (var g in Bottoms.Append("bodice")) data.Add(a, g);
        return data;
    }

    public static TheoryData<string> Skirts() => new(Bottoms.Where(b => b != "trouser"));

    /// <summary>Front and back of a garment sewn together, in all sizes of its audience.</summary>
    private static Project Make(string audience, string garment, string language = "en")
    {
        var p = ProjectTemplates.Blank(language == "pl", audience);
        var blocks = garment switch
        {
            "skirt" => new[] { "skirt", "skirt-back" },
            "trouser" => ["trouser-front", "trouser-back"],
            "bodice" => ["bodice-front", "bodice-back", "sleeve"],
            _ => [garment],
        };
        foreach (var b in blocks) BlockLibrary.Insert(p, b);
        void Sew(int a, int b, params (int A, int B)[] edges)
        {
            var seam = ProjectEditor.AddSeam(p, p.Pieces[a].Id, edges[0].A, p.Pieces[b].Id, edges[0].B);
            foreach (var (x, y) in edges.Skip(1))
            {
                ProjectEditor.AddSeamEdge(p, seam.Id, true, p.Pieces[a].Id, x);
                ProjectEditor.AddSeamEdge(p, seam.Id, false, p.Pieces[b].Id, y);
            }
        }
        if (garment == "skirt") Sew(0, 1, (1, 1), (2, 2));
        if (garment == "trouser")
        {
            Sew(0, 1, (1, 1), (2, 2), (3, 3));
            Sew(0, 1, (5, 5), (6, 6));
            foreach (var i in new[] { 0, 1 })
                foreach (var e in new[] { 7, 8 }) ProjectEditor.AddSeam(p, p.Pieces[i].Id, e, p.Pieces[i].Id, e);
        }
        if (garment == "bodice")
        {
            Sew(0, 1, (1, 1));
            Sew(0, 1, (3, 3));
            Sew(2, 1, (0, 2));
            Sew(2, 0, (1, 2));
        }
        SizeTables.Add(p, SizeTables.For(p));
        return p;
    }

    private static int Waist(Project p, Piece piece) => Assert.Single(WaistEdge.Of(ProjectEvaluator.Evaluate(p).Piece(piece.Id)!));

    /// <summary>The first edge that takes a zip and is no fold: the side.</summary>
    private static int Side(Project p, Piece piece)
    {
        var made = ProjectEvaluator.Evaluate(p).Piece(piece.Id)!;
        return Enumerable.Range(0, made.Edges.Count).First(i => !made.Edges[i].Source.IsFold && ProjectEditor.ZipProblem(p, made, i) == null);
    }

    private static List<string> Issues(Project p) => PatternCheck.Run(p)
        // a long circle skirt really is wider than the fabric in the largest sizes
        .Where(i => !(i.Message.Contains("circle") && i.Message.Contains("than the fabric"))).Select(i => $"{string.Join(' ', i.Sizes)}: {i.Message}").ToList();

    [Theory]
    [MemberData(nameof(Garments))]
    public static void EveryBlockFitsEverySizeOfItsTable(string audience, string garment)
    {
        var p = Make(audience, garment);
        Assert.Empty(Issues(p));
        foreach (var size in FitReport.Run(p, "en"))
        {
            // nothing opens yet: a woven bodice needs a slit, a skirt a zip
            var rows = size.Rows.Where(r => !r.IsOpening).ToList();
            Assert.Contains(rows, r => r.Point == FitPoint.Hip);
            Assert.All(rows, r => Assert.True(!r.IsProblem && r.Verdict != FitVerdict.CannotTell, $"{size.Size} {r.Point}: {r.Ease} {r.Note}"));
            if (garment == "bodice") continue;
            Assert.InRange(rows.Single(r => r.Point == FitPoint.Waist).Ease!.Value, 0.9, garment == "trouser" ? 2 : 2.7);
            Assert.True(rows.Single(r => r.Point == FitPoint.Hip).Ease >= 3.9, $"{size.Size}: {rows.Single(r => r.Point == FitPoint.Hip).Ease}");
        }
    }

    [Theory]
    [MemberData(nameof(Garments))]
    public static void TheWaistIsFoundOnEveryBlockAndClosedWithAZip(string audience, string garment)
    {
        var p = Make(audience, garment);
        if (garment == "bodice")
        {
            Assert.All(ProjectEvaluator.Evaluate(p).Pieces, x => Assert.Empty(WaistEdge.Of(x)));
            return;
        }
        var (front, back) = (p.Pieces[0], p.Pieces[1]);
        if (garment == "trouser") ProjectEditor.AddZipFly(p, front.Id, 8);
        else ProjectEditor.AddZip(p, front.Id, Side(p, front));
        var waist = ProjectEditor.EdgesAround(p, front.Id, Waist(p, front));
        Assert.Equal([(front.Id, Waist(p, front)), (back.Id, Waist(p, back))], waist.OrderBy(e => e.Piece != front.Id));
        var opening = garment == "trouser" ? WaistbandOpening.Front : WaistbandOpening.Side;
        Assert.Equal(opening, ProjectEditor.OpeningOf(p, waist));
        Assert.Null(ProjectEditor.OpeningWarning(p, waist, opening));
        ProjectEditor.AddWaistband(p, waist, new WaistbandSpec());
        Assert.Empty(Issues(p));
        Assert.All(FitReport.Run(p, "en").SelectMany(s => s.Rows.Select(r => (s.Size, Row: r))), x => Assert.False(x.Row.IsProblem || x.Row.Verdict == FitVerdict.CannotTell, $"{x.Size} {x.Row.Point}: {x.Row.Note}"));
    }

    // ---------------- zips

    [Theory]
    [MemberData(nameof(Skirts))]
    public static void AZipOnTheFoldOpensTheCentreBack(string garment)
    {
        var p = Make("women", garment);
        var back = p.Pieces[1];
        var fold = back.Outline.FindIndex(s => s.IsFold);
        var was = p.Profiles.Select(x => PatternCheck.EvaluateSize(p, x).Piece(back.Id)!).Select(x => (x.Area, Centre: x.Edges[fold].Length)).ToList();
        var made = ProjectEditor.AddZip(p, back.Id, fold, "18");
        Assert.False(made.AtSide);
        Assert.False(back.CutOnFold || back.Outline.Any(s => s.IsFold));
        Assert.Equal((2, true), (back.CutCount, back.MirroredPair));
        Assert.Contains(made.End, back.Notches);
        var seam = Assert.Single(p.Seams, s => s.IsSelfSeam());
        foreach (var (ev, before) in p.Profiles.Select(x => PatternCheck.EvaluateSize(p, x)).Zip(was))
        {
            // the seam is left below the zip only, the piece keeps its shape
            Assert.Equal(before.Centre - 18, ev.Piece(back.Id)!.Edges[seam.EdgeA].Length, 0.02);
            Assert.Equal(before.Area, ev.Piece(back.Id)!.Area, 0.5);
        }
        Assert.Empty(Issues(p));
        Assert.Equal(18, BillOfMaterials.Compute(ProjectEvaluator.Evaluate(p)).Notions.Single().Size);
        var waist = ProjectEditor.EdgesAround(p, back.Id, Waist(p, back));
        Assert.Equal(WaistbandOpening.Back, ProjectEditor.OpeningOf(p, waist));
        Assert.Contains("zip", Assert.Throws<EditException>(() => { ProjectEditor.AddZip(p, back.Id, back.Outline.FindIndex(s => s.To == made.End || s.From == made.End && s.Label == "zip")); }).Message);
    }

    [Fact]
    public static void AZipAtTheSideIsMarkedOnBothPieces()
    {
        var p = Make("women", "skirt", "pl");
        var (front, back) = (p.Pieces[0], p.Pieces[1]);
        var seams = p.Seams.Select(s => s.AllEdges().ToList()).ToList();
        var made = ProjectEditor.AddZip(p, front.Id, 1, "16");
        Assert.True(made.AtSide);
        Assert.Equal(seams, p.Seams.Select(s => s.AllEdges().ToList()));
        foreach (var ev in p.Profiles.Select(x => PatternCheck.EvaluateSize(p, x)))
        {
            // the notches meet when the side is sewn
            double Down(Piece x)
            {
                var piece = ev.Piece(x.Id)!;
                var line = piece.Edges[1].Points;
                var at = piece.Points[x.Notches[^1]];
                var walked = 0.0;
                for (var i = 0; i + 1 < line.Count; i++)
                {
                    var step = Geometry.Vec2.Distance(line[i], line[i + 1]);
                    if (Math.Abs(Geometry.Vec2.Distance(line[i], at) + Geometry.Vec2.Distance(at, line[i + 1]) - step) < 0.001) return walked + Geometry.Vec2.Distance(line[i], at);
                    walked += step;
                }
                return -1;
            }
            Assert.Equal(16, Down(front), 0.05);
            Assert.Equal(16, Down(back), 0.05);
        }
        // the sleeve edge of a bodice, a hem and a side that is not sewn take no zip
        Assert.Throws<EditException>(() => { ProjectEditor.AddZip(p, front.Id, front.Outline.FindIndex(s => s.Label == "dół")); });
        var loose = ProjectTemplates.Blank(false, "women");
        BlockLibrary.Insert(loose, "skirt");
        Assert.Contains("Sew this edge", Assert.Throws<EditException>(() => { ProjectEditor.AddZip(loose, "skirt", 1); }).Message);
    }

    [Fact]
    public static void AWaistbandThatOpensWhereTheGarmentDoesNotIsReported()
    {
        var p = Make("women", "skirt");
        var waist = ProjectEditor.EdgesAround(p, "skirt", 0);
        Assert.Contains("fold", ProjectEditor.OpeningWarning(p, waist, WaistbandOpening.Front));
        Assert.Contains("no zip", ProjectEditor.OpeningWarning(p, waist, WaistbandOpening.Side));
        Assert.Null(ProjectEditor.OpeningWarning(p, waist, WaistbandOpening.None));
        ProjectEditor.AddZip(p, "skirt", 1);
        Assert.Contains("the zip is at the side", ProjectEditor.OpeningWarning(p, waist, WaistbandOpening.Front));
        // the overlap follows the zip
        var band = ProjectEditor.AddWaistband(p, waist, new WaistbandSpec());
        var ev = ProjectEvaluator.Evaluate(p);
        Assert.Equal(3 + Darts.SewnLength(ev.Piece("skirt")!, 0), ev.Piece(band.Id)!.Points["N1"].X, 0.05);
    }

    // ---------------- what an assistant refuses

    [Fact]
    public static void FliesAndPocketsGoOnlyWhereTheyBelongAndOnlyOnce()
    {
        var p = Make("men", "trouser");
        var front = p.Pieces[0];
        for (var e = 0; e < front.Outline.Count; e++)
        {
            var piece = ProjectEvaluator.Evaluate(p).Piece(front.Id)!;
            Assert.Equal(e == 8, ProjectEditor.FlyProblem(p, piece, e) == null);
            if (e != 8) Assert.Throws<EditException>(() => { ProjectEditor.AddZipFly(p, front.Id, e); });
        }
        Assert.Throws<EditException>(() => { ProjectEditor.AddZipFly(p, p.Pieces[1].Id, 8); });
        ProjectEditor.AddZipFly(p, front.Id, 8);
        var fly = front.Outline.FindIndex(s => s.Label == "fly");
        Assert.Contains("zip here already", Assert.Throws<EditException>(() => { ProjectEditor.AddZipFly(p, front.Id, fly); }).Message);

        Assert.Throws<EditException>(() => { ProjectEditor.AddSlantPocket(p, front.Id, "W0", new SlantPocketSpec()); });
        var pocket = ProjectEditor.AddSlantPocket(p, front.Id, "WS", new SlantPocketSpec());
        var corner = front.Outline[pocket.Opening].From;
        Assert.Contains("pocket at this corner already", Assert.Throws<EditException>(() => { ProjectEditor.AddSlantPocket(p, front.Id, corner, new SlantPocketSpec("2", "8", "10", "20")); }).Message);
        Assert.Equal(["Pocket bag – back", "Pocket bag – front"], new[] { pocket.UnderBag.Name, pocket.UpperBag.Name });
    }

    // ---------------- instructions

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public static void TheAssistantsWriteTheirStepsInTheSewingOrder(string language)
    {
        using var _ = Localization.CoreText.Use(language);
        var p = Make("men", "trouser", language);
        var front = p.Pieces[0];
        ProjectEditor.AddInstruction(p, "Cutting", "…");
        ProjectEditor.AddInstruction(p, "Sides", "…", [front.Id], [p.Seams[0].Id, p.Seams[1].Id]);
        ProjectEditor.AddInstruction(p, "Crotch", "…", [front.Id], p.Seams.Skip(2).Select(s => s.Id));
        ProjectEditor.AddInstruction(p, "Hem", "…", [front.Id]);
        // the waistband first: the order of making must not matter
        ProjectEditor.AddWaistband(p, ProjectEditor.EdgesAround(p, front.Id, 0), new WaistbandSpec());
        ProjectEditor.AddSlantPocket(p, front.Id, "WS", new SlantPocketSpec());
        ProjectEditor.AddZipFly(p, front.Id, front.Outline.FindIndex(s => s.To == "W0"));
        var titles = language == "pl" ? new[] { "Cutting", "Kieszenie skośne", "Rozporek", "Sides", "Crotch", "Pasek", "Hem" } : ["Cutting", "Slanted pockets", "Zip fly", "Sides", "Crotch", "Waistband", "Hem"];
        Assert.Equal(titles, p.Instructions.Select(s => s.Title));
        var ev = ProjectEvaluator.Evaluate(p);
        foreach (var step in p.Instructions.Where(s => s.Figures.Count > 0))
        {
            Assert.True(step.Body.Length > 400 && step.Pieces.Count > 0);
            Assert.All(step.Figures, f => Assert.NotEmpty(FigureRenderer.Render(ev, f, new FigureStyle { Language = language }).Items));
        }
        Assert.Equal(3, p.Instructions.Count(s => s.Figures.Count > 0));
        Assert.Contains("3 cm", p.Instructions[5].Body);

        var skirt = Make("women", "skirt", language);
        ProjectEditor.AddInstruction(skirt, "Darts", "…", [skirt.Pieces[0].Id]);
        ProjectEditor.AddInstruction(skirt, "Sides", "…", [skirt.Pieces[0].Id], [skirt.Seams[0].Id]);
        ProjectEditor.AddZip(skirt, skirt.Pieces[0].Id, 1);
        Assert.Equal(["Darts", language == "pl" ? "Kryty zamek w boku" : "Concealed zip in the side", "Sides"], skirt.Instructions.Select(s => s.Title));
    }

    // ---------------- the fitted bodice

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public static void TheBodiceWithDartsFitsEveryWomensSize(string language)
    {
        using var _ = Localization.CoreText.Use(language);
        var p = ProjectTemplates.Blank(language == "pl", "women");
        foreach (var id in new[] { "fitted-bodice-front", "fitted-bodice-back", "sleeve", "skirt", "skirt-back" }) BlockLibrary.Insert(p, id);
        var (front, back, sleeve, skirt, skirtBack) = (p.Pieces[0], p.Pieces[1], p.Pieces[2], p.Pieces[3], p.Pieces[4]);
        void Sew(Piece a, int x, Piece b, int y) => ProjectEditor.AddSeam(p, a.Id, x, b.Id, y);
        Sew(front, 1, back, 1);
        Sew(front, 3, back, 3);
        Sew(sleeve, 0, back, 2);
        Sew(sleeve, 1, front, 2);
        Sew(sleeve, 2, sleeve, 4);
        Sew(skirt, 1, skirtBack, 1);
        Sew(skirt, 2, skirtBack, 2);
        // the waist of the bodice is as long as that of the skirt
        Sew(skirt, 0, front, 4);
        Sew(skirtBack, 0, back, 4);
        SizeTables.Add(p, SizeTables.Women);
        Assert.Empty(Issues(p));
        foreach (var size in p.Profiles)
        {
            var ev = PatternCheck.EvaluateSize(p, size);
            Assert.All(p.Seams, s => Assert.InRange(Math.Abs(SeamCheck.Measure(ev, s).Excess), 0, 0.3));
            double Of(string name) => size.Values[p.Measurements.Single(m => NameLocalizer.Translate(m.Name, "en") == name).Name];
            var (f, b) = (ev.Piece(front.Id)!, ev.Piece(back.Id)!);
            // the waist lies a nape-to-waist below the nape, and is the body with 2 cm of ease
            Assert.Equal(Of("backLength"), b.Points["CH"].Y - b.Points["CN"].Y, 0.01);
            Assert.InRange(2 * (Darts.SewnLength(f, 4) + Darts.SewnLength(b, 4)) - Of("waist"), 1.8, 2.4);
            var (bust, waist) = (Darts.Find(f).Single(d => d.Edge == 3), Darts.Find(f).Single(d => d.Edge == 4));
            Assert.Single(Darts.Find(b));
            // both darts end short of the bust point and do not cross
            Assert.InRange(bust.Width, 2, 5);
            Assert.True(f.Points[waist.Tip].Y > f.Points[bust.Tip].Y + 1);
            Assert.InRange(f.Points[bust.Tip].X - f.Points[waist.Tip].X, 1, 5);
        }
        foreach (var fit in FitReport.Run(p, "en"))
        {
            FitRow Row(FitPoint point) => fit.Rows.Single(r => r.Point == point);
            Assert.InRange(Row(FitPoint.Chest).Ease!.Value, 5.5, 6.5);
            Assert.InRange(Row(FitPoint.Waist).Ease!.Value, 1.8, 5);
            // measured 2 cm above the hips of the skirt, which hangs from the waist of the bodice
            Assert.True(Row(FitPoint.Hip).Ease >= 2.5, $"{fit.Size}: {Row(FitPoint.Hip).Ease}");
            Assert.DoesNotContain(fit.Rows, r => !r.IsOpening && r.IsProblem);
        }
    }

    [Fact]
    public static void TheSewnBodiceWithDartsHangsOnTheBody()
    {
        var p = ProjectTemplates.Blank(false, "women");
        var front = BlockLibrary.Insert(p, "fitted-bodice-front");
        var back = BlockLibrary.Insert(p, "fitted-bodice-back");
        ProjectEditor.AddSeam(p, front.Id, 1, back.Id, 1);
        ProjectEditor.AddSeam(p, front.Id, 3, back.Id, 3);
        var drape = Drape.GarmentDrape.Simulate(p, new Drape.DrapeOptions());
        var waist = ProjectEvaluator.Evaluate(p).Values["backLength"];
        foreach (var piece in drape.Pieces)
        {
            // from the shoulders to the waist, neither slipped down nor bunched up
            var (top, bottom) = (piece.Positions.Max(q => q.Y), piece.Positions.Min(q => q.Y));
            Assert.InRange(top - bottom, waist - 4, waist + 6);
        }
        Assert.Contains(drape.Log, l => l.StartsWith("darts: 2"));
    }
}

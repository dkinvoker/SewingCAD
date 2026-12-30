using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.IO;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Tests;

/// <summary>The draft of the instructions and the steps of the assistants make one set of instructions, in whatever order they are made.</summary>
public sealed class InstructionCompletionTests
{
    private static Project Garment(bool trousers)
    {
        var p = ProjectTemplates.Blank(true, "women");
        Piece Block(string id) => BlockLibrary.Insert(p, id);
        void Sew(Piece a, string from, Piece b, string name, params string[] more)
        {
            int Edge(Piece x, string f) => x.Outline.FindIndex(s => s.From == f);
            var seam = ProjectEditor.AddSeam(p, a.Id, Edge(a, from), b.Id, Edge(b, from), name: name);
            foreach (var f in more)
            {
                ProjectEditor.AddSeamEdge(p, seam.Id, true, a.Id, Edge(a, f));
                ProjectEditor.AddSeamEdge(p, seam.Id, false, b.Id, Edge(b, f));
            }
        }
        if (!trousers)
        {
            Sew(Block("skirt"), "WS", Block("skirt-back"), "Boki", "H");
            return p;
        }
        var (front, back) = (Block("trouser-front"), Block("trouser-back"));
        Sew(front, "WS", back, "Boki", "H", "KO");
        Sew(front, "HI", back, "Szwy wewnętrzne", "KI");
        Sew(front, "C0", front, "Środek przodu");
        Sew(back, "C0", back, "Środek tyłu");
        Sew(front, "CX", front, "Krok przodu");
        Sew(back, "CX", back, "Krok tyłu");
        return p;
    }

    private static void Assist(Project p, bool trousers)
    {
        var front = p.Pieces[0];
        EvaluatedPiece Made() => ProjectEvaluator.Evaluate(p).Piece(front.Id)!;
        int Find(Func<EvaluatedPiece, int, bool> takes) => Enumerable.Range(0, front.Outline.Count).First(i => takes(Made(), i));
        // the zip first: the pocket still belongs before it
        if (trousers)
        {
            ProjectEditor.AddZipFly(p, front.Id, Find((x, i) => ProjectEditor.FlyProblem(p, x, i) == null));
            ProjectEditor.AddSlantPocket(p, front.Id, "WS", SlantPocketSpec.For(p));
        }
        else ProjectEditor.AddZip(p, front.Id, Find((x, i) => !x.Source.Outline[i].IsFold && ProjectEditor.ZipProblem(p, x, i) == null));
        ProjectEditor.AddWaistband(p, ProjectEditor.EdgesAround(p, front.Id, Find((x, i) => WaistEdge.Is(x, i))), new WaistbandSpec());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DraftAndAssistantsMakeOneSetOfInstructions(bool trousers, bool draftFirst)
    {
        using var _ = CoreText.Use("pl");
        var p = Garment(trousers);
        if (draftFirst) InstructionDraft.Apply(p, true);
        Assist(p, trousers);
        InstructionDraft.Complete(p, true);
        if (Environment.GetEnvironmentVariable("SEWINGCAD_STEPS") is { Length: > 0 } dir)
            File.WriteAllText(Path.Combine(dir, $"{(trousers ? "trousers" : "skirt")}-{(draftFirst ? "draft-first" : "draft-last")}.txt"),
                string.Join("\n\n", p.Instructions.Select(s => $"## {s.Title} [{s.Role}]\n{s.Body}")));

        int At(string role) => Assert.Single(p.Instructions.Select((s, i) => (s, i)), x => x.s.Role == role).i;
        var order = new List<int> { At(StepRoles.Cutting), At(StepRoles.Darts) };
        if (trousers) order.Add(At(StepRoles.Pocket));
        order.Add(At(trousers ? StepRoles.Fly : StepRoles.Zip));
        if (trousers || draftFirst) order.Add(p.Instructions.FindIndex(s => s.Title == "Szew: Boki"));
        order.AddRange([At(StepRoles.Waistband), At(StepRoles.Finishing)]);
        Assert.Equal(order.Order(), order);
        Assert.DoesNotContain(-1, order);
        Assert.Equal(0, order[0]);
        Assert.Equal(p.Instructions.Count - 1, order[^1]);

        // every seam once
        Assert.Equal(p.Seams.Select(s => s.Id).Order(), p.Instructions.SelectMany(s => s.Seams).Order());
        // every piece is cut out, as it is cut now
        var cutting = p.Instructions[0];
        Assert.Equal(p.Pieces.Select(x => x.Id).Order(), cutting.Pieces.Order());
        Assert.All(p.Pieces, x => Assert.Single(cutting.Body.Split('\n'), l => l.StartsWith($"- **{x.Name}** – {PatternRenderer.CutText(x, true)}", StringComparison.Ordinal)));
        Assert.All(p.Pieces.Select(x => x.MaterialId).Distinct(), m => Assert.Single(cutting.Figures, f => f.MaterialId == m));
        // what the assistants explain is not told again
        Assert.DoesNotContain(p.Instructions, s => s.Role is StepRoles.Notions or StepRoles.OtherPieces or StepRoles.Interfacing);
        Assert.True(InstructionDraft.IsComplete(p, true));
        Assert.Equal(0, InstructionDraft.Complete(p, true));
    }

    [Fact]
    public void AZipInTheFoldChangesTheListForCutting()
    {
        var p = Garment(trousers: false);
        InstructionDraft.Apply(p, true);
        var back = p.Pieces[1];
        Assert.Contains($"**{back.Name}** – Wytnij 1 szt. na złożeniu", p.Instructions[0].Body);
        ProjectEditor.AddZip(p, back.Id, back.Outline.FindIndex(s => s.IsFold));
        Assert.Contains($"**{back.Name}** – Wytnij 2 szt. (lustrzane)", p.Instructions[0].Body);
    }

    [Fact]
    public void StepsOfTheAuthorStay()
    {
        var p = Garment(trousers: false);
        ProjectEditor.AddInstruction(p, "Boki po mojemu", "Zszyj boki szwem francuskim.", seams: [p.Seams[0].Id]);
        var own = p.Instructions[0];
        InstructionDraft.Complete(p, true);
        Assert.Same(own, Assert.Single(p.Instructions, s => s.Seams.Contains(p.Seams[0].Id)));
        Assert.Equal("Zszyj boki szwem francuskim.", own.Body);
        Assert.Equal([StepRoles.Cutting, StepRoles.Darts, null, StepRoles.Finishing], p.Instructions.Select(s => s.Role));
    }

    [Fact]
    public void ANewDraftKeepsTheStepsOfTheAssistants()
    {
        var p = Garment(trousers: true);
        Assist(p, trousers: true);
        var kept = p.Instructions.ToList();
        kept.Single(s => s.Role == StepRoles.Fly).Body = "Po mojemu.";
        ProjectEditor.AddInstruction(p, "Stary krok", "");
        p = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(p)); // the roles are saved
        InstructionDraft.Apply(p, true, replace: true);
        Assert.Equal(kept.Select(s => s.Title), p.Instructions.Where(s => StepRoles.IsAssistant(s.Role)).Select(s => s.Title));
        Assert.Contains(p.Instructions, s => s.Body == "Po mojemu.");
        Assert.DoesNotContain(p.Instructions, s => s.Title == "Stary krok");
    }

    /// <summary>The overlap of a waistband must not be eased in; the fullness of a sleeve cap must.</summary>
    [Fact]
    public void AnOverlapIsNotFullness()
    {
        var p = Garment(trousers: false);
        Assist(p, trousers: false);
        p.Instructions.Clear();
        InstructionDraft.Apply(p, true);
        var band = Assert.Single(p.Instructions, s => s.Role == StepRoles.Waistband);
        Assert.Contains("zakładka 3 cm", band.Body);
        Assert.DoesNotContain(p.Instructions, s => s.Body.Contains("rozłóż nadmiar"));

        foreach (var id in new[] { "mens-jeans", "mens-chinos", "womens-a-line-skirt", "womens-half-circle-skirt", "womens-wide-trousers", "mens-linen-kurta" })
        {
            var sample = SampleLibrary.Load(id);
            InstructionDraft.Apply(sample, true, replace: true);
            Assert.DoesNotContain(sample.Instructions, s => s.Body.Contains("rozłóż nadmiar"));
        }
        var blouse = SampleLibrary.Load("womens-silk-blouse");
        InstructionDraft.Apply(blouse, true, replace: true);
        Assert.Contains(blouse.Instructions, s => s.Body.Contains("„Rękaw” jest celowo dłuższa: rozłóż nadmiar"));
        // a cuff shorter than a woven sleeve is not stretched: the sleeve is taken in
        var shirt = SampleLibrary.Load("mens-shirt");
        InstructionDraft.Apply(shirt, true, replace: true);
        Assert.Contains("Strona „Rękaw” jest celowo dłuższa", shirt.Instructions.Single(s => s.Title == "Szew: Mankiet").Body);
        var hoodie = SampleLibrary.Load("mens-hoodie");
        InstructionDraft.Apply(hoodie, true, replace: true);
        Assert.Contains("rozciągaj ją", hoodie.Instructions.Single(s => s.Title == "Szew: Mankiety").Body);
    }

    /// <summary>Without a drawing a step shows its pieces on the mannequin: flat ones leave it bare, some of them half dressed.</summary>
    [Fact]
    public void NoStepOfADraftShowsABareMannequin()
    {
        foreach (var sample in SampleLibrary.List())
        {
            var p = SampleLibrary.Load(sample.Id);
            InstructionDraft.Apply(p, true, replace: true);
            Assert.All(p.Instructions, s => Assert.True(s.Figures.Count > 0 || s.Pieces.Count == 0, $"{sample.Id}: {s.Title}"));
        }
    }

    [Fact]
    public void TheWaistbandBringsItsInterfacing()
    {
        using var _ = CoreText.Use("pl");
        var p = Garment(trousers: false);
        SizeTables.Add(p, SizeTables.Women);
        Assist(p, trousers: false);
        var band = p.Pieces.Single(x => x.Placement.Region == "waistband");
        var fuse = Assert.Single(p.Pieces, x => InstructionDraft.IsInterfacing(p, x));
        Assert.Equal(("Flizelina", FabricTypes.Interfacing), (p.FindMaterial(fuse.MaterialId)!.Name, p.FindMaterial(fuse.MaterialId)!.Fabric));
        foreach (var size in p.Profiles)
        {
            var ev = PatternCheck.EvaluateSize(p, size);
            Assert.Equal(ev.Piece(band.Id)!.Points["B"].X, ev.Piece(fuse.Id)!.Points["B"].X, 0.01);
            Assert.Equal(4, ev.Piece(fuse.Id)!.Bounds.Height, 0.01);
        }
        Assert.Contains(fuse.Id, p.Instructions.Single(s => s.Role == StepRoles.Waistband).Pieces);
        Assert.Empty(PatternCheck.Run(p).Select(i => i.Message));

        // a second band uses the same material; a band that is pulled on has none
        var pullOn = Garment(trousers: false);
        ProjectEditor.AddMaterial(pullOn, "Flizelina cienka", FabricTypes.Cotton, "#FFFFFF");
        var waist = ProjectEditor.EdgesAround(pullOn, pullOn.Pieces[0].Id, 0);
        ProjectEditor.AddWaistband(ProjectSerializer.Clone(pullOn) is var ring ? ring : pullOn, waist, new WaistbandSpec { Opening = WaistbandOpening.None });
        Assert.DoesNotContain(ring.Pieces, x => InstructionDraft.IsInterfacing(ring, x));
        ProjectEditor.AddWaistband(pullOn, waist, new WaistbandSpec());
        Assert.Equal(2, pullOn.Materials.Count);
    }

    /// <summary>What the steps of a pocket and a fly tell to interface is cut out and on the shopping list.</summary>
    [Theory]
    [InlineData("pl")]
    [InlineData("en")]
    public void ThePocketAndTheFlyBringTheirInterfacing(string language)
    {
        using var _ = CoreText.Use(language);
        var p = Garment(trousers: true);
        SizeTables.Add(p, SizeTables.Women);
        Assist(p, trousers: true);
        var pocket = p.Instructions.Single(s => s.Role == StepRoles.Pocket);
        var fly = p.Instructions.Single(s => s.Role == StepRoles.Fly);
        Piece[] Fused(InstructionStep step) => step.Pieces.Select(id => p.FindPiece(id)!).Where(x => InstructionDraft.IsInterfacing(p, x)).ToArray();
        var strip = Assert.Single(Fused(pocket));
        Assert.Equal(2, strip.CutCount);
        Assert.Equal(2, Fused(fly).Length);
        Assert.Single(p.Materials, m => m.Fabric == FabricTypes.Interfacing);
        var opening = p.Seams.Single(s => s.Name == CoreText.T("Pocket opening"));
        foreach (var size in p.Profiles)
        {
            var ev = PatternCheck.EvaluateSize(p, size);
            Assert.Empty(ev.AllErrors);
            Assert.Equal(ev.Piece(opening.PieceA)!.Edges[opening.EdgeA].Length, ev.Piece(strip.Id)!.Bounds.Height, 0.01);
            foreach (var x in Fused(fly))
            {
                var of = ev.Pieces.Single(q => x.Name == CoreText.F("{0} – interfacing", q.Source.Name));
                Assert.Equal(Math.Abs(Geometry.Polygon.SignedArea(of.SeamLine)), Math.Abs(Geometry.Polygon.SignedArea(ev.Piece(x.Id)!.SeamLine)), 0.01);
            }
        }
        Assert.Empty(PatternCheck.Run(p).Select(i => i.Message));
        Assert.Contains(BillOfMaterials.Compute(ProjectEvaluator.Evaluate(p)).Fabrics, f => f.Material.Fabric == FabricTypes.Interfacing && f.LengthCm > 10);
    }

    [Fact]
    public void InterfacingIsKnownByItsFabricType()
    {
        var p = Garment(trousers: false);
        var material = ProjectEditor.AddMaterial(p, "Vlieseline G 700", FabricTypes.Interfacing, "#FFFFFF");
        var piece = ProjectTemplates.AddRectangle(p, "Wzmocnienie", "20", "4", "strip");
        piece.MaterialId = material.Id;
        InstructionDraft.Apply(p, true);
        Assert.Contains(piece.Id, p.Instructions.Single(s => s.Role == StepRoles.Interfacing).Pieces);
        Assert.DoesNotContain(p.Instructions, s => s.Role == StepRoles.OtherPieces);
        ProjectEditor.AddWaistband(p, ProjectEditor.EdgesAround(p, p.Pieces[0].Id, 0), new WaistbandSpec());
        Assert.Single(p.Materials, m => m.Fabric == FabricTypes.Interfacing);
    }

    [Fact]
    public void OneWaistEdgeIsEnoughWhenTheSidesAreSewn()
    {
        var p = Garment(trousers: false);
        var (front, back) = (p.Pieces[0], p.Pieces[1]);
        var waist = ProjectEditor.WholeWaist(p, [(front.Id, 0)], out var missing);
        Assert.Empty(missing);
        Assert.Contains(waist, e => e.Piece == back.Id);
        p.Seams.Clear();
        Assert.Equal([(front.Id, 0)], ProjectEditor.WholeWaist(p, [(front.Id, 0)], out missing));
        Assert.Equal([back.Name], missing);
    }

    [Theory]
    [InlineData("women", "44", "talia", 84)]
    [InlineData("men", "L", "talia", 96)]
    [InlineData("kids", "110", "wzrost", 110)]
    public void ANewProjectForASizeStartsWithItsBody(string audience, string size, string measurement, double value)
    {
        var p = ProjectTemplates.ForSize(true, audience, size);
        Assert.Equal((audience, size), (p.Audience, p.ActiveProfile));
        Assert.Equal(value, p.Measurements.Single(m => m.Name == measurement).Value);
        Assert.Equal(value, ProjectEvaluator.Evaluate(p).Values[measurement]);
    }

    /// <summary>The steps speak of notions in other forms than the list: "gumę", "paski", "waist ties".</summary>
    [Fact]
    public void NotionsTheStepsSewOnAreNotAskedForAgain()
    {
        foreach (var (id, language) in new[] { ("mens-joggers", "pl"), ("mens-shorts", "pl"), ("workshop-apron", "pl"), ("workshop-apron", "en"), ("wizard-robe", "en") })
            Assert.DoesNotContain(InstructionDraft.Create(SampleLibrary.Load(id, language), language == "pl"), s => s.Role == StepRoles.Notions);

        var p = SampleLibrary.Load("mens-joggers");
        p.Accessories.Add(new Accessory { Type = AccessoryTypes.Patch, Name = "Naszywka", PieceId = p.Pieces[0].Id });
        var step = Assert.Single(InstructionDraft.Create(p, true), s => s.Role == StepRoles.Notions);
        Assert.Contains("Naszywka", step.Body);
        Assert.DoesNotContain("Guma", step.Body);
    }

    /// <summary>What the program wrote and nobody edited follows the project; what the author changed stays.</summary>
    [Theory]
    [InlineData("pl")]
    [InlineData("en")]
    public void DraftedListsFollowTheProject(string language)
    {
        var pl = language == "pl";
        using var _ = CoreText.Use(language);
        var p = ProjectTemplates.Blank(pl, "women");
        var (front, back) = (BlockLibrary.Insert(p, "skirt"), BlockLibrary.Insert(p, "skirt-back"));
        var third = ProjectTemplates.AddRectangle(p, "Karczek", "20", "10", "yoke");
        InstructionDraft.Apply(p, pl);
        InstructionStep? Of(string role) => p.Instructions.SingleOrDefault(s => s.Role == role);
        Assert.Equal(3, Of(StepRoles.OtherPieces)!.Pieces.Count);
        Assert.Null(Of(StepRoles.Notions));

        ProjectEditor.AddSeam(p, front.Id, 1, back.Id, 1);
        var button = ProjectEditor.AddAccessory(p, AccessoryTypes.Button, front.Id, "5", "5", name: "Perła");
        // the interface may speak another language than the instructions
        InstructionDraft.Complete(p, !pl);
        var other = Of(StepRoles.OtherPieces)!;
        Assert.Equal([third.Id], other.Pieces);
        Assert.DoesNotContain(front.Name, other.Body);
        Assert.StartsWith(pl ? "Tych elementów" : "No seam", other.Body);

        ProjectEditor.RemovePiece(p, third.Id);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, front.Id, "5", "9", name: "Agrafka");
        front.Outline.Single(s => s.SeamAllowance == "3").SeamAllowance = "5";
        var changes = InstructionDraft.Track(p, () => InstructionDraft.Complete(p, pl));
        Assert.Same(other, Assert.Single(changes.Removed));
        Assert.Null(Of(StepRoles.OtherPieces));
        Assert.Contains("Perła", Of(StepRoles.Notions)!.Body);
        Assert.Contains("Agrafka", Of(StepRoles.Notions)!.Body);
        Assert.Contains("5 cm", Of(StepRoles.Finishing)!.Body);
        Assert.Contains(Of(StepRoles.Finishing), changes.Updated);
        Assert.True(InstructionDraft.IsComplete(p, pl));
        Assert.True(InstructionDraft.IsComplete(p, !pl));

        // edited: it stays, and the notion it lists is not asked for again
        var edited = Of(StepRoles.Notions)!;
        edited.Body = edited.Body + "\n\nPo mojemu.";
        p = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(p));
        p.Accessories.RemoveAll(a => a.Id == button.Id);
        Assert.True(InstructionDraft.IsComplete(p, pl));
        Assert.EndsWith("Po mojemu.", Of(StepRoles.Notions)!.Body);
    }

    [Fact]
    public void ALooseStepOfAnOlderFileGoesToo()
    {
        var p = ProjectTemplates.Blank(true, "women");
        var (front, back) = (BlockLibrary.Insert(p, "skirt"), BlockLibrary.Insert(p, "skirt-back"));
        InstructionDraft.Apply(p, true);
        p.Instructions.ForEach(s => s.Drafted = null);
        ProjectEditor.AddSeam(p, front.Id, 1, back.Id, 1);
        InstructionDraft.Complete(p, true);
        Assert.DoesNotContain(p.Instructions, s => s.Role == StepRoles.OtherPieces);
    }

    /// <summary>The side seam and the inseam join the same two pieces and get the same name from them; two sides of one label are one job.</summary>
    [Fact]
    public void SeamsOfOneDefaultNameAreMergedOnlyWhenTheyAreAPair()
    {
        using var _ = CoreText.Use("en");
        var p = Garment(trousers: true);
        p.Seams.ForEach(s => s.Name = $"{p.FindPiece(s.PieceA)!.Name} + {p.FindPiece(s.PieceB)!.Name}");
        InstructionDraft.Apply(p, false);
        var sewn = p.Instructions.Where(s => s.Seams.Count > 0).ToList();
        Assert.All(sewn, s => Assert.Single(s.Seams));
        Assert.Equal(p.Seams.Count, sewn.Count);
        Assert.Equal(sewn.Count, sewn.Select(s => s.Title).Distinct().Count());
        Assert.EndsWith(" – side", sewn[0].Title);

        foreach (var label in new[] { "side", "" })
        {
            var bag = ProjectTemplates.Blank(false, "women");
            var (a, b) = (ProjectTemplates.AddRectangle(bag, "Front", "30", "40", "f"), ProjectTemplates.AddRectangle(bag, "Back", "30", "40", "b"));
            foreach (var x in new[] { a, b }) x.Outline[1].Label = x.Outline[3].Label = label;
            foreach (var i in new[] { 1, 3, 2 }) ProjectEditor.AddSeam(bag, a.Id, i, b.Id, i);
            InstructionDraft.Apply(bag, false);
            Assert.Equal([2, 1], bag.Instructions.Where(s => s.Seams.Count > 0).Select(s => s.Seams.Count));
        }
    }

    [Theory]
    [InlineData("en", "Lay the pieces out and pin them. Clip the curves, clip the threads and find a flat place. Press the buttonhole.")]
    [InlineData("pl", "Przygotuj nitki i zamknij pudełko, zamiast szukać korony. Zepnij klamerkami.")]
    public void PartsOfWordsAreNoMention(string language, string body)
    {
        var pl = language == "pl";
        using var _ = CoreText.Use(language);
        var p = Garment(trousers: false);
        string[] types = [AccessoryTypes.Lace, AccessoryTypes.Clip, AccessoryTypes.Rivet, AccessoryTypes.Zipper, AccessoryTypes.Button];
        foreach (var type in types) ProjectEditor.AddAccessory(p, type, p.Pieces[0].Id, "5", "50", "15", "50");
        ProjectEditor.AddInstruction(p, "A", body);
        InstructionDraft.Complete(p, pl);
        Assert.Equal(types.Length, p.Instructions.Single(s => s.Role == StepRoles.Notions).Body.Split("\n- ").Length - 1);
        Assert.Contains("- ", p.Instructions.Single(s => s.Role == StepRoles.Finishing).Body);
        Assert.True(InstructionDraft.IsComplete(p, pl));
    }

    [Theory]
    [InlineData("en", "Sew on the lace, hammer in the rivets, attach a metal clip and sew the buttons. Put the zipper in. Hem the skirt.")]
    [InlineData("pl", "Przyszyj koronkę i guziki, wbij nity, doczep klamerkę, wszyj zamki. Podwiń dół.")]
    public void InflectedWordsAreAMention(string language, string body)
    {
        var pl = language == "pl";
        var p = Garment(trousers: false);
        string[] types = [AccessoryTypes.Lace, AccessoryTypes.Clip, AccessoryTypes.Rivet, AccessoryTypes.Zipper, AccessoryTypes.Button];
        foreach (var type in types) ProjectEditor.AddAccessory(p, type, p.Pieces[0].Id, "5", "50", "15", "50");
        ProjectEditor.AddInstruction(p, "A", body);
        InstructionDraft.Complete(p, pl);
        Assert.DoesNotContain(p.Instructions, s => s.Role is StepRoles.Notions or StepRoles.Finishing);
    }

    [Theory]
    [InlineData("Kieszeń tylna", "Naszyj kieszenie tylne.", true)]
    [InlineData("Pasek", "Przypnij paska koniec.", true)]
    [InlineData("Pas", "Sprawdź, czy pasuje.", false)]
    [InlineData("Przód", "Na przodach zaznacz środek.", true)]
    [InlineData("Listewka", "Podklej obie listewce równe.", true)]
    public void PolishNamesAreFoundInflected(string name, string text, bool found) => Assert.Equal(found, InstructionWords.Name(name, true).IsMatch(text));

    [Theory]
    [InlineData("pl")]
    [InlineData("en")]
    public void ARemovedWaistbandLeavesNothingBehind(string language)
    {
        using var _ = CoreText.Use(language);
        var p = Garment(trousers: false);
        InstructionDraft.Apply(p, language == "pl");
        string State() => string.Join("|", p.Pieces.Select(x => x.Name)) + string.Join("|", p.Variables.Select(v => v.Name)) + string.Join("|", p.Seams.Select(s => s.Name))
            + string.Join("|", p.Instructions.Select(s => s.Title + s.Body + s.Figures.Count));
        var before = State();
        var waist = ProjectEditor.EdgesAround(p, p.Pieces[0].Id, 0);
        var band = ProjectEditor.AddWaistband(p, waist, new WaistbandSpec());
        var with = State();
        // cut after a piece whose name ends like that of the band
        var other = ProjectTemplates.AddRectangle(p, "Other", "20", "4", $"x{band.Id}");
        var own = ProjectTemplates.AddRectangle(p, "Other – interfacing", $"x{band.Id}.B.x", "4", "own");
        own.Placement.Region = "flat";
        own.Placement.Hidden = true;
        ProjectEditor.RemovePiece(p, band.Id);
        Assert.Contains(own, p.Pieces);
        ProjectEditor.RemovePiece(p, own.Id);
        ProjectEditor.RemovePiece(p, other.Id);
        Assert.Equal(before, State());
        Assert.Empty(ProjectEvaluator.Evaluate(p).AllErrors);
        ProjectEditor.AddWaistband(p, waist, new WaistbandSpec());
        Assert.Equal(with, State());
    }

    [Theory]
    [InlineData("pl", false)]
    [InlineData("en", false)]
    [InlineData("en", true)]
    public void TheWaistbandStepQuotesTheSizesOfNow(string language, bool olderFile)
    {
        using var _ = CoreText.Use(language);
        var pl = language == "pl";
        var p = Garment(trousers: false);
        ProjectEditor.AddWaistband(p, ProjectEditor.EdgesAround(p, p.Pieces[0].Id, 0), new WaistbandSpec("4", "3"));
        InstructionDraft.Complete(p, pl);
        var step = p.Instructions.Single(s => s.Role == StepRoles.Waistband);
        if (olderFile) step.Drafted = null;
        var before = step.Body;
        Assert.True(InstructionDraft.IsComplete(p, pl));
        Assert.Contains(p.Variables, v => v.Formula == "3");
        p.Variables.Single(v => v.Formula == "3").Formula = "4.5";
        InstructionDraft.Complete(p, pl);
        Assert.Equal(before.Replace(" 3 cm", pl ? " 4,5 cm" : " 4.5 cm"), step.Body);
        Assert.NotEqual(before, step.Body);
        // edited by the author
        step.Body += "\nPo mojemu.";
        p.Variables.Single(v => v.Formula == "4.5").Formula = "2";
        InstructionDraft.Complete(p, pl);
        Assert.Contains(pl ? "4,5 cm" : "4.5 cm", step.Body);
    }

    /// <summary>The step of a fly speaks of its own zip, not of one in a pocket of the same piece.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASecondZipIsNotSewnByTheFirst(bool trousers)
    {
        var p = Garment(trousers);
        Assist(p, trousers);
        InstructionDraft.Complete(p, true);
        Assert.DoesNotContain(p.Instructions, s => s.Role == StepRoles.Notions);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, p.Pieces[0].Id, "5", "20", "15", "20", name: "Zamek kieszeni");
        InstructionDraft.Complete(p, true);
        var step = p.Instructions.Single(s => s.Role == StepRoles.Notions);
        Assert.Contains("Zamek kieszeni", step.Body);
        Assert.Single(step.Body.Split('\n'), l => l.StartsWith("- ", StringComparison.Ordinal));
    }
}

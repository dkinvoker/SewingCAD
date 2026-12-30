using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Localization;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.Editing;

/// <summary>Illustrated instruction steps for what the assistants make, put where they belong in the sewing order.</summary>
public static partial class ProjectEditor
{
    private static string Say(string en, string pl) => CoreText.IsPolish ? pl : en;

    /// <summary>A length of the drawn size as it is written in a text.</summary>
    private static string Cm(Project p, string formula, Piece? piece = null) => ProjectEvaluator.EvaluateFormula(p, formula, piece)
        .ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo(CoreText.IsPolish ? "pl-PL" : "en-US")) + " cm";

    // ---------------------------------------------------------------- the place in the sewing order

    /// <summary>The usual order of work: cutting, interfacing, darts, pockets, zip or fly, seams, waistband, notions, finishing.</summary>
    internal enum Stage { Cutting, Interfacing, Darts, Pockets, Opening, Seams, Waistband, Notions, Finishing }

    private static readonly (Stage Stage, System.Text.RegularExpressions.Regex Title)[] StageWords =
    [
        .. new[]
        {
            (Stage.Cutting, @"\b(cut|cutting|krojenie|wykrój|wytnij)\b"), (Stage.Interfacing, @"\b(interfacing|flizelin)"), (Stage.Darts, @"\b(darts?\b|zaszew)"),
            (Stage.Pockets, @"\b(pocket|kiesze)"), (Stage.Opening, @"\b(zip|zipper|fly|zamek|rozporek)\b"), (Stage.Waistband, @"\b(waistband|pasek)\b"),
        }.Select(w => (w.Item1, new System.Text.RegularExpressions.Regex(w.Item2, System.Text.RegularExpressions.RegexOptions.IgnoreCase))),
    ];

    /// <summary>Where a step belongs in the order of work; null when its title does not tell.</summary>
    internal static Stage? StageOf(Project p, InstructionStep step)
    {
        switch (step.Role)
        {
            case StepRoles.Cutting: return Stage.Cutting;
            case StepRoles.Interfacing: return Stage.Interfacing;
            case StepRoles.Darts: return Stage.Darts;
            case StepRoles.Pocket: return Stage.Pockets;
            case StepRoles.Zip or StepRoles.Fly: return Stage.Opening;
            case StepRoles.Waistband: return Stage.Waistband;
            case StepRoles.OtherPieces or StepRoles.Notions: return Stage.Notions;
            case StepRoles.Finishing: return Stage.Finishing;
        }
        var seams = step.Seams.Select(id => p.Seams.FirstOrDefault(s => s.Id == id)).OfType<Seam>().ToList();
        if (seams.Count > 0)
            return seams.Any(s => s.AllEdges().Any(e => p.FindPiece(e.Piece)?.Placement.Region == "waistband")) ? Stage.Waistband
                : seams.All(s => IsPocketSeam(p, s)) ? Stage.Pockets : Stage.Seams;
        if (step.Figures.Any(f => f.Kind == FigureKinds.Cutting)) return Stage.Cutting;
        foreach (var (stage, title) in StageWords)
            if (title.IsMatch(step.Title)) return stage;
        return null;
    }

    /// <summary>
    /// The seam makes a pocket of a skirt or trousers: it sews an opening of a panel to a piece that lies inside, or such pieces to
    /// each other. A facing of the waist is no pocket.
    /// </summary>
    private static bool IsPocketSeam(Project p, Seam seam)
    {
        bool Hangs((string Piece, int Edge) e) => p.FindPiece(e.Piece) is { } x && IsPanelRegion(x) && x.Placement.Top > 15;
        var openings = p.Seams.Where(s => s.AllEdges().FirstOrDefault(Hangs) is { Piece: { } panel } && PocketOpening(p, s, panel)).ToList();
        if (openings.Count == 0) return false;
        var ev = ProjectEvaluator.Evaluate(p);
        openings.RemoveAll(s => s.AllEdges().Any(e => Hangs(e) && ev.Piece(e.Piece) is { } made && WaistEdge.Is(made, e.Edge)));
        if (openings.Contains(seam)) return true;
        var bags = openings.SelectMany(s => s.AllEdges()).Where(e => !Hangs(e)).Select(e => e.Piece).ToHashSet();
        return seam.AllEdges().Any(e => bags.Contains(e.Piece)) && seam.AllEdges().All(e => p.FindPiece(e.Piece)?.Placement.Region == "flat");
    }

    /// <summary>The place for a new step: before the first one of a later stage, or of the same stage with a later seam.</summary>
    internal static int PlaceFor(Project p, Stage stage, int seam = int.MaxValue)
    {
        var end = BeforeFinishing(p);
        for (var i = 0; i < end; i++)
        {
            if (StageOf(p, p.Instructions[i]) is not { } other) continue;
            if (other > stage || other == stage && p.Instructions[i].Seams.Select(id => p.Seams.FindIndex(s => s.Id == id)).DefaultIfEmpty(-1).Max() > seam) return i;
        }
        return stage == Stage.Finishing ? p.Instructions.Count : end;
    }

    /// <summary>The end of the instructions, but before the steps at their end that only hem and press.</summary>
    internal static int BeforeFinishing(Project p)
    {
        var i = p.Instructions.Count;
        while (i > 0 && p.Instructions[i - 1] is { Seams.Count: 0 } last
            && (last.Role == StepRoles.Finishing || i > 1 && last.Role == null && InstructionWords.Finishing.IsMatch(last.Title))) i--;
        return i;
    }

    /// <summary>The waistband closes the waist after everything that ends in it.</summary>
    private static int AfterTheWaist(Project p, IReadOnlyCollection<string> panels)
    {
        var last = p.Instructions.FindLastIndex(s => s.Seams.Select(id => p.Seams.FirstOrDefault(x => x.Id == id)).Any(x => x != null && x.AllEdges().Any(e => panels.Contains(e.Piece))));
        return last < 0 ? PlaceFor(p, Stage.Waistband) : last + 1;
    }

    private static InstructionStep AddStep(Project p, string role, int index, string title, string body, IEnumerable<Piece> pieces, IEnumerable<Seam?> seams, params StepFigure[] figures)
    {
        var step = AddInstruction(p, title, body, pieces.Select(x => x.Id).Distinct().ToList(), seams.OfType<Seam>().Select(s => s.Id).Distinct().ToList(), index);
        step.Role = role;
        step.Figures.AddRange(figures);
        InstructionDraft.UpdateCutting(p);
        return step;
    }

    private static bool IsInSteps(Project p, Seam s) => p.Instructions.Any(x => x.Seams.Contains(s.Id));

    private static StepFigure Flat(string caption, params (Piece Piece, string Side)[] pieces) => new()
    {
        Kind = FigureKinds.Diagram, Caption = caption,
        Pieces = pieces.Select(x => new FigurePiece { PieceId = x.Piece.Id, Side = x.Side }).ToList(),
    };

    private static StepFigure Captioned(StepFigure figure, string caption)
    {
        figure.Caption = caption;
        return figure;
    }

    // ---------------------------------------------------------------- the texts

    private static void AddPocketStep(Project p, SlantPocket pocket, Seam opening, Seam bags) =>
        AddStep(p, StepRoles.Pocket, PlaceFor(p, Stage.Pockets), Say("Slanted pockets", "Kieszenie skośne"), Say("""
            1. Press a 1.5 cm strip of interfacing along the slanted opening of each front, so that it does not stretch.
            2. Sew the front bag to the opening, right sides together. Trim the allowances to 5 mm, press them towards the bag and stitch the
               bag to them 2 mm from the seam.
            3. Turn the bag to the inside, press the edge and topstitch the opening 6 mm from it.
            4. Lay the pocket facing with its wrong side on the back bag, level at the waist and the side, and topstitch its free edges.
            5. Lay the front on the facing: the ends of the opening meet the notches. Sew the two bags together round the curve and neaten the edge.
            6. Baste the pocket to the front at the waist and the side, 5 mm from the edge. From now on treat the layers as one.
            """, """
            1. Wzdłuż skośnego wejścia na obu przodach naprasuj pasek flizeliny szerokości 1,5 cm, żeby się nie wyciągnęło.
            2. Przyszyj worek przedni do wejścia kieszeni prawą stroną do prawej. Przytnij naddatki do 5 mm, odprasuj je w stronę worka
               i przeszyj worek razem z nimi 2 mm od szwu.
            3. Wywiń worek na lewą stronę, zaprasuj brzeg i przestebnuj wejście 6 mm od krawędzi.
            4. Obłożenie kieszeni połóż lewą stroną na worku tylnym, równo z talią i bokiem, i przestebnuj jego wolne brzegi.
            5. Połóż przód na obłożeniu tak, żeby końce wejścia trafiły w nacięcia. Zszyj oba worki po łuku i obrzuć brzeg.
            6. Przyfastryguj kieszeń do przodu w talii i na boku, 5 mm od brzegu. Od tej chwili traktuj te warstwy jak jedną.
            """), [pocket.Front, pocket.Facing, pocket.UpperBag, pocket.UnderBag, .. InterfacingOf(p, pocket.Front)], [opening, bags],
            Flat(Say("The front, the facing and both bags", "Przód, obłożenie i oba worki"), (pocket.Front, "right"), (pocket.Facing, "right"), (pocket.UpperBag, "wrong"), (pocket.UnderBag, "right")),
            Captioned(FigureFactory.ForSeam(p, opening), Say("The front bag on the opening", "Worek przedni na wejściu kieszeni")),
            FigureFactory.Machine("straight", 2.5, needle: "80/12 universal", foot: Say("standard", "standardowa")));

    private static void AddFlyStep(Project p, ZipFly fly, int centre)
    {
        var below = p.Seams.FirstOrDefault(s => s.AllEdges().Contains((fly.Front.Id, centre)));
        // the lower seam has a step of its own: here it is only begun
        var later = below == null ? null : p.Instructions.FirstOrDefault(x => x.Seams.Contains(below.Id));
        AddStep(p, StepRoles.Fly, PlaceFor(p, Stage.Opening), Say("Zip fly", "Rozporek"), Say($"""
            1. Interface the facing and the shield. Neaten the rounded edge of the facing. Fold the shield lengthwise, wrong sides together, and
               neaten its long edges together.
            2. {(later == null ? "Sew the centre seam of the fronts from the notch at the end of the fly downwards" : $"Sew the first 4 cm of the centre seam of the fronts, from the notch at the end of the fly downwards (the rest follows in the step “{later.Title}”)")}; secure the start with a few back stitches.
            3. Sew the facing to the front that lies on top (the left one, for women often the right one), right sides together, from the waist to the
               notch. Trim to 5 mm, turn the facing to the inside and press.
            4. On the other front press the allowance under so that the fold lies 3 mm beyond the centre line. Lay it on the zip tape close to the
               teeth, put the shield underneath and sew through all of them.
            5. Lay the fronts centre on centre and pin. Turn the work over and sew the second zip tape to the facing only, with two rows of stitches.
            6. Fold the shield out of the way and topstitch along the line marked on the front. Then put it back and sew a bar tack at the end
               of the curve through all layers.
            """, $"""
            1. Podklej flizeliną obłożenie i listewkę. Obrzuć zaokrąglony brzeg obłożenia. Listewkę złóż wzdłuż na pół lewą stroną do środka
               i obrzuć razem jej długie brzegi.
            2. {(later == null ? "Zszyj szew środkowy przodów od nacięcia na końcu rozporka w dół" : $"Zszyj pierwsze 4 cm szwu środkowego przodów, od nacięcia na końcu rozporka w dół (resztę zszyjesz w kroku „{later.Title}”)")}; początek wzmocnij kilkoma ściegami wstecz.
            3. Przyszyj obłożenie do przodu, który leży na wierzchu (lewego, w spodniach damskich często prawego), prawą stroną do prawej,
               od talii do nacięcia. Przytnij naddatki do 5 mm, wywiń obłożenie na lewą stronę i zaprasuj.
            4. Na drugim przodzie zaprasuj naddatek pod spód tak, żeby zagięcie wystawało 3 mm poza linię środka. Połóż je na taśmie zamka tuż przy
               ząbkach, pod spód podłóż listewkę i przeszyj wszystko razem.
            5. Ułóż przody środek na środek i zepnij szpilkami. Od lewej strony przyszyj drugą taśmę zamka do samego obłożenia, dwoma rzędami ściegu.
            6. Odchyl listewkę i przestebnuj rozporek wzdłuż linii zaznaczonej na przodzie. Potem ułóż ją z powrotem i na końcu łuku zrób rygiel
               przez wszystkie warstwy.
            """), [fly.Front, fly.Facing, fly.Shield, .. InterfacingOf(p, fly.Facing), .. InterfacingOf(p, fly.Shield)], [below != null && !IsInSteps(p, below) ? below : null],
            Flat(Say("The front with the topstitching line, the facing and the shield", "Przód z linią stębnowania, obłożenie i listewka"), (fly.Front, "right"), (fly.Facing, "wrong"), (fly.Shield, "wrong")),
            FigureFactory.Machine("straight", 2.5, needle: "80/12 universal", foot: Say("zipper", "do zamków"), notes: Say("Topstitching 3 mm long, bar tack: dense zigzag 2 mm wide", "Stębnowanie ściegiem 3 mm, rygiel: gęsty zygzak szerokości 2 mm")));
    }

    private static void AddZipStep(Project p, SeamZip zip, Piece? other, Seam? seam)
    {
        // a zip is sewn to edges that are still open: before the step that closes the seam
        var closes = seam == null ? -1 : p.Instructions.FindIndex(s => s.Seams.Contains(seam.Id));
        var side = zip.AtSide;
        // what is left of the seam is sewn in its own step, when it has one
        var later = closes < 0 ? null : p.Instructions[closes].Title;
        AddStep(p, StepRoles.Zip, closes < 0 ? PlaceFor(p, Stage.Opening) : closes, side ? Say("Concealed zip in the side", "Kryty zamek w boku") : Say("Concealed zip in the centre seam", "Kryty zamek w szwie środkowym"),
            Say($"""
            1. Neaten the edges the zip goes into. Press the teeth of the zip flat with a cool iron, so that they unroll.
            2. {(side ? "The zip goes only into the **left** side, which is still open." : "The seam is still open.")} Lay the open zip face down on the right side of the fabric, the teeth on the seam line. Sew the
               tape with a concealed zip foot from the top edge to the notch.
            3. Sew the other tape to the {(side ? $"other piece ({other!.Name})" : "other half")} in the same way. Close the zip and check that the top edges are level.
            4. {(later != null ? $"The rest of the seam is sewn in the step “{later}”: below the zip with a zipper foot, from the notch to the lower end.{(side ? " The right side is sewn there along its whole length." : "")}"
                : $"Sew the rest of the seam below the zip with a zipper foot, from the notch to the lower end. Press it open.{(side ? " Sew the right side along its whole length." : "")}")}
            """, $"""
            1. Obrzuć brzegi, w które wszyjesz zamek. Letnim żelazkiem rozprasuj ząbki zamka, żeby się odchyliły.
            2. {(side ? "Zamek jest tylko w **lewym** boku, jeszcze niezszytym." : "Szew jest jeszcze niezszyty.")} Otwarty zamek połóż prawą stroną na prawej stronie tkaniny, ząbkami na linii szwu. Przyszyj taśmę
               stopką do zamków krytych, od górnego brzegu do nacięcia.
            3. Drugą taśmę przyszyj tak samo do {(side ? $"drugiego elementu ({other!.Name})" : "drugiej połowy")}. Zapnij zamek i sprawdź, czy górne brzegi są na jednej wysokości.
            4. {(later != null ? $"Resztę szwu zszyjesz w kroku „{later}”: poniżej zamka zwykłą stopką do zamków, od nacięcia do dołu.{(side ? " Prawy bok zszyjesz tam na całej długości." : "")}"
                : $"Resztę szwu poniżej zamka zszyj zwykłą stopką do zamków, od nacięcia do dołu. Rozprasuj.{(side ? " Prawy bok zszyj na całej długości." : "")}")}
            """), other == null ? [zip.Piece] : [zip.Piece, other], [closes < 0 ? seam : null],
            other == null
                ? Flat(Say("The notch shows where the zip ends", "Nacięcie pokazuje koniec zamka"), (zip.Piece, "right"))
                : Flat(Say("The notches on both pieces show where the zip ends", "Nacięcia na obu elementach pokazują koniec zamka"), (zip.Piece, "right"), (other, "right")),
            FigureFactory.Machine("straight", 2.5, needle: "80/12 universal", foot: Say("concealed zip", "do zamków krytych"), notes: Say("The rest of the seam: ordinary zipper foot", "Reszta szwu: zwykła stopka do zamków")));
    }

    private static void AddWaistbandStep(Project p, Piece band, Seam seam, WaistbandOpening opening, string height, string overlap)
    {
        var panels = seam.AllEdges().Select(e => e.Piece).Where(id => id != band.Id).ToHashSet();
        p.Instructions.Insert(AfterTheWaist(p, panels), WaistbandStep(p, band, seam, opening, Cm(p, height, band), Cm(p, overlap, band)));
        InstructionDraft.UpdateCutting(p);
    }

    /// <summary>Pieces of interfacing cut after another piece: their formulas follow it.</summary>
    public static IEnumerable<Piece> InterfacingOf(Project p, Piece piece)
    {
        // not "LowerFront." for the front
        var name = new System.Text.RegularExpressions.Regex($@"(?<![\w.]){System.Text.RegularExpressions.Regex.Escape(NameInFormulas(piece))}\.");
        return p.Pieces.Where(x => x != piece && InstructionDraft.IsInterfacing(p, x) && x.Points.Any(q => name.IsMatch(q.X) || name.IsMatch(q.Y)));
    }

    internal static string WaistbandPlace(WaistbandOpening? opening) => opening switch
    {
        WaistbandOpening.Front => Say(" at the centre front", " na środku przodu"),
        WaistbandOpening.Back => Say(" at the centre back", " na środku tyłu"),
        WaistbandOpening.Side => Say(" at the side", " z boku"),
        _ => "",
    };

    /// <summary>How a folded waistband is sewn on. <paramref name="opening"/> null: it opens somewhere the project does not tell.</summary>
    internal static InstructionStep WaistbandStep(Project p, Piece band, Seam seam, WaistbandOpening? opening, string height, string overlap)
    {
        var closed = opening == WaistbandOpening.None;
        var panels = seam.AllEdges().Select(e => e.Piece).Where(id => id != band.Id).ToHashSet();
        var ends = closed ? p.Seams.FirstOrDefault(s => s != seam && s.AllEdges().All(e => e.Piece == band.Id)) : null;
        var where = WaistbandPlace(opening);
        var text = closed
            ? Say($"""
              1. Sew the short ends of the waistband together, right sides facing, and press the seam open.
              2. Pin one long edge to the waist, right sides together, matching the notches with the centres and the side seams. Sew and press the allowances
                 towards the band.
              3. Press the other long edge under, fold the band in half ({height} wide) and pin it on the inside, so that it covers the seam by 2 mm.
              4. Topstitch from the right side, exactly in the seam. For elastic leave 5 cm open, pull it through and close the gap.
              """, $"""
              1. Zszyj krótsze brzegi paska prawymi stronami do siebie i rozprasuj szew.
              2. Przypnij jeden długi brzeg do talii prawą stroną do prawej; nacięcia muszą trafić w środki i szwy boczne. Zszyj, a naddatki odprasuj
                 w stronę paska.
              3. Drugi długi brzeg zaprasuj pod spód, złóż pasek na pół (szerokość {height}) i przypnij od środka tak, żeby zakrył szew o 2 mm.
              4. Przestebnuj od prawej strony dokładnie w linii szwu. Jeśli w pasku ma być guma, zostaw 5 cm otworu, wciągnij ją i zamknij otwór.
              """)
            : Say($"""
              1. Interface the waistband. Press it in half lengthwise, wrong sides together, open it again and press the allowance of the edge that is not
                 sewn to the waist under.
              2. Pin the notched edge to the waist, right sides together: the notches meet the centres and the side seams, and the overlap of {overlap} reaches
                 beyond the opening{where}. Sew and press the allowances towards the band.
              3. Fold the ends of the band right sides together, sew across them, trim the corners and turn.
              4. Pin the pressed edge on the inside, so that it covers the seam by 2 mm, and topstitch from the right side, exactly in the seam.
              5. Make a buttonhole in the end that lies on top and sew the button to the overlap.
              """, $"""
              1. Podklej pasek flizeliną. Zaprasuj go wzdłuż na pół lewą stroną do środka, rozłóż i zaprasuj pod spód naddatek brzegu, którego nie
                 przyszywasz do talii.
              2. Przypnij brzeg z nacięciami do talii prawą stroną do prawej: nacięcia trafiają w środki i szwy boczne, a zakładka {overlap} wystaje
                 poza zapięcie{where}. Zszyj, a naddatki odprasuj w stronę paska.
              3. Końce paska złóż prawą stroną do środka, zszyj w poprzek, przytnij narożniki i wywiń.
              4. Zaprasowany brzeg przypnij od środka tak, żeby zakrył szew o 2 mm, i przestebnuj od prawej strony dokładnie w linii szwu.
              5. W końcu, który leży na wierzchu, zrób dziurkę, a na zakładce przyszyj guzik.
              """);
        return new InstructionStep
        {
            Title = band.Name, Body = text, Role = StepRoles.Waistband, Drafted = InstructionDraft.Signature(text),
            Pieces = [band.Id, .. InterfacingOf(p, band).Select(x => x.Id), .. panels],
            Seams = [.. new[] { ends, seam }.OfType<Seam>().Select(s => s.Id)],
            Figures =
            [
                Captioned(FigureFactory.ForSeam(p, seam), Say("The waistband and the edges it is sewn to", "Pasek i krawędzie, do których się go przyszywa")),
                FigureFactory.Section(SectionTypes.WaistBand, Say("The finished waistband in cross-section", "Gotowy pasek w przekroju")),
            ],
        };
    }
}

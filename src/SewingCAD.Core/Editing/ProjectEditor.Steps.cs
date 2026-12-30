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

    /// <summary>The step sews panels of the garment to each other (a shoulder, side, inseam, crotch).</summary>
    private static bool JoinsPanels(Project p, InstructionStep step) => step.Seams.Select(id => p.Seams.FirstOrDefault(s => s.Id == id))
        .Any(s => s != null && s.AllEdges().All(e => p.FindPiece(e.Piece) is { } x && IsPanelRegion(x)));

    private static bool SewsWaistband(Project p, InstructionStep step) => step.Seams.Select(id => p.Seams.FirstOrDefault(s => s.Id == id))
        .Any(s => s != null && s.AllEdges().Any(e => p.FindPiece(e.Piece)?.Placement.Region == "waistband"));

    /// <summary>Pockets and flies are made while the panels still lie flat: before the first step that joins them.</summary>
    private static int WhileFlat(Project p)
    {
        var i = p.Instructions.FindIndex(s => JoinsPanels(p, s));
        if (i < 0) i = p.Instructions.FindIndex(s => SewsWaistband(p, s));
        return i < 0 ? BeforeFinishing(p) : i;
    }

    /// <summary>The end of the instructions, but before the steps at their end that only hem and press.</summary>
    private static int BeforeFinishing(Project p)
    {
        string[] words = ["hem", "finish", "press", "podwin", "podłoż", "wykończ", "prasowan", "dół", "dołu"];
        var i = p.Instructions.Count;
        while (i > 1 && words.Any(w => p.Instructions[i - 1].Title.Contains(w, StringComparison.OrdinalIgnoreCase)) && p.Instructions[i - 1].Seams.Count == 0) i--;
        return i;
    }

    /// <summary>The waistband closes the waist after everything that ends in it.</summary>
    private static int AfterTheWaist(Project p, IReadOnlyCollection<string> panels)
    {
        var last = p.Instructions.FindLastIndex(s => s.Seams.Select(id => p.Seams.FirstOrDefault(x => x.Id == id)).Any(x => x != null && x.AllEdges().Any(e => panels.Contains(e.Piece))));
        return last < 0 ? BeforeFinishing(p) : last + 1;
    }

    private static InstructionStep AddStep(Project p, int index, string title, string body, IEnumerable<Piece> pieces, IEnumerable<Seam?> seams, params StepFigure[] figures)
    {
        var step = AddInstruction(p, title, body, pieces.Select(x => x.Id).Distinct().ToList(), seams.OfType<Seam>().Select(s => s.Id).Distinct().ToList(), index);
        step.Figures.AddRange(figures);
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
        AddStep(p, WhileFlat(p), Say("Slanted pockets", "Kieszenie skośne"), Say("""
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
            """), [pocket.Front, pocket.Facing, pocket.UpperBag, pocket.UnderBag], [opening, bags],
            Flat(Say("The front, the facing and both bags", "Przód, obłożenie i oba worki"), (pocket.Front, "right"), (pocket.Facing, "right"), (pocket.UpperBag, "wrong"), (pocket.UnderBag, "right")),
            Captioned(FigureFactory.ForSeam(p, opening), Say("The front bag on the opening", "Worek przedni na wejściu kieszeni")),
            FigureFactory.Machine("straight", 2.5, needle: "80/12 universal", foot: Say("standard", "standardowa")));

    private static void AddFlyStep(Project p, ZipFly fly, int centre)
    {
        var below = p.Seams.FirstOrDefault(s => s.AllEdges().Contains((fly.Front.Id, centre)));
        AddStep(p, WhileFlat(p), Say("Zip fly", "Rozporek"), Say("""
            1. Interface the facing and the shield. Neaten the rounded edge of the facing. Fold the shield lengthwise, wrong sides together, and
               neaten its long edges together.
            2. Sew the centre seam of the fronts from the notch at the end of the fly downwards; secure the start with a few back stitches.
            3. Sew the facing to the front that lies on top (the left one, for women often the right one), right sides together, from the waist to the
               notch. Trim to 5 mm, turn the facing to the inside and press.
            4. On the other front press the allowance under so that the fold lies 3 mm beyond the centre line. Lay it on the zip tape close to the
               teeth, put the shield underneath and sew through all of them.
            5. Lay the fronts centre on centre and pin. Turn the work over and sew the second zip tape to the facing only, with two rows of stitches.
            6. Fold the shield out of the way and topstitch along the line marked on the front. Then put it back and sew a bar tack at the end
               of the curve through all layers.
            """, """
            1. Podklej flizeliną obłożenie i listewkę. Obrzuć zaokrąglony brzeg obłożenia. Listewkę złóż wzdłuż na pół lewą stroną do środka
               i obrzuć razem jej długie brzegi.
            2. Zszyj szew środkowy przodów od nacięcia na końcu rozporka w dół; początek wzmocnij kilkoma ściegami wstecz.
            3. Przyszyj obłożenie do przodu, który leży na wierzchu (lewego, w spodniach damskich często prawego), prawą stroną do prawej,
               od talii do nacięcia. Przytnij naddatki do 5 mm, wywiń obłożenie na lewą stronę i zaprasuj.
            4. Na drugim przodzie zaprasuj naddatek pod spód tak, żeby zagięcie wystawało 3 mm poza linię środka. Połóż je na taśmie zamka tuż przy
               ząbkach, pod spód podłóż listewkę i przeszyj wszystko razem.
            5. Ułóż przody środek na środek i zepnij szpilkami. Od lewej strony przyszyj drugą taśmę zamka do samego obłożenia, dwoma rzędami ściegu.
            6. Odchyl listewkę i przestebnuj rozporek wzdłuż linii zaznaczonej na przodzie. Potem ułóż ją z powrotem i na końcu łuku zrób rygiel
               przez wszystkie warstwy.
            """), [fly.Front, fly.Facing, fly.Shield], [below != null && !IsInSteps(p, below) ? below : null],
            Flat(Say("The front with the topstitching line, the facing and the shield", "Przód z linią stębnowania, obłożenie i listewka"), (fly.Front, "right"), (fly.Facing, "wrong"), (fly.Shield, "wrong")),
            FigureFactory.Machine("straight", 2.5, needle: "80/12 universal", foot: Say("zipper", "do zamków"), notes: Say("Topstitching 3 mm long, bar tack: dense zigzag 2 mm wide", "Stębnowanie ściegiem 3 mm, rygiel: gęsty zygzak szerokości 2 mm")));
    }

    private static void AddZipStep(Project p, SeamZip zip, Piece? other, Seam? seam)
    {
        // a zip is sewn to edges that are still open: before the step that closes the seam
        var closes = seam == null ? -1 : p.Instructions.FindIndex(s => s.Seams.Contains(seam.Id));
        var side = zip.AtSide;
        AddStep(p, closes < 0 ? WhileFlat(p) : closes, side ? Say("Concealed zip in the side", "Kryty zamek w boku") : Say("Concealed zip in the centre seam", "Kryty zamek w szwie środkowym"),
            Say($"""
            1. Neaten the edges the zip goes into. Press the teeth of the zip flat with a cool iron, so that they unroll.
            2. {(side ? "The zip goes only into the **left** side, which is still open." : "The seam is still open.")} Lay the open zip face down on the right side of the fabric, the teeth on the seam line. Sew the
               tape with a concealed zip foot from the top edge to the notch.
            3. Sew the other tape to the {(side ? $"other piece ({other!.Name})" : "other half")} in the same way. Close the zip and check that the top edges are level.
            4. Sew the rest of the seam below the zip with a zipper foot, from the notch to the lower end. Press it open.{(side ? " Sew the right side along its whole length." : "")}
            """, $"""
            1. Obrzuć brzegi, w które wszyjesz zamek. Letnim żelazkiem rozprasuj ząbki zamka, żeby się odchyliły.
            2. {(side ? "Zamek jest tylko w **lewym** boku, jeszcze niezszytym." : "Szew jest jeszcze niezszyty.")} Otwarty zamek połóż prawą stroną na prawej stronie tkaniny, ząbkami na linii szwu. Przyszyj taśmę
               stopką do zamków krytych, od górnego brzegu do nacięcia.
            3. Drugą taśmę przyszyj tak samo do {(side ? $"drugiego elementu ({other!.Name})" : "drugiej połowy")}. Zapnij zamek i sprawdź, czy górne brzegi są na jednej wysokości.
            4. Resztę szwu poniżej zamka zszyj zwykłą stopką do zamków, od nacięcia do dołu. Rozprasuj.{(side ? " Prawy bok zszyj na całej długości." : "")}
            """), other == null ? [zip.Piece] : [zip.Piece, other], [side || seam != null && IsInSteps(p, seam) ? null : seam],
            other == null
                ? Flat(Say("The notch shows where the zip ends", "Nacięcie pokazuje koniec zamka"), (zip.Piece, "right"))
                : Flat(Say("The notches on both pieces show where the zip ends", "Nacięcia na obu elementach pokazują koniec zamka"), (zip.Piece, "right"), (other, "right")),
            FigureFactory.Machine("straight", 2.5, needle: "80/12 universal", foot: Say("concealed zip", "do zamków krytych"), notes: Say("The rest of the seam: ordinary zipper foot", "Reszta szwu: zwykła stopka do zamków")));
    }

    private static void AddWaistbandStep(Project p, Piece band, Seam seam, WaistbandOpening opening, string height, string overlap)
    {
        var closed = opening == WaistbandOpening.None;
        var panels = seam.AllEdges().Select(e => e.Piece).Where(id => id != band.Id).ToHashSet();
        var ends = closed ? p.Seams.FirstOrDefault(s => s != seam && s.AllEdges().All(e => e.Piece == band.Id)) : null;
        var where = opening switch
        {
            WaistbandOpening.Front => Say("at the centre front", "na środku przodu"),
            WaistbandOpening.Back => Say("at the centre back", "na środku tyłu"),
            _ => Say("at the side", "z boku"),
        };
        var text = closed
            ? Say($"""
              1. Sew the short ends of the waistband together, right sides facing, and press the seam open.
              2. Pin one long edge to the waist, right sides together, matching the notches with the centres and the side seams. Sew and press the allowances
                 towards the band.
              3. Press the other long edge under, fold the band in half ({Cm(p, height, band)} wide) and pin it on the inside, so that it covers the seam by 2 mm.
              4. Topstitch from the right side, exactly in the seam. For elastic leave 5 cm open, pull it through and close the gap.
              """, $"""
              1. Zszyj krótsze brzegi paska prawymi stronami do siebie i rozprasuj szew.
              2. Przypnij jeden długi brzeg do talii prawą stroną do prawej; nacięcia muszą trafić w środki i szwy boczne. Zszyj, a naddatki odprasuj
                 w stronę paska.
              3. Drugi długi brzeg zaprasuj pod spód, złóż pasek na pół (szerokość {Cm(p, height, band)}) i przypnij od środka tak, żeby zakrył szew o 2 mm.
              4. Przestebnuj od prawej strony dokładnie w linii szwu. Jeśli w pasku ma być guma, zostaw 5 cm otworu, wciągnij ją i zamknij otwór.
              """)
            : Say($"""
              1. Interface the waistband. Press it in half lengthwise, wrong sides together, open it again and press the allowance of the edge that is not
                 sewn to the waist under.
              2. Pin the notched edge to the waist, right sides together: the notches meet the centres and the side seams, and the overlap of {Cm(p, overlap, band)} reaches
                 beyond the opening {where}. Sew and press the allowances towards the band.
              3. Fold the ends of the band right sides together, sew across them, trim the corners and turn.
              4. Pin the pressed edge on the inside, so that it covers the seam by 2 mm, and topstitch from the right side, exactly in the seam.
              5. Make a buttonhole in the end that lies on top and sew the button to the overlap.
              """, $"""
              1. Podklej pasek flizeliną. Zaprasuj go wzdłuż na pół lewą stroną do środka, rozłóż i zaprasuj pod spód naddatek brzegu, którego nie
                 przyszywasz do talii.
              2. Przypnij brzeg z nacięciami do talii prawą stroną do prawej: nacięcia trafiają w środki i szwy boczne, a zakładka {Cm(p, overlap, band)} wystaje
                 poza zapięcie {where}. Zszyj, a naddatki odprasuj w stronę paska.
              3. Końce paska złóż prawą stroną do środka, zszyj w poprzek, przytnij narożniki i wywiń.
              4. Zaprasowany brzeg przypnij od środka tak, żeby zakrył szew o 2 mm, i przestebnuj od prawej strony dokładnie w linii szwu.
              5. W końcu, który leży na wierzchu, zrób dziurkę, a na zakładce przyszyj guzik.
              """);
        AddStep(p, AfterTheWaist(p, panels), band.Name, text, [band, .. panels.Select(id => GetPiece(p, id))], [ends, seam],
            Captioned(FigureFactory.ForSeam(p, seam), Say("The waistband and the edges it is sewn to", "Pasek i krawędzie, do których się go przyszywa")),
            FigureFactory.Section(SectionTypes.WaistBand, Say("The finished waistband in cross-section", "Gotowy pasek w przekroju")));
    }
}

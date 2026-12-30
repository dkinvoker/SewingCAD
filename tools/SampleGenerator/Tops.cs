using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;
using static SewingCAD.Core.Editing.Blocks;
using static SampleGenerator.Kit;

namespace SampleGenerator;

/// <summary>Menswear tops.</summary>
public static partial class Samples
{
    private const string Ivory = "#F5F1E8";

    // ------------------------------------------------------------------ 1. T-shirt

    public static Project TShirt()
    {
        var p = New("Koszulka T-shirt męska", "Koszulki", "men", 2,
            "Klasyczny T-shirt z dzianiny jersey z krótkim rękawem i ściągaczem przy dekolcie.",
            """
            # Koszulka T-shirt męska

            Podstawowy, luźny T-shirt z **dzianiny bawełnianej jersey**. Dobry pierwszy projekt na maszynie
            z owerlokiem albo ściegiem elastycznym.

            ## Materiały
            - jersey bawełniany 160–180 g/m², szerokość 150 cm,
            - ściągacz (rib) 20 × 50 cm na wykończenie dekoltu,
            - nici poliestrowe w kolorze dzianiny, igła do dzianin (stretch) 80.

            ## Parametry
            Wykrój jest sparametryzowany: szerokość wynika z obwodu klatki (`q = chest/4 + 2.5`), długość z wzrostu,
            a długość ściągacza to 87% zmierzonego obwodu dekoltu. Główka rękawa sama dopasowuje się do podkroju pachy. Zmień wymiary w zakładce *Wymiary* lub wybierz rozmiar S–XL.

            > Wskazówka: przy cienkiej dzianinie zwiększ luz (`ease`) do 3 cm.
            """);
        Mat(p, "jersey", "Jersey bawełniany", FabricTypes.Jersey, "#2F4858", 170, foldedToMiddle: true);
        Mat(p, "rib", "Ściągacz", FabricTypes.Knit, "#2F4858", 220, notes: "Rozciągliwość min. 50%");
        p.ThreadColor = "#2F4858";
        Sizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("ease", "2.5", "Luz na ćwiartkę obwodu"),
            ("q", "chest/4 + ease", "Ćwiartka obwodu z luzem"),
            ("length", "height*0.4", "Długość od podstawy szyi"),
            ("neckW", "neck/6 + 2", "Połowa szerokości dekoltu"),
            ("armDepth", "chest/8 + 13.5", "Głębokość pachy"),
            ("sw", "upperArm + 5", "Szerokość rękawa"),
            ("capX", Blocks.CapTop("sw", "front.SH.len", "back.SH.len"), "Szczyt główki od tylnej pachy"),
            ("capH", Blocks.CapHeight("back.SH.len"), "Wysokość główki dopasowana do podkroju"),
            ("sleeveLen", "capH + 11", "Długość rękawa"),
            ("hemW", "sw - 5", "Szerokość dołu rękawa"));

        var front = Bodice(p, "front", "Przód", "jersey", new BodiceOptions { NeckDepth = "neckW + 3", ShoulderLen = "shoulder + 0.5", HemFlare = "0.5" })
            .Allowance("1").Sa("CN", "0.7").Sa("HS", "2.5");
        var back = Bodice(p, "back", "Tył", "jersey", new BodiceOptions { NeckDepth = "2", ShoulderLen = "shoulder + 0.5", HemFlare = "0.5", Back = true })
            .Allowance("1").Sa("CN", "0.7").Sa("HS", "2.5");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "jersey").Allowance("1").Sa("WR", "2.5");
        ArmholeNotches(p, front, back, sleeve);
        var band = Rect(p, "band", "Ściągacz dekoltu", "rib", $"{Len(("front", "CN"), ("back", "CN"))}*2*0.87", "5", "collar").Allowance("0.7")
            .Note("Złóż wzdłuż na pół (prawą stroną na zewnątrz). Wszywaj lekko naciągając.");
        band.Piece.Placement.Folded = true;
        BandNotches(band, "A", "D", "band.B.x/4", "band.B.x/2", "band.B.x*0.75");

        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = SewMany(p, "Ściągacz do dekoltu", [(band, "A")], [(front, "CN"), (back, "CN")], "-13%");
        var s3 = Sew(p, sleeve, "CT", front, "SH", "Główka – przód");
        var s4 = Sew(p, sleeve, "L", back, "SH", "Główka – tył");
        var s5 = Sew(p, front, "AP", back, "AP", "Boki");
        var s6 = Sew(p, sleeve, "R", sleeve, "WL", "Szew rękawa");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Label, back.Id, "1", "4", size: 3, color: "#FFFFFF", finish: "fabric", name: "Metka", text: "M");

        Step(p, "Przygotowanie i krojenie", """
            1. **Zdekatyzuj dzianinę**: wypierz ją i wysusz tak, jak będziesz prać gotową koszulkę – bawełna kurczy się nawet o 5%.
            2. Złóż oba brzegi fabryczne do środka, **prawą stroną do wewnątrz**, tak żeby się spotkały – powstaną **dwa złożenia**.
               Kolumienki (oczka) muszą biec prosto, równolegle do złożeń.
            3. Do jednego złożenia przyłóż **krawędź środka przodu**, do drugiego tyłu. Potem rozłóż resztę dzianiny i odrysuj
               na niej rękawy, jeden w lustrzanym odbiciu – nitka prosta wzdłuż kolumienek.
            4. Ściągacz wytnij tak, żeby **największa rozciągliwość szła wzdłuż** paska.
            5. Zaznacz nacięcia (3 mm w naddatku): środek główki rękawa, środek przodu i tyłu na dekolcie oraz znaki na
               podkrojach pach i główce – **jedno nacięcie to przód, dwa to tył**.

            > Tnij nożem krążkowym na macie – nożyczki ciągną dzianinę i krawędzie wychodzą faliste.
            """, [front, back, sleeve, band])
            .Cutting("jersey", "Układ na dzianinie z dwoma złożeniami");
        Step(p, "Ustawienie maszyny", """
            Do dzianiny potrzebujesz ściegu, który się rozciąga razem z materiałem:

            - **owerlok 4-nitkowy** – idealny do wszystkich szwów konstrukcyjnych (różnicowy transport 1,3–1,5),
            - albo **ścieg elastyczny** („błyskawica”) na zwykłej maszynie, długość 2,5 mm, i zygzak do obrzucenia,
            - **igła stretch 75/11 lub 80/12** – ma zaokrąglony czubek, który nie przecina oczek.

            Zrób próbę na skrawku złożonym podwójnie: szew po rozciągnięciu nie może pękać ani falować.
            """, [front])
            .Machine("overlock", 2.5, 4, "80/12 stretch", "standardowa", "Transport różnicowy 1,3; nacisk stopki lekko zmniejszony")
            .Machine("stretch", 2.5, 0, "80/12 stretch", "standardowa", "Alternatywa bez owerloka");
        Step(p, "Zszyj ramiona", """
            1. Połóż tył prawą stroną do góry, przód na nim **prawą stroną w dół** – ramiona do ramion.
            2. Spnij szpilkami w poprzek szwu, główkami na zewnątrz.
            3. Na szew przyłóż **taśmę stabilizującą** (tasiemkę 6 mm lub pasek flizeliny tasiemkowej) od strony tyłu.
            4. Zszyj owerlokiem na szerokość naddatku 1 cm, wszywając taśmę.
            5. Zaprasuj naddatki **w stronę tyłu**.
            """, [front, back], [s1])
            .Seam(p, s1, "Ramiona – prawymi stronami do siebie, taśma w szwie")
            .Section(SectionTypes.OverlockedSeam, "Szew owerlokowy, naddatki do tyłu");
        Step(p, "Wszyj ściągacz w dekolt", """
            1. Zszyj krótkie boki ściągacza w obwód (szew 0,7 cm), rozprasuj naddatki.
            2. Złóż ściągacz wzdłuż na pół, **prawą stroną na zewnątrz**, i zaprasuj na parze bez naciągania.
            3. Ściągacz ma nacięcia co ćwierć obwodu. Podziel tak samo dekolt i zaznacz szpilkami. Szew ściągacza ustaw na lewym ramieniu.
            4. Przypnij ściągacz do **prawej strony** dekoltu, surowe brzegi razem, dopasowując ćwiartki.
            5. Szyj na 0,7 cm od strony ściągacza, **naciągając tylko ściągacz** – dekolt leży swobodnie.
            6. Naddatki zaprasuj w stronę koszulki i przestebnuj **podwójną igłą** 6 mm od szwu.

            > Jeśli ściągacz po wszyciu odstaje – był za długi. Skróć go o 1–2 cm: zmniejsz mnożnik `0.87` w długości elementu *Ściągacz dekoltu*.
            """, [band, front, back], [s2])
            .Seam(p, s2, "Ściągacz złożony na pół, wszyty w dekolt prawą stroną")
            .Section(SectionTypes.FoldedBand, "Ściągacz złożony – przekrój");
        Step(p, "Wszyj rękawy na płasko", """
            1. Rozłóż korpus prawą stroną do góry. Rękaw połóż **prawą stroną w dół**.
            2. Nacięcie na szczycie główki przypnij do szwu ramienia, potem końce główki do końców podkroju pachy.
            3. Dopasuj nacięcia: pojedyncze do przodu, podwójne do tyłu. Główka jest tak długa jak podkrój, nie trzeba jej marszczyć.
            4. Zszyj owerlokiem od strony rękawa. Naddatki zaprasuj w stronę rękawa.

            Wszywanie *na płasko* (przed zszyciem boków) jest dużo łatwiejsze niż wszywanie w okrągło.
            """, [sleeve, front, back], [s3, s4])
            .Seams(p, "Główka rękawa do podkroju – nacięcie przy szwie ramienia", s3)
            .Pose(sleeve, rotY: 20, lift: 6);
        Step(p, "Zszyj boki i rękawy", """
            1. Złóż koszulkę prawą stroną do środka, wyrównaj dół rękawa i dół korpusu.
            2. **Szwy pod pachą muszą się spotkać** – przypnij je najpierw, naddatki skieruj w przeciwne strony.
            3. Zszyj jednym ciągłym szwem: od dołu rękawa, przez pachę, do dołu koszulki.
            4. Zabezpiecz końce łańcuszka owerloka – przewlecz je igłą z dużym uchem pod szew.
            """, [front, back, sleeve], [s5, s6])
            .Seams(p, "Boki – przód na tyle prawymi stronami", s5)
            .Seams(p, "Szew rękawa", s6);
        Step(p, "Podłóż dół i rękawy", """
            1. Podwiń dół koszulki na **2,5 cm** do lewej strony i zaprasuj. Przypnij co 8 cm.
            2. Aby podwinięcie nie falowało, możesz podkleić je pasem taśmy klejowej do dzianin (*stretch tape*).
            3. Przeszyj od prawej strony **podwójną igłą** 4 mm, ścieg prosty 3 mm, 2 cm od dołu.
            4. Tak samo podłóż rękawy.
            5. Wyciągnij nitki na lewą stronę i zawiąż. Przyszyj metkę na środku tyłu.
            6. Zaprasuj całość przez tkaninę zaparzaczkę – żelazko na „bawełna”, bez przesuwania po dzianinie.
            """, [front, back, sleeve])
            .Machine("twin-needle", 3, 0, "podwójna stretch 4,0/75", "standardowa", "Napięcie górnej nici lekko zmniejszone")
            .Section(SectionTypes.SingleFoldHem, "Podwinięcie pojedyncze z dwuigłą")
            .Stitched("Linia stebnowania dołu", front, "right", StitchStyles.TwinNeedle, "HS");
        Interfacing(p, FuseStrip(p, "shoulderTape", "Taśma z flizeliny na ramiona", Len(("front", "NS")), "1", 2));
        return p;
    }

    // ------------------------------------------------------------------ shared shirt back with yoke

    private static (PieceBuilder Yoke, PieceBuilder Back) ShirtBack(Project p, string material, string yokeMaterial)
    {
        var yoke = Piece(p, "yoke", "Karczek", yokeMaterial)
            .Pt("CN", "0", "2").Pt("NS", "neckW", "0").Pt("SH", $"NS.x + shoulder*cos({BackShoulderAngle})", $"shoulder*sin({BackShoulderAngle})")
            .Pt("YA", "SH.x - 0.8", "yokeD").Pt("YC", "0", "yokeD")
            .Outline("CN", "NS", "SH", "YA", "YC").Neckline(BackShoulderAngle).Fold("YC")
            .Label("CN", "dekolt").Label("NS", "ramię").Label("SH", "pacha").Label("YA", "szew karczka")
            .Grain("NS.x + 3", "2", "yokeD - 2").Cut(2).Place("back")
            .Note("Wytnij 2 razy na złożeniu: wierzch i podszewka karczka.");
        // the armhole of the back goes on in the direction of the yoke's
        var back = Piece(p, "back", "Tył", material)
            .Pt("YC", "0", "yokeD").Pt("YA", "yoke.YA.x", "yokeD").Pt("AP", "q", "armDepth").Pt("HS", "q + 0.5", "length")
            .Pt("CH", "0", "length + tail")
            .Pt("a1", "YA.x + (YA.x - yoke.SH.x)*(a1.y - YA.y)/(YA.y - yoke.SH.y)", "YA.y + (AP.y - YA.y)*0.25", true)
            .Pt("a2", "AP.x - (AP.y - YA.y)*0.25", "AP.y", true)
            .Outline("YC", "YA", "AP", "HS", "CH").C("YA", "a1", "a2").Hem("HS", "AP", "CH").Fold("CH")
            .Label("YC", "szew karczka").Label("YA", "pacha").Label("AP", "bok").Label("HS", "dół")
            .Sa("HS", "1.2", "dół").Notch("AP").Grain("q*0.45", "yokeD + 5", "length - 8")
            .Place("back", top: 0);
        return (yoke, back);
    }

    /// <summary>Slit at the back of a shirt sleeve and the bias strip that binds it.</summary>
    private static PieceBuilder SleevePlacket(Project p, PieceBuilder sleeve, string material)
    {
        sleeve.Pt("S1", "WL.x + hemW*0.25", "sleeveLen").Pt("S2", "S1.x", "sleeveLen - 12").Line("S1", "S2", "rozporek mankietu");
        return Rect(p, "sleeveBinding", "Lamówka rozporka", material, "3.5", "25").Cut(2).Allowance("0")
            .Note("Pasek na obie krawędzie rozcięcia długości 12 cm.");
    }

    private static void SleevePlacketStep(Project p, PieceBuilder sleeve, PieceBuilder binding) =>
        Step(p, "Rozporek rękawa", """
            Rozporek szyje się **na płasko, zanim rękaw trafi do podkroju** – potem trudno się do niego dostać.

            1. Przeszyj wąskie „V” wokół linii rozporka: 5 mm od niej przy dole, zbiegając do zera na czubku. Rozetnij do czubka.
            2. Rozłóż rozcięcie w linię prostą i przyłóż lamówkę prawą stroną do **lewej** strony rękawa. Zszyj na 5 mm,
               na czubku łapiąc tylko 1–2 nitki rękawa.
            3. Podwiń drugi brzeg lamówki 7 mm, przełóż na prawą stronę, zakryj szew i przestebnuj 1 mm od brzegu.
            4. Złóż rękaw przy rozcięciu i przeszyj czubek lamówki skośnie – nie będzie się wywijać na wierzch.
            5. Lamówkę od strony przodu rękawa podwiń do środka, tylną zostaw wystawioną pod guzik.
            """, [sleeve, binding])
            .Flat("Rękaw z linią rozporka i lamówka", (sleeve, "wrong"), (binding, "right"))
            .Section(SectionTypes.Binding, "Lamówka obejmuje brzeg rozcięcia");

    private static void ShirtVars(Project p, string ease, string lengthK)
    {
        Vars(p,
            ("ease", ease, "Luz na ćwiartkę obwodu"),
            ("q", "chest/4 + ease", "Ćwiartka obwodu z luzem"),
            ("length", $"height*{lengthK}", "Długość od podstawy szyi do boku"),
            ("tail", "5", "Wydłużenie poły na środku"),
            ("neckW", "neck/6 + 1", "Połowa szerokości dekoltu"),
            ("armDepth", "chest/8 + 13", "Głębokość pachy"),
            ("yokeD", "9", "Głębokość karczka"),
            ("placket", "1.75", "Połowa szerokości listwy guzikowej (brzeg przodu od środka)"),
            ("sw", "upperArm + 8", "Szerokość rękawa"),
            ("capX", Blocks.CapTop("sw", "front.SH.len", "(yoke.SH.len + back.YA.len)"), "Szczyt główki od tylnej pachy"),
            ("capH", Blocks.CapHeight("(yoke.SH.len + back.YA.len)"), "Wysokość główki dopasowana do podkroju"),
            ("cuffH", "6.5", "Wysokość mankietu"),
            ("sleeveLen", "armLength - cuffH + 2", "Długość rękawa bez mankietu"),
            ("hemW", "wrist + 12", "Szerokość dołu rękawa (2 zakładki)"),
            ("cuffW", "wrist + 6", "Długość mankietu"));
    }

    // ------------------------------------------------------------------ 2. classic shirt

    public static Project Shirt()
    {
        var p = New("Koszula męska klasyczna", "Koszule", "men", 4,
            "Koszula z oxfordu z karczkiem, kołnierzem na stójce, mankietami i kieszonką.",
            """
            # Koszula męska klasyczna

            Ponadczasowa koszula z **bawełnianego oxfordu**. Projekt pokazuje karczek, listwę guzikową,
            kołnierz ze stójką, mankiety z rozporkiem oraz kieszeń naszywaną.

            ## Materiały
            - oxford bawełniany 120–140 g/m²,
            - flizelina klejowa średnia (kołnierz, stójka, mankiety),
            - guziki 11 mm – 10 szt. (7 na listwie, 1 w stójce, po 1 w każdym mankiecie) i 1 zapasowy.

            ## Parametry
            - `ease` – luz (domyślnie 4 cm na ćwiartkę, czyli 16 cm w obwodzie: *regular fit*),
            - `tail` – o ile poły są dłuższe na środku,
            - `cuffW` – długość mankietu liczona z obwodu nadgarstka.

            Wymiary dobierzesz z listy rozmiarów S–XL albo wpiszesz własne.
            """);
        Mat(p, "oxford", "Oxford błękitny", FabricTypes.Oxford, "#A9C3E0", 130, folded: true);
        Mat(p, "fuse", "Flizelina", FabricTypes.Interfacing, "#FFFFFF", 40, notes: "Klejowa, do kołnierza i mankietów");
        p.ThreadColor = "#A9C3E0";
        Sizes(p, "S", "M", "L", "XL");
        ShirtVars(p, "4", "0.43");

        var front = Bodice(p, "front", "Przód", "oxford", new BodiceOptions
        { NeckDepth = "neckW + 1", HemFlare = "0", Tail = "tail", Extension = "placket", ArmDepth = "armDepth", Q = "q" })
            .Allowance("1").Sa("HS", "1.2").Sa("EH", "4.5", "listwa (1 + 3,5 cm)")
            .Note("Lewy przód: listwa z dziurkami. Prawy przód: guziki.");
        var (yoke, back) = ShirtBack(p, "oxford", "oxford");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "oxford").Allowance("1");
        ArmholeNotches(p, front, back, sleeve, "YA");
        var cuff = Rect(p, "cuff", "Mankiet", "oxford", "cuffW + 3", "cuffH*2", "cuff-right").Cut(2, pair: true).Allowance("1")
            .Note("Złożony na pół, flizelina na połowę wierzchnią.");
        cuff.Piece.Placement.Folded = true;
        cuff.Pt("M1", "0", "cuffH").Pt("M2", "B.x", "cuffH").Line("M1", "M2", "linia złamania");
        // the ends of the stand rise and the ends of the collar drop, so that the collar lies over the stand and the shoulders;
        // the straight distances are shortened by what the curves add to the length
        PieceBuilder Stand(string id, string name, string material) =>
            Piece(p, id, name, material)
                .Pt("S", $"{Len(("front", "CN"), ("yoke", "CN"))} + placket", "1.2", true).Pt("BM", "S.x - 2*S.y^2/(3*S.x)", "4.7").Pt("BL", "0", "BM.y - S.y").Pt("BR", "BM.x*2", "BL.y")
                .Pt("TM", "BM.x", "BM.y - 3.5").Pt("T1", "placket + 0.3", "BL.y - 2.9").Pt("T2", "BR.x - T1.x", "T1.y")
                .Pt("t1", "(T1.x + TM.x)/2", "TM.y", true).Pt("t2", "BR.x - t1.x", "TM.y", true)
                .Pt("b1", "BM.x/2", "BM.y", true).Pt("b2", "BR.x - b1.x", "BM.y", true).Pt("e1", "0.3", "T1.y", true).Pt("e2", "BR.x - e1.x", "T1.y", true)
                .Outline("T1", "TM", "T2", "BR", "BM", "BL").Q("T1", "t1").Q("TM", "t2").Q("T2", "e2").Q("BR", "b2").Q("BM", "b1").Q("BL", "e1")
                .Label("T1", "kołnierz").Label("TM", "kołnierz").Label("BR", "dekolt").Label("BM", "dekolt").Label("T2", "koniec stójki").Label("BL", "koniec stójki")
                .Grain("BM.x", "TM.y + 0.5", "BM.y - 0.5");
        PieceBuilder Collar(string id, string name, string material) =>
            Piece(p, id, name, material)
                .Pt("S", "stand.T1.len", "1.2", true).Pt("K1", "1.8", "7").Pt("KM", "K1.x + S.x - 2*S.y^2/(3*S.x)", "K1.y - S.y").Pt("K2", "KM.x*2 - K1.x", "K1.y")
                .Pt("P1", "0", "0").Pt("P2", "KM.x*2", "0").Pt("PM", "KM.x", "KM.y - 5")
                .Pt("p1", "KM.x*0.6", "PM.y", true).Pt("p2", "P2.x - p1.x", "PM.y", true)
                .Pt("k1", "(K1.x + KM.x)/2", "KM.y", true).Pt("k2", "P2.x - k1.x", "KM.y", true)
                .Outline("P1", "PM", "P2", "K2", "KM", "K1").Q("P1", "p1").Q("PM", "p2").Q("K2", "k2").Q("KM", "k1")
                .Label("P1", "brzeg zewnętrzny").Label("PM", "brzeg zewnętrzny").Label("P2", "szpic").Label("K1", "szpic").Label("K2", "stójka").Label("KM", "stójka")
                .Grain("KM.x", "PM.y + 0.5", "KM.y - 0.5");
        var stand = Stand("stand", "Stójka", "oxford").Cut(2).Allowance("1").Place("collar")
            .Pt("F1", "placket", "BL.y + (BM.y - BL.y)*2*placket/BM.x").Pt("F2", "BR.x - F1.x", "F1.y")
            .Pt("R1", "BM.x - yoke.CN.len", "BM.y - S.y*(yoke.CN.len/BM.x)^2", true).Pt("R2", "BR.x - R1.x", "R1.y", true).Notch("BM", "TM", "F1", "F2", "R1", "R2")
            .Note("Nacięcia na dole: środek przodu, ramię, środek tyłu, ramię, środek przodu.");
        var collar = Collar("collar", "Kołnierz", "oxford").Cut(2).Allowance("1").Place("collar").Notch("KM")
            .Note("Spodni kołnierz przytnij po trzech bokach o 2 mm. Szew schowa się wtedy pod spód.");
        cuff.Notch("M1", "M2");
        var pocket = Rect(p, "pocket", "Kieszeń", "oxford", "12", "13.5", "pocket").Allowance("1").Sa("A", "3.5", "obłożenie");
        pocket.Place("pocket", top: 21, offset: 5);

        var slit = SleevePlacket(p, sleeve, "oxford");
        var collarFuse = Collar("collarFuse", "Flizelina kołnierza", "fuse").Place("flat").Allowance("0");
        var standFuse = Stand("standFuse", "Flizelina stójki", "fuse").Place("flat").Allowance("0");
        var cuffFuse = Rect(p, "cuffFuse", "Flizelina mankietu", "fuse", "cuff.B.x", "cuffH").Cut(2).Allowance("0");

        var cs = ProjectEditor.AddAccessory(p, AccessoryTypes.Button, front.Id, "0", "CN.y + 6", "0", "length - 6", count: 7, size: 1.1,
            color: "#F4F4F0", finish: "pearl", name: "Guziki listwy");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, cuff.Id, "2", "cuffH/2", size: 1.1, color: "#F4F4F0", finish: "pearl", name: "Guzik mankietu").Sets = 2;
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, stand.Id, "placket", "BL.y - 1.3", size: 1.1, color: "#F4F4F0", finish: "pearl", name: "Guzik stójki");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Label, yoke.Id, "0.5", "3.5", size: 3, color: "#1E3A5F", finish: "fabric", name: "Metka", text: "SC");

        var w = "#A9C3E0";
        var sYoke = Sew(p, yoke, "YA", back, "YC", "Karczek – tył", 1, w);
        var sShoulder = Sew(p, yoke, "NS", front, "NS", "Ramiona", 1, w);
        var sCap1 = Sew(p, sleeve, "CT", front, "SH", "Główka – przód", 1, w);
        var sCap2 = SewMany(p, "Główka – tył", [(sleeve, "L")], [(back, "YA"), (yoke, "SH")], null, 1, w);
        var sSide = Sew(p, front, "AP", back, "AP", "Boki (szew francuski)", 0, w);
        var sCuff = SewMany(p, "Mankiet", [(cuff, "C")], [(sleeve, "WR")], "cuffW + 3 - hemW", 1, w);
        var sCollar = SewMany(p, "Kołnierz do stójki", [(stand, "T1"), (stand, "TM")], [(collar, "K2"), (collar, "KM")], null, 1, w);
        var sNeck = SewMany(p, "Stójka do dekoltu", [(stand, "BR"), (stand, "BM")], [(front, "EN"), (front, "CN"), (yoke, "CN")], null, 1, w);
        _ = cs;

        Step(p, "Przygotowanie i krojenie", """
            1. Wypierz i wyprasuj oxford – bawełna koszulowa kurczy się 2–3%.
            2. Złóż tkaninę wzdłuż prawą stroną do środka. Tył i karczek przyłóż **do złożenia**, przody i rękawy
               wytnij w parze. Kołnierz, stójkę i mankiety też tnij przez dwie warstwy – od razu wychodzą po dwie sztuki.
               Kieszeń wytnij na końcu, z rozłożonej, pojedynczej warstwy.
            3. Flizelinę tnij **bez naddatków** – szwy będą cieńsze. Naprasuj ją na wierzchnie części kołnierza i stójki
               oraz na jedną połowę każdego mankietu: żelazko na „wełna”, bez pary,
               docisk 10–12 s w każdym miejscu, nie przesuwaj żelazka.
            4. Zaznacz nacięcia: szczyt główki, znaki na podkrojach pach i główce (jedno to przód, dwa to tył), zakładki na dole
               rękawa, środek tyłu, linię złamania listwy.
            """, [front, back, yoke, sleeve, cuff, collar, stand, pocket, slit, collarFuse, standFuse, cuffFuse])
            .Cutting("oxford", "Układ elementów na tkaninie złożonej wzdłuż")
            .Cutting("fuse", "Flizelina – bez naddatków")
            .Flat("Elementy z flizeliną (kropki)", (collar, "wrong"), (stand, "wrong"), (cuff, "wrong"));
        Step(p, "Ustawienie maszyny", """
            Koszula szyta jest ściegiem prostym o **krótszej długości** niż zwykle – szwy są równiejsze i mocniejsze.
            Do stebnowań przy brzegu (2 mm) użyj stopki z prowadnikiem albo stopki do stębnowania krawędzi.

            > Wymień igłę przed rozpoczęciem – tępa igła robi „zaciągnięcia” na gęstej bawełnie.
            """, [front])
            .Machine("straight", 2.2, 0, "70/10 lub 80/12 microtex", "standardowa", "Szwy konstrukcyjne")
            .Machine("straight", 2.8, 0, "80/12", "do stębnowania krawędzi", "Stebnowania 2 mm i 6 mm od brzegu");
        Step(p, "Listwy przodów", """
            1. Na lewym przodzie zaprasuj naddatek listwy do lewej strony 1 + 3,5 cm: najpierw 1 cm, potem jeszcze raz 3,5 cm.
               Powstaje listwa szerokości 3,5 cm, której środek to środek przodu – tam trafią dziurki i guziki.
            2. Przestebnuj listwę **2 mm od obu brzegów** od prawej strony.
            3. Na prawym przodzie (strona guzików) podwiń listwę tak samo, ale stebnuj tylko wewnętrzny brzeg.
            """, [front])
            .Stitched("Stebnowanie listwy 2 mm od brzegu", front, "right", StitchStyles.Edgestitch, "EH")
            .Section(SectionTypes.DoubleFoldHem, "Listwa podwinięta dwukrotnie");
        Step(p, "Kieszeń", """
            1. Obłożenie kieszeni podwiń 1 + 2,5 cm do lewej strony i przestebnuj.
            2. Pozostałe brzegi zaprasuj na 1 cm do lewej strony – pomoże szablon z kartonu.
            3. Przypnij kieszeń na lewym przodzie wg oznaczeń i przyszyj **2 mm od brzegu**.
            4. Górne rogi wzmocnij małym trójkątem (5 × 10 mm) – tu kieszeń najczęściej się wyrywa.
            """, [front, pocket])
            .Stitched("Przyszycie kieszeni 2 mm od brzegu", pocket, "right", StitchStyles.Edgestitch, "B", "C", "D")
            .Pose(pocket, lift: 3);
        Step(p, "Karczek metodą „burrito”", """
            1. Połóż wierzchni karczek prawą stroną do góry, na nim tył prawą stroną w dół, a na tym spodni karczek
               prawą stroną w dół. Zszyj szew karczka – tył jest teraz „przekładany” między dwiema warstwami.
            2. Odwiń karczki do góry i zaprasuj. Przestebnuj 2 mm od szwu przez obie warstwy karczka.
               Na środek wierzchniego karczka, tuż pod dekoltem, przyszyj metkę – przez jedną warstwę, spodnią odchyl.
            3. Przypnij ramiona przodów do **wierzchniego** karczka prawymi stronami.
            4. Zwiń przody i tył w rulon, wciągnij spodni karczek na wierzch i przypnij ramiona między warstwami
               (jak naleśnik – „burrito”). Zszyj ramiona przez trzy warstwy.
            5. Wywróć całość przez otwór szyi. Wszystkie szwy karczka są teraz ukryte.
            """, [yoke, back, front], [sYoke, sShoulder])
            .Seam(p, sYoke, "Tył między dwiema warstwami karczka")
            .Seam(p, sShoulder, "Ramiona przodu do karczka")
            .Section(SectionTypes.Enclosed, "Szew ukryty między warstwami karczka")
            .Pose(yoke, rotX: -10, lift: 4);
        Step(p, "Kołnierz", """
            1. Złóż dwie części kołnierza prawymi stronami do siebie (wierzchnia z flizeliną na górze).
            2. Zszyj brzeg zewnętrzny i oba szpice, dolną krawędź (wklęsłą, z nacięciem na środku) zostaw otwartą. Na czubku szpica zrób
               **jeden ukośny ścieg**, będzie ostrzejszy.
            3. Przytnij naddatki do 3 mm, rogi ukośnie. Wywróć, wypchnij rogi tępym szpikulcem.
            4. Zaprasuj tak, żeby szew był lekko schowany pod spód. Przestebnuj 6 mm od brzegu.
            """, [collar])
            .Stitched("Kołnierz – stebnowanie 6 mm od brzegu", collar, "right", StitchStyles.Topstitch, "K1", "P1", "PM", "P2")
            .Section(SectionTypes.EnclosedInterfaced, "Kołnierz wywrócony i przestebnowany");
        Step(p, "Stójka i wszycie w dekolt", """
            1. Włóż kołnierz między dwie części stójki (prawe strony stójki do kołnierza). Nacięcia środka tyłu trafiają na siebie, a szpice
               kończą się 2 cm przed końcami stójki, na linii środka przodu. Zszyj górny brzeg i zaokrąglone końce. Łuki natnij co 1 cm.
            2. Wywróć stójkę, zaprasuj.
            3. Przyszyj **spodnią** stójkę do dekoltu: prawa strona stójki do lewej strony koszuli. Dopasuj nacięcia: środek tyłu,
               ramiona i środek przodu.
            4. Wierzchnią stójkę podwiń na 1 cm, przypnij tak, żeby zakryła szew, i przestebnuj 2 mm od brzegu
               dookoła całej stójki.
            """, [collar, stand, front, yoke], [sCollar, sNeck])
            .Seam(p, sCollar, "Kołnierz między warstwami stójki")
            .Seam(p, sNeck, "Stójka do dekoltu – środki dopasowane")
            .Pose(collar, rotX: 30, lift: 8).Pose(stand, lift: 4);
        SleevePlacketStep(p, sleeve, slit);
        Step(p, "Rękawy szwem zakładkowym", """
            1. Rękaw przypnij do podkroju **lewymi stronami** do siebie – szew zakładkowy wychodzi na prawą stronę.
            2. Zszyj na 1 cm. Przytnij naddatek rękawa do 4 mm.
            3. Szerszy naddatek korpusu zawiń wokół węższego i zaprasuj w stronę korpusu.
            4. Przestebnuj 2 mm od zawiniętego brzegu. Od prawej strony widać dwa równoległe szwy.
            """, [sleeve, front, back], [sCap1, sCap2])
            .Seams(p, "Rękaw do podkroju pachy", sCap1)
            .Section(SectionTypes.FlatFelledSeam, "Szew zakładkowy")
            .Pose(sleeve, rotY: 15, lift: 5);
        Step(p, "Boki szwem francuskim", """
            1. Złóż koszulę **lewymi stronami** do siebie. Zszyj bok i rękaw jednym szwem 5 mm od brzegu.
            2. Przytnij naddatki do 3 mm, wywróć na lewą stronę i zaprasuj dokładnie na szwie.
            3. Zszyj drugi raz 6 mm od brzegu – surowe brzegi są zamknięte w środku.
            4. Zaprasuj szew w stronę tyłu.
            """, [front, back, sleeve], [sSide])
            .Seams(p, "Boki – szyte najpierw lewymi stronami", sSide)
            .Section(SectionTypes.FrenchSeam, "Szew francuski");
        Step(p, "Mankiety", """
            1. Mankiet z flizeliną złóż wzdłuż linii złamania prawymi stronami do siebie i zszyj krótkie boki.
            2. Przytnij rogi, wywróć, zaprasuj. Wolny brzeg wierzchniej części podwiń na 1 cm.
            3. Na dole rękawa ułóż **dwie zakładki** w stronę rozporka, aż dół będzie tak długi jak mankiet. Sfastryguj je.
            4. Spodnią część mankietu przyszyj do **lewej** strony dołu rękawa.
            5. Wierzchnią część przełóż na prawą stronę, zakryj szew i przestebnuj dookoła 2 mm od brzegu.
            """, [cuff, sleeve], [sCuff])
            .Seam(p, sCuff, "Mankiet do dołu rękawa")
            .Section(SectionTypes.CuffBand, "Mankiet złożony, zakrywa szew");
        Step(p, "Dół, dziurki i guziki", """
            1. Podłóż dół koszuli wąskim podwinięciem **2 × 6 mm**; na zaokrągleniach zaprasuj ostrożnie parą.
            2. Na lewej listwie zaznacz 7 pionowych dziurek co 9–10 cm. Wykonaj je programem maszyny
               i rozetnij przecinakiem od końców do środka.
            3. W stójce (lewa strona przodu) zrób jedną **poziomą** dziurkę na linii środka przodu, 1,75 cm od końca.
            4. W każdym mankiecie zrób po jednej poziomej dziurce 1,5 cm od końca, po stronie bliżej rozporka od strony przodu.
            5. Przyszyj guziki: 7 na prawej listwie, 1 na prawym końcu stójki i po 1 na drugim końcu każdego mankietu.
               Miejsce zaznacz przez gotową dziurkę.
            6. Zaprasuj gotową koszulę: najpierw kołnierz i mankiety, potem rękawy, na końcu korpus.
            """, [cuff, sleeve, front, back])
            .Section(SectionTypes.DoubleFoldHem, "Wąskie podwinięcie dołu 2 × 6 mm")
            .Machine("buttonhole", 0.4, 4, "80/12", "do dziurek", "Długość dziurki = średnica guzika + 2 mm");
        return p;
    }

    // ------------------------------------------------------------------ 3. polo

    public static Project Polo()
    {
        var p = New("Koszulka polo", "Koszulki", "men", 3,
            "Polo z dzianiny pique z dzianym kołnierzem, krytą listwą na trzy guziki i wyhaftowanym logo.",
            """
            # Koszulka polo

            Sportowa koszulka z dzianiny **pique**, z kołnierzem z gotowego ściągacza i krótką listwą na trzy guziki.
            Na lewej piersi wyhaftowane jest małe logo – możesz je zmienić w zakładce *Wykrój* narzędziem **Haft**.

            ## Materiały
            - dzianina pique 200 g/m²,
            - gotowy kołnierz dziany lub ściągacz 10 × 50 cm,
            - 3 guziki 11 mm, flizelina do listwy.
            """);
        Mat(p, "pique", "Pique granatowe", FabricTypes.Knit, "#1F2F4F", 200, foldedToMiddle: true);
        Mat(p, "rib", "Ściągacz biały", FabricTypes.Knit, "#F4F4F4", 240, "stripes", "#1F2F4F");
        p.ThreadColor = "#1F2F4F";
        Sizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("q", "chest/4 + 3", "Ćwiartka obwodu z luzem"),
            ("length", "height*0.4", "Długość"),
            ("neckW", "neck/6 + 1", "Połowa szer. dekoltu"),
            ("armDepth", "chest/8 + 13", "Głębokość pachy"),
            ("sw", "upperArm + 6", "Szerokość rękawa"),
            ("capX", Blocks.CapTop("sw", "front.SH.len", "back.SH.len"), "Szczyt główki od tylnej pachy"),
            ("capH", Blocks.CapHeight("back.SH.len"), "Wysokość główki dopasowana do podkroju"),
            ("sleeveLen", "capH + 10", "Długość rękawa"),
            ("hemW", "sw - 4", "Dół rękawa"));
        var front = Bodice(p, "front", "Przód", "pique", new BodiceOptions { NeckDepth = "neckW + 1.5", HemFlare = "0.5" }).Allowance("1").Sa("HS", "2.5")
            .Pt("P1", "0", "CN.y").Pt("P2", "0", "CN.y + 14").Line("P1", "P2", "rozcięcie listwy")
            .Pt("P3", "1.5", "CN.y").Pt("P4", "1.5", "P2.y").Line("P3", "P4", "szew listwy");
        var back = Bodice(p, "back", "Tył", "pique", new BodiceOptions { NeckDepth = "2", HemFlare = "0.5", Tail = "3", Back = true }).Allowance("1").Sa("HS", "2.5");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "pique").Allowance("1").Sa("WR", "2");
        ArmholeNotches(p, front, back, sleeve);
        var collar = Rect(p, "collar", "Kołnierz dziany", "rib", $"{Len(("front", "CN"), ("back", "CN"))}*2*0.96", "8", "collar").Allowance("1");
        BandNotches(collar, "C", null, "front.CN.len*0.96", "collar.B.x/2", "collar.B.x - front.CN.len*0.96");
        var placket = Rect(p, "placket", "Listwa", "pique", "6", "15").Cut(2).Allowance("1").Note("Złożona wzdłuż ma 3 cm szerokości, tyle co okienko w przodzie.");

        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, front.Id, "0", "CN.y + 2", "0", "CN.y + 12", count: 3, size: 1.1, color: "#F2F2EE", finish: "pearl", name: "Guziki listwy");
        Stroke(p, front, "Logo", "#D4A72C", "satin", 1.2, true, Star(10, 24, 2.2));
        Text(p, front, "SC", 7.6, 27.2, 1.6, "#D4A72C", "satin", 0.8);

        var s2 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s3 = SewMany(p, "Kołnierz", [(collar, "C")], [(front, "CN"), (back, "CN")], "-4%");
        var s4 = Sew(p, sleeve, "CT", front, "SH", "Główka – przód");
        var s4b = Sew(p, sleeve, "L", back, "SH", "Główka – tył");
        var s5 = Sew(p, front, "AP", back, "AP", "Boki z rozporkami", 1);

        Step(p, "Krojenie i flizelina", """
            1. Pique ma wyraźny prążek – ułóż wszystkie elementy tak, żeby **nitka prosta biegła wzdłuż prążka**.
            2. Złóż oba brzegi dzianiny do środka, prawą stroną do wewnątrz, tak żeby się spotkały – powstaną **dwa złożenia**.
               Do jednego przyłóż przód, do drugiego tył. Rękawy odrysuj na rozłożonej reszcie, jeden w lustrzanym odbiciu.
               Kołnierz dziany jest gotowym elementem – przytnij go na długość.
            3. Na listwy naprasuj flizelinę do dzianin (elastyczną), także na linię rozcięcia przodu (pasek 4 cm).
            4. Zaznacz kredą linię rozcięcia listwy na przodzie – **jeszcze nie tnij**.
            """, [front, back, sleeve, placket, collar])
            .Cutting("pique", "Układ na pique z dwoma złożeniami")
            .Flat("Listwy z flizeliną", (placket, "wrong"));
        Step(p, "Listwa polo", """
            1. Obie listwy złóż wzdłuż na pół, lewą stroną do środka, i zaprasuj. Jeden długi brzeg podwiń na 1 cm.
            2. Narysuj na przodzie linie szwów listwy: po obu stronach rozcięcia, **1,5 cm od niego**, długości 14 cm.
            3. Przyłóż listwy prawą stroną do prawej strony przodu, surowy brzeg 0,5 cm od linii rozcięcia, i przyszyj na 1 cm,
               dokładnie po narysowanych liniach. Oba szwy kończą się **na tej samej wysokości**.
            4. Rozetnij przód wzdłuż linii, 1 cm przed końcem szwów skręć nożyczkami do ich ostatnich ściegów (litera Y).
               Powstaje okienko szerokie na 3 cm, czyli na jedną listwę.
            5. Odwróć listwy w stronę okienka, zakryj szwy podwiniętym brzegiem i przestebnuj 2 mm od krawędzi.
            6. Lewą listwę połóż na prawej – obie wypełniają teraz całe okienko. Wsuń ich dolne końce i trójkąt z nacięcia
               pod przód i przeszyj w prostokąt z krzyżykiem.
            """, [front, placket])
            .Flat("Listwa przyłożona do linii rozcięcia", (front, "right"), (placket, "wrong"))
            .Section(SectionTypes.PlacketBand, "Listwa złożona, zakrywa szew")
            .Pose(placket, lift: 4);
        Step(p, "Haft logo", """
            Logo wyhaftuj **przed zszyciem boków**, na płasko. Pod pique podłóż flizelinę zrywalną, na wierzch
            rozpuszczalną folię – ścieg nie zapadnie się w prążek. Haftuj ściegiem satynowym gęstość 0,4 mm.
            """, [front]);
        Step(p, "Ramiona i kołnierz", """
            1. Zszyj ramiona prawymi stronami owerlokiem, wszywając taśmę stabilizującą.
            2. Przypnij kołnierz do dekoltu od prawej strony – środek kołnierza na środku tyłu, końce **w połowie
               szerokości listew**, czyli na linii środka przodu. Zszyj.
            3. Szew na tyle zakryj tasiemką karkową (odcinek od ramienia do ramienia) i przestebnuj obie jej krawędzie.
            """, [front, back, collar], [s2, s3])
            .Seam(p, s2, "Ramiona prawymi stronami")
            .Seam(p, s3, "Kołnierz dziany do dekoltu")
            .Pose(collar, rotX: 25, lift: 6);
        Step(p, "Rękawy i boki z rozporkami", """
            1. Wszyj rękawy na płasko – środek główki do szwu ramienia.
            2. Zszyj szwy rękawów i boki jednym szwem, ale **zatrzymaj się 6 cm nad dołem przodu** (rozporek).
            3. Tył jest dłuższy o 3 cm – sprawdź, czy rozporki zaczynają się na tej samej wysokości.
            4. Naddatki rozporków podwiń na 1 cm i przestebnuj w kształt litery U. Górę rozporka zabezpiecz ryglem.
            """, [front, back, sleeve], [s4, s4b, s5])
            .Seams(p, "Główka rękawa do podkroju", s4)
            .Seams(p, "Boki – szew kończy się nad rozporkiem", s5)
            .Machine("bartack", 0.4, 3, "80/12 stretch", "standardowa", "Rygiel na końcu rozporka");
        Step(p, "Podłożenie, dziurki i guziki", """
            1. Podwiń dół przodu i tyłu na 2,5 cm, rękawy na 2 cm. Przeszyj podwójną igłą.
            2. Na lewej (górnej) listwie wykonaj **trzy pionowe dziurki** co 5 cm, pierwszą 1,5 cm pod kołnierzem.
            3. Przyszyj guziki na spodniej listwie.
            """, [front, back, sleeve])
            .Section(SectionTypes.SingleFoldHem, "Podwinięcie z dwuigłą")
            .Machine("twin-needle", 3, 0, "podwójna stretch 4,0/75", "standardowa");
        Interfacing(p, FuseCopy(p, "placketFuse", placket, "Flizelina listwy"), FuseStrip(p, "slitFuse", "Flizelina pod rozcięcie", "4", "16"));
        return p;
    }

    // ------------------------------------------------------------------ 4. hoodie

    public static Project Hoodie()
    {
        var p = New("Bluza z kapturem", "Bluzy", "men", 3,
            "Ciepła bluza z dresówki z kapturem, kieszenią kangurką, ściągaczami i haftem na piersi.",
            """
            # Bluza z kapturem (hoodie)

            Wygodna bluza z **dresówki pętelkowej lub drapanej**, z dwuczęściowym kapturem ze sznurkiem,
            kieszenią kangurką i ściągaczami przy rękawach i dole. Na piersi haftowany napis.

            ## Materiały
            - dresówka 280–320 g/m²,
            - ściągacz 1 × 1,
            - sznurek 140 cm, 2 przelotki metalowe.

            ## Wskazówki
            Dresówka ma ograniczoną rozciągliwość, dlatego luz jest większy niż w T-shircie (`ease = 6`).
            """);
        Mat(p, "fleece", "Dresówka szara melanż", FabricTypes.Fleece, "#8C9096", 300);
        Mat(p, "rib", "Ściągacz", FabricTypes.Knit, "#7E8288", 260);
        p.ThreadColor = "#55595F";
        Sizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("ease", "6", "Luz"),
            ("q", "chest/4 + ease", "Ćwiartka obwodu"),
            ("length", "height*0.37", "Długość bez ściągacza"),
            ("neckW", "neck/6 + 2", "Dekolt"),
            ("armDepth", "chest/8 + 14.5", "Pacha"),
            ("sw", "upperArm + 10", "Szerokość rękawa"),
            ("capX", Blocks.CapTop("sw", "front.SH.len", "back.SH.len"), "Szczyt główki od tylnej pachy"),
            ("capH", Blocks.CapHeight("back.SH.len"), "Wysokość główki dopasowana do podkroju"),
            ("sleeveLen", "armLength - 4", "Długość rękawa"),
            ("hemW", "wrist + 8", "Dół rękawa"),
            ("hoodH", "head*0.62", "Wysokość kaptura"),
            ("hoodW", "(front.CN.len + back.CN.len) + 3", "Głębokość kaptura: dół równy połowie dekoltu"));
        var front = Bodice(p, "front", "Przód", "fleece", new BodiceOptions { NeckDepth = "neckW + 2.5", HemFlare = "-1", ShoulderLen = "shoulder + 2" }).Allowance("1").Sa("HS", "1");
        var back = Bodice(p, "back", "Tył", "fleece", new BodiceOptions { NeckDepth = "2", HemFlare = "-1", ShoulderLen = "shoulder + 2", Back = true }).Allowance("1").Sa("HS", "1");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "fleece").Allowance("1");
        ArmholeNotches(p, front, back, sleeve);
        var hood = Piece(p, "hood", "Kaptur", "fleece")
            .Pt("FT", "0", "0").Pt("FN", "0", "hoodH").Pt("BN", "hoodW - 3", "hoodH - 1").Pt("BT", "hoodW", "hoodH*0.3")
            .Pt("n1", "hoodW*0.5", "hoodH + 1", true).Pt("b1", "hoodW + 1", "hoodH*0.7", true)
            .Pt("t1", "hoodW*0.85", "-1", true).Pt("t2", "hoodW*0.3", "-2", true)
            .Outline("FT", "FN", "BN", "BT").Q("FN", "n1").Q("BN", "b1").C("BT", "t1", "t2")
            .Label("FT", "przód kaptura").Label("FN", "dekolt").Label("BT", "szew środkowy")
            .Sa("FT", "4", "tunel").Grain("hoodW*0.45", "5", "hoodH - 5").Cut(2, pair: true).Place("hood").Allowance("1");
        var pocket = Piece(p, "pocket", "Kieszeń kangurka", "fleece")
            .Pt("A", "6", "0").Pt("B", "q*1.1 - 6", "0").Pt("C", "q*1.1", "14.5").Pt("D", "q*1.1", "22").Pt("E", "0", "22").Pt("F", "0", "14.5")
            .Outline("A", "B", "C", "D", "E", "F").Sa("B", "2", "wejście").Sa("F", "2", "wejście")
            .Grain("q*0.55", "4", "18").Place("pocket", top: 44, offset: -17).Allowance("1")
            .Note("Skośne wejścia mają ponad 15 cm, żeby zmieściła się dłoń.");
        var cuff = Rect(p, "cuff", "Mankiet", "rib", "wrist - 0.5", "16", "cuff-right").Cut(2).Allowance("1");
        cuff.Piece.Placement.Folded = true;
        var band = Rect(p, "band", "Ściągacz dołu", "rib", $"{Len(("front", "HS"), ("back", "HS"))}*2*0.88", "16", "waistband").Allowance("1");
        band.Piece.Placement.Folded = true;
        BandNotches(band, "A", "D", "band.B.x/4", "band.B.x/2", "band.B.x*0.75");
        BandNotches(cuff, "A", "D", "cuff.B.x/2");
        band.Place("waistband", top: 0);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Drawstring, hood.Id, "1.5", "hoodH - 2", "1.5", "hoodH + 18", size: 0.8, color: "#F2F2F2", finish: "fabric", name: "Sznurek").CutLength = "140";
        ProjectEditor.AddAccessory(p, AccessoryTypes.Rivet, hood.Id, "1.5", "hoodH - 4", size: 0.9, color: "#C8C8C8", finish: "metal", name: "Przelotki").Sets = 2;
        Text(p, front, "TATRY", 2, 16, 3.2, "#F2F2F2", "satin", 2);
        Stroke(p, front, "Góry", "#F2F2F2", "running", 1.2, false, 2, 14, 5, 10, 7, 12, 10, 7.5, 13, 11, 15.5, 9, 18, 14);

        var sh = Sew(p, front, "NS", back, "NS", "Ramiona", 0);
        var hc = Sew(p, hood, "BT", hood, "BT", "Szew środkowy kaptura", 1);
        var hn = SewMany(p, "Kaptur do dekoltu", [(hood, "FN")], [(front, "CN"), (back, "CN")]);
        var sl = Sew(p, sleeve, "CT", front, "SH", "Rękawy – przód");
        var slb = Sew(p, sleeve, "L", back, "SH", "Rękawy – tył");
        var sd = Sew(p, front, "AP", back, "AP", "Boki");
        var cf = SewMany(p, "Mankiety", [(cuff, "A")], [(sleeve, "WR")], "wrist - 0.5 - hemW");
        var cuffRing = Sew(p, cuff, "B", cuff, "D", "Mankiet w obwód");
        var bandRing = Sew(p, band, "B", band, "D", "Ściągacz dołu w obwód");
        var bd = SewMany(p, "Ściągacz dołu", [(band, "A")], [(front, "HS"), (back, "HS")], "-12%");

        // place the hem band at the bottom of the body: after the bodice length
        band.Place("waistband", top: 66);
        Step(p, "Krojenie", """
            1. Dresówka pętelkowa ma prawą stronę gładką, lewą – pętelki lub meszek. Do krojenia rozłóż ją **prawą stroną do góry**.
            2. Krój **w jednej warstwie**: dresówka jest gruba, a tak potrzeba jej najmniej. Przód i tył odrysuj w całości – najpierw
               jedną połowę, potem odbij wykrój lustrzanie względem linii środka i dorysuj drugą. Rękawy i kaptur odrysuj po dwa razy, drugi raz
               w lustrzanym odbiciu.
            3. Ściągacz (rib) tnij tak, by **rozciągliwość biegła wzdłuż** mankietów i pasa.
            4. Zaznacz nacięcia: szczyt główki, znaki na pachach i główce (jedno to przód, dwa to tył), środek przodu i tyłu,
               położenie kieszeni (kredą od prawej strony).
            """, [front, back, sleeve, hood, pocket, cuff, band])
            .Cutting("fleece", "Układ na dresówce w jednej warstwie")
            .Cutting("rib", "Ściągacz – mankiety i pas");
        Step(p, "Ustawienie maszyny", """
            Dresówka jest gruba – zwiększ długość ściegu i użyj mocniejszej igły. Szwy konstrukcyjne owerlokiem,
            stebnowania podwójną igłą lub coverlockiem.
            """, [front])
            .Machine("overlock", 3, 4.5, "90/14 stretch", "standardowa", "Transport różnicowy 1,5 – brzegi nie falują")
            .Machine("coverstitch", 3.5, 5, "90/14 stretch", "coverlock", "Stebnowania kieszeni i kaptura");
        Step(p, "Kieszeń kangurka", """
            1. Skośne wejścia kieszeni podwiń na 2 cm do lewej strony i przestebnuj podwójną igłą 1,5 cm od brzegu.
            2. Górę i boki zaprasuj na 1 cm do lewej strony.
            3. Przypnij kieszeń na przodzie wg oznaczenia – środek kieszeni na środku przodu.
            4. Przyszyj górę i boki **2 mm od brzegu**, dół zostaw otwarty – wejdzie w szew ściągacza.
            5. Końce wejść zabezpiecz ryglem lub kilkoma ściegami wstecz.
            """, [pocket, front])
            .Stitched("Wejścia kieszeni i przyszycie do przodu", pocket, "right", StitchStyles.Edgestitch, "A", "C", "E")
            .Pose(pocket, lift: 5);
        Step(p, "Haft na przodzie", """
            1. Wyhaftuj napis i linię gór **na płasko, przed zszyciem bluzy**.
            2. Pod haft podłóż flizelinę zrywalną, napnij przód w tamborku bez rozciągania pętelek.
            3. Po haftowaniu oderwij flizelinę i zaprasuj haft od lewej strony przez ręcznik.
            """, [front]);
        Step(p, "Ramiona, rękawy, boki", """
            1. Zszyj ramiona prawymi stronami (owerlok), zaprasuj naddatki do tyłu.
            2. Wszyj rękawy na płasko – środek główki do szwu ramienia.
            3. Zszyj boki z rękawami jednym ciągłym szwem od mankietu do dołu – szwy pod pachą muszą się spotkać.
            """, [front, back, sleeve], [sh, sl, slb, sd])
            .Seam(p, sh, "Ramiona prawymi stronami")
            .Seams(p, "Rękaw do podkroju", sl)
            .Seams(p, "Boki – przód na tyle", sd);
        Step(p, "Kaptur", """
            1. Złóż obie części kaptura prawymi stronami do siebie i zszyj szew środkowy.
            2. Rozprasuj naddatki, przestebnuj po obu stronach szwu podwójną igłą.
            3. Zaprasuj brzeg przodu kaptura 4 cm do lewej strony i rozłóż – to linia zagięcia tunelu.
            4. Wybij **przelotki** w wierzchniej części tunelu: 1,5 cm za linią zagięcia (5,5 cm od surowego brzegu) i 4 cm
               nad dolnym brzegiem kaptura. Od lewej strony podklej je wcześniej flizeliną.
            5. Podwiń brzeg 1 cm, potem złóż po zaprasowanej linii (tunel) i przestebnuj. Przelotki zostają na wierzchu.
            6. Ramiona bluzy są już zszyte, więc dekolt tworzy pełny obwód. Przypnij kaptur do dekoltu prawymi stronami – szew środkowy kaptura na środku tyłu,
               krawędzie przodu kaptura zachodzą na siebie 1 cm na środku przodu. Zszyj owerlokiem.
            7. Przeciągnij sznurek przez przelotki i tunel agrafką.
            """, [hood, front, back], [hc, hn])
            .Seams(p, "Dwie części kaptura – szew środkowy", hc)
            .Seam(p, hn, "Kaptur do dekoltu")
            .Section(SectionTypes.DoubleFoldHem, "Tunel na sznurek")
            .Pose(hood, rotY: -30, lift: 10);
        Step(p, "Ściągacze – mankiety i pas", """
            1. Zszyj mankiety i ściągacz dołu w obwód (krótkie boki prawymi stronami), rozprasuj naddatki.
            2. Złóż wzdłuż na pół lewymi stronami do siebie – surowe brzegi razem.
            3. Nacięcia dzielą ściągacz dołu na ćwiartki, a mankiet na połowy. Podziel tak samo dół bluzy i rękaw, zaznacz szpilkami.
            4. Przypnij ściągacz do **prawej strony** bluzy, szew ściągacza przy szwie bocznym.
            5. Szyj owerlokiem od strony ściągacza, **naciągając go** do długości otworu.
               Pamiętaj, żeby złapać dół kieszeni kangurka.
            """, [cuff, band, sleeve, front, back], [cuffRing, bandRing, cf, bd])
            .Seam(p, bd, "Ściągacz dołu złożony na pół, do dołu bluzy")
            .Section(SectionTypes.FoldedBand, "Ściągacz – przekrój");
        Interfacing(p, FuseStrip(p, "eyeletFuse", "Flizelina pod przelotki", "3", "3", 2));
        return p;
    }

    // ------------------------------------------------------------------ 5. bomber

    public static Project Bomber()
    {
        var p = New("Kurtka bomberka", "Kurtki", "men", 4,
            "Bomberka z satyny z prążkowanymi ściągaczami, zamkiem błyskawicznym i naszywką na rękawie.",
            """
            # Kurtka bomberka

            Klasyczna kurtka lotnicza z **satyny poliestrowej** na podszewce, z kontrastowymi ściągaczami
            w paski, zamkiem rozdzielczym i naszywką na lewym rękawie.

            ## Materiały
            - satyna / nylon i podszewka,
            - ściągacz w paski,
            - zamek rozdzielczy metalowy 65 cm (skróć go u góry do długości przodu), zamek 12 cm do kieszonki, naszywka termo.
            """);
        Mat(p, "satin", "Satyna oliwkowa", FabricTypes.Satin, "#4B5A2A", 120);
        Mat(p, "rib", "Ściągacz w paski", FabricTypes.Knit, "#1E1E1E", 280, "stripes", "#E07A1F");
        Mat(p, "lining", "Podszewka pomarańczowa", FabricTypes.Satin, "#E07A1F", 70);
        p.ThreadColor = "#3F4A22";
        Sizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("q", "chest/4 + 6", "Ćwiartka obwodu"),
            ("length", "height*0.34", "Długość bez ściągacza"),
            ("neckW", "neck/6 + 1.5", "Dekolt"),
            ("armDepth", "chest/8 + 15.5", "Pacha"),
            ("sw", "upperArm + 12", "Rękaw"),
            ("capX", Blocks.CapTop("sw", "front.SH.len", "back.SH.len"), "Szczyt główki od tylnej pachy"),
            ("capH", Blocks.CapHeight("back.SH.len"), "Wysokość główki dopasowana do podkroju"),
            ("sleeveLen", "armLength - 5", "Długość rękawa"),
            ("hemW", "wrist + 12", "Dół rękawa"));
        var front = Bodice(p, "front", "Przód", "satin", new BodiceOptions { NeckDepth = "neckW + 2", HemFlare = "-1.5", OpenCentre = true, ShoulderLen = "shoulder + 1.5" }).Allowance("1").Sa("CN", "0.8").Sa("HS", "0.8");
        var back = Bodice(p, "back", "Tył", "satin", new BodiceOptions { NeckDepth = "2", HemFlare = "-1.5", ShoulderLen = "shoulder + 1.5", Back = true }).Allowance("1").Sa("CN", "0.8").Sa("HS", "0.8");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "satin").Allowance("1").Sa("WR", "0.8");
        ArmholeNotches(p, front, back, sleeve);
        var cuff = Rect(p, "cuff", "Mankiet", "rib", "wrist - 0.5", "14", "cuff-right").Cut(2).Allowance("0.8");
        cuff.Piece.Placement.Folded = true;
        var band = Rect(p, "band", "Ściągacz dołu", "rib", $"{Len(("front", "HS"), ("back", "HS"))}*2*0.85", "14", "waistband").Allowance("0.8");
        band.Piece.Placement.Folded = true;
        // the band and the collar open at the front: notches at the side seams, the shoulders and the centre back
        BandNotches(band, "A", "D", "front.HS.len*0.85", "band.B.x/2", "band.B.x - front.HS.len*0.85");
        BandNotches(cuff, "A", "D", "cuff.B.x/2");
        band.Place("waistband", top: 60);
        var collar = Rect(p, "collar", "Kołnierz", "rib", $"{Len(("front", "CN"), ("back", "CN"))}*2*0.92", "12").Allowance("0.8").Place("collar");
        collar.Piece.Placement.Folded = true;
        BandNotches(collar, "A", "D", "front.CN.len*0.92", "collar.B.x/2", "collar.B.x - front.CN.len*0.92");
        var lining = Bodice(p, "liningFront", "Podszewka przodu", "lining", new BodiceOptions { NeckDepth = "neckW + 2", HemFlare = "-1.5", OpenCentre = true, ShoulderLen = "shoulder + 1.5" });
        lining.Allowance("1").Sa("CN", "0.8").Sa("HS", "0.8").Place("flat");
        var liningBack = Bodice(p, "liningBack", "Podszewka tyłu", "lining", new BodiceOptions { NeckDepth = "2", HemFlare = "-1.5", ShoulderLen = "shoulder + 1.5", Back = true })
            .Allowance("1").Sa("CN", "0.8").Sa("HS", "0.8").Place("flat");
        var liningSleeve = Sleeve(p, "liningSleeve", "Podszewka rękawa", "lining", region: "flat").Allowance("1").Sa("WR", "0.8");
        ArmholeNotches(p, lining, liningBack, liningSleeve);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, front.Id, "0", "CN.y", "0", "length + 12", size: 0.8, color: "#B08D57", finish: "metal", name: "Zamek rozdzielczy");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Patch, sleeve.Id, "sw/2", "capH + 8", size: 7, color: "#C0392B", finish: "fabric", name: "Naszywka", text: "PL");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, sleeve.Id, "sw/2 - 6", "capH + 4", "sw/2 + 6", "capH + 4", size: 0.6, color: "#B08D57", finish: "metal", name: "Kieszonka na rękawie");

        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = Sew(p, sleeve, "CT", front, "SH", "Rękawy – przód", 1);
        var s2b = Sew(p, sleeve, "L", back, "SH", "Rękawy – tył", 1);
        var s3 = Sew(p, front, "AP", back, "AP", "Boki");
        var s7 = Sew(p, cuff, "B", cuff, "D", "Mankiet w obwód");
        var s6 = SewMany(p, "Mankiety", [(cuff, "A")], [(sleeve, "WR")], "wrist - 0.5 - hemW");
        var s4 = SewMany(p, "Ściągacz dołu", [(band, "A")], [(front, "HS"), (back, "HS")], "-15%");
        var s5 = SewMany(p, "Kołnierz", [(collar, "A")], [(front, "CN"), (back, "CN")], "-8%");

        Step(p, "Krojenie", """
            1. Satyna jest śliska – tnij na pojedynczej warstwie lub na tkaninie podklejonej papierem.
               Używaj ciężarków zamiast szpilek (szpilki zostawiają ślady).
            2. Podszewkę (przód, tył i rękaw) tnij z osobnych elementów wykroju, ściągacze w poprzek z pasiastej dzianiny –
               **paski poziomo**.
            3. Zaznacz nacięcia kredą krawiecką lub mydłem – na satynie nie używaj długopisu.
            """, [front, back, sleeve, cuff, band, collar, lining, liningBack, liningSleeve])
            .Cutting("satin", "Układ na satynie")
            .Cutting("lining", "Podszewka");
        Step(p, "Ustawienie maszyny", """
            Satyna marszczy się przy zbyt długim ściegu i napiętej nici. Do szycia ściągaczy użyj owerloka
            albo wąskiego zygzaka, żeby szew mógł się rozciągnąć.
            """, [front])
            .Machine("straight", 2.5, 0, "70/10 microtex", "standardowa", "Nacisk stopki zmniejszony; nić poliestrowa")
            .Machine("zigzag", 2, 1.5, "80/12 stretch", "standardowa", "Szwy ze ściągaczem");
        Step(p, "Kieszonka na rękawie i naszywka", """
            1. Na lewym rękawie zaznacz prostokąt kieszonki 14 × 1 cm, od lewej strony podklej flizeliną.
            2. Przyłóż zamek 12 cm i podszewkę kieszonki, przeszyj prostokąt, rozetnij środek z jaskółkami na końcach.
            3. Przełóż podszewkę na lewą stronę, przestebnuj ramkę zamka 2 mm od brzegu, zszyj worek kieszonki.
            4. Naszywkę przyprasuj i obszyj ściegiem prostym 1 mm od brzegu.
            Robi się to **na płasko, przed zszyciem rękawa**.
            """, [sleeve]).Pose(sleeve, rotY: 90, lift: 4);
        Step(p, "Korpus kurtki", """
            1. Zszyj ramiona przodów z tyłem prawymi stronami, rozprasuj naddatki.
            2. Wszyj rękawy (główka do podkroju, środek główki do szwu ramienia).
            3. Przestebnuj szwy rękawów **6 mm** od szwu na korpusie, naddatki do korpusu.
            4. Zszyj boki z rękawami jednym szwem.
            """, [front, back, sleeve], [s1, s2, s2b, s3])
            .Seam(p, s1, "Ramiona prawymi stronami")
            .Seams(p, "Rękaw do podkroju", s2)
            .Section(SectionTypes.TopstitchedSeam, "Szew przestebnowany 6 mm");
        Step(p, "Ściągacze i kołnierz", """
            1. Złóż ściągacze na pół wzdłuż (lewymi stronami do siebie) i sfastryguj surowe brzegi.
            2. Przyszyj na 0,8 cm kołnierz do dekoltu i ściągacz do dołu, **naciągając je równomiernie** – końce kończą się
               1,5 cm przed krawędzią przodu (miejsce na zamek).
            3. Mankiety zszyj w obwód, złóż na pół i wszyj w rękawy, szew mankietu przy szwie rękawa.
            """, [band, collar, cuff, front, back, sleeve], [s4, s5, s7, s6])
            .Seam(p, s4, "Ściągacz dołu złożony na pół")
            .Section(SectionTypes.FoldedBand, "Ściągacz – przekrój")
            .Pose(collar, rotX: 20, lift: 6);
        Step(p, "Zamek i podszewka", """
            1. Przypnij zamek rozdzielczy do krawędzi przodów, prawą stroną zamka do prawej strony kurtki, ząbki do środka.
               Przyszyj stopką do zamków.
            2. Zszyj podszewkę jak kurtkę (ramiona, rękawy, boki), w jednym rękawie zostaw **otwór 15 cm**.
            3. Połóż podszewkę na kurtce prawymi stronami do siebie i zszyj wzdłuż zamka, kołnierza i ściągacza dołu.
            4. Wywróć całą kurtkę przez otwór w rękawie podszewki, połącz mankiety z podszewką rękawów.
            5. Zaszyj otwór ściegiem krytym, zaprasuj przez tkaninę.
            """, [front, lining, liningBack, liningSleeve], [])
            .Flat("Przód kurtki i podszewka – prawymi stronami do siebie", (front, "right"), (lining, "wrong"))
            .Section(SectionTypes.Enclosed, "Krawędź z zamkiem – kurtka i podszewka")
            .Pose(front, rotY: -25, lift: 4);
        Interfacing(p, FuseStrip(p, "weltFuse", "Flizelina pod kieszonkę", "17", "4"));
        return p;
    }

    // ------------------------------------------------------------------ 6. flannel overshirt

    public static Project Flannel()
    {
        var p = New("Koszula flanelowa w kratę", "Koszule", "men", 4,
            "Ciepła koszula wierzchnia z flaneli w kratę z dwiema kieszeniami z patkami.",
            """
            # Koszula flanelowa (overshirt)

            Luźniejsza koszula wierzchnia z grubej **flaneli w kratę**, noszona także jako lekka kurtka.
            Dwie kieszenie z patkami, guziki z rogu, karczek i rękaw z mankietem.

            ## Dopasowanie kraty
            Przy krojeniu dopasuj kratę na środku przodu, na kieszeniach i na bokach. Kup o **20% materiału więcej**.
            Tabela poniżej podaje długość bez tej rezerwy. Karczek i kieszenie można wykroić po skosie – efekt ukośnej kraty jest bardzo dekoracyjny.
            """);
        Mat(p, "flannel", "Flanela w kratę", FabricTypes.Flannel, "#9E2B25", 220, "checks", "#1C1C1C");
        p.ThreadColor = "#1C1C1C";
        Sizes(p, "M", "L", "XL");
        ShirtVars(p, "6", "0.42");
        var front = Bodice(p, "front", "Przód", "flannel", new BodiceOptions { NeckDepth = "neckW + 1", HemFlare = "0", Extension = "2.5", Tail = "2" })
            .Allowance("1").Sa("HS", "1.4");
        var (yoke, back) = ShirtBack(p, "flannel", "flannel");
        back.Sa("HS", "1.4");
        // the facing repeats the front edge, the neckline and the first 4 cm of the shoulder
        var facing = Piece(p, "facing", "Odszycie przodu", "flannel")
            .Pt("EN", "front.EN.x", "front.EN.y").Pt("CN", "0", "front.CN.y").Pt("NS", "front.NS.x", "0")
            .Pt("SF", $"NS.x + 4*cos({FrontShoulderAngle})", $"4*sin({FrontShoulderAngle})").Pt("FB", "6", "front.CH.y").Pt("EH", "front.EH.x", "front.EH.y")
            .Pt("nc", "front.nc.x", "front.nc.y", true).Pt("ns", "front.ns.x", "front.ns.y", true)
            .Pt("f1", "NS.x + 1", "CN.y + 6", true).Pt("f2", "6", "CN.y + 14", true)
            .Outline("EN", "CN", "NS", "SF", "FB", "EH").C("CN", "nc", "ns").C("SF", "f1", "f2")
            .Label("CN", "dekolt").Label("NS", "ramię").Label("SF", "brzeg wewnętrzny").Label("FB", "dół").Label("EH", "krawędź przodu")
            .Sa("SF", "0.5").Sa("FB", "1.4").Grain("2", "CN.y + 8", "FB.y - 8").Cut(2, pair: true).Place("flat").Allowance("1")
            .Note("Podklej flizeliną na całości. Wewnętrzny brzeg obrzuć.");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "flannel").Allowance("1");
        ArmholeNotches(p, front, back, sleeve, "YA");
        var cuff = Rect(p, "cuff", "Mankiet", "flannel", "cuffW + 3", "cuffH*2", "cuff-right").Cut(2, pair: true).Allowance("1");
        cuff.Piece.Placement.Folded = true;
        var collar = Rect(p, "collar", "Kołnierz", "flannel", $"{Len(("front", "CN"), ("yoke", "CN"))}*2", "8", "collar").Cut(2).Allowance("1");
        BandNotches(collar, "C", null, "front.CN.len", "collar.B.x/2", "collar.B.x - front.CN.len");
        var pocket = Piece(p, "pocket", "Kieszeń", "flannel")
            .Pt("A", "0", "0").Pt("B", "14", "0").Pt("C", "14", "14").Pt("M", "7", "16").Pt("D", "0", "14")
            .Outline("A", "B", "C", "M", "D").Sa("A", "3.5").Grain("7", "2", "13").Cut(2, pair: true).Place("pocket", top: 19, offset: 4).Allowance("1");
        var flap = Piece(p, "flap", "Patka", "flannel")
            .Pt("A", "0", "0").Pt("B", "15", "0").Pt("C", "15", "4").Pt("M", "7.5", "6").Pt("D", "0", "4")
            .Outline("A", "B", "C", "M", "D").Grain("7.5", "1", "5").Cut(4, pair: true).Place("pocket", top: 17.5, offset: 3.5).Allowance("1");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, front.Id, "0", "CN.y + 5", "0", "length - 8", count: 7, size: 1.5, color: "#3B2A1E", finish: "horn", name: "Guziki z rogu");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, flap.Id, "7.5", "4", size: 1.3, color: "#3B2A1E", finish: "horn", name: "Guzik patki").Sets = 2;
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, cuff.Id, "2", "cuffH/2", size: 1.3, color: "#3B2A1E", finish: "horn", name: "Guzik mankietu").Sets = 2;

        var slit = SleevePlacket(p, sleeve, "flannel");
        var s1 = Sew(p, yoke, "YA", back, "YC", "Karczek", 1);
        var s2 = Sew(p, yoke, "NS", front, "NS", "Ramiona", 1);
        var s3 = Sew(p, sleeve, "CT", front, "SH", "Rękawy – przód", 2);
        var s3b = SewMany(p, "Rękawy – tył", [(sleeve, "L")], [(back, "YA"), (yoke, "SH")], null, 2);
        var s4 = Sew(p, front, "AP", back, "AP", "Boki", 2);
        var s5 = SewMany(p, "Kołnierz do dekoltu", [(collar, "C")], [(front, "CN"), (yoke, "CN")], null, 1);
        Step(p, "Krojenie z dopasowaniem kraty", """
            1. Flanelę w kratę tnij **w jednej warstwie** – tylko wtedy masz pewność, że krata zgadza się na obu przodach.
            2. Wybierz dominujący pasek kraty i ustaw go na tej samej wysokości na przodach, tyle i rękawach
               (najlepiej na linii pach).
            3. Karczek i kieszenie możesz wyciąć **ze skosu** – to klasyczny akcent flaneli i nie trzeba dopasowywać kraty.
            4. Środek przodu (linia guzików) ustaw dokładnie na środku pionowego paska.
            5. Odszycia przodu tnij wzdłuż nitki, podklej je flizeliną i obrzuć ich wewnętrzny brzeg. Krata odszycia nie musi pasować.
            """, [front, facing, back, yoke, sleeve, cuff, collar, pocket, flap, slit])
            .Cutting("flannel", "Układ elementów – dominujący pasek kraty na linii pach");
        Step(p, "Kieszenie z patkami", """
            1. Górę kieszeni podwiń 1 + 2,5 cm i przestebnuj. Pozostałe brzegi (z czubkiem) zaprasuj na 1 cm.
            2. Przypnij kieszeń na przodzie tak, żeby **krata kieszeni zgadzała się z kratą przodu**. Przyszyj 2 mm od brzegu.
            3. Patki zszyj prawymi stronami (spód + wierzch) wzdłuż boków i czubka, przytnij, wywróć, przestebnuj 6 mm.
            4. Wykonaj dziurkę w patce, przyszyj patkę **1,5 cm nad kieszenią** do góry nogami, przytnij naddatek,
               odwiń w dół i przestebnuj 6 mm – surowy brzeg schowa się pod spodem.
            """, [front, pocket, flap])
            .Stitched("Kieszeń przyszyta 2 mm od brzegu", pocket, "right", StitchStyles.Edgestitch, "B", "C", "M", "D")
            .Stitched("Patka – stebnowanie 6 mm", flap, "right", StitchStyles.Topstitch, "B", "C", "M", "D")
            .Pose(flap, rotX: -35, lift: 4);
        Step(p, "Karczek i ramiona", """
            Zszyj karczek metodą „burrito”, dokładnie jak w klasycznej koszuli:
            1. Tył między dwiema warstwami karczka – zszyj, odwiń, przestebnuj 2 mm.
            2. Przody przypnij do wierzchniego karczka, zwiń całość w rulon i zamknij w spodnim karczku.
            3. Zszyj ramiona przez trzy warstwy i wywróć przez szyję.
            """, [yoke, back, front], [s1, s2])
            .Seam(p, s1, "Tył między warstwami karczka")
            .Section(SectionTypes.Enclosed, "Szew zamknięty w karczku");
        SleevePlacketStep(p, sleeve, slit);
        Step(p, "Rękawy i boki", """
            1. Wszyj rękawy szwem zakładkowym – lewymi stronami do siebie, naddatek rękawa przycięty, szerszy zawinięty.
            2. Przestebnuj **podwójnie**: 2 mm i 6 mm od szwu – to wygląda „roboczo” i wzmacnia gruby materiał.
            3. Zszyj boki z rękawami tak samo, szwem zakładkowym, od mankietu do dołu.
            """, [front, back, sleeve], [s3, s3b, s4])
            .Seams(p, "Rękaw do podkroju", s3)
            .Section(SectionTypes.FlatFelledSeam, "Szew zakładkowy z podwójnym stebnowaniem");
        Step(p, "Kołnierz, mankiety, dół", """
            1. Kołnierz typu *camp* (bez stójki): zszyj obie części po trzech bokach, wywróć, przestebnuj 6 mm.
            2. Przypnij kołnierz do prawej strony dekoltu: środek na środku tyłu, końce **na linii środka przodu**, czyli 2,5 cm od
               krawędzi. Na odcinku od ramienia do ramienia przypnij tylko spodnią część, wierzchnią odchyl.
            3. Na przodach połóż odszycia prawą stroną do dołu, kołnierz znajdzie się w środku. Zszyj dekolt i obie krawędzie przodu
               aż do dołu. Zetnij rogi, natnij łuki, przy szwach ramion natnij naddatek aż do szwu.
            4. Wywróć odszycia do środka i zaprasuj. Ich brzeg na ramieniu przyszyj ręcznie do naddatku szwu.
            5. Z tyłu podwiń brzeg wierzchniej części kołnierza na 1 cm, zakryj nim szew dekoltu i przestebnuj 2 mm od brzegu.
            6. Na dole rękawa ułóż **dwie zakładki** po 1,5 cm w stronę rozporka (rękaw jest o 3 cm szerszy niż mankiet)
               i sfastryguj je. Potem mankiety jak w koszuli: złóż, zszyj boki, wywróć, przyszyj spodnią część do lewej
               strony rękawa, wierzchnią zakryj szew i przestebnuj.
            7. Podłóż dół razem z odszyciem wąskim podwinięciem 2 × 7 mm.
            8. Przestebnuj krawędzie przodów 6 mm od brzegu, wykonaj pionowe dziurki na lewym przodzie i przyszyj guziki z rogu.
            9. W każdym mankiecie zrób jedną poziomą dziurkę, 1,5 cm od końca po stronie przodu rozporka. Guzik przyszyj na drugim końcu.
            """, [collar, facing, cuff, front, back, sleeve], [s5])
            .Flat("Przód i jego odszycie", (front, "right"), (facing, "wrong"))
            .Section(SectionTypes.Facing, "Krawędź przodu z odszyciem")
            .Stitched("Kołnierz – stebnowanie 6 mm", collar, "right", StitchStyles.Topstitch, "D", "A", "B")
            .Section(SectionTypes.DoubleFoldHem, "Wąskie podwinięcie dołu")
            .Pose(collar, rotX: 20, lift: 5);
        Interfacing(p, FuseCopy(p, "facingFuse", facing, "Flizelina odszycia przodu"));
        return p;
    }

    // ------------------------------------------------------------------ 7. waistcoat

    /// <summary>Turns the round hem of a waistcoat front into its point, 4.5 cm beside the centre front.</summary>
    private static void WaistcoatPoint(PieceBuilder front)
    {
        front.Pt("CH", "4.5", "length + 7").Pt("EH", "-1.8", "length + 3").Sa("HS", "1");
        var hem = front.Piece.Outline[front.EdgeFrom("HS")];
        (hem.Kind, hem.Control1, hem.Control2) = (SegmentKind.Line, null, null);
        front.Piece.Points.RemoveAll(q => q.Name is "hs" or "hc");
    }

    public static Project Waistcoat()
    {
        var p = New("Kamizelka garniturowa", "Kamizelki", "men", 4,
            "Kamizelka z tweedu w jodełkę z satynowym tyłem, pięcioma guzikami i klamrą regulacyjną.",
            """
            # Kamizelka garniturowa

            Elegancka kamizelka z **tweedu w jodełkę**, z tyłem z podszewkowej satyny i regulacją klamrą.
            Przody zakończone szpicami, dwie kieszenie wpuszczane z listewką.

            ## Materiały
            - tweed na przody, satyna podszewkowa na tył, podszewkę i worki kieszeni,
            - flizelina krawiecka, 5 guzików 15 mm, klamra kamizelkowa 3 cm.
            """);
        Mat(p, "tweed", "Tweed w jodełkę", FabricTypes.Tweed, "#6B5B4B", 380, "herringbone", "#4A3E33");
        Mat(p, "satin", "Satyna tył", FabricTypes.Satin, "#3A2E4A", 90);
        p.ThreadColor = "#4A3E33";
        Sizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("q", "chest/4 + 1.5", "Ćwiartka obwodu"),
            ("length", "backLength + 15", "Długość do boku"),
            ("neckW", "neck/6 + 1.5", "Dekolt"),
            ("armDepth", "chest/8 + 15", "Głęboka pacha"),
            ("vDepth", "armDepth + 3", "Głębokość dekoltu V"));
        var front = Bodice(p, "front", "Przód", "tweed", new BodiceOptions
        { NeckDepth = "vDepth", HemFlare = "-1", Tail = "7", Extension = "1.8", ShoulderLen = "shoulder - 4", WaistIn = "2", VNeck = true }).Allowance("1");
        WaistcoatPoint(front);
        front.Pt("W1", "4", "armDepth + 10").Pt("W2", "15", "armDepth + 9").Line("W1", "W2", "kieszeń górna")
            .Pt("W3", "6", "length - 6").Pt("W4", "18", "length - 7").Line("W3", "W4", "kieszeń dolna");
        var back = Bodice(p, "back", "Tył", "satin", new BodiceOptions { NeckDepth = "2", HemFlare = "-1", Tail = "2", ShoulderLen = "shoulder - 4", WaistIn = "3", Back = true }).Allowance("1")
            .Cut(2).Sa("HS", "1").Note("Wytnij 2 razy na złożeniu: tył i podszewka tyłu.");
        var lining = Bodice(p, "frontLining", "Podszewka przodu", "satin", new BodiceOptions
        { NeckDepth = "vDepth", HemFlare = "-1", Tail = "7", Extension = "1.8", ShoulderLen = "shoulder - 4", WaistIn = "2", VNeck = true }).Allowance("1").Place("flat");
        WaistcoatPoint(lining);
        var bag = Rect(p, "pocketBag", "Worek kieszeni", "satin", "14", "20").Cut(4).Allowance("1");
        var welt = Rect(p, "welt", "Listewka kieszeni", "tweed", "12", "5").Cut(4).Allowance("1");
        var strap = Rect(p, "strap", "Pasek regulacji", "satin", "16", "6").Cut(2).Allowance("1");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, front.Id, "0", "vDepth + 2", "0", "length + 1.5", count: 5, size: 1.5, color: "#2A211A", finish: "horn", name: "Guziki");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Buckle, back.Id, "q*0.5", "armDepth + 12", size: 3, color: "#B8B8B8", finish: "metal", name: "Klamra");

        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = SewMany(p, "Boki", [(front, "AP"), (front, "WS")], [(back, "AP"), (back, "WS")]);
        Step(p, "Krojenie i usztywnienie", """
            1. Tweed w jodełkę ma kierunek – wszystkie elementy przodu tnij **w jednym kierunku** (góra wykroju do góry).
            2. Tył i podszewkę tnij z satyny, paski regulacji także z satyny.
            3. Na całe przody naprasuj flizelinę tkaną średniej grubości: żelazko „wełna”, para, docisk 15 s, przez
               mokrą zaparzaczkę. Zostaw do ostygnięcia na płasko.
            4. Wzdłuż krawędzi przodu i dekoltu naprasuj taśmę stabilizującą 1 cm (zapobiega wyciąganiu skosu).
            """, [front, back, lining, welt, bag, strap])
            .Cutting("tweed", "Przody i listewki z tweedu")
            .Cutting("satin", "Tył i paski z satyny")
            .Flat("Przód z flizeliną", (front, "wrong"));
        Step(p, "Kieszenie z listewką", """
            1. Listewkę złóż wzdłuż na pół prawymi stronami, zszyj krótkie boki, wywróć, zaprasuj.
            2. Przyłóż listewkę do linii kieszeni na prawej stronie przodu (brzegi surowe w górę) i przyszyj.
            3. Nad nią przyłóż worek kieszeni i przyszyj równoległą linię **1 cm wyżej, 5 mm krótszą z obu stron**.
            4. Rozetnij między szwami z jaskółkami w rogach, przełóż worki na lewą stronę.
            5. Postaw listewkę do góry i przyszyj jej boki do przodu ściegiem krytym lub przestebnuj 1 mm.
            6. Zszyj worki kieszeni dookoła.
            """, [front, welt, bag])
            .Flat("Listewka na linii kieszeni", (front, "right"), (welt, "right"))
            .Pose(welt, lift: 4);
        Step(p, "Przód z podszewką", """
            1. Połóż przód tweedowy na podszewce przodu prawymi stronami do siebie.
            2. Zszyj wzdłuż **dekoltu, krawędzi przodu, szpica dołu i podkroju pachy** – boki i ramiona zostaw otwarte.
            3. Przytnij naddatki do 5 mm, natnij łuki co 1 cm, rogi skośnie.
            4. Wywróć przez otwarty bok, wypchnij szpic i zaprasuj tak, żeby podszewka cofnęła się 1–2 mm do środka.
            """, [front, lining])
            .Flat("Przód z tweedu i jego podszewka", (front, "right"), (lining, "wrong"))
            .Section(SectionTypes.Enclosed, "Krawędź przodu – tweed i podszewka")
            .Pose(front, rotY: -20, lift: 5, flipped: true);
        Step(p, "Tył z paskiem regulacji", """
            1. Paski regulacji złóż na pół wzdłuż, zszyj, wywróć, zaprasuj szwem na środku spodu.
            2. Przyszyj paski do tyłu w talii (1–2 cm od boków), na jeden pasek nawlecz klamrę.
            3. Połóż tył na podszewce tyłu prawymi stronami, paski regulacji zostają w środku. Zszyj dekolt, pachy i dół,
               ramiona i boki zostaw otwarte. Przytnij naddatki i natnij łuki.
            4. **Nie wywracaj tyłu** – zostaje lewą stroną na zewnątrz, bo za chwilę wsuniesz w niego gotowe przody.
            """, [back, strap])
            .Stitched("Tył – dekolt, pachy i dół zszyte z podszewką", back, "right", StitchStyles.Seam, "CN", "SH", "HS")
            .Pose(back, rotY: 180);
        Step(p, "Łączenie i guziki", """
            1. Wywrócone już przody wsuń między tył a podszewkę tyłu: prawa strona tweedu do prawej strony tyłu.
               Dopasuj ramiona i zszyj je przez 4 warstwy.
            2. Tak samo zszyj boki. W jednym boku nie łap podszewki tyłu na odcinku 10 cm – to **otwór do wywrócenia**.
            3. Dopiero teraz wywróć całą kamizelkę przez ten otwór, wyciągając przody na wierzch. Zaprasuj
               i zaszyj otwór ręcznie ściegiem krytym.
            4. Wykonaj 5 dziurek na lewym przodzie (pozioma dziurka „oczko”), przyszyj guziki na nóżce z nici.
            5. Zaprasuj przez wilgotną zaparzaczkę, przody na rękawnicy krawieckiej.
            """, [front, back], [s1, s2])
            .Seam(p, s1, "Ramiona przodu i tyłu")
            .Seam(p, s2, "Boki")
            .Machine("buttonhole", 0.4, 4.5, "90/14", "do dziurek", "Dziurka z oczkiem, nić gruba");
        Interfacing(p, FuseCopy(p, "frontFuse", front, "Flizelina przodu"));
        return p;
    }

    // ------------------------------------------------------------------ 8. tank top

    public static Project TankTop()
    {
        var p = New("Koszulka bez rękawów (tank top)", "Koszulki", "men", 1,
            "Lekka koszulka na ramiączkach z dzianiny, wykończona lamówką.",
            """
            # Tank top

            Najprostszy projekt w kolekcji: **dwa elementy i lamówki**. Idealny do nauki szycia dzianin.

            ## Materiały
            - jersey lub dzianina wiskozowa,
            - lamówka z tej samej dzianiny (pas 4 cm wycięty w poprzek).
            """);
        Mat(p, "jersey", "Jersey melanż", FabricTypes.Jersey, "#D9D4CB", 150, foldedToMiddle: true);
        p.ThreadColor = "#BDB6AA";
        Sizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("q", "chest/4 + 1.5", "Ćwiartka obwodu"),
            ("length", "height*0.41", "Długość"),
            ("neckW", "neck/6 + 4", "Szeroki dekolt"),
            ("armDepth", "chest/8 + 15", "Głęboka pacha"));
        var front = Bodice(p, "front", "Przód", "jersey", new BodiceOptions { NeckDepth = "neckW + 6", ShoulderLen = "4.5", ArmholeWidth = "0.5", HemFlare = "1" }).Allowance("1").Sa("CN", "0.6").Sa("SH", "0.6").Sa("HS", "2");
        var back = Bodice(p, "back", "Tył", "jersey", new BodiceOptions { NeckDepth = "4", ShoulderLen = "4.5", ArmholeWidth = "0.5", HemFlare = "1", Back = true }).Allowance("1").Sa("CN", "0.6").Sa("SH", "0.6").Sa("HS", "2");
        var bind = Rect(p, "binding", "Lamówka dekoltu", "jersey", $"{Len(("front", "CN"), ("back", "CN"))}*2*0.9 + 1.2", "4").Allowance("0")
            .Note("90% obwodu dekoltu i 2 × 6 mm na zszycie w obwód.");
        var armBind = Rect(p, "armBinding", "Lamówka pachy", "jersey", $"{Len(("front", "SH"), ("back", "SH"))}*0.9", "4").Cut(2).Allowance("0")
            .Note("90% długości podkroju. Końce zszywa się razem z bokami.");
        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = Sew(p, front, "AP", back, "AP", "Boki");
        Step(p, "Krojenie", """
            1. Złóż oba brzegi jerseyu do środka, prawą stroną do wewnątrz, tak żeby się spotkały – powstaną **dwa złożenia**.
               Do jednego przyłóż przód, do drugiego tył.
            2. Lamówki tnij z rozłożonej reszty, w poprzek kolumienek (największa rozciągliwość wzdłuż lamówki), szerokość 4 cm.
            3. Zaznacz środek przodu i tyłu na dekolcie.
            """, [front, back, bind, armBind])
            .Cutting("jersey", "Układ na jerseyu z dwoma złożeniami");
        Step(p, "Ramiona", """
            1. Złóż przód z tyłem prawymi stronami, ramiona do ramion.
            2. Zszyj owerlokiem, wszywając cienką tasiemkę stabilizującą – wąskie ramiączka łatwo się wyciągają.
            3. Naddatki zaprasuj do tyłu.
            """, [front, back], [s1])
            .Seam(p, s1, "Ramiona prawymi stronami")
            .Machine("overlock", 2.5, 4, "75/11 stretch", "standardowa", "Transport różnicowy 1,3");
        Step(p, "Lamówki dekoltu i pach", """
            1. Lamówkę dekoltu zszyj w obwód na 6 mm. Wszystkie lamówki złóż wzdłuż na pół lewą stroną do środka i zaprasuj.
            2. Przyłóż do dekoltu od prawej strony, surowe brzegi razem, i przyszyj owerlokiem na 6 mm,
               **lekko naciągając lamówkę** (ok. 10%) – na zaokrągleniach odrobinę mocniej.
            3. Zaprasuj lamówkę do góry, naddatki do środka i przestebnuj podwójną igłą 3 mm od szwu.
            4. Podkroje pach wykończ **otwartymi** lamówkami, na płasko, zanim zszyjesz boki.
            """, [front, back, bind, armBind])
            .Section(SectionTypes.Binding, "Lamówka – przekrój")
            .Machine("twin-needle", 3, 0, "podwójna stretch 2,5/75", "standardowa");
        Step(p, "Boki i dół", """
            1. Zszyj boki jednym szwem od pachy do dołu – końce lamówek pach muszą się spotkać.
            2. Podwiń dół na 2 cm i przeszyj podwójną igłą.
            3. Zaprasuj przez zaparzaczkę.
            """, [front, back], [s2])
            .Seams(p, "Boki prawymi stronami", s2)
            .Section(SectionTypes.SingleFoldHem, "Podwinięcie dołu");
        return p;
    }
}

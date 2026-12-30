using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;
using static SewingCAD.Core.Editing.Blocks;
using static SampleGenerator.Kit;

namespace SampleGenerator;

/// <summary>Menswear trousers, shorts and the workshop apron.</summary>
public static partial class Samples
{
    /// <summary>The leg widths are parts of the thigh, so that they grade; <paramref name="knee"/> is null for shorts.</summary>
    private static void TrouserVars(Project p, string len, string? knee, string hem)
    {
        Vars(p, ("pantLen", len, "Długość od talii do dołu"));
        if (knee != null) Vars(p, ("kneeHalf", knee, "Połowa szerokości przodu w kolanie"));
        Vars(p,
            ("hemHalf", hem, "Połowa szerokości przodu u dołu"),
            ("wbW", $"{Len(("front", "W0"), ("back", "W0"))}*2 + 4", "Długość paska: talia spodni i 4 cm zakładki"));
    }

    /// <summary>Facing and shield of a trouser fly.</summary>
    private static (PieceBuilder Facing, PieceBuilder Shield) Fly(Project p, string material)
    {
        var facing = Piece(p, "flyFacing", "Obłożenie rozporka", material)
            .Pt("A", "0", "0").Pt("B", "4.5", "0").Pt("C", "4.5", "rise - 13").Pt("D", "0", "rise - 7").Pt("c", "4.5", "rise - 8", true)
            .Outline("A", "B", "C", "D").Q("C", "c").Grain("2.2", "2", "rise - 12").Place("flat").Allowance("1")
            .Note("Lewa strona zapięcia: podklej flizeliną.");
        var shield = Rect(p, "flyShield", "Listewka rozporka", material, "8", "rise - 6").Allowance("1")
            .Note("Złóż wzdłuż na pół – osłania skórę przed zamkiem.");
        return (facing, shield);
    }

    // ------------------------------------------------------------------ 9. chinos

    public static Project Chinos()
    {
        var p = New("Spodnie chinosy", "Spodnie", "men", 4,
            "Klasyczne chinosy z diagonalu bawełnianego z kieszeniami skośnymi, rozporkiem na zamek i paskiem.",
            """
            # Spodnie chinosy

            Spodnie o prostym, lekko zwężanym kroju z **bawełnianego diagonalu**. Kieszenie skośne z przodu,
            kieszenie wpuszczane z tyłu, rozporek na zamek i pasek ze szlufkami.

            ## Materiały
            - diagonal (twill) 240 g/m²,
            - podszewka kieszeniowa, zamek spodniowy 18 cm, 3 guziki 15 mm (pasek i kieszenie tylne),
            - flizelina do paska.

            ## Parametry
            Długość nogawki to `inseam + rise`. Szerokość w kolanie (`kneeHalf`) i u dołu (`hemHalf`) rośnie razem z obwodem uda;
            obie liczby to połowa szerokości przodu, a tył jest o 1,5 cm szerszy. Dla kroju *slim* dopisz w obu wzorach `- 1`.
            """);
        Mat(p, "twill", "Diagonal beżowy", FabricTypes.Canvas, "#C8B48C", 240, folded: true);
        Mat(p, "pocketing", "Podszewka kieszeni", FabricTypes.Cotton, "#E8E2D4", 110);
        p.ThreadColor = "#A89468";
        Sizes(p, "S", "M", "L", "XL");
        TrouserVars(p, "inseam + rise - 2", "thigh*0.2", "thigh*0.17");
        var front = Trouser(p, "front", "Przód nogawki", "twill", back: false).Allowance("1").Sa("HO", "4")
            .Pt("P1", "waist/4 - 2", "0").Pt("P2", "H.x - 0.3", "17").Line("P1", "P2", "kieszeń skośna")
            .Pt("Z1", "0", "0").Pt("Z2", "0", "rise - 8").Pt("Z3", "3.5", "rise - 10").Line("Z1", "Z2", "rozporek");
        var back = Trouser(p, "back", "Tył nogawki", "twill", back: true).Allowance("1").Sa("HO", "4")
            .Pt("D1", "waist/8 + 1.2", "-1.2").Pt("D2", "waist/8 + 2.5", "10").Pt("D3", "waist/8 + 2.7", "-1.05").Line("D1", "D2", "zaszewka").Line("D2", "D3", "zaszewka")
            .Pt("K1", "5", "8").Pt("K2", "18", "7.5").Line("K1", "K2", "kieszeń wpuszczana");
        var wb = Rect(p, "waistband", "Pasek", "twill", "wbW - 3", "8", "waistband").Allowance("1").Note("Złóż na pół, flizelina na całą długość.");
        wb.Piece.Placement.Folded = true;
        // from the button: overlap, centre front, side, centre back, side; the back dart takes 1.5 cm
        BandNotches(wb, "C", null, "4", "M1.x + front.W0.len", "M2.x + back.W0.len - 1.5", "M3.x + back.W0.len - 1.5");
        wb.Place("waistband", top: 44);
        var bag = Rect(p, "pocketBag", "Worek kieszeni przedniej", "pocketing", "17", "30").Cut(4).Allowance("1");
        var backBag = Rect(p, "backPocketBag", "Worek kieszeni tylnej", "pocketing", "17", "36").Cut(2).Allowance("1")
            .Note("Jeden na kieszeń: krótsze brzegi do wypustek, potem złóż i zszyj boki.");
        var (flyFacing, flyShield) = Fly(p, "twill");
        var welt = Rect(p, "welt", "Wypustka kieszeni", "twill", "16", "5").Cut(4).Allowance("0").Note("Po dwie na kieszeń, z flizeliną.");
        // the facing replaces the corner of the front that is cut off along the pocket line
        var pocketFacing = Piece(p, "pocketFacing", "Obłożenie kieszeni skośnej", "twill")
            .Pt("A", "front.P1.x - 3", "0").Pt("WS", "front.WS.x", "0").Pt("H", "front.H.x", "front.H.y").Pt("E", "H.x - 5", "H.y")
            .Pt("hs", "front.hs.x", "front.hs.y", true).Outline("A", "WS", "H", "E").Q("WS", "hs")
            .Label("A", "talia").Label("WS", "bok").Label("H", "dół").Label("E", "brzeg wewnętrzny").Sa("H", "0.5").Sa("E", "0.5")
            .Grain("H.x - 3.5", "3", "18").Cut(2, pair: true).Place("flat").Allowance("1").Note("Naszyte na worek. Zastępuje odcięty róg przodu i widać je w wejściu kieszeni.");
        var loop = Rect(p, "loops", "Szlufki (pas)", "twill", "3", "50").Allowance("0.5");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, wb.Id, "2.5", "2", size: 1.5, color: "#6B5A3C", finish: "horn", name: "Guzik paska");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, back.Id, "(K1.x + K2.x)/2", "K1.y + 2", count: 2, size: 1.5,
            color: "#6B5A3C", finish: "horn", name: "Guziki kieszeni tylnych");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, front.Id, "1.5", "1", "1.5", "rise - 9", size: 0.6, color: "#A89468", finish: "metal", name: "Zamek rozporka");
        var t = "#A89468";
        var s1 = SewMany(p, "Szew boczny", [(front, "WS"), (front, "H"), (front, "KO")], [(back, "WS"), (back, "H"), (back, "KO")], null, 0, t);
        var s2 = SewMany(p, "Szew wewnętrzny", [(front, "HI"), (front, "KI")], [(back, "HI"), (back, "KI")], null, 0, t);
        var s3 = Sew(p, front, "CX", front, "CX", "Krok przodu", 2, t);
        var s3b = Sew(p, back, "CX", back, "CX", "Krok tyłu", 2, t);
        var s4 = SewMany(p, "Pasek", [(wb, "C")], [(front, "W0"), (back, "W0")], "4", 1, t);
        Step(p, "Krojenie i oznaczenia", """
            1. Diagonal ma skośny prążek – wszystkie nogawki tnij **w jednym kierunku** (góra wykroju w tę samą stronę),
               inaczej nogawki będą się różnić odcieniem.
            2. Złóż tkaninę wzdłuż, prawą stroną do środka. Linia kantu (nitka prosta) równolegle do brzegu.
            3. Pasek tnij wzdłuż brzegu, worki kieszeni z cienkiej bawełny.
            4. Zaznacz zaszewki tyłu, wejścia kieszeni, koniec rozporka i nacięcia kolan.
            5. Obrzuć owerlokiem wszystkie brzegi nogawek przed szyciem – diagonal mocno się strzępi.
            """, [front, back, wb, bag, backBag, loop, flyFacing, flyShield, welt, pocketFacing])
            .Cutting("twill", "Układ nogawek na diagonalu")
            .Cutting("pocketing", "Worki kieszeni przednich i tylnych");
        Step(p, "Ustawienie maszyny", """
            Chinosy szyje się mocną nicią i trochę dłuższym ściegiem. Do stebnowań ozdobnych użyj nici
            o grubości 40 (*topstitch*) w kolorze kontrastowym, a w szpulce zwykłej nici.
            """, [front])
            .Machine("straight", 2.5, 0, "90/14 jeans", "standardowa", "Szwy konstrukcyjne")
            .Machine("straight", 3.5, 0, "100/16 topstitch", "do stębnowania", "Stebnowania 6 mm, nić 40");
        Step(p, "Zaszewki i kieszenie tylne", """
            1. Zszyj zaszewki tyłu od szerokiego końca do czubka, ostatnie 1 cm szyj **dokładnie po krawędzi** złożenia.
               Nie cofaj ściegu na czubku – zawiąż nitki.
            2. Zaprasuj zaszewki w stronę środka tyłu na rękawnicy krawieckiej.
            3. Kieszenie wpuszczane: wypustki podklej flizeliną, złóż wzdłuż na pół i przyszyj po obu stronach linii
               kieszeni, tak żeby stykały się złożonymi brzegami. Do dolnej wypustki doszyj jeden krótszy brzeg worka
               kieszeni tylnej.
            4. Przetnij tył między szwami, na końcach w „Y”, przełóż wypustki i worek na lewą stronę i zaprasuj.
            5. Zagnij worek do góry, przyszyj jego drugi brzeg do górnej wypustki, zszyj boki worka i przestebnuj
               trójkąciki na końcach wejścia.
            6. Na środku każdej kieszeni, pod wejściem, przyszyj guzik, a nad nim w wypustkach zrób dziurkę (albo pętelkę).
            """, [back, welt, backBag])
            .Flat("Tył nogawki – zaszewka i linia kieszeni", (back, "wrong"))
            .Pose(back, rotY: 180);
        Step(p, "Kieszenie skośne", """
            1. Przenieś na przód skośną linię kieszeni i **odetnij róg 1 cm nad nią** – ten centymetr to naddatek. Róg zastąpi obłożenie.
            2. Przyłóż worek kieszeni do skośnego brzegu prawymi stronami i przyszyj na 1 cm, dokładnie po linii.
            3. Przytnij naddatek do 5 mm, skieruj go na worek i przeszyj worek 2 mm od szwu, żeby nie wychodził na wierzch.
            4. Wywróć worek na lewą stronę, zaprasuj wejście i przestebnuj **6 mm** od brzegu.
            5. Obłożenie z diagonalu naszyj na drugą część worka, równo z górą i bokiem. Podłóż je pod wejście tak, żeby talia i bok
               obłożenia uzupełniły odcięty róg, i zszyj worek dookoła.
            6. Sfastryguj górę i bok kieszeni z przodem w naddatku.
            """, [front, bag, pocketFacing])
            .Flat("Worek kieszeni na wejściu kieszeni", (front, "right"), (bag, "wrong"))
            .Section(SectionTypes.Facing, "Wejście kieszeni podkrojone i przestebnowane")
            .Pose(bag, lift: 5);
        Step(p, "Rozporek na zamek", """
            1. Zszyj szew środkowy przodów od dołu kroku do znaku końca rozporka.
            2. Obłożenie rozporka przyszyj prawą stroną do krawędzi lewego przodu, podkrój naddatki i wywróć do środka.
            3. Listewkę złóż wzdłuż na pół, obrzuć. Połóż na niej zamek (prawą stroną do góry) i przyszyj jego prawą taśmę.
            4. Prawy przód podwiń 7 mm i przyszyj tuż przy ząbkach, na zamku i listewce.
            5. Zamknij rozporek tak, żeby lewy przód zachodził 5 mm za ząbki. Od lewej strony przyszyj drugą taśmę zamka
               **tylko do obłożenia**.
            6. Odchyl listewkę i od prawej strony przestebnuj **charakterystyczny łuk** 3,5 cm od środka. Na dole zrób rygiel
               przez wszystkie warstwy, już z listewką.
            """, [front, flyFacing, flyShield])
            .Flat("Obłożenie i listewka rozporka", (front, "right"), (flyFacing, "wrong"), (flyShield, "right"))
            .Stitched("Linia stebnowania rozporka", front, "right", StitchStyles.Topstitch, "C0")
            .Machine("bartack", 0.4, 3, "90/14 jeans", "standardowa", "Rygiel u dołu rozporka");
        Step(p, "Boki i szwy wewnętrzne", """
            1. Przyłóż przód do tyłu prawymi stronami, dopasuj nacięcia (biodro, kolano). Zszyj szew boczny.
            2. Rozprasuj naddatki na rękawnicy.
            3. Zszyj szwy wewnętrzne nogawek od kroku do dołu . Nad kolanem lekko **naciągnij tył**,
               wtedy nogawka dobrze układa się pod pośladkiem.
            4. Rozprasuj, zaprasuj kanty: przód nogawki składamy na linii nitki prostej.
            """, [front, back], [s1, s2])
            .Seams(p, "Szew boczny – przód na tyle", s1)
            .Seams(p, "Szew wewnętrzny", s2)
            .Section(SectionTypes.PlainSeamOpen, "Szew rozprasowany, brzegi obrzucone");
        Step(p, "Krok", """
            1. Wywróć jedną nogawkę na prawą stronę i wsuń ją w drugą (wywróconą na lewo) – prawe strony do siebie.
            2. Dopasuj szwy wewnętrzne w kroku, przypnij.
            3. Zszyj krok od końca rozporka przez krok do tyłu pasa. **W kroku przeszyj drugi raz** 2 mm obok – tu szew
               najbardziej pracuje.
            4. Przytnij naddatek w kroku do 7 mm i obrzuć razem.
            """, [front, back], [s3, s3b])
            .Section(SectionTypes.LegInLeg, "Jedna nogawka wsunięta w drugą")
            .Seams(p, "Krok – nogawka w nogawce", s3, s3b);
        Step(p, "Pasek, szlufki i podłożenie", """
            1. Z paska na szlufki zrób rurkę 1 cm, przestebnuj obie krawędzie, potnij na 6 szlufek po 8 cm.
            2. Fastryguj szlufki do góry spodni: przy szwach bocznych, po 2 z przodu i 2 z tyłu.
            3. Pasek z flizeliną przyszyj prawą stroną do lewej strony spodni (szlufki w szwie), złóż na pół,
               zakryj szew od prawej strony i przestebnuj 2 mm.
            4. Szlufki odegnij do góry, podwiń końce i przyszyj ryglem do paska.
            5. Wykonaj dziurkę na pasku, przyszyj guzik. Podwiń nogawki 1 + 3 cm ściegiem krytym.
            """, [wb, front, back, loop], [s4])
            .Seam(p, s4, "Pasek do góry spodni")
            .Section(SectionTypes.WaistBand, "Pasek złożony, zakrywa szew")
            .Section(SectionTypes.BlindHem, "Dół podłożony ściegiem krytym")
            .Pose(wb, lift: 4);
        Interfacing(p, FuseStrip(p, "bandFuse", "Flizelina paska", $"{wb.Id}.B.x", "8"), FuseStrip(p, "weltFuse", "Flizelina wypustek", "16", "5", 4),
            FuseCopy(p, "flyFuse", flyFacing, "Flizelina obłożenia rozporka"));
        return p;
    }

    // ------------------------------------------------------------------ 10. jeans

    public static Project Jeans()
    {
        var p = New("Jeansy 5 kieszeni", "Spodnie", "men", 5,
            "Jeansy z ciężkiego denimu z karczkiem, nitami, skórzaną naszywką i pomarańczowym stebnowaniem.",
            """
            # Jeansy pięciokieszeniowe

            Najtrudniejszy projekt w kolekcji – klasyczne **jeansy 5 kieszeni** z denimu 13 oz.
            Wszystkie szwy są stebnowane podwójnie pomarańczową nicią, kieszenie wzmocnione nitami,
            na pasku skórzana naszywka.

            ## Materiały
            - denim 13–14 oz (440 g/m²), bawełna na worki kieszeni,
            - nici jeansowe nr 30 pomarańczowe, igła jeans 100,
            - guzik jeansowy, 6 nitów, zamek metalowy 18 cm, naszywka skórzana.

            ## Kolejność szycia
            Jeansy szyje się w kolejności *płaskiej*: najpierw kieszenie i karczek, potem szew wewnętrzny,
            krok i dopiero na końcu boki – to umożliwia przestebnowanie szwów na płasko.
            """);
        Mat(p, "denim", "Denim indygo", FabricTypes.Denim, "#2B3F66", 440, folded: true);
        Mat(p, "pocketing", "Podszewka kieszeni", FabricTypes.Cotton, "#D9CBB0", 120);
        p.ThreadColor = "#D98E04";
        Sizes(p, "S", "M", "L", "XL");
        TrouserVars(p, "inseam + rise - 1", "thigh*0.19", "thigh*0.18");
        var front = Trouser(p, "front", "Przód", "denim", back: false).Allowance("1")
            .Pt("P1", "waist/4 - 6", "0").Pt("P2", "H.x - 0.5", "9").Pt("pc", "waist/4 - 5", "8", true).Line("P1", "P2", "kieszeń");
        // the back is drafted whole and cut 7 cm below the waist (centre) into yoke and leg; the side curve is split at 1/5
        var back = Trouser(p, "back", "Tył", "denim", back: true).Allowance("1");
        back.Pt("YC", "W0.x + (C0.x - W0.x)*7/(C0.y - W0.y)", "W0.y + 7")
            .Pt("YS", "WS.x*0.64 + hs.x*0.32 + H.x*0.04", "WS.y*0.64 + hs.y*0.32 + H.y*0.04")
            .Pt("ys", "hs.x*0.8 + H.x*0.2", "hs.y*0.8 + H.y*0.2", true)
            .Outline("YC", "YS", "H", "KO", "HO", "HI", "KI", "CX", "C0")
            .Q("YS", "ys").C("KI", "ki", "kc").Q("CX", "cc")
            .Label("YC", "szew karczka").Label("YS", "bok").Label("H", "bok").Label("KO", "bok").Label("HO", "dół")
            .Label("HI", "szew wewnętrzny").Label("KI", "szew wewnętrzny").Label("CX", "krok tyłu").Label("C0", "środek tyłu")
            .Sa("HO", "3", "dół").Place("leg-back", top: 51);
        foreach (var name in new[] { "W0", "WS" }) back.Piece.FindPoint(name)!.IsConstruction = true;
        // a dart of the waist is closed in the yoke: its side half is turned around the middle of the lower edge
        Vars(p,
            ("yokeDart", "1.75", "Zaszewka zamknięta w karczku: o tyle talia tyłu jest węższa"),
            ("yokeTurn", "atan(yokeDart/((back.YC.y + back.YS.y - back.W0.y - back.WS.y)/2))", "Kąt obrotu boku karczka przy zamykaniu zaszewki (stopnie)"));
        string TurnX(string q) => $"PV.x + ({q}.x - PV.x)*cos(yokeTurn) + ({q}.y - PV.y)*sin(yokeTurn)";
        string TurnY(string q) => $"PV.y - ({q}.x - PV.x)*sin(yokeTurn) + ({q}.y - PV.y)*cos(yokeTurn)";
        var yoke = Piece(p, "yoke", "Karczek", "denim")
            .Pt("PV", "(back.YC.x + back.YS.x)/2", "(back.YC.y + back.YS.y)/2", true)
            .Pt("ws", "back.WS.x*0.8 + back.hs.x*0.2", "back.WS.y*0.8 + back.hs.y*0.2", true)
            .Pt("W0", "back.W0.x", "back.W0.y").Pt("WS", TurnX("back.WS"), TurnY("back.WS")).Pt("YS", TurnX("back.YS"), TurnY("back.YS")).Pt("YC", "back.YC.x", "back.YC.y")
            .Pt("wt", TurnX("ws"), TurnY("ws"), true)
            .Pt("wm", "(back.W0.x + back.WS.x - yokeDart)/2", "(back.W0.y + back.WS.y)/2", true)
            .Outline("W0", "WS", "YS", "YC").Q("W0", "wm").Q("WS", "wt").Q("YS", "PV")
            .Label("W0", "talia").Label("WS", "bok").Label("YS", "szew karczka").Label("YC", "środek tyłu")
            .Grain("waist/8", "-0.5", "3").Cut(2, pair: true).Place("leg-back", top: 45).Allowance("1")
            .Note("Zaszewka 1,75 cm jest już zamknięta w kroju, dlatego dolny brzeg jest lekko wygięty.");
        var bpocket = Piece(p, "backPocket", "Kieszeń tylna", "denim")
            .Pt("A", "0", "0").Pt("B", "15", "0").Pt("C", "15", "13").Pt("M", "7.5", "16").Pt("D", "0", "13")
            .Outline("A", "B", "C", "M", "D").Sa("A", "2.5").Grain("7.5", "2", "12").Cut(2, pair: true).Place("pocket", top: 56, offset: 36).Allowance("1");
        // the waist of the back is on the yoke
        ProjectEditor.SetVariable(p, "wbW", $"{Len(("front", "W0"), ("yoke", "W0"))}*2 + 4", "Długość paska: talia spodni i 4 cm zakładki");
        var coin = Rect(p, "coin", "Kieszonka na monety", "denim", "8", "9").Allowance("1").Sa("A", "2");
        var coinFacing = Piece(p, "pocketFacing", "Obłożenie kieszeni", "denim")
            .Pt("A", "front.P1.x - 3", "0").Pt("WS", "front.WS.x", "0")
            .Pt("S", "WS.x*0.09 + front.hs.x*0.42 + front.H.x*0.49", "front.hs.y*0.42 + front.H.y*0.49").Pt("E", "S.x - 8", "S.y + 1")
            .Pt("hs", "WS.x*0.3 + front.hs.x*0.7", "front.hs.y*0.7", true).Outline("A", "WS", "S", "E").Q("WS", "hs")
            .Label("A", "talia").Label("WS", "bok").Label("S", "dół").Label("E", "brzeg wewnętrzny").Sa("S", "0.5").Sa("E", "0.5")
            .Grain("E.x + 2", "2", "11").Cut(2, pair: true).Place("flat").Allowance("1").Note("Naszyte na worek. Zastępuje odcięty róg przodu, na prawym jest kieszonka na monety.");
        var wb = Rect(p, "waistband", "Pasek", "denim", "wbW", "8.5", "waistband").Allowance("1");
        wb.Piece.Placement.Folded = true;
        BandNotches(wb, "C", null, "4", "M1.x + front.W0.len", "M2.x + yoke.W0.len", "M3.x + yoke.W0.len");
        wb.Place("waistband", top: 44);
        var bag = Rect(p, "pocketBag", "Worek kieszeni", "pocketing", "17", "28").Cut(4).Allowance("1");
        var (flyFacing, flyShield) = Fly(p, "denim");
        var loops = Rect(p, "loops", "Szlufki (pas)", "denim", "3.5", "45").Allowance("0").Note("Potnij na 5 szlufek po 9 cm.");
        var t = "#D98E04";
        Stroke(p, bpocket, "Ozdobne stebnowanie", t, "running", 0.8, false, 1.5, 5, 7.5, 9, 13.5, 5);
        Stroke(p, bpocket, "Ozdobne stebnowanie 2", t, "running", 0.8, false, 1.5, 6, 7.5, 10, 13.5, 6);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Rivet, front.Id, "P1.x", "P1.y + 0.7", size: 0.8, color: "#B87333", finish: "metal", name: "Nit kieszeni").Sets = 2;
        ProjectEditor.AddAccessory(p, AccessoryTypes.Rivet, front.Id, "P2.x - 0.5", "P2.y", size: 0.8, color: "#B87333", finish: "metal", name: "Nit kieszeni bok").Sets = 2;
        ProjectEditor.AddAccessory(p, AccessoryTypes.Rivet, coin.Id, "1", "1", "B.x - 1", "1", count: 2, size: 0.8, color: "#B87333", finish: "metal", name: "Nit kieszonki na monety");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, wb.Id, "2.5", "2", size: 1.7, color: "#9A9A9A", finish: "metal", name: "Guzik jeansowy");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Patch, wb.Id, "B.x/2 + 5", "2", size: 6, color: "#8B5A2B", finish: "leather", name: "Naszywka skórzana", text: "SC");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, front.Id, "1.5", "1", "1.5", "rise - 9", size: 0.6, color: "#9A9A9A", finish: "metal", name: "Zamek");
        var s2 = SewMany(p, "Szew wewnętrzny", [(front, "HI"), (front, "KI")], [(back, "HI"), (back, "KI")], null, 2, t);
        var s3 = Sew(p, front, "CX", front, "CX", "Krok przodu", 2, t);
        var s3b = Sew(p, back, "CX", back, "CX", "Krok tyłu", 2, t);
        var s4 = SewMany(p, "Boki", [(front, "WS"), (front, "H"), (front, "KO")], [(yoke, "WS"), (back, "YS"), (back, "H"), (back, "KO")], null, 0, t);
        var s5 = SewMany(p, "Pasek", [(wb, "C")], [(front, "W0"), (yoke, "W0")], "4", 1, t);
        var s6 = Sew(p, yoke, "YS", back, "YC", "Karczek", 2, t);
        var s6b = Sew(p, yoke, "YC", yoke, "YC", "Środek karczka", 2, t);
        Step(p, "Krojenie", """
            1. Denim **upierz dwukrotnie** w 40°C – surowy denim kurczy się nawet 8%.
            2. Złóż wzdłuż prawą stroną do środka. Nogawki tnij w jednym kierunku, nitka prosta równolegle do brzegu.
            3. Karczek, kieszenie i pasek z denimu, worki kieszeni z mocnej bawełny.
            4. Zaznacz kredą wzór ozdobnego stebnowania na kieszeniach tylnych i położenie kieszeni na tyle.
            """, [front, back, yoke, bpocket, coinFacing, coin, wb, bag, flyFacing, flyShield, loops])
            .Cutting("denim", "Układ na denimie złożonym wzdłuż");
        Step(p, "Maszyna i nici", """
            Jeansy to gruby materiał i wiele warstw. Klasyczny wygląd daje **gruba pomarańczowa nić (30–40)** w stebnowaniach,
            zwykła nić w szpulce. Przed grubymi przejściami (szwy zakładkowe w kroku) podłóż pod tył stopki
            wyrównywacz lub złożony kawałek denimu. Szyj powoli, ręcznie pokrętłem przez najgrubsze miejsca.
            """, [front])
            .Machine("straight", 2.5, 0, "100/16 jeans", "standardowa", "Szwy konstrukcyjne")
            .Machine("straight", 3.5, 0, "100/16 topstitch", "jeans", "Nić 30–40 pomarańczowa; napięcie górnej nici większe o 1")
            .Machine("bartack", 0.4, 3.5, "100/16 jeans", "standardowa", "Rygle na kieszeniach i rozporku");
        Step(p, "Kieszenie przednie", """
            1. Kieszonkę na monety podwiń u góry 1 + 1 cm i przestebnuj, boki zaprasuj na 1 cm.
            2. Przyszyj kieszonkę do **prawego obłożenia**, 3 cm pod talią i 2,5 cm od boku, dwoma ściegami: 2 mm i 6 mm od brzegu.
            3. Na przodach zaznacz linię kieszeni i **odetnij róg 1 cm nad nią**, to naddatek. Róg zastąpi obłożenie.
            4. Worek przyszyj do wejścia prawymi stronami, przytnij naddatek, wywróć i przestebnuj **podwójnie** (2 mm i 8 mm).
            5. Obłożenie naszyj na drugą część worka, równo z górą i bokiem. Podłóż je pod wejście tak, żeby uzupełniło odcięty róg,
               i zszyj worek dookoła szwem francuskim.
            6. Wbij nity w rogach wejścia kieszeni.
            """, [front, coinFacing, coin, bag])
            .Flat("Kieszonka na monety na obłożeniu", (coinFacing, "right"), (coin, "right"))
            .Section(SectionTypes.TopstitchedSeam, "Wejście kieszeni – podwójne stebnowanie")
            .Pose(coin, lift: 4);
        Step(p, "Tył: karczek i kieszenie", """
            1. Przestebnuj ozdobny wzór na kieszeniach tylnych **przed ich przyszyciem** – po kredowej linii.
            2. Podwiń górę kieszeni 1 + 1,5 cm i przestebnuj, resztę brzegów zaprasuj na 1 cm (czubek – idealnie symetryczny).
            3. Przyszyj karczek do tyłu **szwem zakładkowym**, naddatki w dół, przestebnuj podwójnie.
            4. Karczki łączą się na środku tyłu dopiero w szwie kroku – sprawdź, czy szwy karczka trafiają na siebie.
            5. Przypnij kieszenie wg oznaczeń, przyszyj podwójnym ściegiem i wzmocnij górne rogi ryglem.
            """, [back, yoke, bpocket], [s6, s6b])
            .Seam(p, s6, "Karczek do tyłu nogawki")
            .Stitched("Kieszeń tylna – podwójne przeszycie", bpocket, "right", StitchStyles.Topstitch, "B", "C", "M", "D")
            .Section(SectionTypes.FlatFelledSeam, "Karczek – szew zakładkowy")
            .Pose(back, rotY: 180).Pose(yoke, rotY: 180).Pose(bpocket, rotY: 180, lift: 3);
        Step(p, "Rozporek z zamkiem", """
            1. Przyszyj obłożenie do lewego przodu, a zamek do listewki i prawego przodu. Drugą taśmę zamka przyszyj do obłożenia.
            2. Od prawej strony przestebnuj **łuk rozporka podwójnie** nicią ozdobną.
            3. Na dole łuku wykonaj rygiel, który przechodzi przez wszystkie warstwy.
            """, [front, flyFacing, flyShield])
            .Stitched("Łuk rozporka", front, "right", StitchStyles.Topstitch, "C0");
        Step(p, "Szew wewnętrzny i krok", """
            1. Zszyj szwy wewnętrzne nogawek szwem zakładkowym – naddatek tyłu zawija naddatek przodu.
            2. Przestebnuj podwójnie od prawej strony. Przy wąskiej nogawce pomaga **wolne ramię** maszyny.
            3. Zszyj krok od rozporka do szwu wewnętrznego (też zakładkowo); w miejscu spotkania szwów szyj ręcznie pokrętłem.
            """, [front, back], [s2, s3, s3b])
            .Seams(p, "Szew wewnętrzny nogawki", s2)
            .Section(SectionTypes.LegInLeg, "Jedna nogawka wsunięta w drugą")
            .Seams(p, "Krok", s3, s3b)
            .Section(SectionTypes.FlatFelledSeam, "Szew zakładkowy z podwójnym stebnowaniem");
        Step(p, "Boki", """
            1. Zszyj boki prawymi stronami, przymierz spodnie – to ostatni moment na zwężenie.
            2. Obrzuć naddatki razem owerlokiem i zaprasuj do tyłu.
            3. Przestebnuj pojedynczo 6 mm od szwu, **tylko od paska do dołu kieszeni** – reszta zostaje płaska.
            """, [front, back, yoke], [s4])
            .Seams(p, "Boki prawymi stronami", s4)
            .Section(SectionTypes.OverlockedSeam, "Szew boczny obrzucony");
        Step(p, "Pasek, nity, guzik", """
            1. Z paska na szlufki zrób rurkę 1 cm, przestebnuj po obu stronach i potnij na 5 szlufek.
            2. Pasek przyszyj prawą stroną do lewej strony spodni, złóż, zakryj szew od prawej i przestebnuj dookoła.
            3. Szlufki (5 szt.) przyszyj ryglem u dołu i u góry paska.
            4. Wybij dziurkę z oczkiem i zamocuj guzik jeansowy (młotkiem przez podkładkę).
            5. Wbij nity, przyszyj naszywkę skórzaną na tyle paska.
            6. Podwiń nogawki **2 × 1,5 cm** i przestebnuj nicią ozdobną.
            """, [wb, front, back, yoke, loops], [s5])
            .Seam(p, s5, "Pasek do spodni")
            .Section(SectionTypes.DoubleFoldHem, "Podłożenie nogawki 2 × 1,5 cm");
        Interfacing(p, FuseCopy(p, "flyFuse", flyFacing, "Flizelina obłożenia rozporka"));
        return p;
    }

    // ------------------------------------------------------------------ 11. shorts

    public static Project Shorts()
    {
        var p = New("Szorty lniane", "Spodnie", "men", 2,
            "Wakacyjne szorty z lnu z paskiem na gumie i sznurkiem oraz kieszeniami w szwach bocznych.",
            """
            # Szorty lniane

            Przewiewne szorty z **lnu**, z paskiem na gumie i ozdobnym sznurkiem. Kieszenie ukryte w szwach bocznych.

            ## Materiały
            - len 180 g/m², guma 3 cm (obwód talii minus 5 cm), sznurek 120 cm, skrawek flizeliny pod dziurki.
            """);
        Mat(p, "linen", "Len granatowy", FabricTypes.Linen, "#2E4A62", 180, folded: true);
        p.ThreadColor = "#2E4A62";
        Sizes(p, "S", "M", "L", "XL");
        TrouserVars(p, "rise + inseam*0.25", null, "thigh*0.24");
        var front = Trouser(p, "front", "Przód", "linen", back: false, pullOn: true, shorts: true).Allowance("1").Sa("W0", "4.5", "tunel na gumę");
        var back = Trouser(p, "back", "Tył", "linen", back: true, pullOn: true, shorts: true, backWider: "2.7", crotchDrop: "0.4").Allowance("1").Sa("W0", "4.5", "tunel na gumę");
        var pocket = Piece(p, "pocket", "Kieszeń w szwie", "linen")
            .Pt("A", "0", "0").Pt("B", "0", "18").Pt("C", "12", "20").Pt("D", "14", "8").Pt("c1", "15", "18", true)
            .Outline("A", "B", "C", "D").Q("C", "c1").Grain("7", "5", "17").Cut(4, pair: true).Place("flat").Allowance("1");
        front.Place("leg-front", top: 41);
        back.Place("leg-back", top: 41);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Drawstring, front.Id, "0.8", "2", "0.8", "13", size: 0.6, color: "#F0EBDD", finish: "fabric", name: "Sznurek").CutLength = "120";
        var s1 = SewMany(p, "Boki z kieszeniami", [(front, "WS"), (front, "H")], [(back, "WS"), (back, "H")]);
        var s2 = Sew(p, front, "HI", back, "HI", "Szew wewnętrzny");
        var s3 = Sew(p, front, "CX", front, "CX", "Krok przodu");
        var s3b = Sew(p, back, "CX", back, "CX", "Krok tyłu");
        Step(p, "Krojenie i obrzucanie", """
            1. Len wypierz w 40°C – kurczy się do 5% i po praniu jest przyjemnie miękki.
            2. Złóż wzdłuż, tnij przód, tył i 4 worki kieszeni (dwie pary).
            3. Len mocno się strzępi: **obrzuć wszystkie brzegi** owerlokiem lub zygzakiem od razu po wykrojeniu.
            """, [front, back, pocket])
            .Cutting("linen", "Układ na lnie złożonym wzdłuż")
            .Machine("straight", 2.5, 0, "80/12 universal", "standardowa", "Len: żelazko gorące z parą");
        Step(p, "Kieszenie w szwie bocznym", """
            1. Worek przyłóż do boku przodu prawymi stronami (między nacięciami) i przyszyj na 1 cm.
            2. Drugi worek tak samo przyszyj do boku tyłu.
            3. Odwiń worki na zewnątrz, naddatki do worka i przestebnuj worek 2 mm od szwu – nie będzie wychodził na wierzch.
            4. Przyłóż przód do tyłu prawymi stronami i zszyj bok **od paska do górnego nacięcia**, dalej dookoła worka,
               i od dolnego nacięcia do dołu nogawki.
            5. Zaprasuj worek w stronę przodu.
            """, [front, back, pocket], [s1])
            .Flat("Worek przyszyty do boku przodu", (front, "right"), (pocket, "wrong"))
            .Seams(p, "Boki z workami – szew omija wejście", s1)
            .Pose(pocket, rotY: 90, lift: 6);
        Step(p, "Nogawki i krok", """
            1. Zszyj szwy wewnętrzne obu nogawek prawymi stronami, zaprasuj.
            2. Wywróć jedną nogawkę na prawą stronę i wsuń w drugą.
            3. Zszyj krok jednym szwem od przodu do tyłu, w kroku przeszyj podwójnie.
            """, [front, back], [s2, s3, s3b])
            .Seams(p, "Szew wewnętrzny", s2)
            .Section(SectionTypes.LegInLeg, "Jedna nogawka wsunięta w drugą")
            .Seams(p, "Krok – nogawka w nogawce", s3, s3b);
        Step(p, "Tunel na gumę i dół", """
            1. Na przodzie wykonaj **dwie dziurki** na sznurek 2 cm od środka, 2,5 cm poniżej linii złamania tunelu
               (od lewej strony podklej kawałek flizeliny).
            2. Podwiń górę 1 cm, potem 3,5 cm i przestebnuj dolny brzeg tunelu, zostawiając 5 cm otworu na tyle.
            3. Wciągnij gumę 3 cm agrafką, zszyj jej końce zakładką, zaszyj otwór. Przeciągnij sznurek przez dziurki.
            4. Podwiń nogawki 1 + 2 cm i przestebnuj.
            """, [front, back])
            .Section(SectionTypes.DoubleFoldHem, "Tunel z gumą")
            .Stitched("Tunel – stebnowanie", front, "right", StitchStyles.Topstitch, "W0");
        Interfacing(p, FuseStrip(p, "holeFuse", "Flizelina pod dziurki", "8", "3"));
        Elastic(p, front, "Guma 3 cm", 3, "0", "2", "WS.x", "2").CutLength = "waist - 5";
        return p;
    }

    // ------------------------------------------------------------------ 12. joggers

    public static Project Joggers()
    {
        var p = New("Spodnie dresowe (joggery)", "Spodnie", "men", 2,
            "Wygodne joggery z dresówki ze ściągaczami na dole nogawek i paskiem z gumą.",
            """
            # Joggery

            Spodnie dresowe zwężane ku dołowi, zakończone **ściągaczami**. Pasek z gumą i sznurkiem, kieszenie boczne.

            ## Materiały
            - dresówka 280 g/m², ściągacz, guma 3 cm (obwód talii minus 5 cm), sznurek 130 cm, skrawek flizeliny pod dziurki.
            """);
        Mat(p, "fleece", "Dresówka grafitowa", FabricTypes.Fleece, "#3C3F44", 280, folded: true);
        Mat(p, "rib", "Ściągacz", FabricTypes.Knit, "#35383C", 260);
        p.ThreadColor = "#2E3034";
        Sizes(p, "S", "M", "L", "XL");
        TrouserVars(p, "rise + inseam - 7", "thigh*0.19", "thigh*0.125");
        var front = Trouser(p, "front", "Przód", "fleece", back: false).Allowance("1").Sa("HO", "1", "ściągacz");
        var back = Trouser(p, "back", "Tył", "fleece", back: true).Allowance("1").Sa("HO", "1", "ściągacz");
        var wb = Rect(p, "waistband", "Pasek", "fleece", $"{Len(("front", "W0"), ("back", "W0"))}*2*0.88", "10", "waistband").Allowance("1");
        wb.Piece.Placement.Folded = true;
        BandNotches(wb, "C", "A", "back.W0.len*0.88", "waistband.B.x/2", "waistband.B.x - back.W0.len*0.88");
        wb.Place("waistband", top: 44);
        var cuff = Rect(p, "cuff", "Ściągacz nogawki", "rib", $"{Len(("front", "HO"), ("back", "HO"))}*0.8", "18").Cut(2).Allowance("1");
        var pocket = Piece(p, "pocket", "Worek kieszeni", "fleece")
            .Pt("A", "0", "0").Pt("B", "0", "17").Pt("C", "11", "22").Pt("D", "16", "10").Pt("c1", "16", "22", true)
            .Outline("A", "B", "C", "D").Q("C", "c1").Grain("7", "6", "18").Cut(4, pair: true).Place("flat").Allowance("1")
            .Sa("A", "1", "wejście").Note("Wejście 15 cm w szwie bocznym, 6 cm pod paskiem.");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Drawstring, wb.Id, "B.x/2 - 2", "2", "B.x/2 - 5", "16", size: 0.7, color: "#E6E6E6", finish: "fabric", name: "Sznurek").CutLength = "130";
        var s1 = SewMany(p, "Boki", [(front, "WS"), (front, "H"), (front, "KO")], [(back, "WS"), (back, "H"), (back, "KO")]);
        var s2 = SewMany(p, "Szew wewnętrzny", [(front, "HI"), (front, "KI")], [(back, "HI"), (back, "KI")]);
        var s3 = Sew(p, front, "CX", front, "CX", "Krok przodu");
        var s3b = Sew(p, back, "CX", back, "CX", "Krok tyłu");
        var s4 = SewMany(p, "Pasek", [(wb, "C")], [(front, "W0"), (back, "W0")], "-12%");
        Step(p, "Krojenie", """
            1. Dresówkę złóż wzdłuż prawą stroną do środka, nogawki ułóż wzdłuż kolumienek.
            2. Pasek tnij **w poprzek** (rozciągliwość wzdłuż paska), ściągacze nogawek z ribu.
            3. Zaznacz wejścia kieszeni w szwie bocznym.
            """, [front, back, wb, cuff, pocket])
            .Cutting("fleece", "Układ na dresówce")
            .Machine("overlock", 3, 4.5, "90/14 stretch", "standardowa", "Transport różnicowy 1,5");
        Step(p, "Nogawki z kieszeniami", """
            1. Przyłóż worek do boku przodu prawymi stronami, 6 cm pod górną krawędzią, i przyszyj na 1 cm. Drugi worek
               przyszyj tak samo do boku tyłu.
            2. Odwiń worki na zewnątrz, naddatki skieruj do worka i przestebnuj 2 mm od szwu.
            3. Złóż przód z tyłem prawymi stronami i zszyj bok jednym szwem: od góry do wejścia, dookoła worka i dalej
               do dołu nogawki. Końce wejścia wzmocnij ryglem.
            4. Zszyj szwy wewnętrzne nogawek od kroku do dołu.
            """, [front, back, pocket], [s1, s2])
            .Flat("Worek przyłożony do boku przodu", (front, "right"), (pocket, "wrong"))
            .Seams(p, "Boki – omijając wejście kieszeni", s1)
            .Seams(p, "Szew wewnętrzny", s2);
        Step(p, "Krok", """
            1. Wsuń nogawkę w nogawkę prawymi stronami do siebie.
            2. Zszyj krok jednym szwem od przodu do tyłu – szwy wewnętrzne muszą się spotkać.
            3. Owerlok w kroku przeszyj drugi raz ściegiem prostym 2 mm obok, dla wzmocnienia.
            """, [front, back], [s3, s3b])
            .Section(SectionTypes.LegInLeg, "Jedna nogawka wsunięta w drugą")
            .Seams(p, "Krok", s3, s3b);
        Step(p, "Pasek ze sznurkiem i ściągacze", """
            1. Na przodzie paska wykonaj dwie dziurki na sznurek (podklej flizeliną), zszyj pasek w obwód.
            2. Złóż pasek na pół wzdłuż, przypnij do góry spodni prawą stroną (szew paska na środku tyłu).
            3. Przyszyj, zostawiając 5 cm otworu; wciągnij gumę 3 cm, zszyj jej końce i zamknij otwór.
            4. Przeciągnij sznurek przez dziurki.
            5. Ściągacze nogawek zszyj w obwód, złóż na pół i przyszyj, **naciągając** do obwodu nogawki.
            """, [wb, cuff, front, back], [s4])
            .Seam(p, s4, "Pasek złożony na pół do góry spodni")
            .Section(SectionTypes.WaistBand, "Pasek z gumą – przekrój");
        Interfacing(p, FuseStrip(p, "holeFuse", "Flizelina pod dziurki", "8", "3"));
        Elastic(p, wb, "Guma 3 cm", 3, "0", "2.5", "waist - 5", "2.5");
        return p;
    }

    // ------------------------------------------------------------------ 13. pajama pants

    public static Project PajamaPants()
    {
        var p = New("Spodnie od piżamy", "Bielizna nocna", "men", 1,
            "Najprostsze spodnie: dwie części nogawek, tunel na gumę, bawełna w paski.",
            """
            # Spodnie od piżamy

            Projekt na pierwsze spodnie: **tylko dwa elementy** (przód i tył, każdy ×2), tunel na gumę i podwinięcie.

            ## Materiały
            - bawełna lub flanela, guma 2,5 cm (obwód talii minus 4 cm).
            """);
        Mat(p, "cotton", "Bawełna w paski", FabricTypes.Cotton, "#E8EEF5", 130, "stripes", "#2D4F8A", folded: true);
        p.ThreadColor = "#2D4F8A";
        Sizes(p, "S", "M", "L", "XL");
        TrouserVars(p, "rise + inseam - 3", "thigh*0.24", "thigh*0.225");
        var front = Trouser(p, "front", "Przód", "cotton", back: false, pullOn: true).Allowance("1").Sa("W0", "4", "tunel").Sa("HO", "4");
        var back = Trouser(p, "back", "Tył", "cotton", back: true, pullOn: true, crotchDrop: "1").Allowance("1").Sa("W0", "4", "tunel").Sa("HO", "4");
        front.Place("leg-front", top: 41);
        back.Place("leg-back", top: 41);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Label, back.Id, "4", "2", size: 3, color: "#FFFFFF", finish: "fabric", name: "Metka", text: "ZZZ");
        var s1 = SewMany(p, "Boki", [(front, "WS"), (front, "H"), (front, "KO")], [(back, "WS"), (back, "H"), (back, "KO")]);
        var s2 = SewMany(p, "Szew wewnętrzny", [(front, "HI"), (front, "KI")], [(back, "HI"), (back, "KI")]);
        var s3 = Sew(p, front, "CX", front, "CX", "Krok przodu");
        var s3b = Sew(p, back, "CX", back, "CX", "Krok tyłu");
        Step(p, "Krojenie w paski", """
            1. Złóż tkaninę wzdłuż tak, żeby **paski na obu warstwach leżały dokładnie na sobie** – przypnij co 10 cm.
            2. Przyłóż nogawki nitką prostą wzdłuż pasków. Paski przodu i tyłu powinny spotkać się w szwie bocznym
               na tej samej wysokości (zgraj dół nogawek z tym samym paskiem).
            3. **Wybierz teraz wykończenie szwów.** Z owerlokiem lub zygzakiem: obrzuć brzegi od razu i szyj zwykłym szwem.
               Bez owerloka: szew francuski (piżama będzie często prana) – wtedy brzegów nie obrzucaj.
            """, [front, back])
            .Cutting("cotton", "Układ nogawek – dół na tym samym pasku")
            .Machine("straight", 2.5, 0, "80/12 universal", "standardowa");
        Step(p, "Nogawki", """
            Paski dopasuj szpilkami na każdym pasku. Zszyj bok i szew wewnętrzny każdej nogawki wybranym sposobem:

            - **zwykły szew** (brzegi obrzucone): prawymi stronami do siebie, 1 cm od brzegu, naddatki zaprasuj na tył,
            - **szew francuski**: najpierw **lewymi** stronami do siebie 4 mm od brzegu, przytnij do 3 mm, wywróć
              prawymi stronami do siebie i przeszyj 6 mm od brzegu; zaprasuj na tył.
            """, [front, back], [s1, s2])
            .Seams(p, "Boki – paski dopasowane", s1)
            .Section(SectionTypes.FrenchSeam, "Szew francuski – czyste wnętrze");
        Step(p, "Krok", """
            1. Wywróć jedną nogawkę na prawą stronę i wsuń w drugą – prawe strony do siebie.
            2. Zszyj krok od przodu do tyłu, dopasowując szwy wewnętrzne.
            3. W kroku przeszyj drugi raz dla wzmocnienia.
            """, [front, back], [s3, s3b])
            .Section(SectionTypes.LegInLeg, "Jedna nogawka wsunięta w drugą")
            .Seams(p, "Krok", s3, s3b);
        Step(p, "Tunel i podwinięcie", """
            1. Podwiń górę 1 cm, potem 3 cm (tunel), zaprasuj.
               Rozłóż zagięcie i przyszyj metkę na prawej stronie tyłu, przy szwie środkowym, 2 cm poniżej górnego zagięcia. Złóż tunel z powrotem.
            2. Przestebnuj dolny brzeg tunelu, zostawiając 5 cm otworu na tyle.
            3. Wciągnij gumę 2,5 cm agrafką, nałóż końce na siebie 2 cm i zszyj zygzakiem, zamknij otwór.
            4. Podwiń nogawki 1 + 3 cm i przestebnuj.
            """, [front, back])
            .Section(SectionTypes.DoubleFoldHem, "Tunel z gumą")
            .Stitched("Stebnowanie tunelu", front, "right", StitchStyles.Topstitch, "W0");
        Elastic(p, front, "Guma 2,5 cm", 2.5, "0", "2", "WS.x", "2").CutLength = "waist - 4";
        return p;
    }

    // ------------------------------------------------------------------ 14. workshop apron

    public static Project Apron()
    {
        var p = New("Fartuch warsztatowy", "Akcesoria", "men", 1,
            "Fartuch z woskowanego płótna ze skórzanymi paskami, nitami i kieszeniami na narzędzia.",
            """
            # Fartuch warsztatowy

            Solidny fartuch do warsztatu, kuchni albo grilla. **Płótno canvas**, paski ze skóry, wzmocnienia nitami.

            ## Materiały
            - canvas 400 g/m²,
            - pasek skórzany 2,5 cm – 2,5 m (2 paski na szyję i 2 po 80 cm do wiązania), 12 nitów, 2 kółka/klamry.

            ## Parametry
            Szerokość i długość wynikają ze wzrostu i obwodu bioder – fartuch rośnie razem z właścicielem.
            """);
        Mat(p, "canvas", "Canvas woskowany", FabricTypes.Canvas, "#6E6248", 400);
        Sizes(p, "S", "M", "L", "XL");
        p.ThreadColor = "#E8DCC0";
        Vars(p,
            ("bibW", "26", "Szerokość napierśnika"),
            ("skirtW", "hip*0.6", "Szerokość dołu"),
            ("apronL", "height*0.5", "Długość"),
            ("bibH", "26", "Wysokość napierśnika"));
        var apron = Piece(p, "apron", "Fartuch", "canvas")
            .Pt("TL", "-bibW/2", "0").Pt("TR", "bibW/2", "0").Pt("SR", "skirtW/2", "bibH + 8").Pt("BR", "skirtW/2", "apronL")
            .Pt("BL", "-skirtW/2", "apronL").Pt("SL", "-skirtW/2", "bibH + 8")
            .Pt("r1", "bibW/2 + 1", "bibH*0.8", true).Pt("r2", "skirtW/2 - 6", "bibH + 6", true)
            .Pt("l1", "-skirtW/2 + 6", "bibH + 6", true).Pt("l2", "-bibW/2 - 1", "bibH*0.8", true)
            .Outline("TL", "TR", "SR", "BR", "BL", "SL").C("TR", "r1", "r2").C("SL", "l1", "l2")
            .Sa("TL", "3", "obłożenie").Sa("BR", "3", "dół").Allowance("2")
            .Grain("0", "8", "apronL - 10").Place("front", top: 8);
        var pocket = Rect(p, "pocket", "Kieszeń na narzędzia", "canvas", "skirtW - 10", "22").Allowance("1.5").Sa("A", "4.5");
        pocket.Place("pocket", top: 62, offset: -26)
            .Pt("Q1", "B.x/3", "0").Pt("Q2", "B.x/3", "C.y").Line("Q1", "Q2", "przeszycie przegródki")
            .Pt("Q3", "B.x*2/3", "0").Pt("Q4", "B.x*2/3", "C.y").Line("Q3", "Q4", "przeszycie przegródki");
        var chest = Rect(p, "chestPocket", "Kieszonka na piersi", "canvas", "13", "14").Allowance("1.5").Sa("A", "4.5");
        chest.Place("pocket", top: 18, offset: -6.5);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Ribbon, apron.Id, "-bibW/2 + 2", "0", "-bibW/2 + 2", "-30", size: 2.5, color: "#5A3A22", finish: "leather", name: "Pasek na szyję").CutLength = "45";
        ProjectEditor.AddAccessory(p, AccessoryTypes.Ribbon, apron.Id, "bibW/2 - 2", "0", "bibW/2 - 2", "-30", size: 2.5, color: "#5A3A22", finish: "leather", name: "Pasek na szyję 2").CutLength = "45";
        ProjectEditor.AddAccessory(p, AccessoryTypes.Ribbon, apron.Id, "SL.x + 1", "SL.y + 2", "SL.x - 80", "SL.y + 2", size: 2.5, color: "#5A3A22", finish: "leather", name: "Pasek do wiązania w talii").CutLength = "80";
        ProjectEditor.AddAccessory(p, AccessoryTypes.Ribbon, apron.Id, "SR.x - 1", "SR.y + 2", "SR.x + 80", "SR.y + 2", size: 2.5, color: "#5A3A22", finish: "leather", name: "Pasek do wiązania w talii 2").CutLength = "80";
        ProjectEditor.AddAccessory(p, AccessoryTypes.Rivet, apron.Id, "-bibW/2 + 2", "2", "bibW/2 - 2", "2", count: 2, size: 1, color: "#B87333", finish: "metal", name: "Nity pasków").Sets = 4; // two rivets at each end of the neck strap and of the ties
        ProjectEditor.AddAccessory(p, AccessoryTypes.Rivet, pocket.Id, "1", "1", "B.x - 1", "1", count: 4, size: 0.9, color: "#B87333", finish: "metal", name: "Nity kieszeni");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Patch, chest.Id, "6.5", "8", size: 5, color: "#2B2B2B", finish: "leather", name: "Naszywka", text: "SC");
        Step(p, "Krojenie i maszyna", """
            1. Canvas woskowany **nie lubi szpilek** – zostawiają trwałe dziurki. Używaj klipsów krawieckich.
            2. Tnij w pojedynczej warstwie nożem krążkowym, nitka prosta pionowo.
            3. Nie prasuj gorącym żelazkiem – wosk się topi. Zagięcia zaginaj kostką krawiecką lub młotkiem gumowym.
            """, [apron, pocket, chest])
            .Cutting("canvas", "Układ na canvasie")
            .Machine("straight", 3.5, 0, "110/18 jeans", "teflonowa lub rolkowa", "Nić 30 jasna; stopka nie klei się do wosku");
        Step(p, "Obrębienie fartucha", """
            1. Podwiń boki i łuki 1 cm, potem jeszcze raz 1 cm. Górę i dół podwiń dwa razy po 1,5 cm.
            2. Na łukach pod pachami nacinaj tylko pierwszą warstwę – druga ładnie się ułoży.
            3. Przestebnuj **podwójnym ściegiem** (2 mm i 8 mm od brzegu) jasną nicią.
            """, [apron])
            .Stitched("Obrębienie dookoła – podwójne stebnowanie", apron, "right", StitchStyles.Topstitch, "TL", "TR", "SR", "BR", "BL", "SL")
            .Section(SectionTypes.DoubleFoldHem, "Brzeg podwinięty dwukrotnie");
        Step(p, "Kieszenie", """
            1. Górę kieszeni podwiń 1,5 + 3 cm i przestebnuj. Pozostałe brzegi zagnij na 1,5 cm.
            2. Przypnij klipsami kieszeń na fartuchu (wg oznaczeń) i przyszyj 2 mm od brzegu, potem drugi raz 8 mm.
            3. Przeszyj pionowe przegródki wzdłuż linii na kieszeni – od dołu do góry, zakończ ryglem.
            4. Kieszonkę na piersi przyszyj tak samo, naszywkę przynituj lub przyszyj przed przyszyciem kieszonki.
            5. Górne rogi kieszeni wzmocnij nitami.
            """, [apron, pocket, chest])
            .Flat("Kieszenie na fartuchu", (apron, "right"), (pocket, "right"), (chest, "right"))
            .Stitched("Kieszeń – przyszycie i przegródki", pocket, "right", StitchStyles.Topstitch, "B", "C", "D")
            .Pose(pocket, lift: 4).Pose(chest, lift: 4);
        Step(p, "Paski skórzane", """
            1. Końce pasków na szyję przyłóż od lewej strony napierśnika, 2 cm od rogów.
            2. Przebij otwory dziurkaczem i zamocuj nity (2 na każdy pasek).
            3. Dwa paski do wiązania (po 80 cm) przynituj do boków fartucha tuż pod łukiem, 1 cm od brzegu.
               Zawiąż je z tyłu na kokardę. Końce pasków zetnij ukośnie, a krawędzie skóry możesz wygładzić woskiem.
            """, [apron]);
        return p;
    }
}

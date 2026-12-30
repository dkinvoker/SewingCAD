using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;
using static SewingCAD.Core.Editing.Blocks;
using static SampleGenerator.Kit;

namespace SampleGenerator;

/// <summary>Everyday clothes for women and children: wide trousers, leggings, a knit dress and a hooded sweatshirt.</summary>
public static partial class Samples
{
    // ------------------------------------------------------------------ 26. women's wide trousers

    public static Project WideTrousers()
    {
        var p = New("Spodnie szerokie damskie", "Spodnie", "women", 4,
            "Spodnie z wysokim stanem i szeroką, prostą nogawką: zaszewki, kieszenie skośne, pasek i kryty zamek z tyłu.",
            """
            # Spodnie szerokie

            Eleganckie spodnie z **lejącej gabardyny**. Stan sięga talii, od bioder nogawka opada prosto i szeroko aż do buta.
            Z przodu i z tyłu po jednej zaszewce, w bokach skośne kieszenie. Kryty zamek jest w szwie środkowym tyłu,
            więc przód zostaje gładki i nie trzeba szyć rozporka.

            ## Materiały
            - gabardyna, krepa albo wełna garniturowa 220–280 g/m². Tkanina ma opadać, a nie stać. Z lnu wyjdzie wersja letnia,
            - cienka bawełna na worki kieszeni, flizelina do paska,
            - kryty zamek 20 cm, płaski guzik 18 mm, 30 cm taśmy prostej z flizeliny do wejść kieszeni.

            ## Parametry
            - `pantLen` – długość od talii do dołu, bez paska. Przymierz w butach: dół ma kończyć się 1–2 cm nad podłogą.
            - `kneeHalf` i `hemHalf` – połowa szerokości przodu w kolanie i u dołu. Do prostych spodni
              zmień mnożniki 0.27 i 0.29 na 0.23 i 0.22.
            """);
        Mat(p, "gabardine", "Gabardyna bordowa", FabricTypes.Wool, "#7A2B3A", 240, folded: true);
        Mat(p, "pocketing", "Kieszeniówka", FabricTypes.Cotton, "#E8E2D4", 110);
        Mat(p, "fuse", "Flizelina", FabricTypes.Interfacing, "#FFFFFF", 40, width: 90, notes: "Klejowa, do paska");
        p.ThreadColor = "#7A2B3A";
        Sizes(p, "34", "36", "38", "40", "42", "44", "46", "48", "50", "52");
        Vars(p,
            ("pantLen", "inseam + rise - 5", "Długość od talii do dołu, bez paska"),
            ("kneeHalf", "thigh*0.27", "Połowa szerokości przodu w kolanie"),
            ("hemHalf", "thigh*0.29", "Połowa szerokości przodu u dołu"),
            ("zaszPrzodu", "1.5", "Szerokość zaszewki przodu"),
            ("zaszTyłu", "3", "Szerokość zaszewki tyłu"));
        // the waist is fitted with darts instead of the straight sides of the block
        PieceBuilder Leg(string id, string name, bool back)
        {
            var dart = back ? "zaszTyłu" : "zaszPrzodu";
            var leg = Trouser(p, id, name, "gabardine", back, crotchDrop: "0.4")
                .Pt("WS", back ? "waist/4 + 2.5 + zaszTyłu" : "waist/4 + 0.5 + zaszPrzodu", "0")
                .Pt("hs", back ? "hip/4 + 2.5" : "hip/4 + 1", "9", true);
            string OnWaist(string point) => back ? $"W0.y + (WS.y - W0.y)*({point}.x - W0.x)/(WS.x - W0.x)" : "0";
            leg.Pt("D1", back ? "W0.x + (WS.x - W0.x)*0.45 - zaszTyłu/2" : "WS.x*0.45 - zaszPrzodu/2", OnWaist("D1"))
                .Pt("D3", $"D1.x + {dart}", OnWaist("D3"))
                .Pt("D2", back ? "(D1.x + D3.x)/2 - 13*(WS.y - W0.y)/(WS.x - W0.x)" : "(D1.x + D3.x)/2", back ? "(D1.y + D3.y)/2 + 13" : "9")
                .Line("D1", "D2", "zaszewka").Line("D2", "D3", "zaszewka");
            leg.Place(back ? "leg-back" : "leg-front", top: 41);
            return leg.Allowance("1.5").Sa("W0", "1").Sa("HO", "4").Sa("CX", "1").Sa("C0", back ? "1.5" : "1");
        }
        var front = Leg("front", "Przód nogawki", false);
        var back = Leg("back", "Tył nogawki", true);
        // the zip ends 2 cm above the end of the straight part of the centre back
        back.Pt("Z", "W0.x + (C0.x - W0.x)*20/(C0.y - W0.y)", "W0.y + 20").Notch("Z");

        var s1 = SewMany(p, "Boki", [(front, "WS"), (front, "H"), (front, "KO")], [(back, "WS"), (back, "H"), (back, "KO")]);
        var s2 = SewMany(p, "Szew wewnętrzny", [(front, "HI"), (front, "KI")], [(back, "HI"), (back, "KI")]);
        var s3 = Sew(p, front, "CX", front, "CX", "Krok przodu");
        var s3b = Sew(p, back, "CX", back, "CX", "Krok tyłu");
        var slant = ProjectEditor.AddSlantPocket(p, front.Id, "WS", new SlantPocketSpec("3.5", "17", "15", "28") { BagMaterial = "pocketing", Step = false });
        var facing = new PieceBuilder(p, slant.Facing);
        var upper = new PieceBuilder(p, slant.UpperBag);
        var under = new PieceBuilder(p, slant.UnderBag);
        var sOpening = p.Seams[^2];
        var sBag = p.Seams[^1];
        var waist = new[] { (front.Id, front.EdgeFrom("W0")), (facing.Id, WaistEdge(p, facing.Piece)), (back.Id, back.EdgeFrom("W0")) };
        var wb = new PieceBuilder(p, ProjectEditor.AddWaistband(p, waist, new WaistbandSpec("4", "3") { Opening = WaistbandOpening.Back, Step = false }));
        var s4 = p.Seams[^1];
        p.Accessories[^1].Name = "Guzik paska";
        p.Accessories[^1].Color = "#5B1F2B";
        var bandFuse = Rect(p, "bandFuse", "Flizelina paska", "fuse", $"{wb.Id}.B.x", "4").Allowance("0")
            .Note("Na zewnętrzną połowę paska. Jeśli brakuje szerokości, złóż ją z dwóch odcinków stykiem.");
        bandFuse.Piece.Grainline = ["G1", "G2"];
        bandFuse.Pt("G1", "B.x*0.4", "C.y/2", true).Pt("G2", "B.x*0.6", "C.y/2", true);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, back.Id, "W0.x", "W0.y", "Z.x", "Z.y", size: 0.5, color: "#7A2B3A", finish: "plastic", name: "Kryty zamek");

        Step(p, "Krojenie i oznaczenia", """
            1. Gabardynę zdekatyzuj parą: prowadź żelazko tuż nad tkaniną i zostaw ją płasko do wyschnięcia.
            2. Złóż tkaninę wzdłuż, prawą stroną do środka. Wszystkie nogawki ułóż **górą w tę samą stronę** – gabardyna inaczej
               odbija światło pod włos.
            3. Linię nitki prostej odmierz od brzegu na obu końcach. Przy tak szerokiej nogawce nawet 1 cm różnicy skręca ją wokół nogi.
            4. Worki wytnij z kieszeniówki, a obłożenia kieszeni z gabardyny.
            5. Natnij znaki na 4 mm: biodro, kolano, końce wejścia kieszeni, koniec zamka. Czubki zaszewek zaznacz fastrygą.
            6. Obrzuć pojedynczo boki, szwy wewnętrzne, krok i dół nogawek. Talia i skośne wejście zostają surowe.
            """, [front, back, wb, facing, upper, under, bandFuse])
            .Cutting("gabardine", "Układ na tkaninie złożonej wzdłuż")
            .Cutting("pocketing", "Worki kieszeni")
            .Machine("straight", 2.5, 0, "80/12 universal", "standardowa", "Do zamka: stopka do zamków krytych");
        Step(p, "Zaszewki", """
            1. Złóż zaszewkę prawymi stronami do siebie, tak żeby obie linie leżały na sobie. Szpilki wbij w poprzek.
            2. Szyj od talii do czubka. Ostatni centymetr poprowadź **dokładnie po złożeniu**, nie cofaj ściegu, zawiąż nitki.
            3. Zaszewki przodu zaprasuj w stronę środka przodu, a tyłu w stronę środka tyłu. Czubek rozprasuj na poduszce krawieckiej.
            """, [front, back])
            .Flat("Przód i tył z zaszewkami (lewa strona)", (front, "wrong"), (back, "wrong"))
            .Pose(back, rotY: 180);
        Step(p, "Kieszenie skośne", """
            Róg przodu jest już odcięty w wykroju. W gotowych spodniach uzupełnia go obłożenie widoczne w wejściu kieszeni.

            1. Skośny brzeg przodu biegnie po ukosie i łatwo się rozciąga: od lewej strony naprasuj na nim taśmę z flizeliny.
            2. Worek przedni przyłóż do skośnego brzegu przodu prawymi stronami do siebie i zszyj na 1 cm.
            3. Naddatki przytnij do 5 mm, zaprasuj na worek i przeszyj worek 2 mm od szwu. Dzięki temu nie wyjdzie na wierzch.
            4. Wywiń worek na lewą stronę, zaprasuj i przestebnuj wejście 6 mm od brzegu.
            5. Obłożenie połóż na worku tylnym, lewą stroną do niego, równo z talią i bokiem. Naszyj dwa wewnętrzne brzegi zygzakiem.
            6. Podłóż worek tylny pod przód i dopasuj nacięcia: obłożenie ma uzupełnić róg. Zszyj dół obu worków na 1 cm i obrzuć.
            7. Przyfastryguj kieszeń do talii i boku, 5 mm od brzegu. Od teraz przód szyje się jak jedną część.
            """, [front, facing, upper, under], [sOpening, sBag])
            .Seam(p, sOpening, "Worek przedni do wejścia kieszeni")
            .Section(SectionTypes.Facing, "Wejście kieszeni: naddatki przeszyte do worka")
            .Flat("Obłożenie i worek tylny", (facing, "right"), (under, "right"))
            .Pose(upper, lift: 5).Pose(under, lift: -4);
        Step(p, "Boki i szwy wewnętrzne", """
            1. Połóż przód na tyle prawymi stronami do siebie. Zepnij talię, nacięcie biodra, nacięcie kolana i dół, dopiero potem resztę.
            2. Zszyj bok na 1,5 cm. Szew chwyta też obłożenie i worek kieszeni, a wejście zostaje wolne.
            3. Zszyj szew wewnętrzny każdej nogawki, od kroku do dołu. Tył ma tu głębszy łuk: ułóż go od spodu i dopasuj do przodu.
            4. Rozprasuj szwy na rękawnicy albo na zwiniętym ręczniku.
            """, [front, back, facing], [s1, s2])
            .Seams(p, "Boki – przód na tyle", s1)
            .Seams(p, "Szew wewnętrzny", s2)
            .Section(SectionTypes.PlainSeamOpen, "Szew rozprasowany, brzegi obrzucone");
        Step(p, "Kryty zamek z tyłu i krok", """
            Zamek kryty wszywa się w brzegi **jeszcze niezszyte**, dlatego robimy go przed szwem kroku.

            1. Letnim żelazkiem rozprasuj ząbki zamka, żeby się odchyliły.
            2. Otwarty zamek połóż prawą stroną na prawej stronie tyłu: ząbki na linii szwu (1,5 cm od brzegu), górny koniec 1 cm pod
               surowym brzegiem talii. Szyj stopką do zamków krytych do nacięcia. Drugą taśmę przyszyj tak samo do drugiego tyłu.
            3. Zamknij zamek i sprawdź, czy talia i kieszenie są na jednej wysokości.
            4. Wywróć jedną nogawkę na prawą stronę i wsuń ją w drugą. Zepnij szwy wewnętrzne w kroku.
            5. Szyj od końca zamka przez krok aż do talii z przodu. Pierwsze 2 cm przy zamku zrób zwykłą stopką do zamków.
            6. Łuk kroku przeszyj drugi raz 2 mm obok i przytnij w nim naddatki do 7 mm. Prosty odcinek z tyłu rozprasuj.
            """, [front, back], [s3, s3b])
            .Flat("Tył – nacięcie na końcu zamka", (back, "right"))
            .Section(SectionTypes.InvisibleZip, "Kryty zamek w szwie środkowym tyłu")
            .Section(SectionTypes.LegInLeg, "Jedna nogawka wsunięta w drugą")
            .Seams(p, "Krok", s3, s3b)
            .Pose(back, rotY: 180);
        Step(p, "Pasek", """
            1. Naprasuj flizelinę na zewnętrzną połowę paska. Zaprasuj linię złamania i rozłóż pasek.
            2. Przypnij pasek do talii prawymi stronami do siebie. Nacięcia trafiają kolejno na: tył (za zakładką), bok, środek przodu,
               drugi bok. Zakładka 3 cm wystaje poza zamek.
            3. Zszyj na 1 cm, naddatki zaprasuj w górę.
            4. Złóż pasek na linii złamania **prawymi stronami do środka** i zszyj krótkie końce. Przytnij rogi, wywróć pasek.
            5. Wolny brzeg podwiń na 1 cm, zakryj nim szew i przyszyj ręcznie ściegiem krytym albo od prawej strony „w szew”.
            6. Na wierzchnim końcu zrób poziomą dziurkę, na zakładce przyszyj guzik.
            """, [wb, bandFuse, front, back, facing], [s4])
            .Seam(p, s4, "Pasek do talii – nacięcia na szwach")
            .Section(SectionTypes.WaistBand, "Pasek złożony zakrywa szew")
            .Machine("buttonhole", 0.4, 4, "80/12", "do dziurek", "Długość dziurki = średnica guzika + 3 mm")
            .Pose(wb, lift: 4);
        Step(p, "Dół nogawek", """
            1. Powieś spodnie na dobę za pasek. Ukośne części nogawek wydłużą się i dopiero wtedy da się wyrównać dół.
            2. Załóż spodnie z butami, do których będą noszone, i zaznacz długość.
            3. Zaprasuj podwinięcie 4 cm na lewą stronę. Przyszyj ręcznie **ściegiem krytym**, chwytając po jednej nitce wierzchu,
               albo maszyną ze stopką do ściegu krytego.
            4. Zaprasuj kanty: złóż nogawkę szwami do siebie i prasuj przez zaparzaczkę od dołu do czubka zaszewki.
            """, [front, back])
            .Section(SectionTypes.BlindHem, "Dół podłożony ściegiem krytym")
            .Machine("blind-hem", 2.5, 2, "80/12", "do ściegu krytego", "Ustaw prowadnik na zagięciu");
        return p;
    }

    /// <summary>The edge of a pocket facing that belongs to the waist: the upper one of the edges outside the piece it backs.</summary>
    private static int WaistEdge(Project p, Piece facing)
    {
        var ev = SewingCAD.Core.Evaluation.ProjectEvaluator.Evaluate(p).Piece(facing.Id)!;
        var top = ev.Points["V"];
        return ev.Edges.FindIndex(e => (e.Source.From == "V" || e.Source.To == "V") && Math.Abs(e.Points[0].Y - e.Points[^1].Y) < Math.Abs(e.Points[0].X - e.Points[^1].X) && top.Y < 5);
    }

    // ------------------------------------------------------------------ 27. leggings

    public static Project Leggings()
    {
        var p = New("Legginsy", "Spodnie", "women", 2,
            "Dopasowane legginsy z wysokim, szerokim pasem. Tylko trzy elementy.",
            """
            # Legginsy

            Codzienne legginsy z **dzianiny z elastanem**: przód, tył i szeroki pasek z gumą, bez sznurka. Wykrój jest
            węższy niż ciało, bo dzianina ma się na nim rozciągnąć.

            ## Materiały
            - bawełna z elastanem albo dzianina sportowa 220–280 g/m², rozciągliwa **w obu kierunkach**: 10 cm musi się rozciągnąć
              przynajmniej do 15 cm i wrócić,
            - guma 3 cm, długość: obwód talii minus 8 cm. **Jest potrzebna**: pas przechodzi przez biodra, a w talii trzyma go guma,
            - igła stretch 75, nici poliestrowe.

            > **Test przysiadu.** Naciągnij próbkę o połowę i przyłóż do dłoni. Jeśli widać skórę, dzianina jest za cienka.

            ## Parametry
            - `rozciąg` – jaką część obwodu ciała ma wykrój. Domyślne 0.9 pasuje do większości dzianin. Do bardzo elastycznej lycry
              wpisz 0.85, do bawełny z małą ilością elastanu 0.95.
            - `dłNogawki` – od kroku do dołu. Dla wersji 7/8 odejmij 8 cm.
            """);
        Mat(p, "jersey", "Dzianina z elastanem, granat", FabricTypes.Jersey, "#2B3350", 250, folded: true, notes: "Rozciągliwość min. 50% w obu kierunkach");
        p.ThreadColor = "#2B3350";
        Sizes(p, "34", "36", "38", "40", "42", "44", "46", "48", "50", "52");
        Vars(p,
            ("rozciąg", "0.9", "Część obwodu ciała, jaką ma wykrój"),
            ("krokY", "rise - 5", "Krok: górny brzeg nogawki leży 5 cm pod talią, resztę zakrywa pas"),
            ("dłNogawki", "inseam - 7", "Długość wewnętrzna od kroku do kostki"),
            ("góraQ", "max(waist*0.7 + hip*0.3; hip*0.845)*rozciąg/4", "Ćwiartka górnego brzegu nogawek"),
            ("dłPasa", "max(waist*0.92; hip*0.76)", "Długość pasa: po naciągnięciu przechodzi przez biodra, w talii trzyma go guma"));
        PieceBuilder Leg(string id, string name, bool back)
        {
            var (more, w0) = back ? ("+", "2.4") : ("-", "0.6");
            return Piece(p, id, name, "jersey")
                .Pt("W0", w0, back ? "-2" : "0").Pt("WS", $"W0.x + góraQ {more} 0.5", "0")
                .Pt("H", back ? "hip*rozciąg/4 + 2" : "hip*rozciąg/4 - 0.7", "krokY - 6")
                .Pt("CX", back ? "-hip*0.065" : "-hip*0.03", back ? "krokY + 0.8" : "krokY")
                .Pt("CR", "(H.x + CX.x)/2", "krokY", true)
                .Pt("KO", $"CR.x + thigh*0.145 {more} 0.4", "krokY + dłNogawki*0.47")
                .Pt("KI", $"CR.x - thigh*0.145 {(back ? "-" : "+")} 0.4", "KO.y")
                .Pt("HO", $"CR.x + wrist*0.36 {more} 0.2", "krokY + dłNogawki")
                .Pt("HI", $"CR.x - wrist*0.36 {(back ? "-" : "+")} 0.2", "HO.y")
                .Pt("C0", back ? "0.6" : "0.2", "krokY - 6.5")
                .Pt("hs", $"H.x - (KO.x - H.x)*0.12", "8", true)
                .Pt("h1", "H.x + (KO.x - H.x)*0.2", "H.y + (KO.y - H.y)*0.35", true).Pt("h2", "KO.x - (HO.x - KO.x)*0.35", "KO.y - (KO.y - H.y)*0.3", true)
                .Pt("k1", "KO.x + (HO.x - KO.x)*0.12", "KO.y + (HO.y - KO.y)*0.35", true).Pt("k2", "HO.x - (HO.x - KO.x)*0.15", "HO.y - (HO.y - KO.y)*0.3", true)
                .Pt("m1", "HI.x + (KI.x - HI.x)*0.15", "HO.y - (HO.y - KO.y)*0.3", true).Pt("m2", "KI.x - (KI.x - HI.x)*0.12", "KO.y + (HO.y - KO.y)*0.35", true)
                .Pt("ki", "KI.x + (KI.x - HI.x)*0.35", "KI.y - (HI.y - KI.y)*0.35", true)
                .Pt("kc", $"CX.x + (KI.y - CX.y)*0.2*tan({(back ? "14" : "4")})", "CX.y + (KI.y - CX.y)*0.2", true)
                .Pt("cc", back ? "-0.6" : "0", "CX.y", true)
                .Outline("W0", "WS", "H", "KO", "HO", "HI", "KI", "CX", "C0")
                .Q("WS", "hs").C("H", "h1", "h2").C("KO", "k1", "k2").C("HI", "m1", "m2").C("KI", "ki", "kc").Q("CX", "cc")
                .Label("W0", "góra").Label("WS", "bok").Label("H", "bok").Label("KO", "bok").Label("HO", "dół")
                .Label("HI", "szew wewnętrzny").Label("KI", "szew wewnętrzny").Label("CX", back ? "krok tyłu" : "krok przodu").Label("C0", back ? "środek tyłu" : "środek przodu")
                .Notch("H", "KO", "KI").Grain("CR.x", "krokY + 5", "HO.y - 8")
                .Allowance("0.7").Sa("HO", "2", "dół").Cut(2, pair: true).Place(back ? "leg-back" : "leg-front", top: 46);
        }
        var front = Leg("front", "Przód", false);
        var back = Leg("back", "Tył", true);
        var band = Rect(p, "waistband", "Pas", "jersey", "dłPasa", "17", "waistband").Allowance("0.7")
            .Note("Najbardziej rozciągliwy kierunek dzianiny biegnie wzdłuż pasa. Po złożeniu ma 8,5 cm.");
        band.Piece.Placement.Folded = true;
        band.Place("waistband", top: 38.5);
        band.Pt("F1", "0", "C.y/2", true).Pt("F2", "B.x", "C.y/2", true).Line("F1", "F2", "linia złamania")
            .Pt("N1", "B.x/4", "C.y", true).Pt("N2", "B.x/2", "C.y", true).Pt("N3", "B.x*0.75", "C.y", true).Notch("N1", "N2", "N3");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Label, back.Id, "W0.x + 1", "1.5", size: 2.5, color: "#C9CEDC", finish: "fabric", name: "Metka", text: "SC");
        Elastic(p, band, "Guma 3 cm do pasa", 3, "0", "4.25", "waist - 8", "4.25");
        var s1 = SewMany(p, "Boki", [(front, "WS"), (front, "H"), (front, "KO")], [(back, "WS"), (back, "H"), (back, "KO")]);
        var s2 = SewMany(p, "Szew wewnętrzny", [(front, "HI"), (front, "KI")], [(back, "HI"), (back, "KI")]);
        var s3 = Sew(p, front, "CX", front, "CX", "Krok przodu");
        var s3b = Sew(p, back, "CX", back, "CX", "Krok tyłu");
        var ring = Sew(p, band, "B", band, "D", "Pas w obwód");
        var s4 = SewMany(p, "Pas do nogawek", [(band, "C")], [(front, "W0"), (back, "W0")], $"dłPasa - {Len(("front", "W0"), ("back", "W0"))}*2");
        Step(p, "Dzianina i krojenie", """
            1. Wypierz dzianinę tak, jak będziesz prać legginsy, i zostaw ją rozłożoną na kilka godzin – po rozwinięciu z belki się kurczy.
            2. Znajdź **najbardziej rozciągliwy kierunek** – zwykle od brzegu do brzegu. Ma otaczać nogę i talię, więc nitka prosta
               nogawek biegnie wzdłuż brzegu, a pas leży w poprzek.
            3. Złóż dzianinę wzdłuż prawą stroną do środka. Nie pozwól jej zwisać ze stołu, bo się naciągnie.
            4. Użyj ciężarków i noża krążkowego albo cienkich szpilek wbitych w naddatki. Tył ma szerszy krok i wyższą górę – podpisz części.
            5. Nacięcia rób tylko na 3 mm, naddatek ma 0,7 cm.
            """, [front, back, band])
            .Cutting("jersey", "Układ na dzianinie złożonej wzdłuż");
        Step(p, "Ustawienie maszyny", """
            Szew musi rozciągać się razem z dzianiną, inaczej pęknie przy pierwszym przysiadzie. Najlepszy jest **owerlok czteronitkowy**.
            Na zwykłej maszynie wybierz ścieg elastyczny („błyskawicę”) albo bardzo wąski zygzak.

            > Zszyj próbkę i naciągnij ją do oporu. Jeśli nitka pęka, poluzuj napięcie albo zwiększ szerokość zygzaka.
            """, [front])
            .Machine("overlock", 2.5, 5, "75/11 stretch", "standardowa", "Transport różnicowy 1,3 – brzegi nie falują")
            .Machine("zigzag", 2.5, 1, "75/11 stretch", "standardowa", "Zamiast owerloka: szerokość 0,5–1 mm");
        Step(p, "Nogawki", """
            1. Połóż przód na tyle prawymi stronami do siebie. Zepnij górę, nacięcie biodra, nacięcie kolana i dół.
            2. Zszyj bok od góry do dołu. **Nie ciągnij dzianiny** – prowadź ją tylko płasko przed stopką.
            3. Zszyj szew wewnętrzny, dopasowując nacięcia kolan. Między kolanem a krokiem tył naciągnij odrobinę.
            4. Zaprasuj naddatki na tył, letnim żelazkiem z parą.
            """, [front, back], [s1, s2])
            .Seams(p, "Boki – przód na tyle", s1)
            .Seams(p, "Szew wewnętrzny", s2)
            .Section(SectionTypes.OverlockedSeam, "Naddatki obrzucone razem i zaprasowane na tył");
        Step(p, "Krok", """
            1. Jedną nogawkę wywróć na prawą stronę i wsuń w drugą, prawe strony do siebie.
            2. Zepnij szwy wewnętrzne w kroku. Naddatki ułóż w przeciwne strony, wtedy zgrubienie jest najmniejsze.
            3. Zszyj jednym ciągiem od środka przodu przez krok do środka tyłu.
            4. Na łuku, 10 cm w obie strony od szwów wewnętrznych, przeszyj drugi raz ściegiem elastycznym. To miejsce pracuje najmocniej.
            """, [front, back], [s3, s3b])
            .Section(SectionTypes.LegInLeg, "Jedna nogawka wsunięta w drugą")
            .Seams(p, "Krok", s3, s3b);
        Step(p, "Wysoki pas", """
            1. Zszyj krótkie końce pasa prawymi stronami do siebie. Szew trafi na środek tyłu.
            2. Gumę zszyj w obwód na zakładkę 1,5 cm i przyszyj zygzakiem po lewej stronie pasa, tuż nad linią złamania,
               równo ją naciągając.
            3. Złóż pas wzdłuż lewymi stronami do środka. Guma jest teraz w górnym brzegu.
            4. Nałóż pas na prawą stronę legginsów, surowe brzegi razem, **złożeniem w dół**. Nacięcia dzielą pas na ćwiartki:
               szew na środek tyłu, środkowe nacięcie na środek przodu, pozostałe dwa w okolice szwów bocznych.
            5. Zszyj owerlokiem od strony pasa, lekko go naciągając między szpilkami. Odwiń pas do góry.
            6. Metkę przyszyj z tyłu tuż pod pasem, przy szwie środkowym, drobnym zygzakiem.
            """, [band, front, back], [ring, s4])
            .Seam(p, s4, "Pas złożony na pół, do górnego brzegu nogawek")
            .Section(SectionTypes.WaistBand, "Złożony pas – przekrój");
        Step(p, "Dół nogawek", """
            1. Przymierz legginsy. Dół ma kończyć się przy kostce i nie marszczyć się nad stopą.
            2. Podwiń 2 cm na lewą stronę i zaprasuj. Wąską nogawkę nałóż na wolne ramię maszyny.
            3. Przeszyj od prawej strony podwójną igłą albo zygzakiem 1,5 cm od brzegu. Zacznij przy szwie wewnętrznym.
            """, [front, back])
            .Section(SectionTypes.SingleFoldHem, "Podwinięcie podwójną igłą")
            .Machine("twin-needle", 3, 0, "podwójna stretch 4,0/75", "standardowa", "Napięcie górnej nici zmniejszone");
        return p;
    }

    // ------------------------------------------------------------------ 28. knit dress

    public static Project KnitDress()
    {
        var p = New("Sukienka z dzianiny z długim rękawem", "Sukienki", "women", 3,
            "Miękka sukienka odcinana w talii, z dopasowaną górą, długim rękawem i rozkloszowaną spódnicą. Bez zamka.",
            """
            # Sukienka z dzianiny

            Dopasowana góra, długi rękaw i spódnica, która rozchodzi się od talii w miękkie fale. Zakłada się ją przez głowę: dzianina
            się rozciąga, więc **nie ma ani zamka, ani zaszewek**.

            ## Materiały
            - jersey wiskozowy, bawełniany z elastanem albo punto 200–260 g/m², rozciągliwość w poprzek co najmniej 35%,
            - przezroczysta guma 6 mm do talii i ramion, długość: obwód talii i 30 cm,
            - igła stretch 75, podwójna igła stretch.

            ## Parametry
            - `skirtLen` – długość spódnicy od talii.
            - `kątKlosza` – kąt połowy przodu spódnicy w stopniach. Wzór sam dobiera go tak, żeby w każdym rozmiarze biodra miały
              podobny luz. Możesz wpisać liczbę: 20 to łagodna litera A, 28 miękki klosz, 45 pełne półkole. Talia zawsze pasuje do góry.
            - `luz` – luz na ćwiartkę obwodu. Do grubszego punto wpisz `0.5`.
            """);
        Mat(p, "jersey", "Jersey morski", FabricTypes.Jersey, "#1F6670", 220, folded: true, notes: "Rozciągliwość w poprzek min. 35%");
        p.ThreadColor = "#1F6670";
        Sizes(p, "34", "36", "38", "40", "42", "44", "46", "48", "50", "52");
        Vars(p,
            ("ease", "0", "Luz na ćwiartkę obwodu w biuście"),
            ("q", "chest/4 + ease", "Ćwiartka obwodu w biuście"),
            ("wcięcie", "q - waist/4 - 0.5", "O ile góra zwęża się do talii"),
            ("length", "backLength", "Długość góry od podstawy szyi do talii"),
            ("neckW", "neck/6 + 3", "Połowa szerokości dekoltu"),
            ("szewRamienia", "backWidth*0.56 - neckW + 1.4", "Szew ramienia: rośnie razem z szerokością pleców"),
            ("armDepth", "chest/12 + 13.4", "Głębokość pachy"),
            ("sw", "upperArm*0.85 + 6.5", "Szerokość rękawa"),
            ("capX", Blocks.CapTop("sw", "front.SH.len", "back.SH.len"), "Szczyt główki od tylnej pachy"),
            ("capH", Blocks.CapHeight("back.SH.len"), "Wysokość główki dopasowana do podkroju"),
            ("sleeveLen", "armLength + 1", "Długość rękawa"),
            ("hemW", "wrist + 3", "Szerokość dołu rękawa"),
            ("skirtLen", "height*0.36", "Długość spódnicy od talii"),
            ("kątKlosza", "(hip - waist + 15)/(rise*3.2)*180/pi", "Kąt połowy przodu spódnicy (stopnie)"),
            ("łukKlosza", "4/3*tan(kątKlosza/4)", "Długość uchwytów łuku jako część promienia"),
            ("promPrzodu", "front.HS.len*180/(pi*kątKlosza)", "Promień talii z przodu: łuk tak długi jak dół góry"),
            ("promTyłu", "back.HS.len*180/(pi*kątKlosza)", "Promień talii z tyłu"));
        var front = Bodice(p, "front", "Góra – przód", "jersey", new BodiceOptions { NeckDepth = "neckW + 3.5", ShoulderLen = "szewRamienia", HemFlare = "-wcięcie", Tail = "1" }).Allowance("1").Sa("CN", "0.7").Sa("HS", "1", "talia");
        var back = Bodice(p, "back", "Góra – tył", "jersey", new BodiceOptions { NeckDepth = "3", ShoulderLen = "szewRamienia", HemFlare = "-wcięcie", Back = true }).Allowance("1").Sa("CN", "0.7").Sa("HS", "1", "talia");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "jersey").Allowance("1").Sa("WR", "2");
        ArmholeNotches(p, front, back, sleeve);
        // a ring sector whose waist arc is exactly as long as the hem of the bodice; the centre of the circle is (0, 0)
        PieceBuilder Skirt(string id, string name, string r, bool isBack) =>
            Piece(p, id, name, "jersey")
                .Pt("W0", "0", $"{r}").Pt("WS", $"{r}*sin(kątKlosza)", $"{r}*cos(kątKlosza)")
                .Pt("HM", $"({r} + skirtLen)*sin(kątKlosza)", $"({r} + skirtLen)*cos(kątKlosza)").Pt("C0", "0", $"({r} + skirtLen)")
                .Pt("w1", $"{r}*łukKlosza", $"{r}", true).Pt("w2", $"WS.x - {r}*łukKlosza*cos(kątKlosza)", $"WS.y + {r}*łukKlosza*sin(kątKlosza)", true)
                .Pt("h1", $"HM.x - ({r} + skirtLen)*łukKlosza*cos(kątKlosza)", $"HM.y + ({r} + skirtLen)*łukKlosza*sin(kątKlosza)", true).Pt("h2", $"({r} + skirtLen)*łukKlosza", $"({r} + skirtLen)", true)
                .Outline("W0", "WS", "HM", "C0").C("W0", "w1", "w2").C("HM", "h1", "h2").Fold("C0")
                .Label("W0", "talia").Label("WS", "bok").Label("HM", "dół").Allowance("1").Sa("HM", "2", "dół")
                .Pt("B", "WS.x + 20*sin(kątKlosza)", "WS.y + 20*cos(kątKlosza)").Notch("B")
                .Grain($"({r} + skirtLen)*0.15", $"{r} + 8", $"({r} + skirtLen) - 8").Place(isBack ? "back" : "front", top: 42);
        var skirtFront = Skirt("skirtFront", "Spódnica – przód", "promPrzodu", false);
        var skirtBack = Skirt("skirtBack", "Spódnica – tył", "promTyłu", true);
        var band = Rect(p, "band", "Plisa dekoltu", "jersey", $"{Len(("front", "CN"), ("back", "CN"))}*2*0.88", "4", "collar").Allowance("0.7")
            .Note("Rozciągliwy kierunek dzianiny biegnie wzdłuż plisy. Po złożeniu ma 2 cm.");
        band.Piece.Placement.Folded = true;
        BandNotches(band, "A", "D", "back.CN.len*0.88", "band.B.x/2", "band.B.x - back.CN.len*0.88");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Label, back.Id, "1", "CN.y + 1.5", size: 2.5, color: "#E8F1F1", finish: "fabric", name: "Metka", text: "SC");

        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var ring = Sew(p, band, "B", band, "D", "Plisa w obwód");
        var s2 = SewMany(p, "Plisa do dekoltu", [(band, "A")], [(front, "CN"), (back, "CN")], "-12%");
        var s3 = Sew(p, sleeve, "CT", front, "SH", "Rękawy – przód");
        var s3b = Sew(p, sleeve, "L", back, "SH", "Rękawy – tył");
        var s4 = Sew(p, front, "AP", back, "AP", "Boki góry");
        var s5 = Sew(p, sleeve, "R", sleeve, "WL", "Szew rękawa");
        var s6 = Sew(p, skirtFront, "WS", skirtBack, "WS", "Boki spódnicy");
        var s7 = Sew(p, skirtFront, "W0", front, "HS", "Talia – przód");
        var s7b = Sew(p, skirtBack, "W0", back, "HS", "Talia – tył");
        Step(p, "Krojenie", """
            1. Wypierz jersey i wysusz na płasko. Wiskoza potrafi skurczyć się o 5–8%.
            2. Złóż dzianinę wzdłuż prawą stroną do środka. Cztery części korpusu przyłóż linią złożenia **dokładnie do zagięcia**,
               rękawy wytnij w parze.
            3. Rozciągliwy kierunek otacza ciało: biegnie w poprzek góry i spódnicy, a w plisie dekoltu wzdłuż paska.
            4. Zaznacz nacięcia na podkrojach pach i główce (jedno to przód, dwa to tył), biodro na bokach spódnicy oraz środek przodu
               i tyłu na talii.
            """, [front, back, sleeve, skirtFront, skirtBack, band])
            .Cutting("jersey", "Układ na dzianinie złożonej wzdłuż");
        Step(p, "Ustawienie maszyny", """
            Szwy główne wykonaj owerlokiem albo wąskim zygzakiem, podwinięcia podwójną igłą. Miękki jersey faluje przy byle okazji:
            zmniejsz docisk stopki, a na próbce sprawdź, czy szew leży płasko.
            """, [front])
            .Machine("overlock", 2.5, 4.5, "75/11 stretch", "standardowa", "Transport różnicowy 1,3–1,5")
            .Machine("zigzag", 2.5, 1, "75/11 stretch", "standardowa", "Zamiast owerloka; brzegi obrzuć szerszym zygzakiem")
            .Machine("twin-needle", 3, 0, "podwójna stretch 4,0/75", "standardowa", "Podwinięcia rękawów i dołu");
        Step(p, "Ramiona i dekolt", """
            1. Zszyj ramiona prawymi stronami do siebie. Razem ze szwem przyszyj odcinek przezroczystej gumy, bez naciągania.
               Ciężka spódnica nie rozciągnie wtedy ramion.
            2. Plisę zszyj w obwód i złóż wzdłuż lewymi stronami do środka.
            3. Szew plisy przypnij na środku tyłu, nacięcia do szwów ramion i środka przodu.
            4. Zszyj na 0,7 cm, naciągając **tylko plisę**. Najwięcej naciągu potrzebuje przód, na najgłębszym łuku.
            5. Naddatki zaprasuj w dół i przestebnuj 2 mm od szwu podwójną igłą.
            6. Przyszyj metkę na środku tyłu, tuż pod plisą.
            """, [front, back, band], [s1, ring, s2])
            .Seam(p, s1, "Ramiona prawymi stronami")
            .Seam(p, s2, "Plisa do dekoltu – nacięcia na ramionach")
            .Section(SectionTypes.TopstitchedSeam, "Naddatki pod dekoltem, przestebnowane");
        Step(p, "Rękawy i boki góry", """
            1. Rozłóż górę na płasko, prawą stroną do góry. Przyłóż rękaw prawą stroną w dół: szczyt główki do szwu ramienia,
               pojedyncze nacięcie do przodu, podwójne do tyłu.
            2. Zszyj rękaw od strony korpusu. Główka jest równie długa jak podkrój, nic nie trzeba wdawać.
            3. Złóż górę wzdłuż ramion i zszyj jednym szwem rękaw i bok, od nadgarstka do talii. Szwy pach mają się spotkać.
            """, [front, back, sleeve], [s3, s3b, s4, s5])
            .Seams(p, "Rękaw do podkroju", s3)
            .Seams(p, "Boki góry", s4)
            .Pose(sleeve, rotY: 15, lift: 5);
        Step(p, "Spódnica", """
            1. Połóż przód spódnicy na tyle prawymi stronami do siebie, dopasuj nacięcia bioder i zszyj oba boki.
            2. Szyj **od dołu do talii**. Boki biegną po lekkim skosie i szyte z góry na dół wyciągają się przy brzegu.
            3. Zaprasuj naddatki na tył. Nie wieszaj spódnicy, dopóki nie będzie zszyta z górą.
            """, [skirtFront, skirtBack], [s6])
            .Seams(p, "Boki spódnicy", s6)
            .Section(SectionTypes.OverlockedSeam, "Naddatki obrzucone razem");
        Step(p, "Szew talii", """
            1. Wywróć spódnicę na lewą stronę i wsuń do niej górę, która jest na prawej stronie. Prawe strony są teraz do siebie, a brzegi
               talii leżą razem.
            2. Zepnij szwy boczne, środek przodu i środek tyłu, potem miejsca pomiędzy. Oba brzegi mają tę samą długość.
            3. Przezroczystą gumę utnij na długość **obwodu talii**, zaznacz ćwiartki i przypnij do naddatku.
            4. Zszyj talię na 1 cm razem z gumą. Guma utrzyma ciężar spódnicy i talia nie opadnie na biodra.
            5. Zaprasuj naddatki w górę.
            """, [front, back, skirtFront, skirtBack], [s7, s7b])
            .Seam(p, s7, "Spódnica do góry – przód")
            .Seam(p, s7b, "Spódnica do góry – tył")
            .Section(SectionTypes.PlainSeamSide, "Naddatki talii razem z gumą, w stronę góry")
            .Pose(skirtFront, lift: 4);
        Step(p, "Podwinięcia", """
            1. Powieś sukienkę na wieszaku na dobę. Klosz wyciągnie się na skosach, zwykle o 1–2 cm.
            2. Załóż sukienkę i niech ktoś zaznaczy długość od podłogi. Wyrównaj dół.
            3. Rękawy i dół podwiń na 2 cm, zaprasuj i przeszyj od prawej strony podwójną igłą. Na łuku dołu szyj powoli i nie naciągaj,
               a nadmiar rozłóż równo i zaprasuj z parą.
            """, [skirtFront, skirtBack, sleeve])
            .Section(SectionTypes.SingleFoldHem, "Podwinięcie podwójną igłą")
            .Stitched("Linia stebnowania dołu", skirtFront, "right", StitchStyles.TwinNeedle, "HM");
        Elastic(p, skirtFront, "Guma przezroczysta 6 mm – talia", 0.6, "W0.x", "W0.y", "WS.x", "WS.y").CutLength = "waist";
        Elastic(p, front, "Guma przezroczysta 6 mm – ramiona", 0.6, "front.NS.x", "front.NS.y", "front.SH.x", "front.SH.y").Sets = 2;
        return p;
    }

    // ------------------------------------------------------------------ 29. children's hoodie

    public static Project KidsHoodie()
    {
        var p = New("Bluza dziecięca z kapturem", "Dzieci", "kids", 3,
            "Ciepła bluza z misiem, kieszenią kangurką i kapturem na podszewce. Bez sznurka, bezpieczna na placu zabaw.",
            """
            # Bluza dziecięca z kapturem

            Bluza z **dresówki** na każdy dzień (domyślnie dla 8-latka, wzrost 128 cm; rozmiary 98–152). Kaptur ma miękką podszewkę,
            na piersi jest haftowany miś, a przy rękawach i dole są ściągacze, które rosną razem z dzieckiem.

            > **Bezpieczeństwo:** kaptur celowo nie ma sznurka. W ubraniach dla małych dzieci sznurki przy szyi są niedopuszczalne
            > (norma EN 14682), bo mogą zahaczyć się na zjeżdżalni albo o drzwi autobusu.

            ## Materiały
            - dresówka 260–300 g/m², jersey na podszewkę kaptura, ściągacz o rozciągliwości min. 40%,
            - mulina w 3 kolorach, flizelina zrywalna pod haft.

            ## Na wyrost
            Wybierz rozmiar według wzrostu. Żeby bluza starczyła na dwa sezony, dodaj 3 cm do `sleeveLen` i 2 cm do `length`:
            ściągacze przytrzymają nadmiar.
            """);
        Mat(p, "fleece", "Dresówka miętowa", FabricTypes.Fleece, "#6FA79A", 280, folded: true);
        Mat(p, "lining", "Jersey w paski", FabricTypes.Jersey, "#F3E9D2", 170, "stripes", "#E0A23B", notes: "Podszewka kaptura");
        Mat(p, "rib", "Ściągacz musztardowy", FabricTypes.Knit, "#E0A23B", 240);
        p.ThreadColor = "#4E7F74";
        Sizes(p, "98", "104", "110", "116", "122", "128", "134", "140", "146", "152");
        Vars(p,
            ("ease", "4", "Luz na ćwiartkę obwodu"),
            ("q", "chest/4 + ease", "Ćwiartka obwodu z luzem"),
            ("length", "height*0.33", "Długość bez ściągacza"),
            ("neckW", "neck/6 + 3.5", "Połowa szerokości dekoltu (głowa dziecka jest duża)"),
            ("armDepth", "chest/8 + 10.5", "Głębokość pachy"),
            ("sw", "upperArm + 8", "Szerokość rękawa"),
            ("capX", Blocks.CapTop("sw", "front.SH.len", "back.SH.len"), "Szczyt główki od tylnej pachy"),
            ("capH", Blocks.CapHeight("back.SH.len"), "Wysokość główki dopasowana do podkroju"),
            ("sleeveLen", "armLength - 4.5", "Długość rękawa bez mankietu"),
            ("hemW", "wrist + 5", "Dół rękawa"),
            ("hoodH", "head*0.6", "Wysokość kaptura"),
            ("hoodW", "front.CN.len + back.CN.len + 3", "Głębokość kaptura: dół równy połowie dekoltu"),
            ("kieszeń", "q*1.15", "Szerokość kieszeni u dołu"));
        var front = Bodice(p, "front", "Przód", "fleece", new BodiceOptions { NeckDepth = "neckW + 2.5", HemFlare = "-0.5", ShoulderLen = "shoulder + 1" }).Allowance("1").Sa("HS", "1");
        var back = Bodice(p, "back", "Tył", "fleece", new BodiceOptions { NeckDepth = "1.8", HemFlare = "-0.5", ShoulderLen = "shoulder + 1", Back = true }).Allowance("1").Sa("HS", "1");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "fleece").Allowance("1");
        ArmholeNotches(p, front, back, sleeve);
        PieceBuilder Hood(string id, string name, string material) =>
            Piece(p, id, name, material)
                .Pt("FT", "0", "0").Pt("FN", "0", "hoodH").Pt("BN", "hoodW - 3", "hoodH - 1").Pt("BT", "hoodW", "hoodH*0.3")
                .Pt("n1", "hoodW*0.5", "hoodH + 1", true).Pt("b1", "hoodW + 1", "hoodH*0.7", true)
                .Pt("t1", "hoodW*0.85", "-1", true).Pt("t2", "hoodW*0.3", "-2", true)
                .Outline("FT", "FN", "BN", "BT").Q("FN", "n1").Q("BN", "b1").C("BT", "t1", "t2")
                .Label("FT", "przód kaptura").Label("FN", "dekolt").Label("BN", "szew środkowy").Label("BT", "szew środkowy")
                .Grain("hoodW*0.45", "5", "hoodH - 5").Cut(2, pair: true).Allowance("1");
        var hood = Hood("hood", "Kaptur", "fleece").Place("hood");
        // the shoulder seams meet the hood here: the back neckline is measured from the centre back
        hood.Pt("SN", "BN.x - (BN.x - FN.x)*back.CN.len/(front.CN.len + back.CN.len)", "hoodH + 0.3", true);
        var hoodLining = Hood("hoodLining", "Podszewka kaptura", "lining").Place("flat").Note("Ten sam kształt co kaptur, z miękkiego jerseyu.");
        var pocket = Piece(p, "pocket", "Kieszeń kangurka", "fleece")
            .Pt("A", "kieszeń*0.2", "0").Pt("B", "kieszeń*0.8", "0").Pt("C", "kieszeń", "9").Pt("D", "kieszeń", "15").Pt("E", "0", "15").Pt("F", "0", "9")
            .Outline("A", "B", "C", "D", "E", "F").Label("A", "góra").Label("E", "bok").Label("C", "bok").Label("D", "dół").Sa("B", "2", "wejście").Sa("F", "2", "wejście")
            .Grain("kieszeń/2", "3", "12").Allowance("1")
            .Note("Wchodzi w szew ściągacza. Skośne wejście ma ok. 10 cm, tyle potrzebuje dłoń dziecka.");
        pocket.Place("pocket", top: 27, offset: -11.5);
        var cuff = Rect(p, "cuff", "Mankiet", "rib", "wrist + 0.5", "10", "cuff-right").Cut(2).Allowance("1");
        cuff.Piece.Placement.Folded = true;
        var band = Rect(p, "band", "Ściągacz dołu", "rib", $"{Len(("front", "HS"), ("back", "HS"))}*2*0.86", "10", "waistband").Allowance("1");
        band.Piece.Placement.Folded = true;
        band.Place("waistband", top: 42);
        BandNotches(band, "A", "D", "band.B.x/4", "band.B.x/2", "band.B.x*0.75");
        BandNotches(cuff, "A", "D", "cuff.B.x/2");
        // a teddy bear in the middle of the chest
        const string brown = "#8A5B3C", cream = "#F3E3C7", dark = "#3A2A20";
        foreach (var x in new[] { -3.0, 3 })
        {
            Stroke(p, front, "Miś – ucho", brown, "fill", 1.5, true, Circle(x, 13.4, 1.5, 14));
            Stroke(p, front, "Miś – środek ucha", cream, "fill", 1.2, true, Circle(x, 13.5, 0.7, 10));
        }
        Stroke(p, front, "Miś – głowa", brown, "fill", 1.5, true, Circle(0, 17, 4, 28));
        Stroke(p, front, "Miś – pyszczek", cream, "fill", 1.5, true, Circle(0, 18.6, 1.8, 18));
        foreach (var x in new[] { -1.6, 1.6 }) Stroke(p, front, "Miś – oko", dark, "fill", 1.5, true, Circle(x, 16, 0.35, 10));
        Stroke(p, front, "Miś – nos", dark, "fill", 1.5, true, -0.7, 17.7, 0.7, 17.7, 0, 18.6);
        Stroke(p, front, "Miś – uśmiech", dark, "stem", 1, false, -0.8, 19.3, -0.3, 19.6, 0, 19.2, 0.3, 19.6, 0.8, 19.3);

        var sh = Sew(p, front, "NS", back, "NS", "Ramiona");
        var hc = Sew(p, hood, "BT", hood, "BT", "Kaptur – góra");
        var hb = Sew(p, hood, "BN", hood, "BN", "Kaptur – tył");
        var hn = SewMany(p, "Kaptur do dekoltu", [(hood, "FN")], [(front, "CN"), (back, "CN")]);
        var sl = Sew(p, sleeve, "CT", front, "SH", "Rękawy – przód");
        var slb = Sew(p, sleeve, "L", back, "SH", "Rękawy – tył");
        var sd = Sew(p, front, "AP", back, "AP", "Boki");
        var ss = Sew(p, sleeve, "R", sleeve, "WL", "Szew rękawa");
        var cuffRing = Sew(p, cuff, "B", cuff, "D", "Mankiet w obwód");
        var bandRing = Sew(p, band, "B", band, "D", "Ściągacz dołu w obwód");
        var cf = SewMany(p, "Mankiety", [(cuff, "A")], [(sleeve, "WR")], "wrist + 0.5 - hemW");
        var bd = SewMany(p, "Ściągacz dołu", [(band, "A")], [(front, "HS"), (back, "HS")], "-14%");
        Step(p, "Krojenie", """
            1. Dresówkę i jersey wypierz w 40°C – ubrania dziecięce pierze się często i nie mogą się potem skurczyć.
            2. Złóż dresówkę wzdłuż prawą stroną do środka. Przód i tył przyłóż do złożenia, rękawy i kaptur wytnij w parze, kieszeń
               z pojedynczej warstwy.
            3. Podszewkę kaptura wytnij z jerseyu w paski: dwie części w lustrzanym odbiciu.
            4. Ściągacz tnij tak, żeby rozciągał się **wzdłuż** pasków.
            5. Zaznacz nacięcia: szczyt główki, znaki na pachach (jedno to przód, dwa to tył), środek przodu, położenie kieszeni.
            """, [front, back, sleeve, hood, hoodLining, pocket, cuff, band])
            .Cutting("fleece", "Układ na dresówce złożonej wzdłuż")
            .Cutting("lining", "Podszewka kaptura")
            .Cutting("rib", "Ściągacze")
            .Machine("overlock", 3, 4.5, "80/12 stretch", "standardowa", "Transport różnicowy 1,5");
        Step(p, "Haft misia", """
            Haftuj **przed zszyciem bluzy**, kiedy przód leży płasko.

            1. Podłóż pod przód flizelinę zrywalną i napnij w tamborku, nie rozciągając dresówki.
            2. Zacznij od uszu i głowy (ścieg wypełniający), potem pyszczek, na końcu oczy, nos i uśmiech.
            3. Oderwij flizelinę i zaprasuj haft od lewej strony na ręczniku. Lewą stronę podklej miękką flizeliną, żeby nitki nie drapały.
            4. Nie masz hafciarki? Wytnij misia z filcu i naszyj gęstym zygzakiem. Nie używaj guzików zamiast oczu – dziecko może je
               odgryźć.
            """, [front])
            .Flat("Położenie misia na przodzie", (front, "right"))
            .Machine("zigzag", 0.4, 2, "80/12 haft", "do haftu", "Flizelina zrywalna pod spodem");
        Step(p, "Kieszeń kangurka", """
            1. Skośne wejścia podwiń na 2 cm i przestebnuj podwójną igłą 1,5 cm od brzegu.
            2. Górę i proste boki zaprasuj na 1 cm do lewej strony.
            3. Przypnij kieszeń na środku przodu, dolnym brzegiem równo z dołem przodu.
            4. Przyszyj górę i boki 2 mm od brzegu. Końce wejść wzmocnij ryglem. Dół przyfastryguj, zamknie go szew ściągacza.
            """, [pocket, front])
            .Stitched("Przyszycie góry i boków", pocket, "right", StitchStyles.Edgestitch, "A", "C", "E")
            .Pose(pocket, lift: 5);
        Step(p, "Ramiona, rękawy, boki", """
            1. Zszyj ramiona prawymi stronami do siebie, naddatki zaprasuj do tyłu.
            2. Wszyj rękawy na płasko: szczyt główki do szwu ramienia, pojedyncze nacięcie do przodu.
            3. Zszyj jednym szwem rękaw i bok, od nadgarstka do dołu. Szwy pach mają się spotkać.
            """, [front, back, sleeve], [sh, sl, slb, sd, ss])
            .Seam(p, sh, "Ramiona prawymi stronami")
            .Seams(p, "Rękaw do podkroju", sl)
            .Seams(p, "Boki", sd);
        Step(p, "Kaptur z podszewką", """
            1. Zszyj szew środkowy kaptura z dresówki, od przodu przez czubek głowy do karku. To samo zrób z podszewką.
            2. Na łuku natnij naddatki co 2 cm i rozprasuj je na zwiniętym ręczniku.
            3. Włóż podszewkę w kaptur prawymi stronami do siebie, dopasuj szwy środkowe i zszyj **brzeg wokół twarzy**.
            4. Wywróć, zaprasuj tak, żeby podszewka schowała się 1 mm pod dresówkę, i przestebnuj brzeg 2 cm od krawędzi.
            5. Złóż dolne brzegi kaptura i podszewki razem i przyfastryguj. Dalej traktuj je jak jedną warstwę.
            6. Przypnij kaptur do dekoltu prawymi stronami do siebie: szew kaptura na środek tyłu, przednie krawędzie stykają się
               na środku przodu. Zszyj owerlokiem przez wszystkie warstwy.
            7. Na szew karku naszyj od środka tasiemkę albo pasek jerseyu, żeby nie ocierał szyi.
            """, [hood, hoodLining, front, back], [hc, hb, hn])
            .Seams(p, "Dwie części kaptura", hc, hb)
            .Section(SectionTypes.Enclosed, "Brzeg kaptura: dresówka i podszewka")
            .Seam(p, hn, "Kaptur do dekoltu")
            .Pose(hood, rotY: -30, lift: 10);
        Step(p, "Ściągacze", """
            1. Mankiety i ściągacz dołu zszyj w obwód, a potem złóż wzdłuż lewymi stronami do środka.
            2. Ściągacz dołu dzielą nacięcia na ćwiartki. Podziel tak samo dół bluzy: szwy boczne, środek przodu, środek tyłu.
            3. Przypnij ściągacz do prawej strony bluzy, szwem przy szwie bocznym. Zszyj od strony ściągacza i **naciągaj tylko jego**.
               Złap dolny brzeg kieszeni.
            4. Mankiet nałóż na rękaw, szwem do szwu rękawa, i przyszyj tak samo. Wygodniej szyć od środka rękawa.
            5. Naddatki zaprasuj w stronę bluzy i przestebnuj dół podwójną igłą.
            """, [cuff, band, sleeve, front, back, pocket], [cuffRing, bandRing, cf, bd])
            .Seam(p, bd, "Ściągacz złożony na pół, do dołu bluzy")
            .Section(SectionTypes.FoldedBand, "Ściągacz – przekrój");
        Interfacing(p, FuseStrip(p, "embroideryFuse", "Flizelina pod haft", "14", "14"));
        return p;
    }
}

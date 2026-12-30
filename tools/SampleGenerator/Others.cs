using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;
using static SewingCAD.Core.Editing.Blocks;
using static SampleGenerator.Kit;

namespace SampleGenerator;

/// <summary>Womenswear, kids and accessories.</summary>
public static partial class Samples
{
    // ------------------------------------------------------------------ 15. A-line skirt

    public static Project Skirt()
    {
        var p = New("Spódnica trapezowa", "Spódnice", "women", 2,
            "Spódnica w kształcie litery A z wełny, z paskiem i krytym zamkiem w boku.",
            """
            # Spódnica trapezowa

            Klasyczna spódnica **w linii A** – dopasowana w talii, rozszerzona ku dołowi. Szyta z wełny garniturowej,
            z krytym zamkiem w lewym boku i paskiem na guzik.

            ## Materiały
            - wełna 260 g/m², kryty zamek 20 cm, guzik, flizelina do paska.

            ## Parametry
            `flare` określa poszerzenie dołu w każdym boku, `skirtLen` długość od talii.
            """);
        Mat(p, "wool", "Wełna butelkowa zieleń", FabricTypes.Wool, "#2F5D50", 260);
        p.ThreadColor = "#2F5D50";
        Sizes(p, "34", "36", "38", "40", "42", "44", "46", "48", "50", "52");
        Vars(p,
            ("skirtLen", "58", "Długość od talii"),
            ("flare", "8.5", "Poszerzenie dołu (na bok)"),
            ("dart", "2", "Szerokość zaszewki"));
        PieceBuilder Half(string id, string name, bool back) =>
            Piece(p, id, name, "wool")
                .Pt("W0", "0", back ? "0.8" : "0").Pt("WS", "waist/4 + dart + 0.5", "-0.8").Pt("H", "hip/4 + 1", "20")
                .SkirtHem("skirtLen", "flare")
                .Pt("h1", "hip/4 + 0.4", "8", true)
                .Outline("W0", "WS", "H", "HM", "C0").Q("WS", "h1").Hem("HM", "H", "C0").Fold("C0")
                .Label("W0", "talia").Label("WS", "bok").Label("HM", "dół").Sa("W0", "1").Sa("HM", "3", "dół")
                .Pt("D1", "waist/8 - dart/2", "0").Pt("D2", "waist/8", back ? "14" : "10").Pt("D3", "waist/8 + dart/2", "0")
                .Line("D1", "D2", "zaszewka").Line("D2", "D3", "zaszewka")
                .Grain("hip/8", "10", "skirtLen - 8").Place(back ? "back" : "front", top: 40).Allowance("1.5");
        var front = Half("front", "Przód", false);
        var back = Half("back", "Tył", true);
        var wb = Rect(p, "waistband", "Pasek", "wool", $"({Len(("front", "W0"), ("back", "W0"))} - dart*2)*2 + 4", "7", "waistband").Allowance("1");
        wb.Piece.Placement.Folded = true;
        // from the zip: centre front, side, centre back, then the overlap
        BandNotches(wb, "C", null, "front.W0.len - dart", "M1.x*2", "M2.x + back.W0.len - dart", "M3.x + back.W0.len - dart");
        wb.Place("waistband", top: 39);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, front.Id, "H.x - 0.3", "0.5", "H.x - 0.3", "20.5", size: 0.5, color: "#2F5D50", finish: "plastic", name: "Kryty zamek");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, wb.Id, "waist + 2", "1.75", size: 1.5, color: "#1C2B26", finish: "horn", name: "Guzik");
        var s1 = SewMany(p, "Boki", [(front, "WS"), (front, "H")], [(back, "WS"), (back, "H")]);
        var s2 = SewMany(p, "Pasek", [(wb, "C")], [(front, "W0"), (back, "W0")], "4");
        Step(p, "Krojenie i dekatyzacja", """
            1. Wełnę **zdekatyzuj parą**: rozłóż na desce, przyłóż mokrą zaparzaczkę i paruj centymetr po centymetrze,
               nie dociskając żelazka. Zostaw do wyschnięcia na płasko.
            2. Rozłóż wełnę **w jednej warstwie**, prawą stroną do góry. Przód i tył odrysuj w całości: najpierw jedną połowę,
               potem odbij wykrój lustrzanie względem linii środka i dorysuj drugą. Do rozmiaru 44 obie części mieszczą się obok siebie, od 46 ułóż je jedna pod drugą.
            3. Zaznacz zaszewki fastrygą odznaczającą – kreda na wełnie łatwo się ściera.
            4. Obrzuć boki i dół owerlokiem.
            """, [front, back, wb])
            .Cutting("wool", "Układ na wełnie w jednej warstwie")
            .Machine("straight", 2.5, 0, "80/12 universal", "standardowa", "Do zamka krytego – stopka do zamków krytych");
        Step(p, "Zaszewki", """
            1. Złóż zaszewkę prawymi stronami, dopasowując linie zaszewki; przypnij szpilkami w poprzek.
            2. Szyj od talii do czubka, ostatnie 2 cm **dokładnie po złożeniu** – czubek nie może tworzyć „bąbla”.
            3. Nie cofaj ściegu na czubku: zostaw 10 cm nitek i zawiąż je podwójnym węzłem.
            4. Zaprasuj zaszewki w stronę środka na poduszce krawieckiej, przez wilgotną zaparzaczkę.
            """, [front, back])
            .Flat("Przód i tył z zaszewkami (lewa strona)", (front, "wrong"), (back, "wrong"));
        Step(p, "Kryty zamek i boki", """
            1. Zamek kryty wszywa się **przed** zszyciem boku. Rozprasuj ząbki zamka żelazkiem (letnie), żeby się rozwinęły.
            2. Przyłóż zamek prawą stroną do prawej strony przodu (lewy bok), ząbki na linii szwu, i przyszyj
               stopką do zamków krytych aż do suwaka.
            3. Tak samo przyszyj drugą taśmę do tyłu.
            4. Zamknij zamek, zszyj resztę lewego boku od końca zamka do dołu (zwykłą stopką do zamków).
            5. Zszyj prawy bok, rozprasuj oba szwy.
            """, [front, back], [s1])
            .Seams(p, "Boki – przód na tyle", s1)
            .Section(SectionTypes.InvisibleZip, "Kryty zamek wszyty w bok")
            .Section(SectionTypes.PlainSeamOpen, "Szew boczny pod zamkiem, rozprasowany")
            .Pose(front, rotY: -45, lift: 4);
        Step(p, "Pasek", """
            1. Na połowę paska naprasuj flizelinę.
            2. Przyszyj pasek do talii prawymi stronami, z zakładką 3 cm na guzik na końcu przy zamku.
            3. Złóż pasek na pół wzdłuż, prawymi stronami do siebie, zszyj krótkie końce, przytnij rogi, wywróć.
            4. Podwiń wolny brzeg paska, zakryj szew i przyszyj ręcznie ściegiem krytym lub od prawej „w szew”.
            5. Wykonaj dziurkę w zakładce, przyszyj guzik z rogu.
            """, [wb, front, back], [s2])
            .Seam(p, s2, "Pasek do talii spódnicy")
            .Section(SectionTypes.WaistBand, "Pasek – przekrój");
        Step(p, "Podłożenie dołu", """
            1. Przymierz spódnicę i zaznacz długość szpilkami.
            2. Podwiń dół 3 cm, zaprasuj. Na kloszowym dole naddatek ma nadmiar – zmarszcz go lekko fastrygą i wyparuj.
            3. Przyszyj ręcznie **ściegiem krytym** (podszywanie) – łapiąc tylko 1–2 nitki wierzchu,
               albo maszynowo ściegiem krytym z odpowiednią stopką.
            """, [front, back])
            .Section(SectionTypes.BlindHem, "Dół podłożony ściegiem krytym")
            .Machine("blind-hem", 2.5, 2, "80/12", "do ściegu krytego", "Ustaw prowadnik na zagięciu");
        Interfacing(p, FuseStrip(p, "bandFuse", "Flizelina paska", $"{wb.Id}.B.x", "3.5"));
        return p;
    }

    // ------------------------------------------------------------------ 16. blouse

    public static Project Blouse()
    {
        var p = New("Bluzka jedwabna z krótkim rękawem", "Bluzki", "women", 3,
            "Delikatna bluzka z jedwabiu z zaszewkami piersiowymi, krótkim rękawem i wiązaniem przy dekolcie.",
            """
            # Bluzka jedwabna

            Lekka bluzka z **jedwabiu lub wiskozy**, z zaszewkami piersiowymi, krótkim rękawem i wstążką wiązaną przy dekolcie.
            Z tyłu rozcięcie zapinane na jeden guzik z pętelką – bez niego głowa nie przejdzie przez dekolt.

            ## Materiały
            - jedwab lub wiskoza 70–90 g/m²,
            - guzik 10 mm, 5 cm cienkiego sznureczka na pętelkę.

            ## Wskazówki
            Jedwab tnij między dwiema warstwami papieru i używaj cienkiej igły 60/8. Szwy wykończ szwem francuskim.
            """);
        Mat(p, "silk", "Jedwab pudrowy róż", FabricTypes.Silk, "#E9C9C3", 75);
        p.ThreadColor = "#E9C9C3";
        Sizes(p, "34", "36", "38", "40", "42", "44", "46", "48", "50", "52");
        Vars(p,
            ("q", "chest/4 + 2.5", "Ćwiartka obwodu"),
            ("length", "backLength + 20", "Długość"),
            ("neckW", "neck/6 + 1.5", "Dekolt"),
            ("armDepth", "chest/8 + 12", "Pacha"),
            ("sw", "upperArm + 6", "Szerokość rękawa"),
            ("capX", Blocks.CapTop("sw", "front.SH.len", "back.SH.len"), "Szczyt główki od tylnej pachy"),
            ("capH", Blocks.CapHeight("back.SH.len", ease: "1.02"), "Wysokość główki dopasowana do podkroju"),
            ("sleeveLen", "capH + 6", "Długość rękawa"),
            ("hemW", "sw - 2", "Dół rękawa"));
        var front = Bodice(p, "front", "Przód", "silk", new BodiceOptions { NeckDepth = "neckW + 3", WaistIn = "2", HemFlare = "1.5", ShoulderLen = "shoulder", SideDrop = "3" }).Allowance("1").Sa("CN", "0.7")
            .Pt("B1", "q", "armDepth + 4").Pt("BP", "q*0.45", "armDepth + 3").Pt("B2", "q", "armDepth + 7")
            .Line("B1", "BP", "zaszewka piersiowa").Line("BP", "B2", "zaszewka piersiowa");
        var back = Bodice(p, "back", "Tył", "silk", new BodiceOptions { NeckDepth = "2", WaistIn = "2.5", HemFlare = "1.5", Back = true }).Allowance("1").Sa("CN", "0.7")
            .Pt("O1", "0", "CN.y").Pt("O2", "0", "CN.y + 12").Line("O1", "O2", "rozcięcie");
        var slitFacing = Rect(p, "slitFacing", "Odszycie rozcięcia", "silk", "8", "15").Allowance("0").Note("Obrzuć trzy boki – góra wchodzi w szew dekoltu.");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "silk").Allowance("1");
        // closer to the underarm than usual: over sizes 34–52 the notches then still meet
        ArmholeNotches(p, front, back, sleeve, fromUnderarm: 5);
        var tie = Rect(p, "tie", "Wiązanie", "silk", $"{Len(("front", "CN"), ("back", "CN"))}*2 + 90", "8").Allowance("0.7").Note("Obwód dekoltu i 2 × 45 cm na kokardę. Skos 45° wygląda najlepiej.");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Ribbon, front.Id, "-1", "CN.y - 1", "-6", "CN.y + 18", size: 2.5, color: "#E9C9C3", finish: "fabric", name: "Kokarda").CutLength = "0";
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, back.Id, "0.5", "4", size: 1, color: "#F7F1EA", finish: "pearl", name: "Guzik z pętelką");
        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = SewMany(p, "Rękawy – przód", [(sleeve, "CT")], [(front, "SH")], "2%");
        var s2b = SewMany(p, "Rękawy – tył", [(sleeve, "L")], [(back, "SH")], "2%");
        var s3 = SewMany(p, "Boki (szew francuski)", [(front, "AP"), (front, "WS")], [(back, "AP"), (back, "WS")]);
        Step(p, "Krojenie jedwabiu", """
            1. Jedwab jest śliski: rozłóż go na **bibule lub papierze** i przypnij razem z papierem do stołu, tnij przez papier.
            2. Wiązanie tnij ze skosu (45°) – ładnie się układa i nie strzępi się tak mocno.
            3. Używaj cienkich szpilek do jedwabiu i wbijaj je tylko w naddatki.
            4. Nacięcia zaznacz cienką nitką fastrygującą, nie nacinaj – jedwab łatwo rozedrzeć.
            """, [front, back, sleeve, tie, slitFacing])
            .Cutting("silk", "Układ na jedwabiu – wiązanie ze skosu")
            .Machine("straight", 2, 0, "60/8 microtex", "z płytką prostego ściegu", "Nić jedwabna lub cienka poliestrowa; zaczynaj na skrawku");
        Step(p, "Zaszewki piersiowe", """
            1. Złóż zaszewkę, dopasuj linie, przypnij.
            2. Szyj od boku do czubka, ostatnie 1,5 cm po samym złożeniu. Zawiąż nitki zamiast cofać.
            3. Zaprasuj zaszewkę w dół na poduszce krawieckiej, żelazko na „jedwab”, przez organzę.
            """, [front])
            .Flat("Przód z zaszewkami (lewa strona)", (front, "wrong"));
        Step(p, "Rozcięcie z pętelką", """
            1. Odszycie połóż na środku tyłu prawą stroną do prawej strony, górne brzegi razem.
            2. Przeszyj wąskie „U” wokół linii rozcięcia: 4 mm od niej z obu stron, na dole dwa poprzeczne ściegi.
               W szew po jednej stronie, 1 cm pod dekoltem, wsuń **pętelkę** skierowaną do środka odszycia.
            3. Rozetnij po linii aż do dolnych ściegów, nie przecinając nitki.
            4. Przełóż odszycie na lewą stronę, wyroluj szew i zaprasuj. Dolne rogi odszycia złap ręcznie do tyłu.
            """, [back, slitFacing])
            .Flat("Tył z linią rozcięcia i odszycie", (back, "right"), (slitFacing, "wrong"))
            .Section(SectionTypes.Facing, "Brzeg rozcięcia z odszyciem")
            .Pose(back, rotY: 180);
        Step(p, "Ramiona szwem francuskim", """
            1. Złóż przód z tyłem **lewymi stronami**, zszyj ramiona 5 mm od brzegu.
            2. Przytnij do 3 mm, wywróć, zaprasuj na szwie.
            3. Zszyj drugi raz, 6 mm od brzegu – surowe brzegi zostaną zamknięte w środku.
            """, [front, back], [s1])
            .Seam(p, s1, "Ramiona – najpierw lewymi stronami")
            .Section(SectionTypes.FrenchSeam, "Szew francuski");
        Step(p, "Wiązanie przy dekolcie", """
            1. Zszyj wiązanie z kawałków ze skosu w jeden pas, złóż wzdłuż prawymi stronami.
            2. Zszyj **tylko końce** (od końca do znaku dekoltu), przytnij, wywróć, zaprasuj.
            3. Środkową część wiązania przyszyj do dekoltu jak lamówkę: jedną warstwę do prawej strony dekoltu,
               drugą podwiń i przyszyj ręcznie od lewej strony ściegiem krytym.
            4. Naprzeciw pętelki przyszyj guzik.
            5. Wolne końce zawiąż z przodu w kokardę i wyrównaj ich długość.
            """, [front, back, tie])
            .Section(SectionTypes.Binding, "Wiązanie jako lamówka dekoltu");
        Step(p, "Rękawy", """
            1. Między nacięciami główki przeszyj dwa rzędy ściegu marszczącego (4 mm), 5 i 8 mm od brzegu.
            2. Przypnij rękaw do podkroju, ściągnij nitki dolnej nici, rozkładając luz równomiernie.
               Na jedwabiu nie może powstać ani jedna zakładka.
            3. Zszyj od strony rękawa, usuń nitki marszczenia, obrzuć naddatki razem i zaprasuj w stronę rękawa.
            """, [front, back, sleeve], [s2, s2b])
            .Seams(p, "Rękaw do podkroju – główka lekko zmarszczona", s2)
            .Pose(sleeve, rotY: 15, lift: 4);
        Step(p, "Boki i wąskie podwinięcia", """
            1. Zszyj boki i rękawy jednym **szwem francuskim**.
            2. Dół i rękawy: przeszyj 6 mm od brzegu, zaprasuj na tym szwie do lewej strony, przytnij blisko szwu,
               podwiń drugi raz i przestebnuj – podwinięcie 2 × 4 mm.
            3. Zaprasuj gotową bluzkę przez organzę.
            """, [front, back, sleeve], [s3])
            .Seams(p, "Boki – szew francuski", s3)
            .Section(SectionTypes.DoubleFoldHem, "Wąskie podwinięcie 2 × 4 mm");
        return p;
    }

    // ------------------------------------------------------------------ 17. shift dress

    public static Project ShiftDress()
    {
        var p = New("Sukienka prosta (shift)", "Sukienki", "women", 3,
            "Prosta sukienka bez rękawów z lnu, z zamkiem na plecach i podkrojem wykończonym odszyciem.",
            """
            # Sukienka prosta

            Ponadczasowa sukienka **shift** z lnu – bez wcięcia w talii, z delikatnym poszerzeniem dołu.
            Zapięcie na kryty zamek na środku tyłu, dekolt i pachy wykończone jednym, wspólnym odszyciem. Zaszewki piersiowe z boku
            i zaszewki talii z tyłu nadają jej kształt.

            ## Materiały
            - len 200 g/m², kryty zamek 55 cm, flizelina do odszyć.
            """);
        Mat(p, "linen", "Len musztardowy", FabricTypes.Linen, "#C99A2E", 200, folded: true);
        p.ThreadColor = "#C99A2E";
        Sizes(p, "34", "36", "38", "40", "42", "44", "46", "48", "50", "52");
        Vars(p,
            ("q", "chest/4 + 2", "Ćwiartka obwodu w biuście z luzem"),
            ("hipQ", "hip/4 + 1.5", "Ćwiartka obwodu w biodrach z luzem"),
            ("length", "height*0.52", "Długość"),
            ("neckW", "neck/6 + 2.5", "Dekolt"),
            ("armDepth", "chest/8 + 11", "Pacha"));
        var front = Bodice(p, "front", "Przód", "linen", new BodiceOptions { NeckDepth = "neckW + 5", Hip = "hipQ", HemFlare = "3", WaistIn = "0.5", ShoulderLen = "shoulder - 2", SideDrop = "3" }).Allowance("1.5").Sa("HS", "4")
            .Pt("B1", "q", "armDepth + 4").Pt("BP", "q*0.45", "armDepth + 3").Pt("B2", "q", "armDepth + 7")
            .Line("B1", "BP", "zaszewka piersiowa").Line("BP", "B2", "zaszewka piersiowa");
        var back = Bodice(p, "back", "Tył", "linen", new BodiceOptions { NeckDepth = "2.5", Hip = "hipQ", HemFlare = "3", WaistIn = "0.5", ShoulderLen = "shoulder - 2", Back = true, OpenCentre = true }).Allowance("1.5").Sa("HS", "4");
        // back waist dart: a diamond between the shoulder blade and the hip
        back.Pt("T1", "q*0.45", "backLength - 13").Pt("T2", "T1.x + 1.2", "backLength").Pt("T3", "T1.x", "backLength + 13").Pt("T4", "T1.x - 1.2", "backLength")
            .Line("T1", "T2", "zaszewka talii").Line("T2", "T3", "zaszewka talii").Line("T3", "T4", "zaszewka talii").Line("T4", "T1", "zaszewka talii");
        // all-in-one facings: neckline, shoulder and armhole of the dress, 6 cm deep below them
        PieceBuilder DressFacing(string id, string name, string of, bool fold)
        {
            var f = Piece(p, id, name, "linen")
                .Pt("CN", $"{of}.CN.x", $"{of}.CN.y").Pt("NS", $"{of}.NS.x", $"{of}.NS.y").Pt("SH", $"{of}.SH.x", $"{of}.SH.y").Pt("AP", $"{of}.AP.x", $"{of}.AP.y")
                .Pt("SB", $"{of}.AP.x - 0.2", $"{of}.AP.y + 3.5").Pt("CB", "0", "CN.y + 7")
                .Pt("nc", $"{of}.nc.x", $"{of}.nc.y", true).Pt("ns", $"{of}.ns.x", $"{of}.ns.y", true).Pt("a1", $"{of}.a1.x", $"{of}.a1.y", true).Pt("a2", $"{of}.a2.x", $"{of}.a2.y", true)
                .Pt("k1", "SB.x*0.75", "SB.y", true).Pt("k2", "SB.x*0.45", "CB.y", true)
                .Outline("CN", "NS", "SH", "AP", "SB", "CB").C("CN", "nc", "ns").C("SH", "a1", "a2").C("SB", "k1", "k2")
                .Label("CN", "dekolt").Label("NS", "ramię").Label("SH", "pacha").Label("AP", "bok").Label("SB", "dolny brzeg").Label("CB", fold ? "środek przodu" : "środek tyłu")
                .Grain("NS.x + 2", "NS.y + 5", "NS.y + 14").Place("flat").Allowance("1.5").Sa("SB", "0.5");
            return fold ? f.Fold("CB") : f.Cut(2, pair: true);
        }
        var facing = DressFacing("facing", "Odszycie przodu", "front", true);
        var backFacing = DressFacing("backFacing", "Odszycie tyłu", "back", false);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, back.Id, "0", "CN.y", "0", "CN.y + 55", size: 0.5, color: "#C99A2E", finish: "plastic", name: "Kryty zamek");
        Stroke(p, front, "Kwiat", "#FFFFFF", "chain", 1.2, true, Circle(9, 20, 1.6, 12));
        Stroke(p, front, "Łodyga", "#3E6B3A", "stem", 1.2, false, 9, 21.6, 8.5, 25, 9.5, 29);
        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = SewMany(p, "Boki", [(front, "AP"), (front, "WS"), (front, "HP")], [(back, "AP"), (back, "WS"), (back, "HP")]);
        Step(p, "Krojenie", """
            1. Len wypierz przed krojeniem – kurczy się do 5%.
            2. Przód na złożeniu, tył z dwóch części (szew środkowy z zamkiem), odszycia z tego samego lnu.
            3. Na odszycia naprasuj lekką flizelinę.
            4. Obrzuć wszystkie brzegi oprócz dekoltu i pach.
            """, [front, back, facing, backFacing])
            .Cutting("linen", "Układ na lnie")
            .Machine("straight", 2.5, 0, "80/12 universal", "standardowa", "Do zamka krytego – stopka do zamków krytych");
        Step(p, "Zaszewki", """
            1. Zszyj zaszewki piersiowe na przodzie, od boku do czubka.
            2. Zaszewki talii na tyle mają dwa czubki: zacznij **na środku**, w najszerszym miejscu, i szyj do jednego
               czubka, a potem od środka do drugiego. Nitki zawiąż, a zaszewkę natnij w połowie długości.
            3. Zaprasuj zaszewki piersiowe w dół, a talii w stronę środka.
            """, [front, back])
            .Flat("Przód i tył z zaszewkami (lewa strona)", (front, "wrong"), (back, "wrong"));
        Step(p, "Ramiona i odszycia", """
            1. Zszyj ramiona sukienki prawymi stronami, rozprasuj.
            2. Zszyj ramiona odszyć, obrzuć zewnętrzny brzeg odszyć.
            3. Przyłóż odszycie do dekoltu i podkrojów pach prawymi stronami i przyszyj.
            4. Natnij łuki co 1 cm, przytnij naddatki do 5 mm.
            5. **Podkrój** odszycie: naddatki do odszycia, przestebnuj odszycie 2 mm od szwu. Dzięki temu odszycie nie wychodzi na wierzch.
            6. Wywróć sukienkę: przez tunel między sukienką a odszyciem na ramieniu przeciągnij **każdy tył osobno**
               w stronę przodu. Uda się to tylko teraz, gdy szew środkowy tyłu jest jeszcze otwarty na całej długości. Zaprasuj.
            """, [front, back, facing, backFacing], [s1])
            .Flat("Odszycia przodu i tyłu", (facing, "wrong"), (backFacing, "wrong"))
            .Seam(p, s1, "Ramiona prawymi stronami")
            .Section(SectionTypes.Facing, "Odszycie podkrojone")
            .Section(SectionTypes.PlainSeamOpen, "Szew ramienia rozprasowany");
        Step(p, "Kryty zamek w tyle", """
            1. Rozprasuj ząbki zamka krytego letnim żelazkiem.
            2. Odchyl odszycia do góry, żeby nie złapać ich w szew. Górne końce taśm podwiń i przyszyj zamek do obu części tyłu
               stopką do zamków krytych, od szwu dekoltu do znaku.
            3. Zapnij zamek i zszyj resztę szwu środkowego tyłu, od końca zamka do dołu, zwykłą stopką do zamków. Rozprasuj.
            4. Odłóż odszycia do środka. Ich krawędzie przy zamku podwiń i przyszyj ręcznie do jego taśmy.
            """, [back])
            .Flat("Tył – linia zamka w szwie środkowym", (back, "right"))
            .Section(SectionTypes.InvisibleZip, "Kryty zamek w szwie środkowym tyłu")
            .Pose(back, rotY: 180);
        Step(p, "Boki i dół", """
            1. Rozłóż odszycia pod pachami i zszyj boki sukienki **razem z odszyciami** jednym ciągłym szwem.
            2. Rozprasuj, przyszyj odszycie ręcznie kilkoma ściegami do szwu bocznego.
            3. Podłóż dół 1 + 3 cm i przyszyj ręcznie ściegiem krytym.
            """, [front, back], [s2])
            .Seams(p, "Boki razem z odszyciami", s2)
            .Section(SectionTypes.BlindHem, "Dół podłożony ściegiem krytym");
        Interfacing(p, FuseCopy(p, "facingFuse", facing, "Flizelina odszycia przodu"), FuseCopy(p, "backFacingFuse", backFacing, "Flizelina odszycia tyłu"));
        return p;
    }

    // ------------------------------------------------------------------ 18. tote bag

    public static Project ToteBag()
    {
        var p = New("Torba na zakupy z haftem", "Akcesoria", "unisex", 1,
            "Mocna torba z płótna z dnem, długimi uchwytami, kieszenią wewnętrzną i wyhaftowanym napisem.",
            """
            # Torba na zakupy

            Torba z grubego **płótna canvas** z płaskim dnem i długimi uchwytami na ramię.
            Na przedniej ściance wyhaftowany napis *„Zakupy”* i listek.

            ## Materiały
            - canvas 340 g/m² na ścianki i uchwyty, bawełna na podszewkę.

            > Torba to przedmiot, nie ubranie: w podglądzie 3D stoi zszyta na podłodze, z wypełnionym dnem i uchwytami.
            """, mannequin: "female");
        p.Kind = ProjectKinds.Object;
        Mat(p, "canvas", "Canvas ecru", FabricTypes.Canvas, "#E8DFC9", 340);
        Mat(p, "lining", "Bawełna w kropki", FabricTypes.Cotton, "#22356B", 120, "dots", "#F2F2F2");
        p.ThreadColor = "#3C3C3C";
        Vars(p, ("bagW", "38", "Szerokość"), ("bagH", "42", "Wysokość"), ("depth", "10", "Głębokość dna"));
        var body = Piece(p, "body", "Ścianka torby", "canvas")
            .Pt("A", "0", "0").Pt("B", "bagW", "0").Pt("C", "bagW", "bagH - depth/2").Pt("Cn", "bagW - depth/2", "bagH - depth/2")
            .Pt("C2", "bagW - depth/2", "bagH").Pt("D2", "depth/2", "bagH").Pt("Dn", "depth/2", "bagH - depth/2").Pt("D", "0", "bagH - depth/2")
            .Outline("A", "B", "C", "Cn", "C2", "D2", "Dn", "D").Sa("A", "4", "obłożenie").Grain("bagW/2", "5", "bagH - 8").Cut(2).Allowance("1")
            .Place("front");
        var lining = Piece(p, "lining", "Podszewka", "lining")
            .Pt("A", "0", "3").Pt("B", "bagW", "3").Pt("C", "bagW", "bagH - depth/2").Pt("Cn", "bagW - depth/2", "bagH - depth/2")
            .Pt("C2", "bagW - depth/2", "bagH").Pt("D2", "depth/2", "bagH").Pt("Dn", "depth/2", "bagH - depth/2").Pt("D", "0", "bagH - depth/2")
            .Outline("A", "B", "C", "Cn", "C2", "D2", "Dn", "D").Grain("bagW/2", "6", "bagH - 8").Cut(2).Allowance("1").Place("flat")
            .Note("Krótsza o 3 cm: obłożenie z canvasu zawija się do środka torby.");
        var handle = Rect(p, "handle", "Uchwyt", "canvas", "8", "65").Cut(2).Allowance("1").Note("Złóż na 4 i przestebnuj z obu stron.")
            .Place("strap", offset: 10);
        var pocket = Rect(p, "pocket", "Kieszeń wewnętrzna", "lining", "18", "16").Allowance("1");
        Text(p, body, "ZAKUPY", 9, 14, 4, "#22356B", "satin", 2.5);
        Stroke(p, body, "Listek", "#3E7B3A", "fill", 1.5, true, 26, 24, 29, 21, 31, 24, 29, 28);
        Stroke(p, body, "Ogonek", "#3E7B3A", "stem", 1, false, 26, 24, 23, 26);
        // front and back copy: right side, left side and bottom; the cut-out corners are boxed (each corner's two edges
        // are sewn to each other) – that is what gives the bag its flat bottom
        var s1 = Sew(p, body, "B", body, "B", "Bok prawy", 0);
        var s1b = Sew(p, body, "D", body, "D", "Bok lewy", 0);
        var s2 = Sew(p, body, "C2", body, "C2", "Dno", 0);
        var s3 = Sew(p, body, "C", body, "Cn", "Narożnik prawy", 0);
        var s3b = Sew(p, body, "D2", body, "Dn", "Narożnik lewy", 0);
        Step(p, "Krojenie", """
            1. Canvas i podszewkę wypierz przed krojeniem.
            2. Wytnij 2 ścianki z canvasu, 2 z podszewki (są krótsze u góry), uchwyty i kieszeń.
            3. Wycięte narożniki dna zostaw – to z nich powstanie głębokość torby.
            """, [body, lining, handle, pocket])
            .Cutting("canvas", "Canvas – ścianki i uchwyty")
            .Cutting("lining", "Podszewka i kieszeń")
            .Machine("straight", 3, 0, "100/16 jeans", "standardowa", "Gruba nić do stebnowań");
        Step(p, "Haft", """
            1. Wyhaftuj napis i listek na jednej ściance **przed zszyciem torby** – w tamborku lub maszyną hafciarską.
            2. Pod spód podklej flizelinę zrywalną. Najpierw wypełnienie listka, potem łodyżka, na końcu napis.
            3. Zerwij flizelinę i zaprasuj haft od lewej strony na ręczniku.
            """, [body]);
        Step(p, "Kieszeń i boki", """
            1. Kieszeń wewnętrzną podwiń u góry 2 × 1 cm, resztę brzegów zaprasuj na 1 cm, przyszyj do jednej ścianki podszewki.
            2. Złóż ścianki canvasu prawymi stronami i zszyj boki oraz dno, **bez narożników**. Rozprasuj.
            3. Narożniki: rozłóż róg tak, żeby szew boku leżał na szwie dna, i zszyj w poprzek – powstaje płaskie dno.
            4. Tak samo zszyj podszewkę, zostawiając w dnie **otwór 12 cm** do wywrócenia.
            """, [body, lining, pocket], [s1, s1b, s2, s3, s3b])
            .Seam(p, s1, "Ścianki prawymi stronami – boki")
            .Seam(p, s3, "Narożnik dna zszyty w poprzek");
        Step(p, "Uchwyty", """
            1. Złóż uchwyt wzdłuż na pół i zaprasuj, rozłóż i zagnij oba brzegi do środkowego zgięcia, złóż znów na pół – 4 warstwy.
            2. Przestebnuj **2 mm od obu krawędzi**.
            3. Przypnij końce uchwytów do górnej krawędzi canvasu, 9 cm od boków, uchwyty skierowane w dół.
            """, [handle])
            .Stitched("Uchwyt – stebnowanie obu krawędzi", handle, "right", StitchStyles.Edgestitch, "B", "D")
            .Section(SectionTypes.Strap, "Uchwyt złożony na 4")
            .Pose(handle, lift: 6);
        Step(p, "Łączenie z podszewką", """
            1. Włóż torbę z canvasu (prawą stroną na zewnątrz) do podszewki (lewą stroną na zewnątrz) – prawe strony do siebie.
            2. Zszyj górne krawędzie na 1 cm, łapiąc uchwyty. Obłożenie z canvasu zawinie się do środka na 3 cm.
            3. Wywróć przez otwór w podszewce, zaszyj otwór na maszynie przy brzegu.
            4. Wciśnij podszewkę do środka, zaprasuj górę i przestebnuj 3 mm oraz 3,5 cm od góry.
            5. Uchwyty dodatkowo przeszyj w kwadrat z krzyżykiem.
            """, [body, lining, handle])
            .Section(SectionTypes.Enclosed, "Górna krawędź – canvas i podszewka")
            .Machine("straight", 3.5, 0, "100/16 jeans", "standardowa", "Szyj powoli przez uchwyty");
        return p;
    }

    // ------------------------------------------------------------------ 19. scarf

    public static Project Scarf()
    {
        var p = New("Szalik z frędzlami", "Akcesoria", "unisex", 1,
            "Ciepły szalik z wełny w kratę z frędzlami na końcach i haftowanym monogramem.",
            """
            # Szalik z frędzlami

            Najszybszy projekt: prostokąt z **wełny w kratę**, końce wystrzępione we frędzle,
            w rogu monogram wyhaftowany ściegiem łańcuszkowym.

            ## Materiały
            - wełna lub flanela wełniana: pas na całą długość, dłuższy o 2 × 8 cm na frędzle.
            """);
        Mat(p, "wool", "Wełna w kratę", FabricTypes.Wool, "#7C1F2A", 300, "checks", "#1D2A3A");
        p.ThreadColor = "#7C1F2A";
        Vars(p, ("scarfW", "28", "Szerokość"), ("scarfL", "150", "Długość bez frędzli"));
        var scarf = Rect(p, "scarf", "Szalik", "wool", "scarfW", "scarfL").Allowance("0.5").Sa("A", "0").Sa("C", "0")
            .Place("neck");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Fringe, scarf.Id, "0", "scarfL", "scarfW", "scarfL", size: 8, color: "#7C1F2A", finish: "fabric", name: "Frędzle dół").CutLength = "0";
        ProjectEditor.AddAccessory(p, AccessoryTypes.Fringe, scarf.Id, "scarfW", "0", "0", "0", size: 8, color: "#7C1F2A", finish: "fabric", name: "Frędzle góra").CutLength = "0";
        Text(p, scarf, "JK", 3, scarf.Piece.Points.Count > 0 ? 136 : 136, 5, "#E8D9A8", "chain", 1.2);
        Step(p, "Przygotowanie", """
            1. Wytnij szalik **dokładnie wzdłuż nitki** – wyciągnij jedną nitkę wątku i tnij wzdłuż powstałej linii.
               Inaczej frędzle będą nierówne.
            2. Krata powinna być symetryczna: środek szalika na środku pionowego paska.
            """, [scarf])
            .Cutting("wool", "Szalik z pojedynczej warstwy");
        Step(p, "Obrębienie długich brzegów", """
            1. Podwiń długie brzegi 5 mm, potem jeszcze 5 mm, zaprasuj parą.
            2. Przestebnuj 3 mm od brzegu nicią w kolorze dominującym kraty.
            3. Krótkie brzegi przeszyj **ściegiem prostym 8 cm od końca** – to granica frędzli, szew nie pozwoli
               tkaninie się dalej pruć.
            """, [scarf])
            .Section(SectionTypes.DoubleFoldHem, "Wąskie obrębienie 2 × 5 mm")
            .Stitched("Długie brzegi i linie frędzli", scarf, "right", StitchStyles.Edgestitch, "B", "D")
            .Machine("straight", 2.5, 0, "80/12 universal", "standardowa");
        Step(p, "Frędzle", """
            1. Od końca szalika wyciągaj nitki wątku jedna po drugiej, aż do linii przeszycia.
            2. Podziel osnowę na pęczki po 8 nitek, skręć dwa sąsiednie pęczki w tę samą stronę,
               a potem razem w przeciwną – i zawiąż węzeł.
            3. Przytnij frędzle na równo, zaparuj.
            """, [scarf]);
        Step(p, "Monogram", """
            Wyhaftuj monogram ściegiem łańcuszkowym w rogu szalika, 10 cm nad frędzlami.
            Pod spód podłóż rozpuszczalną flizelinę, po haftowaniu wypłucz ją w letniej wodzie.
            """, [scarf]);
        return p;
    }

    // ------------------------------------------------------------------ 20. kids T-shirt with embroidery

    public static Project KidsTee()
    {
        var p = New("Koszulka dziecięca z rakietą", "Dzieci", "kids", 2,
            "Koszulka dla 8-latka z wyhaftowaną rakietą, gwiazdkami i imieniem.",
            """
            # Koszulka dziecięca z haftem

            T-shirt dla dziecka (domyślnie dla 8-latka, wzrost 128 cm; rozmiary 104–140) z kolorowym **haftem rakiety** z gwiazdkami
            i imieniem na plecach. Imię zmienisz w zakładce *Wykrój* (narzędzie haft) albo przez agenta AI.

            ## Materiały
            - jersey, ściągacz, mulina w 4 kolorach, flizelina zrywalna.
            """);
        Mat(p, "jersey", "Jersey żółty", FabricTypes.Jersey, "#F2C94C", 170, foldedToMiddle: true);
        Mat(p, "rib", "Ściągacz granatowy", FabricTypes.Knit, "#1F3A68", 220);
        Sizes(p, "104", "116", "128", "140");
        p.ThreadColor = "#1F3A68";
        Vars(p,
            ("q", "chest/4 + 3", "Ćwiartka obwodu"),
            ("length", "height*0.36", "Długość"),
            ("neckW", "neck/6 + 2.7", "Dekolt (głowa dziecka jest duża, musi przejść przez ściągacz)"),
            ("armDepth", "chest/8 + 10", "Pacha"),
            ("sw", "upperArm + 7", "Rękaw"),
            ("capX", Blocks.CapTop("sw", "front.SH.len", "back.SH.len"), "Szczyt główki od tylnej pachy"),
            ("capH", Blocks.CapHeight("back.SH.len"), "Wysokość główki dopasowana do podkroju"),
            ("sleeveLen", "capH + 5", "Długość rękawa"),
            ("hemW", "sw - 3", "Dół rękawa"));
        var front = Bodice(p, "front", "Przód", "jersey", new BodiceOptions { NeckDepth = "neckW + 3", ShoulderLen = "shoulder - 0.5", HemFlare = "0.5" }).Allowance("1").Sa("CN", "0.7").Sa("HS", "2")
            // a rounder neckline than usual: this one is deep, and with long handles its sides would run almost straight, like a V
            .Pt("nc", "NS.x*0.78", "CN.y", true).Pt("ns", $"NS.x - CN.y*0.4*tan({FrontShoulderAngle})", "CN.y*0.4", true);
        var back = Bodice(p, "back", "Tył", "jersey", new BodiceOptions { NeckDepth = "1.5", ShoulderLen = "shoulder - 0.5", HemFlare = "0.5", Back = true }).Allowance("1").Sa("CN", "0.7").Sa("HS", "2");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "jersey").Allowance("1").Sa("WR", "2");
        ArmholeNotches(p, front, back, sleeve);
        var band = Rect(p, "band", "Ściągacz", "rib", $"{Len(("front", "CN"), ("back", "CN"))}*2*0.9", "4.5", "collar").Allowance("0.7");
        band.Piece.Placement.Folded = true;
        BandNotches(band, "A", "D", "band.B.x/4", "band.B.x/2", "band.B.x*0.75");
        // rocket (centre front at x = 0: draw the right half and mirror)
        Stroke(p, front, "Rakieta – kadłub", "#E74C3C", "fill", 1.5, true, 0, 12, 2, 15, 2.2, 22, 0, 22, -2.2, 22, -2, 15);
        Stroke(p, front, "Rakieta – okienko", "#5DADE2", "satin", 1.2, true, Circle(0, 17, 0.9, 12));
        Stroke(p, front, "Rakieta – lotki", "#1F3A68", "fill", 1.5, true, 2.2, 19.5, 4, 23, 2.2, 22);
        Stroke(p, front, "Rakieta – lotki 2", "#1F3A68", "fill", 1.5, true, -2.2, 19.5, -4, 23, -2.2, 22);
        Stroke(p, front, "Płomień", "#F39C12", "satin", 1.5, false, -1, 22.5, 0, 26, 1, 22.5);
        Stroke(p, front, "Gwiazdka 1", "#FFFFFF", "satin", 1, true, Star(-7, 14, 1.4));
        Stroke(p, front, "Gwiazdka 2", "#FFFFFF", "satin", 1, true, Star(6.5, 12, 1));
        Stroke(p, front, "Gwiazdka 3", "#FFFFFF", "french-knot", 1.5, false, -5, 24, -5.2, 24.2);
        Text(p, back, "OLEK", 2, 8, 3, "#1F3A68", "satin", 1.8);
        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = SewMany(p, "Ściągacz", [(band, "A")], [(front, "CN"), (back, "CN")], "-10%");
        var s3 = Sew(p, sleeve, "CT", front, "SH", "Rękawy – przód");
        var s3b = Sew(p, sleeve, "L", back, "SH", "Rękawy – tył");
        var s4 = Sew(p, front, "AP", back, "AP", "Boki");
        Step(p, "Krojenie", """
            1. Złóż oba brzegi jerseyu do środka, prawą stroną do wewnątrz, tak żeby się spotkały – powstaną **dwa złożenia**.
               Do jednego przyłóż przód, do drugiego tył. Rękawy wytnij w parze.
            2. Ściągacz tnij z rozciągliwością wzdłuż paska.
            3. Zaznacz położenie haftu na przodzie (rakieta) i na plecach (imię).
            """, [front, back, sleeve, band])
            .Cutting("jersey", "Układ na jerseyu z dwoma złożeniami")
            .Machine("overlock", 2.5, 4, "75/11 stretch", "standardowa", "Transport różnicowy 1,3");
        Step(p, "Haft", """
            1. Podklej pod przód flizelinę zrywalną, na wierzch rozpuszczalną folię.
            2. Wyhaftuj rakietę: **najpierw wypełnienia**, potem kontury, na końcu gwiazdki.
            3. Imię na plecach wyhaftuj ściegiem satynowym.
            4. Zerwij flizelinę i zaprasuj haft od lewej strony na ręczniku – haft nie spłaszczy się.
            """, [front, back]).Pose(back, rotY: 180);
        Step(p, "Ramiona i ściągacz", """
            1. Zszyj ramiona prawymi stronami owerlokiem.
            2. Ściągacz zszyj w obwód, złóż na pół wzdłuż. Nacięcia dzielą go na ćwiartki – podziel tak samo dekolt.
            3. Przyszyj do dekoltu na 0,7 cm, **lekko naciągając ściągacz**; naddatki do koszulki, przestebnuj podwójną igłą.
            """, [front, back, band], [s1, s2])
            .Seam(p, s1, "Ramiona prawymi stronami")
            .Section(SectionTypes.FoldedBand, "Ściągacz – przekrój");
        Step(p, "Rękawy i boki", """
            1. Wszyj rękawy na płasko, środek główki do szwu ramienia.
            2. Zszyj boki z rękawami jednym szwem.
            """, [front, back, sleeve], [s3, s3b, s4])
            .Seams(p, "Rękaw do podkroju", s3)
            .Seams(p, "Boki", s4);
        Step(p, "Dół", """
            Podwiń dół koszulki i rękawy na 2 cm, przeszyj podwójną igłą. Dzieci szybko rosną – możesz podwinąć
            rękawy podwójnie na 4 cm i później je wydłużyć.
            """, [front, back, sleeve])
            .Section(SectionTypes.SingleFoldHem, "Podwinięcie z dwuigłą");
        return p;
    }
}

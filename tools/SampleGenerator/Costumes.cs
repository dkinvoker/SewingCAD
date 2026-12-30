using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;
using static SewingCAD.Core.Editing.Blocks;
using static SampleGenerator.Kit;

namespace SampleGenerator;

/// <summary>Costumes, summer clothes and a Christmas decoration.</summary>
public static partial class Samples
{
    // ------------------------------------------------------------------ 21. wizard robe

    public static Project WizardRobe()
    {
        var p = New("Toga czarodzieja", "Kostiumy", "men", 3,
            "Długa, rozpinana toga na imprezę w stylu szkoły magii: spiczasty kaptur, szerokie rękawy, kolorowa lamówka, haftowany herb i kieszeń na różdżkę.",
            """
            # Toga czarodzieja

            Toga ucznia **szkoły magii** na imprezę tematyczną, bal przebierańców albo Halloween. Jest długa do kostek,
            otwarta z przodu, z wielkim spiczastym kapturem na kolorowej podszewce i rękawami rozszerzanymi jak dzwon.
            Krój jest luźny i wybacza błędy – nie ma zamków, dziurek ani ściągaczy.

            ## Materiały
            - czarna gabardyna, wełna kostiumowa lub matowa tkanina zasłonowa 200–260 g/m²,
            - satyna w kolorze twojego domu na listwy przodu i podszewkę kaptura,
            - 1 ozdobna zapinka lub duża haftka, taśma ozdobna 2 cm na rękawy i brzeg kaptura,
            - mulina na herb i flizelina zrywalna, 0,5 m flizeliny do listew.

            ## Wybierz kolory domu
            Zmień kolor satyny w zakładce *Materiały*, a kolor taśmy i herbu w zakładce *Wykrój*:

            - **szkarłat i złoto** (tak jest w projekcie),
            - **butelkowa zieleń i srebro**,
            - **granat i brąz**,
            - **żółć i czerń**.

            Prążkowany szalik do kompletu uszyjesz z przykładu *Szalik z frędzlami*: zmień kratę na paski.

            ## Parametry
            - `length` – długość od podstawy szyi. Skróć ją tak, żeby dół kończył się **5 cm nad podłogą**, inaczej łatwo
              przydepnąć togę na schodach.
            - `flare` – poszerzenie dołu w każdym boku.
            - `bell` – o ile dół rękawa jest szerszy od góry.
            - `hoodTip` – jak długi jest szpic kaptura.

            > Bezpieczeństwo: szerokie rękawy trzymaj z dala od świec i kuchenki.
            """);
        Mat(p, "wool", "Gabardyna czarna", FabricTypes.Wool, "#24222B", 230);
        Mat(p, "satin", "Satyna szkarłatna", FabricTypes.Satin, "#8E1524", 110);
        p.ThreadColor = "#24222B";
        const string gold = "#D9A62E";
        Sizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("ease", "7", "Luz na ćwiartkę obwodu"),
            ("q", "chest/4 + ease", "Ćwiartka obwodu z luzem"),
            ("length", "height*0.74", "Długość od podstawy szyi do kostek"),
            ("flare", "12", "Poszerzenie dołu w każdym boku"),
            ("neckW", "neck/6 + 2.5", "Połowa szerokości dekoltu"),
            ("vDepth", "neckW + 8", "Głębokość dekoltu V"),
            ("bandW", "5", "Szerokość listwy przodu"),
            ("armDepth", "chest/8 + 16.5", "Głębokość pachy"),
            ("sw", "upperArm + 14", "Szerokość rękawa"),
            ("capX", CapTop("sw", "front.SH.len", "back.SH.len"), "Szczyt główki od tylnej pachy"),
            ("capH", CapHeight("back.SH.len"), "Wysokość główki dopasowana do podkroju"),
            ("sleeveLen", "armLength + 1", "Długość rękawa"),
            ("bell", "14", "Poszerzenie dołu rękawa"),
            ("hemW", "sw + bell", "Szerokość dołu rękawa"),
            ("neckHalf", Len(("band", "T0"), ("front", "CN"), ("back", "CN")), "Połowa dekoltu"),
            ("hoodH", "head*0.66", "Wysokość kaptura"),
            ("hoodTip", "12", "Długość szpica kaptura"));

        // the V neckline is one straight line shared by the band and the front
        var front = Piece(p, "front", "Przód", "wool")
            .Pt("CN", "bandW", "vDepth*(1 - bandW/neckW)").Pt("NS", "neckW", "0").Pt("SH", $"NS.x + (shoulder + 1.5)*cos({FrontShoulderAngle})", $"(shoulder + 1.5)*sin({FrontShoulderAngle})")
            .Pt("AP", "q", "armDepth").Pt("HS", "back.HS.x", "back.HS.y").Pt("CH", "bandW", "length + 2")
            .Outline("CN", "NS", "SH", "AP", "HS", "CH").Armhole("SH", FrontShoulderAngle, back: false).Hem("HS", "AP", "CH")
            .Label("CN", "dekolt").Label("NS", "ramię").Label("SH", "pacha").Label("AP", "bok").Label("CH", "szew listwy")
            .Allowance("1.5").Sa("CN", "1").Sa("HS", "4", "dół")
            .Notch("AP").Grain("q*0.5", "armDepth", "length - 10").Cut(2, pair: true).Place("front", offset: 6.5);
        var band = Piece(p, "band", "Listwa przodu", "satin")
            .Pt("T0", "0", "vDepth").Pt("T1", "bandW", "front.CN.y").Pt("B1", "bandW", "length + 2").Pt("B0", "0", "length + 2")
            .Outline("T0", "T1", "B1", "B0")
            .Label("T0", "dekolt").Label("T1", "szew listwy").Label("B1", "dół").Label("B0", "krawędź przodu")
            .Allowance("1.5").Sa("T0", "1").Sa("B0", "1").Grain("bandW/2", "vDepth + 5", "length - 10").Cut(4, pair: true).Place("front", offset: 1.5)
            .Note("2 × wierzch z flizeliną i 2 × spód.");
        var back = Bodice(p, "back", "Tył", "wool", new BodiceOptions { NeckDepth = "2", ShoulderLen = "shoulder + 1.5", HemFlare = "flare", Tail = "2", Back = true })
            .Allowance("1.5").Sa("CN", "1").Sa("HS", "4", "dół");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "wool").Allowance("1.5").Sa("WR", "4", "dół");
        ArmholeNotches(p, front, back, sleeve);
        PieceBuilder Hood(string id, string name, string material) =>
            Piece(p, id, name, material)
                .Pt("FT", "0", "0").Pt("FN", "0", "hoodH").Pt("BN", "neckHalf", "hoodH - 1").Pt("PT", "neckHalf + hoodTip", "hoodH*0.12")
                .Pt("n1", "neckHalf*0.5", "hoodH + 1", true).Pt("b1", "neckHalf + 0.5", "hoodH*0.55", true)
                .Pt("t1", "neckHalf*0.6", "-1.5", true)
                .Outline("FT", "FN", "BN", "PT").Q("FN", "n1").Q("BN", "b1").Q("PT", "t1")
                .Label("FT", "przód kaptura").Label("FN", "dekolt").Label("BN", "szew tyłu").Label("PT", "szew góry")
                .Grain("neckHalf*0.45", "5", "hoodH - 5").Cut(2, pair: true).Allowance("1");
        var hood = Hood("hood", "Kaptur", "wool").Place("hood");
        var hoodLining = Hood("hoodLining", "Podszewka kaptura", "satin").Place("flat");
        var wand = Rect(p, "wandPocket", "Kieszeń na różdżkę", "satin", "7", "36").Allowance("1").Sa("A", "3", "wejście")
            .Note("Naszyta od środka na lewym przodzie, pod pachą. Zmieści różdżkę do 38 cm.");

        ProjectEditor.AddAccessory(p, AccessoryTypes.Clip, band.Id, "1", "vDepth + 1.5", size: 3, color: gold, finish: "metal", name: "Zapinka");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Ribbon, sleeve.Id, "WL.x + 1", "sleeveLen - 4", "WR.x - 1", "sleeveLen - 4", size: 2, color: gold, finish: "fabric", name: "Taśma rękawa").Sets = 2;
        ProjectEditor.AddAccessory(p, AccessoryTypes.Ribbon, hood.Id, "1.5", "0.5", "1.5", "hoodH", size: 2, color: gold, finish: "fabric", name: "Taśma kaptura").CutLength = "2*hoodH + 2";
        // crest on the left chest: shield, moon and stars, a wand
        Stroke(p, front, "Herb – tarcza", "#8E1524", "fill", 1.5, true, 8, 22, 16, 22, 16, 28, 14.6, 31, 12, 33, 9.4, 31, 8, 28);
        Stroke(p, front, "Herb – obwódka", gold, "satin", 2.5, true, 8, 22, 16, 22, 16, 28, 14.6, 31, 12, 33, 9.4, 31, 8, 28);
        Stroke(p, front, "Herb – różdżka", "#F3E3B3", "satin", 2.5, false, 9.8, 30, 13.6, 25.6);
        Stroke(p, front, "Herb – gwiazda", gold, "satin", 1.4, true, Star(14, 25, 1.2));
        Stroke(p, front, "Herb – gwiazdka", gold, "satin", 1, true, Star(10, 24.4, 0.8));
        Stroke(p, front, "Herb – iskry", "#F3E3B3", "french-knot", 1.4, false, 11.9, 24, 12, 24.1);

        var sBand = Sew(p, band, "T1", front, "CH", "Listwa przodu");
        var sShoulder = Sew(p, front, "NS", back, "NS", "Ramiona");
        var sHoodBack = Sew(p, hood, "BN", hood, "BN", "Tył kaptura");
        var sHoodTop = Sew(p, hood, "PT", hood, "PT", "Góra kaptura");
        var sHood = SewMany(p, "Kaptur do dekoltu", [(hood, "FN")], [(band, "T0"), (front, "CN"), (back, "CN")]);
        var sCap = Sew(p, sleeve, "CT", front, "SH", "Rękawy – przód");
        var sCapB = Sew(p, sleeve, "L", back, "SH", "Rękawy – tył");
        var sSide = Sew(p, front, "AP", back, "AP", "Boki");
        var sSleeve = Sew(p, sleeve, "R", sleeve, "WL", "Szew rękawa");

        Step(p, "Krojenie", """
            1. Uprasuj tkaniny. Gabardynę rozłóż **w jednej warstwie**, prawą stroną do góry. Tył odrysuj w całości: najpierw jedną
               połowę, potem odbij wykrój lustrzanie względem linii środka i dorysuj drugą.
            2. Przody, rękawy i kaptur odrysuj po dwa razy, drugi raz w lustrzanym odbiciu (odwróć wykrój na drugą stronę). Toga jest długa – jeśli stół jest za krótki, krój na podłodze.
            3. Z satyny wytnij 4 listwy, podszewkę kaptura i kieszeń na różdżkę. Satyna się ślizga: przypnij ją do papieru
               i tnij razem z nim.
            4. Na dwie listwy (wierzchnie) naprasuj flizelinę. Dzięki niej przód wisi prosto i się nie faluje.
            5. Obrzuć brzegi gabardyny zygzakiem lub owerlokiem.
            """, [front, back, sleeve, hood, band, hoodLining, wand])
            .Cutting("wool", "Układ na czarnej tkaninie w jednej warstwie")
            .Cutting("satin", "Satyna: listwy, podszewka kaptura i kieszeń")
            .Machine("straight", 2.8, 0, "80/12 universal", "standardowa", "Do satyny igła 70/10 microtex");
        Step(p, "Haft herbu", """
            Herb haftuje się **na płaskim przodzie, zanim cokolwiek zszyjesz**.

            1. Przenieś rysunek na lewy przód (kreda albo papier rozpuszczalny). Od spodu podłóż flizelinę zrywalną.
            2. Wypełnij tarczę szkarłatem, potem wyhaftuj różdżkę i gwiazdy, a na końcu złotą obwódkę – zakryje brzegi.
            3. Zerwij flizelinę i zaprasuj haft od lewej strony na ręczniku.

            > Nie haftujesz? Wytnij tarczę z filcu, naprasuj gwiazdki z folii termoprzylepnej i przyszyj ją zygzakiem.
            """, [front])
            .Flat("Położenie herbu na lewym przodzie", (front, "right"));
        Step(p, "Kieszeń na różdżkę", """
            1. Górę kieszeni podwiń 1 cm i jeszcze 2 cm, przestebnuj. Pozostałe brzegi zaprasuj na 1 cm.
            2. Połóż kieszeń na **lewej stronie** lewego przodu, 4 cm od boku, wejściem na wysokości talii.
            3. Przyszyj boki i dół 2 mm od brzegu, złap tylko pojedyncze nitki wierzchu albo użyj czarnej nici.
            4. Na dole przeszyj dwa razy – tam różdżka naciska najmocniej.
            """, [front, wand])
            .Stitched("Przyszycie kieszeni 2 mm od brzegu", wand, "right", StitchStyles.Edgestitch, "B", "C", "D")
            .Pose(front, rotY: 180);
        Step(p, "Listwy przodu", """
            1. Wierzchnią listwę przyłóż do krawędzi przodu prawymi stronami i zszyj na 1,5 cm. Naddatki zaprasuj na listwę.
            2. Spodnią listwę połóż na wierzchniej prawymi stronami i zszyj **krawędź przodu** na 1 cm.
            3. Przytnij naddatki do 5 mm, wywróć i zaprasuj tak, żeby szew leżał dokładnie na krawędzi.
            4. Wolny brzeg spodniej listwy podwiń na 1,5 cm, zakryj nim szew i przyszyj ręcznie albo „w szew” od prawej strony.
            """, [front, band], [sBand])
            .Seam(p, sBand, "Listwa na krawędzi przodu, prawymi stronami")
            .Section(SectionTypes.PlacketBand, "Listwa zakrywa szew od środka");
        Step(p, "Ramiona i rękawy", """
            1. Zszyj ramiona prawymi stronami do siebie i rozprasuj szwy.
            2. Naszyj ozdobną taśmę na płaskie rękawy, 4 cm nad linią dołu – teraz jest to łatwe, po zszyciu rękawa już nie.
            3. Rozłóż togę na płasko. Środek główki rękawa przypnij do szwu ramienia, końce główki do końców podkroju.
            4. Wszyj oba rękawy, naddatki zaprasuj w stronę rękawa.
            """, [front, back, sleeve], [sShoulder, sCap, sCapB])
            .Seam(p, sShoulder, "Ramiona prawymi stronami")
            .Seams(p, "Rękaw do podkroju – środek główki przy szwie ramienia", sCap)
            .Section(SectionTypes.PlainSeamOpen, "Szew ramienia rozprasowany");
        Step(p, "Kaptur ze szpicem", """
            1. Zszyj obie części kaptura prawymi stronami: najpierw tył od dekoltu do szpica, potem górę od szpica do przodu.
               W szpicu **zrób jeden ścieg w poprzek** – czubek będzie ostrzejszy i się nie zgrubi.
            2. Przytnij naddatki przy szpicu do 3 mm. Tak samo zszyj podszewkę z satyny.
            3. Włóż kaptur w podszewkę prawymi stronami do siebie i zszyj brzeg przy twarzy.
            4. Wywróć, wypchnij szpic tępym ołówkiem, zaprasuj i przestebnuj brzeg 6 mm.
            5. Naszyj taśmę wzdłuż brzegu. Dolne krawędzie kaptura i podszewki sfastryguj razem.
            """, [hood, hoodLining], [sHoodBack, sHoodTop])
            .Seams(p, "Dwie części kaptura – tył i góra", sHoodBack, sHoodTop)
            .Section(SectionTypes.Enclosed, "Brzeg kaptura – wierzch i podszewka");
        Step(p, "Kaptur do dekoltu", """
            1. Przypnij środek tyłu kaptura do środka tyłu togi, a przednie brzegi kaptura do **krawędzi listew**.
            2. Dopasuj szwy ramion, resztę rozłóż równo i zszyj na 1 cm.
            3. Natnij naddatek na zaokrągleniu tyłu co 1,5 cm.
            4. Zakryj szew tasiemką bawełnianą i przestebnuj obie jej krawędzie – kaptur jest ciężki i ciągnie dekolt.
            """, [hood, band, front, back], [sHood])
            .Seam(p, sHood, "Kaptur do listwy, przodu i tyłu")
            .Pose(hood, rotX: -10, lift: 8);
        Step(p, "Boki", """
            1. Złóż togę prawymi stronami do siebie. Najpierw przypnij miejsce, w którym **spotykają się szwy pod pachą**.
            2. Zszyj jednym szwem: od dołu rękawa, przez pachę, do dołu togi.
            3. Pod pachą przeszyj jeszcze raz 2 mm obok i natnij naddatek, żeby szew nie ciągnął.
            4. Rozprasuj szwy.
            """, [front, back, sleeve], [sSide, sSleeve])
            .Seams(p, "Boki – przód na tyle", sSide)
            .Seams(p, "Szew rękawa", sSleeve);
        Step(p, "Dół i zapinka", """
            1. Powieś togę na wieszaku **na całą noc**. Ukośne boki się wyciągną i dopiero wtedy warto równać dół.
            2. Załóż ją i poproś kogoś o zaznaczenie dołu w równej odległości od podłogi.
            3. Podwiń dół i rękawy 1 + 3 cm. Na łukach zmarszcz lekko naddatek, zaprasuj i podszyj ściegiem krytym.
            4. Przyszyj zapinkę na listwach, 1,5 cm pod dekoltem.
            5. Różdżka do kieszeni i gotowe!
            """, [front, back, sleeve, band])
            .Section(SectionTypes.DoubleFoldHem, "Podwinięcie dołu 1 + 3 cm")
            .Machine("blind-hem", 2.5, 2, "80/12 universal", "do ściegu krytego", "Możesz też podszyć ręcznie");
        var bandFuse = FuseCopy(p, "bandFuse", band, "Flizelina listwy");
        bandFuse.Cut(2, pair: true);
        Interfacing(p, bandFuse);
        return p;
    }

    // ------------------------------------------------------------------ 22. linen shirt with a stand collar

    public static Project Kurta()
    {
        var p = New("Lniana koszula ze stójką", "Koszule", "men", 3,
            "Długa, wkładana przez głowę koszula z lnu: stójka, krótka listwa z haftem i rozporki po bokach.",
            """
            # Lniana koszula ze stójką

            Przewiewna koszula na lato, wzorowana na indyjskiej **kurcie**. Wkłada się ją przez głowę, więc zamiast długiej
            listwy ma krótkie rozcięcie na trzy guziki. To dobry krok pośredni między T-shirtem a klasyczną koszulą:
            uczysz się stójki i listwy, a nie musisz szyć karczka ani mankietów.

            ## Materiały
            - len 150–190 g/m²,
            - flizelina klejowa do stójki i listew, 3 drewniane guziki 12 mm, mulina granatowa.

            ## Parametry
            - `ease` – luz na ćwiartkę obwodu. Len się nie rozciąga, nie schodź poniżej 4 cm.
            - `length` – długość od podstawy szyi, domyślnie do połowy uda.
            - `slit` – wysokość rozporków po bokach.
            - `opening` – długość rozcięcia pod szyją. Sprawdź, czy przechodzi głowa.
            """);
        Mat(p, "linen", "Len naturalny", FabricTypes.Linen, "#E4DCC8", 170);
        p.ThreadColor = "#CFC4A8";
        const string navy = "#27406B";
        Sizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("ease", "5", "Luz na ćwiartkę obwodu"),
            ("q", "chest/4 + ease", "Ćwiartka obwodu z luzem"),
            ("length", "height*0.47", "Długość od podstawy szyi"),
            ("slit", "14", "Wysokość rozporka bocznego"),
            ("opening", "22", "Długość rozcięcia pod szyją"),
            ("neckW", "neck/6 + 1", "Połowa szerokości dekoltu"),
            ("armDepth", "chest/8 + 14", "Głębokość pachy"),
            ("sw", "upperArm + 9", "Szerokość rękawa"),
            ("capX", CapTop("sw", "front.SH.len", "back.SH.len"), "Szczyt główki od tylnej pachy"),
            ("capH", CapHeight("back.SH.len"), "Wysokość główki dopasowana do podkroju"),
            ("sleeveLen", "armLength + 1", "Długość rękawa"),
            ("hemW", "wrist + 10", "Szerokość dołu rękawa"));
        var front = Bodice(p, "front", "Przód", "linen", new BodiceOptions { NeckDepth = "neckW + 1", HemFlare = "2", ShoulderLen = "shoulder + 0.5" })
            .Allowance("1.5").Sa("CN", "1").Sa("HS", "3", "dół")
            .Pt("P1", "0", "CN.y").Pt("P2", "0", "CN.y + opening").Line("P1", "P2", "rozcięcie listwy")
            .Pt("P3", "1.5", "CN.y").Pt("P4", "1.5", "P2.y").Line("P3", "P4", "szew listwy")
            .Pt("SL", "AP.x + (HS.x - AP.x)*(HS.y - slit - AP.y)/(HS.y - AP.y)", "HS.y - slit").Notch("SL");
        var back = Bodice(p, "back", "Tył", "linen", new BodiceOptions { NeckDepth = "2", HemFlare = "2", ShoulderLen = "shoulder + 0.5", Back = true })
            .Allowance("1.5").Sa("CN", "1").Sa("HS", "3", "dół")
            .Pt("SL", "AP.x + (HS.x - AP.x)*(HS.y - slit - AP.y)/(HS.y - AP.y)", "HS.y - slit").Notch("SL");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "linen").Allowance("1.5").Sa("WR", "3", "dół");
        ArmholeNotches(p, front, back, sleeve);
        var collar = Rect(p, "collar", "Stójka", "linen", $"{Len(("front", "CN"), ("back", "CN"))}*2 + 3", "3.5", "collar").Cut(2).Allowance("1")
            .Note("Obwód dekoltu i 2 × 1,5 cm na zachodzące na siebie listwy. Flizelina na wierzchnią część, rogi możesz zaokrąglić.");
        BandNotches(collar, "C", null, "1.5", "M1.x + front.CN.len", "collar.B.x/2", "collar.B.x - M2.x", "collar.B.x - 1.5");
        var placket = Rect(p, "placket", "Listwa", "linen", "6", "opening + 3").Cut(2).Allowance("1").Note("Złożona wzdłuż ma 3 cm szerokości, tyle co okienko w przodzie.");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, front.Id, "0", "CN.y + 3", "0", "CN.y + opening - 4", count: 3, size: 1.2, color: "#8A5A33", finish: "wood", name: "Guziki drewniane");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Label, back.Id, "0", "4.5", size: 3, color: "#27406B", finish: "fabric", name: "Metka", text: "LEN");
        // embroidered border along the opening: a zigzag with knots
        var zig = new List<double>();
        for (var i = 0; i <= 11; i++) zig.AddRange([i % 2 == 0 ? 3 : 4.4, 9 + i * 2]);
        Stroke(p, front, "Haft przy listwie", navy, "chain", 1.4, false, [.. zig]);
        Stroke(p, front, "Haft – linia", navy, "stem", 1, false, 5.4, 9, 5.4, 31);
        for (var i = 0; i < 3; i++) Stroke(p, front, $"Haft – romb {i + 1}", navy, "satin", 1.2, true, 7, 12 + i * 7, 7.9, 13.5 + i * 7, 7, 15 + i * 7, 6.1, 13.5 + i * 7);

        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona", 1);
        var s2 = SewMany(p, "Stójka do dekoltu", [(collar, "C")], [(front, "CN"), (back, "CN")], "3", 1);
        var s3 = Sew(p, sleeve, "CT", front, "SH", "Rękawy – przód", 1);
        var s3b = Sew(p, sleeve, "L", back, "SH", "Rękawy – tył", 1);
        var s4 = Sew(p, front, "AP", back, "AP", "Boki z rozporkami");
        var s5 = Sew(p, sleeve, "R", sleeve, "WL", "Szew rękawa");
        Step(p, "Dekatyzacja i krojenie", """
            1. Wypierz len w 40°C i wyprasuj go **jeszcze wilgotny**. Kurczy się nawet o 5%, a po praniu mięknie.
            2. Rozłóż len **w jednej warstwie**, prawą stroną do góry. Przód i tył odrysuj w całości: najpierw jedną połowę, potem
               odbij wykrój lustrzanie względem linii środka i dorysuj drugą. Rękawy odrysuj dwa razy, drugi w lustrzanym odbiciu.
            3. Nacięciami zaznacz środek główki, środki dekoltu i **początek rozporków** na bokach.
            4. Fastrygą zaznacz linię rozcięcia na środku przodu. Na razie jej nie tnij.
            5. Naprasuj flizelinę na wierzchnią stójkę, obie listwy i pasek 4 cm pod linią rozcięcia.
            """, [front, back, sleeve, collar, placket])
            .Cutting("linen", "Układ na lnie")
            .Machine("straight", 2.5, 0, "80/12 universal", "standardowa", "Żelazko gorące, dużo pary");
        Step(p, "Haft wzdłuż rozcięcia", """
            1. Przerysuj wzór po obu stronach linii rozcięcia, 3 cm od niej – tyle zajmie listwa.
            2. Zygzak wyhaftuj ściegiem łańcuszkowym, linię sznureczkiem, romby ściegiem płaskim. Dwie nitki muliny wystarczą.
            3. Zaprasuj haft od lewej strony na ręczniku.
            """, [front])
            .Flat("Haft leży 3 cm od linii rozcięcia", (front, "right"));
        Step(p, "Listwa", """
            1. Jeden długi brzeg każdej listwy zaprasuj na 1 cm do lewej strony.
            2. Drugi brzeg przyłóż do prawej strony przodu, 0,5 cm od linii rozcięcia, i przyszyj na 1 cm. Szwy biegną wtedy
               **1,5 cm od linii** i muszą skończyć się na tej samej wysokości.
            3. Rozetnij linię między szwami i zakończ ją cięciem w kształcie litery Y, do ostatnich ściegów. Powstaje okienko
               szerokie na 3 cm, czyli na jedną listwę.
            4. Złóż listwy na pół, zakryj szwy zaprasowanym brzegiem i przestebnuj 2 mm od krawędzi.
            5. Lewą listwę połóż na prawej, wsuń końce pod przód i przeszyj dół w kwadrat z krzyżykiem.
            """, [front, placket])
            .Flat("Listwa obok linii rozcięcia", (front, "right"), (placket, "wrong"))
            .Section(SectionTypes.PlacketBand, "Listwa złożona zakrywa szew")
            .Pose(placket, lift: 4);
        Step(p, "Ramiona", """
            1. Zszyj ramiona **lewymi stronami** do siebie na 6 mm, wywróć, zaprasuj i przeszyj drugi raz na 9 mm.
            2. Naddatek połóż na tył i przestebnuj 2 mm od szwu.
            """, [front, back], [s1])
            .Seam(p, s1, "Ramiona – najpierw lewymi stronami")
            .Section(SectionTypes.FrenchSeam, "Szew francuski zamyka strzępiące się brzegi");
        Step(p, "Stójka", """
            1. Dolny brzeg wierzchniej stójki zaprasuj na 1 cm do lewej strony.
            2. Złóż obie części prawymi stronami, zszyj górę i krótkie boki. Przytnij naddatki, rogi zetnij, wywróć.
            3. Spodnią stójkę przypnij do **lewej strony** koszuli: środki tyłu razem, końce równo z krawędziami listew.
               Listwy sięgają 1,5 cm za środek przodu, dlatego stójka jest o 3 cm dłuższa od samego dekoltu. Zszyj.
            4. Naddatki skieruj do góry, zakryj je wierzchnią stójką i przestebnuj całą stójkę dookoła 2 mm od brzegu.
            5. Przyszyj metkę na środku tyłu, tuż pod stójką.
            """, [collar, front, back], [s2])
            .Seam(p, s2, "Stójka do dekoltu, środki dopasowane")
            .Section(SectionTypes.EnclosedInterfaced, "Stójka wywrócona i przestebnowana")
            .Pose(collar, lift: 6);
        Step(p, "Rękawy", """
            1. Przypnij rękaw do podkroju na płasko: środek główki do szwu ramienia, końce do końców podkroju.
            2. Zszyj na 1,5 cm. Naddatek rękawa przytnij do 6 mm, szerszy zawiń na niego i przestebnuj na korpusie.
            """, [sleeve, front, back], [s3, s3b])
            .Seams(p, "Rękaw do podkroju", s3)
            .Section(SectionTypes.FlatFelledSeam, "Szew zakładkowy");
        Step(p, "Boki i rozporki", """
            1. Obrzuć osobno naddatki boków przodu i tyłu.
            2. Zszyj rękaw i bok jednym szwem od nadgarstka **do nacięcia rozporka**. Zakończ kilkoma ściegami wstecz.
            3. Rozprasuj szew. Poniżej nacięcia zaprasuj naddatki tak, jakby szew biegł dalej, i podwiń je 5 mm.
            4. Przestebnuj rozporek 1 cm od krawędzi w kształt odwróconej litery U. Szczyt wzmocnij ryglem.
            """, [front, back, sleeve], [s4, s5])
            .Seams(p, "Boki – szew kończy się przy nacięciu rozporka", s4)
            .Seams(p, "Szew rękawa", s5)
            .Machine("bartack", 0.4, 3, "80/12 universal", "standardowa", "Rygiel na szczycie rozporka");
        Step(p, "Podwinięcia i guziki", """
            1. Podwiń dół przodu i tyłu osobno 1 + 2 cm i przestebnuj. Rogi rozporków zeszyj ręcznie.
            2. Podwiń rękawy 1 + 2 cm.
            3. Na lewej listwie zrób trzy pionowe dziurki, naprzeciw nich przyszyj guziki.
            4. Zaprasuj koszulę wilgotną, z parą.
            """, [front, back, sleeve])
            .Section(SectionTypes.DoubleFoldHem, "Podwinięcie 1 + 2 cm")
            .Machine("buttonhole", 0.4, 4, "80/12 universal", "do dziurek", "Długość dziurki = średnica guzika + 2 mm");
        Interfacing(p, FuseStrip(p, "collarFuse", "Flizelina stójki", $"{collar.Id}.B.x", "3.5"), FuseCopy(p, "placketFuse", placket, "Flizelina listwy"),
            FuseStrip(p, "slitFuse", "Flizelina pod rozcięcie", "4", "opening + 2"));
        return p;
    }

    // ------------------------------------------------------------------ 23. half-circle skirt

    public static Project HalfCircleSkirt()
    {
        var p = New("Spódnica z półkola", "Spódnice", "women", 2,
            "Wirująca spódnica w groszki wyliczona z obwodu talii: bez zaszewek, z paskiem i krytym zamkiem.",
            """
            # Spódnica z półkola

            Lekko retro spódnica, która ładnie faluje i nie ma ani jednej zaszewki. Cały krój to dwa łuki, a program
            liczy je sam: promień talii to `waist / pi`.

            ## Materiały
            - bawełna, wiskoza lub cienka wełna 120–200 g/m². Sztywniejsza tkanina odstaje, lejąca opada miękko,
            - kryty zamek 20 cm, haftka lub guzik, flizelina do paska.

            ## Parametry
            - `skirtLen` – długość od talii do dołu, bez paska.
            - `waistR` – promień łuku talii. Dla spódnicy z pełnego koła wpisz `waist / (2 * pi)` i skrój cztery takie części.

            > Wzór musi pasować do każdego kierunku nitki. Duże kraty i napisy ułożą się na bokach ukośnie.
            """);
        Mat(p, "cotton", "Bawełna w groszki", FabricTypes.Cotton, "#24365E", 145, "dots", "#F5F0E6", folded: true);
        p.ThreadColor = "#24365E";
        Sizes(p, "34", "36", "38", "40", "42", "44", "46", "48", "50", "52");
        Vars(p,
            ("skirtLen", "60", "Długość bez paska"),
            ("waistR", "waist/pi", "Promień łuku talii"),
            ("hemR", "waistR + skirtLen", "Promień dołu"));
        // an eighth of a circle on the fold: circle centre at (0, 0), cubic arcs with the 45° handle length 0.2652 r
        PieceBuilder Panel(string id, string name, bool back) =>
            Piece(p, id, name, "cotton")
                .Pt("W0", "0", "waistR").Pt("WS", "waistR*sin(45)", "waistR*cos(45)").Pt("HM", "hemR*sin(45)", "hemR*cos(45)").Pt("C0", "0", "hemR")
                .Pt("w1", "waistR*0.2652", "waistR", true).Pt("w2", "waistR*0.5196", "waistR*0.8946", true)
                .Pt("h1", "hemR*0.5196", "hemR*0.8946", true).Pt("h2", "hemR*0.2652", "hemR", true)
                .Outline("W0", "WS", "HM", "C0").C("W0", "w1", "w2").C("HM", "h1", "h2").Fold("C0")
                .Label("W0", "talia").Label("WS", "bok").Label("HM", "dół").Allowance("1.5").Sa("W0", "1").Sa("HM", "1.5", "dół")
                .Pt("Z", "WS.x + 20*sin(45)", "WS.y + 20*cos(45)").Notch("Z")
                .Grain("hemR*0.2", "waistR + 8", "hemR - 8").Place(back ? "back" : "front", top: 40);
        var front = Panel("front", "Przód", false);
        var back = Panel("back", "Tył", true);
        var wb = Rect(p, "waistband", "Pasek", "cotton", $"{Len(("front", "W0"), ("back", "W0"))}*2 + 3", "8", "waistband").Allowance("1")
            .Note("Talia i 3 cm zakładki. Flizelina na całość.");
        wb.Piece.Placement.Folded = true;
        BandNotches(wb, "C", null, "3", "M1.x + front.W0.len", "M2.x + front.W0.len", "M3.x + back.W0.len");
        wb.Place("waistband", top: 38);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, front.Id, "WS.x", "WS.y", "Z.x", "Z.y", size: 0.5, color: "#24365E", finish: "plastic", name: "Kryty zamek");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, wb.Id, "1.5", "2", size: 1.8, color: "#F5F0E6", finish: "pearl", name: "Guzik paska");
        var s1 = Sew(p, front, "WS", back, "WS", "Boki");
        var s2 = SewMany(p, "Pasek", [(wb, "C")], [(front, "W0"), (back, "W0")], "3");
        Step(p, "Krojenie łuków", """
            1. Złóż tkaninę wzdłuż prawą stroną do środka i przyłóż środek przodu, a potem tyłu **do złożenia**.
            2. Nie tnij łuku talii „na oko”: każdy dodatkowy centymetr w głąb powiększa talię o ponad 3 cm.
            3. Po wycięciu od razu przeszyj linię talii ściegiem prostym 8 mm od brzegu (**szew podtrzymujący**).
               Łuk biegnie po skosie i bez tego się wyciągnie.
            4. Na pasek naprasuj flizelinę. Obrzuć boki.
            """, [front, back, wb])
            .Cutting("cotton", "Przód, tył i pasek na bawełnie")
            .Stitched("Szew podtrzymujący w talii", front, "right", StitchStyles.Baste, "W0")
            .Machine("straight", 2.5, 0, "80/12 universal", "standardowa", "Do zamka krytego – stopka do zamków krytych");
        Step(p, "Kryty zamek i boki", """
            1. Rozprasuj ząbki zamka letnim żelazkiem.
            2. Przyszyj zamek do **lewego** boku przodu i tyłu, od górnej krawędzi do nacięcia, stopką do zamków krytych.
            3. Zapnij zamek i zszyj resztę lewego boku, od końca zamka do dołu.
            4. Zszyj prawy bok i rozprasuj oba szwy.
            """, [front, back], [s1])
            .Seams(p, "Boki – przód na tyle", s1)
            .Section(SectionTypes.InvisibleZip, "Kryty zamek wszyty w bok")
            .Section(SectionTypes.PlainSeamOpen, "Szew boczny pod zamkiem, rozprasowany");
        Step(p, "Pasek", """
            1. Zaprasuj jeden długi brzeg paska na 1 cm, potem złóż pasek wzdłuż na pół i zaprasuj zagięcie.
            2. Natnij naddatek talii spódnicy co 2 cm, do szwu podtrzymującego – łuk ułoży się w linię prostą.
            3. Przypnij pasek do talii prawymi stronami. Z tyłu zamka zostaw 3 cm zakładki. Zszyj na 1 cm.
            4. Złóż końce paska prawymi stronami, zszyj krótkie boki i wywróć.
            5. Zaprasowanym brzegiem zakryj szew od środka i przeszyj „w szew” od prawej strony. Dodaj dziurkę i guzik.
            """, [wb, front, back], [s2])
            .Seam(p, s2, "Pasek do talii")
            .Section(SectionTypes.WaistBand, "Pasek – przekrój");
        Step(p, "Dół", """
            1. Powieś spódnicę za pasek **na co najmniej dobę**. Części cięte po skosie wydłużą się bardziej niż środek.
            2. Załóż ją i wyrównaj dół, mierząc od podłogi.
            3. Przeszyj 5 mm od brzegu, zaprasuj na tym szwie, podwiń jeszcze raz na 1 cm i przestebnuj.
               Na łuku szerokie podwinięcie by się marszczyło, dlatego jest tak wąskie.
            """, [front, back])
            .Section(SectionTypes.DoubleFoldHem, "Wąskie podwinięcie 0,5 + 1 cm")
            .Stitched("Stebnowanie dołu", front, "right", StitchStyles.Topstitch, "HM");
        Interfacing(p, FuseStrip(p, "bandFuse", "Flizelina paska", $"{wb.Id}.B.x", "8"));
        return p;
    }

    // ------------------------------------------------------------------ 24. superhero cape and mask

    public static Project SuperheroCape()
    {
        var p = New("Peleryna superbohatera z maską", "Kostiumy", "kids", 1,
            "Dwustronna peleryna z błyskawicą i filcowa maska: strój na bal w jedno popołudnie.",
            """
            # Peleryna superbohatera z maską

            Dwustronna **peleryna** zapinana na rzep i **maska** z filcu. Projekt na jedno popołudnie, w którym dziecko może
            samo wybrać kolory i znak na plecach. Rozmiary 104–140.

            ## Materiały
            - satyna w dwóch kolorach (wierzch i podszewka),
            - filc 2 mm na maskę i błyskawicę, gumka 1 cm × 30 cm, rzep 2 × 5 cm.

            ## Bezpieczeństwo
            Zapięcie na **rzep** puszcza samo, gdy peleryna o coś zahaczy. Nie zastępuj go sznurkiem ani wstążką
            wiązaną pod szyją.

            ## Parametry
            `capeL` to długość od szyi. Peleryna powinna kończyć się nad kolanem, żeby nie plątała się przy bieganiu.
            `capeFlare` poszerza dół.
            """);
        Mat(p, "blue", "Satyna niebieska", FabricTypes.Satin, "#1F4FB5", 100, folded: true);
        Mat(p, "red", "Satyna czerwona", FabricTypes.Satin, "#C8202F", 100, folded: true);
        Mat(p, "felt", "Filc żółty", FabricTypes.Fleece, "#F5C400", 250, width: 45);
        p.ThreadColor = "#1F4FB5";
        Sizes(p, "104", "116", "128", "140");
        Vars(p,
            ("neckW", "neck/6 + 1.5", "Połowa szerokości dekoltu"),
            ("capeL", "height*0.5", "Długość od szyi"),
            ("capeFlare", "14", "Poszerzenie dołu"),
            ("tabL", "8", "Długość przodu pod szyją"));
        PieceBuilder Back(string id, string name, string material) =>
            Piece(p, id, name, material)
                .Pt("CN", "0", "1.5").Pt("NS", "neckW", "0").Pt("SH", "NS.x + shoulder + 1", "3").Pt("HS", "SH.x + capeFlare", "capeL").Pt("CH", "0", "capeL + 3")
                .Pt("s1", "SH.x + 2", "capeL*0.4", true).Pt("hc", "HS.x*0.55", "capeL + 3", true)
                .Outline("CN", "NS", "SH", "HS", "CH").Neckline(BackShoulderAngle).Q("SH", "s1").Q("HS", "hc").Fold("CH")
                .Label("CN", "dekolt").Label("NS", "ramię").Label("SH", "bok").Label("HS", "dół")
                .Grain("neckW", "10", "capeL - 6").Allowance("1");
        PieceBuilder Tab(string id, string name, string material) =>
            Piece(p, id, name, material)
                .Pt("CN", "0", "neckW + 1").Pt("NS", "neckW", "0").Pt("SH", "NS.x + shoulder + 1", "3").Pt("CB", "0", "CN.y + tabL")
                .Pt("k1", "SH.x + 0.5", "SH.y + 7", true).Pt("k2", "neckW", "CB.y", true)
                .Outline("CN", "NS", "SH", "CB").Neckline(FrontShoulderAngle).C("SH", "k1", "k2")
                .Label("CN", "dekolt").Label("NS", "ramię").Label("SH", "dolny brzeg").Label("CB", "środek przodu, rzep")
                .Grain("neckW + 2", "3", "9").Cut(2, pair: true).Allowance("1");
        var back = Back("back", "Peleryna", "blue").Place("back");
        var tab = Tab("front", "Przód zapięcia", "blue").Place("front").Sa("CB", "2.5", "środek przodu, rzep");
        var backLining = Back("backLining", "Podszewka peleryny", "red").Place("flat");
        var tabLining = Tab("frontLining", "Podszewka zapięcia", "red").Place("flat").Sa("CB", "2.5", "środek przodu, rzep");
        var mask = Piece(p, "mask", "Maska", "felt")
            .Pt("T", "0", "1").Pt("U", "9.5", "-0.5").Pt("V", "7", "6").Pt("K", "2.2", "7.5").Pt("N", "0", "4.6")
            .Pt("t1", "4.5", "0.8", true).Pt("v1", "9.5", "4", true).Pt("k1", "4.5", "8", true).Pt("n1", "1.4", "4.8", true)
            .Outline("T", "U", "V", "K", "N").Q("T", "t1").Q("U", "v1").Q("V", "k1").Q("K", "n1").Fold("N")
            .Pt("E1", "2.4", "4.2").Pt("E2", "6.4", "3.2").Pt("e1", "4", "2", true).Pt("e2", "5", "5.6", true)
            .Line("E1", "E2", "otwór na oko")
            .Grain("1.2", "1.8", "4.4").Cut(2).Place("flat").Allowance("0").Note("Otwór na oko: owal 4 × 2,5 cm wokół linii. Przymierz przed wycięciem.");
        var bolt = Piece(p, "bolt", "Błyskawica", "felt")
            .Pt("A", "6", "0").Pt("B", "15", "0").Pt("C", "11", "8").Pt("D", "16", "8").Pt("E", "4", "24").Pt("F", "7", "12").Pt("G", "1", "12")
            .Outline("A", "B", "C", "D", "E", "F", "G").Grain("9", "1", "11").Place("flat").Allowance("0");
        // the felt bolt as it looks sewn on the back
        Stroke(p, back, "Błyskawica", "#F5C400", "fill", 1.5, true, -2, 14, 6, 14, 2.5, 22, 7.5, 22, -4.5, 38, -1.5, 26, -7, 26);
        Stroke(p, back, "Błyskawica – obszycie", "#FFFFFF", "satin", 2, true, -2, 14, 6, 14, 2.5, 22, 7.5, 22, -4.5, 38, -1.5, 26, -7, 26);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Patch, tab.Id, "neckW*0.45", "neckW + 4.5", size: 3.5, color: "#F5C400", finish: "fabric", name: "Znaczek na zapięciu", text: "S");
        var s1 = Sew(p, tab, "NS", back, "NS", "Ramiona");
        var s2 = Sew(p, tab, "CB", tab, "CB", "Zapięcie na rzep");
        Step(p, "Krojenie", """
            1. Pelerynę i podszewkę przyłóż do złożenia tkaniny, części zapięcia wytnij w parze z obu kolorów.
            2. Satyna mocno się strzępi – zostaw ją przypiętą do papieru aż do szycia.
            3. Z filcu wytnij błyskawicę i **dwie warstwy maski**. Filc się nie strzępi, więc nie ma naddatków.
            """, [back, tab, backLining, tabLining, mask, bolt])
            .Cutting("blue", "Wierzch")
            .Cutting("felt", "Filc: maska i błyskawica")
            .Machine("straight", 2.5, 0, "70/10 microtex", "standardowa", "Zaczynaj szew na skrawku, żeby maszyna nie wciągnęła satyny");
        Step(p, "Błyskawica", """
            1. Złóż pelerynę na pół, żeby znaleźć środek. Czubek błyskawicy połóż 12 cm pod dekoltem.
            2. Przyklej ją odrobiną kleju do tkanin albo taśmą dwustronną – szpilki marszczą satynę.
            3. Obszyj brzeg gęstym zygzakiem. W rogach zostaw igłę wbitą w filc i dopiero wtedy obróć pracę.

            > Zamiast błyskawicy możesz wyciąć gwiazdę albo pierwszą literę imienia.
            """, [back, bolt])
            .Flat("Błyskawica na środku pleców", (back, "right"), (bolt, "right"))
            .Machine("zigzag", 0.5, 3, "80/12 universal", "do haftu", "Pod satynę podłóż flizelinę zrywalną")
            .Pose(back, rotY: 180);
        Step(p, "Ramiona", """
            1. Przyłóż obie części zapięcia do ramion peleryny prawymi stronami i zszyj na 1 cm.
            2. Rozprasuj szwy letnim żelazkiem. Tak samo zszyj podszewkę.
            3. Na lewy przód zapięcia, ten, który po zapięciu leży na wierzchu, naszyj znaczek, środkiem 3,5 cm pod dekoltem. Zrób to teraz,
               zanim dojdzie podszewka.
            """, [back, tab, backLining, tabLining], [s1])
            .Seam(p, s1, "Ramiona prawymi stronami")
            .Section(SectionTypes.PlainSeamOpen, "Szew rozprasowany");
        Step(p, "Łączenie z podszewką", """
            1. Połóż pelerynę na podszewce prawymi stronami do siebie i przypnij brzegi.
            2. Zszyj **dookoła** na 1 cm: dekolt, przody, boki i dół. Na środku dołu zostaw otwór 12 cm.
            3. Rogi zetnij, a na dekolcie natnij naddatek co 1 cm.
            4. Wywróć przez otwór, wypchnij rogi, zaprasuj i przestebnuj całość 5 mm od brzegu. Szew zamknie też otwór.
            """, [back, tab, backLining, tabLining])
            .Flat("Wierzch i podszewka prawymi stronami do siebie", (back, "right"), (backLining, "wrong"))
            .Section(SectionTypes.Enclosed, "Brzeg z podszewką, przestebnowany");
        Step(p, "Rzep", """
            1. Zaokrąglij rogi obu kawałków rzepa – ostre drapią w szyję.
            2. Miękką część przyszyj pod spodem lewego przodu, szorstką na wierzchu prawego. Szorstka strona ma być
               skierowana **na zewnątrz**, nie do skóry.
            3. Przymierz: między peleryną a szyją powinny zmieścić się dwa palce.
            """, [tab], [s2])
            .Flat("Rzep na środku przodu", (tab, "right"));
        Step(p, "Maska", """
            1. Przyłóż jedną warstwę do twarzy dziecka i zaznacz oczy. Wytnij otwory w obu warstwach.
            2. Zmierz głowę od skroni do skroni przez tył i odetnij gumkę **krótszą o 10 cm**.
            3. Włóż końce gumki między warstwy przy skroniach i przypnij.
            4. Zszyj obie warstwy 3 mm od brzegu dookoła maski i wokół oczu. Końce gumki przeszyj trzy razy.
            """, [mask])
            .Flat("Maska – dwie warstwy z filcu", (mask, "right"))
            .Section(SectionTypes.TopstitchedSeam, "Dwie warstwy filcu przeszyte przy brzegu");
        Elastic(p, mask, "Gumka 1 cm do maski", 1, "0", "0", "U.x", "0").CutLength = "30";
        return p;
    }

    // ------------------------------------------------------------------ 25. Christmas stocking

    public static Project ChristmasStocking()
    {
        var p = New("Skarpeta świąteczna", "Święta", "unisex", 1,
            "Wielka skarpeta na prezenty z czerwonego polaru, z białym mankietem i haftowanym imieniem.",
            """
            # Skarpeta świąteczna

            Skarpeta na kominek, poręcz albo klamkę. Uszyjesz ją w **godzinę lub dwie** ze skrawków, a z imieniem na mankiecie
            będzie świetnym prezentem. Mieści pomarańczę, książkę kieszonkową i garść cukierków.

            ## Materiały
            - polar, filc lub flausz w dwóch kolorach,
            - bawełna na podszewkę, tasiemka 1,5 × 16 cm na wieszak, mulina.

            ## Parametry
            - `sockW` – szerokość cholewki, `sockH` – wysokość całej skarpety, `cuffTall` – wysokość mankietu.

            > To przedmiot, nie ubranie: w podglądzie 3D skarpeta stoi zszyta i wypchana.
            """);
        p.Kind = ProjectKinds.Object;
        Mat(p, "red", "Polar czerwony", FabricTypes.Fleece, "#B3202C", 280, folded: true);
        Mat(p, "white", "Polar biały", FabricTypes.Fleece, "#F7F4EE", 280);
        Mat(p, "lining", "Bawełna w paski", FabricTypes.Cotton, "#F4EFE4", 130, "stripes", "#2E6B45", folded: true);
        p.ThreadColor = "#B3202C";
        Vars(p, ("sockW", "17", "Szerokość cholewki"), ("sockH", "40", "Wysokość bez mankietu"), ("footL", "28", "Długość stopy"), ("cuffTall", "9", "Wysokość mankietu"));
        PieceBuilder Sock(string id, string name, string material, string top) =>
            Piece(p, id, name, material)
                .Pt("TL", "0", top).Pt("TR", "sockW", top).Pt("AN", "sockW", "sockH*0.55").Pt("TO", "footL - 3", "sockH*0.76").Pt("TB", "footL - 5", "sockH")
                .Pt("HB", "5", "sockH").Pt("HE", "0", "sockH - 7")
                .Pt("a1", "sockW + 0.5", "sockH*0.7", true)
                .Pt("t1", "footL + 2.5", "sockH*0.82", true).Pt("t2", "footL + 1", "sockH", true)
                .Pt("h1", "-0.5", "sockH", true)
                .Outline("TL", "TR", "AN", "TO", "TB", "HB", "HE").Q("AN", "a1").C("TO", "t1", "t2").Q("HB", "h1")
                .Label("TL", "góra").Label("TR", "przód").Label("AN", "podbicie").Label("TO", "palce").Label("TB", "podeszwa").Label("HB", "pięta").Label("HE", "tył")
                .Grain("sockW/2", "4", "sockH - 8").Cut(2, pair: true).Allowance("1");
        var sock = Sock("sock", "Skarpeta", "red", "0").Place("front");
        var lining = Sock("lining", "Podszewka", "lining", "-cuffTall").Place("flat").Note("Sięga do górnego brzegu mankietu.");
        var cuff = Rect(p, "cuff", "Mankiet", "white", "sockW", "cuffTall").Cut(2).Allowance("1").Place("front");
        var loop = Rect(p, "loop", "Wieszak", "white", "4", "14").Allowance("0.5").Note("Albo gotowa tasiemka.");
        // snowflake on the leg
        for (var i = 0; i < 6; i++)
        {
            double a = Math.PI / 6 + i * Math.PI / 3, c = Math.Cos(a), s = Math.Sin(a);
            const double cx = 8.5, cy = 12;
            double X(double r, double side) => Math.Round(cx + c * r - s * side, 2);
            double Y(double r, double side) => Math.Round(cy + s * r + c * side, 2);
            Stroke(p, sock, $"Śnieżynka – ramię {i + 1}", "#FFFFFF", "satin", 2, false, X(0, 0), Y(0, 0), X(5, 0), Y(5, 0));
            Stroke(p, sock, $"Śnieżynka – gałązka {i + 1}", "#FFFFFF", "stem", 1.4, false, X(4.6, 1.5), Y(4.6, 1.5), X(3, 0), Y(3, 0), X(4.6, -1.5), Y(4.6, -1.5));
        }
        Text(p, cuff, "ZUZIA", 3, 3.4, 2.6, "#2E6B45", "satin", 2.4);
        var s0 = Sew(p, cuff, "C", sock, "TL", "Mankiet do skarpety");
        var s1 = Sew(p, sock, "TR", sock, "TR", "Przód");
        var s2 = Sew(p, sock, "AN", sock, "AN", "Podbicie");
        var s3 = Sew(p, sock, "TO", sock, "TO", "Palce");
        var s4 = Sew(p, sock, "TB", sock, "TB", "Podeszwa");
        var s5 = Sew(p, sock, "HB", sock, "HB", "Pięta");
        var s6 = Sew(p, sock, "HE", sock, "HE", "Tył");
        var s7 = Sew(p, cuff, "B", cuff, "B", "Bok mankietu – przód");
        var s8 = Sew(p, cuff, "D", cuff, "D", "Bok mankietu – tył");
        Step(p, "Krojenie", """
            1. Złóż polar prawą stroną do środka i wytnij obie strony skarpety **naraz**, będą lustrzanym odbiciem.
            2. Tak samo wytnij podszewkę. Mankiet wytnij dwa razy.
            3. Sprawdź włos polaru: na wszystkich częściach powinien układać się w dół.
            """, [sock, lining, cuff, loop])
            .Cutting("red", "Skarpeta na polarze")
            .Cutting("lining", "Podszewka")
            .Machine("straight", 3, 0, "90/14 universal", "standardowa", "Zmniejsz nacisk stopki, polar jest gruby");
        Step(p, "Haft", """
            1. Napisz imię kredą na środku jednego mankietu i wyhaftuj je ściegiem płaskim. Haft tekstowy zmienisz w zakładce *Wykrój*.
            2. Śnieżynkę zacznij od sześciu ramion, potem dodaj gałązki.
            3. Na polar połóż folię rozpuszczalną – ściegi nie zapadną się we włos.
            """, [cuff, sock])
            .Flat("Imię na mankiecie, śnieżynka na cholewce", (cuff, "right"), (sock, "right"));
        Step(p, "Mankiet do skarpety", """
            1. Przyłóż mankiet do góry skarpety prawymi stronami i zszyj na 1 cm. Powtórz z drugą stroną.
            2. Rozchyl naddatki palcami. Polaru **nie dotykaj gorącym żelazkiem**, bo się topi.
            """, [cuff, sock], [s0])
            .Seam(p, s0, "Mankiet na górnej krawędzi skarpety");
        Step(p, "Zszycie skarpety", """
            1. Połóż obie strony prawymi stronami do siebie. Najpierw przypnij miejsca, gdzie **spotykają się szwy mankietu**.
            2. Zszyj jednym szwem: od góry mankietu, przez podbicie, palce, podeszwę i piętę, z powrotem do góry.
            3. Przytnij naddatki na palcach i pięcie do 5 mm, na podbiciu natnij je co 1 cm.
            4. Wywróć i wypchnij łuki trzonkiem drewnianej łyżki.
            """, [sock, cuff], [s1, s2, s3, s4, s5, s6, s7, s8])
            .Seams(p, "Szew dookoła, góra zostaje otwarta", s1, s2, s3, s4, s5, s6)
            .Section(SectionTypes.PlainSeamSide, "Szew zwykły");
        Step(p, "Podszewka i wieszak", """
            1. Podszewkę zszyj tak samo, ale na podeszwie zostaw **otwór 10 cm**. Nie wywracaj jej.
            2. Pasek na wieszak złóż wzdłuż na trzy, przestebnuj i złóż w pętelkę. Przypnij do górnego brzegu mankietu przy tylnym
               szwie, pętelką w dół.
            3. Włóż skarpetę do podszewki prawymi stronami do siebie. Podszewka sięga do góry mankietu, więc zrównaj
               górne brzegi i zszyj dookoła, łapiąc wieszak.
            4. Wywróć przez otwór, zaszyj go i wsuń podszewkę do środka.
            5. Przeszyj wieszak jeszcze raz: pełna skarpeta potrafi ważyć ponad kilogram.
            """, [lining, sock, cuff, loop])
            .Flat("Podszewka i wieszak", (lining, "wrong"), (loop, "right"))
            .Section(SectionTypes.Enclosed, "Górny brzeg z podszewką");
        return p;
    }
}

using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;
using static SampleGenerator.Blocks;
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
            - wełna 260 g/m² – 0,8 m, kryty zamek 20 cm, guzik, flizelina do paska.

            ## Parametry
            `flare` określa poszerzenie dołu w każdym boku, `skirtLen` długość od talii.
            """);
        Mat(p, "wool", "Wełna butelkowa zieleń", FabricTypes.Wool, "#2F5D50", 260);
        p.ThreadColor = "#2F5D50";
        MenSizes(p, "36", "38", "40", "42");
        Vars(p,
            ("skirtLen", "58", "Długość od talii"),
            ("flare", "9", "Poszerzenie dołu (na bok)"),
            ("dart", "2", "Szerokość zaszewki"));
        PieceBuilder Half(string id, string name, bool back) =>
            Piece(p, id, name, "wool")
                .Pt("W0", "0", back ? "0.8" : "0").Pt("WS", "waist/4 + dart + 0.5", "-0.8").Pt("H", "hip/4 + 0.5", "20")
                .Pt("HM", "hip/4 + flare", "skirtLen").Pt("C0", "0", "skirtLen + 0.5")
                .Pt("h1", "hip/4 + 0.4", "8", true).Pt("hc", "hip/8 + flare/2", "skirtLen + 1", true)
                .Outline("W0", "WS", "H", "HM", "C0").Q("WS", "h1").Q("HM", "hc").Fold("C0")
                .Label("W0", "talia").Label("WS", "bok").Label("HM", "dół").Sa("HM", "3", "dół")
                .Pt("D1", "waist/8 - dart/2", "0").Pt("D2", "waist/8", back ? "14" : "10").Pt("D3", "waist/8 + dart/2", "0")
                .Line("D1", "D2", "zaszewka").Line("D2", "D3", "zaszewka")
                .Grain("hip/8", "10", "skirtLen - 8").Place(back ? "back" : "front", top: 40).Allowance("1.5");
        var front = Half("front", "Przód", false);
        var back = Half("back", "Tył", true);
        var wb = Rect(p, "waistband", "Pasek", "wool", "waist + 4", "7", "waistband").Allowance("1");
        wb.Piece.Placement.Folded = true;
        wb.Place("waistband", top: 39);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, front.Id, "H.x - 0.3", "1", "H.x - 0.3", "19", size: 0.5, color: "#2F5D50", finish: "plastic", name: "Kryty zamek");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, wb.Id, "waist + 2", "1.75", size: 1.5, color: "#1C2B26", finish: "horn", name: "Guzik");
        var s1 = Sew(p, front, "WS", back, "WS", "Boki");
        var s2 = Sew(p, wb, "C", front, "W0", "Pasek");
        Step(p, "Zaszewki", "Zszyj zaszewki na przodzie i tyle, zaprasuj je w stronę środka.", [front, back]);
        Step(p, "Zamek i boki", "Wszyj kryty zamek w lewy bok, potem zszyj oba boki.", [front, back], [s1]).Pose(front, rotY: -45, lift: 4);
        Step(p, "Pasek i dół", "Przyszyj pasek, wykonaj dziurkę i guzik. Podłóż dół 3 cm ściegiem krytym.", [wb, front, back], [s2]);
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
            Z tyłu zapięcie na jeden guzik z pętelką.

            ## Wskazówki
            Jedwab tnij między dwiema warstwami papieru i używaj cienkiej igły 60/8. Szwy wykończ szwem francuskim.
            """);
        Mat(p, "silk", "Jedwab pudrowy róż", FabricTypes.Silk, "#E9C9C3", 75);
        p.ThreadColor = "#E9C9C3";
        MenSizes(p, "36", "38", "40", "42");
        Vars(p,
            ("q", "chest/4 + 2.5", "Ćwiartka obwodu"),
            ("length", "backLength + 20", "Długość"),
            ("neckW", "neck/6 + 1.5", "Dekolt"),
            ("armDepth", "chest/8 + 10", "Pacha"),
            ("sw", "upperArm + 6", "Szerokość rękawa"),
            ("capH", "12", "Główka"),
            ("sleeveLen", "18", "Długość rękawa"),
            ("hemW", "sw - 2", "Dół rękawa"));
        var front = Bodice(p, "front", "Przód", "silk", new BodiceOptions { NeckDepth = "neckW + 3", WaistIn = "2", HemFlare = "1.5", ShoulderLen = "shoulder" }).Allowance("1")
            .Pt("B1", "q", "armDepth + 4").Pt("BP", "q*0.45", "armDepth + 3").Pt("B2", "q", "armDepth + 7")
            .Line("B1", "BP", "zaszewka piersiowa").Line("BP", "B2", "zaszewka piersiowa");
        var back = Bodice(p, "back", "Tył", "silk", new BodiceOptions { NeckDepth = "2", WaistIn = "2.5", HemFlare = "1.5", Back = true }).Allowance("1");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "silk").Allowance("1");
        var tie = Rect(p, "tie", "Wiązanie", "silk", "110", "8").Allowance("0.7").Note("Skos 45° wygląda najlepiej.");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Ribbon, front.Id, "-1", "CN.y - 1", "-6", "CN.y + 18", size: 2.5, color: "#E9C9C3", finish: "fabric", name: "Kokarda");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, back.Id, "0.5", "4", size: 1, color: "#F7F1EA", finish: "pearl", name: "Guzik z pętelką");
        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = Sew(p, sleeve, "CT", front, "SH", "Rękawy");
        var s3 = Sew(p, front, "AP", back, "AP", "Boki (szew francuski)");
        Step(p, "Zaszewki", "Zszyj zaszewki piersiowe, zaprasuj w dół na poduszce krawieckiej.", [front]);
        Step(p, "Ramiona i wiązanie", "Zszyj ramiona szwem francuskim. Przyszyj wiązanie do dekoltu jak lamówkę – końce zostają wolne.", [front, back, tie], [s1]);
        Step(p, "Rękawy", "Wszyj rękawy, lekko marszcząc główkę między nacięciami.", [front, back, sleeve], [s2]).Pose(sleeve, rotY: 15, lift: 4);
        Step(p, "Boki i dół", "Zszyj boki szwem francuskim, podłóż dół i rękawy wąskim podwinięciem 2 × 4 mm.", [front, back, sleeve], [s3]);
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
            Zapięcie na kryty zamek na środku tyłu, dekolt i pachy wykończone odszyciem.

            ## Materiały
            - len 200 g/m² – 1,4 m, kryty zamek 55 cm, flizelina do odszyć.
            """);
        Mat(p, "linen", "Len musztardowy", FabricTypes.Linen, "#C99A2E", 200);
        p.ThreadColor = "#C99A2E";
        MenSizes(p, "36", "38", "40", "42");
        Vars(p,
            ("q", "max(chest, hip - 4)/4 + 2", "Ćwiartka obwodu"),
            ("length", "height*0.52", "Długość"),
            ("neckW", "neck/6 + 2.5", "Dekolt"),
            ("armDepth", "chest/8 + 11", "Pacha"));
        var front = Bodice(p, "front", "Przód", "linen", new BodiceOptions { NeckDepth = "neckW + 5", HemFlare = "4", WaistIn = "1.5", ShoulderLen = "shoulder - 2" }).Allowance("1.5").Sa("HS", "4");
        var back = Bodice(p, "back", "Tył", "linen", new BodiceOptions { NeckDepth = "2.5", HemFlare = "4", WaistIn = "2", ShoulderLen = "shoulder - 2", Back = true, OpenCentre = true }).Allowance("1.5").Sa("HS", "4");
        var facing = Rect(p, "facing", "Odszycie dekoltu", "linen", "neck + 12", "6").Cut(2).Allowance("1");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, back.Id, "0", "CN.y", "0", "CN.y + 55", size: 0.5, color: "#C99A2E", finish: "plastic", name: "Kryty zamek");
        Stroke(p, front, "Kwiat", "#FFFFFF", "chain", 1.2, true, Circle(9, 20, 1.6, 12));
        Stroke(p, front, "Łodyga", "#3E6B3A", "stem", 1.2, false, 9, 21.6, 8.5, 25, 9.5, 29);
        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = Sew(p, front, "AP", back, "AP", "Boki");
        Step(p, "Zamek", "Wszyj kryty zamek w szew środkowy tyłu, zszyj resztę szwu poniżej.", [back]).Pose(back, rotY: 180);
        Step(p, "Ramiona i odszycia", "Zszyj ramiona sukienki i odszyć, przyszyj odszycie do dekoltu i pach, podkrój, wywróć i przestebnuj krytym ściegiem.", [front, back, facing], [s1]);
        Step(p, "Boki i dół", "Zszyj boki razem z odszyciami. Podłóż dół 4 cm ręcznie ściegiem krytym.", [front, back], [s2]);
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
            - canvas 340 g/m² – 0,6 m, taśma nośna 3 cm – 1,4 m (albo uchwyty z tkaniny).

            > W podglądzie 3D torba jest pokazana przyłożona do manekina.
            """, mannequin: "female");
        Mat(p, "canvas", "Canvas ecru", FabricTypes.Canvas, "#E8DFC9", 340);
        Mat(p, "lining", "Bawełna w kropki", FabricTypes.Cotton, "#22356B", 120, "dots", "#F2F2F2");
        p.ThreadColor = "#3C3C3C";
        Vars(p, ("bagW", "38", "Szerokość"), ("bagH", "42", "Wysokość"), ("depth", "10", "Głębokość dna"));
        var body = Piece(p, "body", "Ścianka torby", "canvas")
            .Pt("A", "0", "0").Pt("B", "bagW", "0").Pt("C", "bagW", "bagH - depth/2").Pt("C2", "bagW - depth/2", "bagH")
            .Pt("D2", "depth/2", "bagH").Pt("D", "0", "bagH - depth/2")
            .Outline("A", "B", "C", "C2", "D2", "D").Sa("A", "4", "obłożenie").Grain("bagW/2", "5", "bagH - 8").Cut(2).Allowance("1")
            .Place("pocket", top: 30, offset: -19);
        var handle = Rect(p, "handle", "Uchwyt", "canvas", "8", "65").Cut(2).Allowance("1").Note("Złóż na 4 i przestebnuj z obu stron.");
        var pocket = Rect(p, "pocket", "Kieszeń wewnętrzna", "lining", "18", "16").Allowance("1");
        Text(p, body, "ZAKUPY", 7, 14, 4, "#22356B", "satin", 2.5);
        Stroke(p, body, "Listek", "#3E7B3A", "fill", 1.5, true, 26, 24, 29, 21, 31, 24, 29, 28);
        Stroke(p, body, "Ogonek", "#3E7B3A", "stem", 1, false, 26, 24, 23, 26);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Ribbon, body.Id, "9", "0", "9", "-28", size: 3, color: "#22356B", finish: "fabric", name: "Uchwyt lewy");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Ribbon, body.Id, "bagW - 9", "0", "bagW - 9", "-28", size: 3, color: "#22356B", finish: "fabric", name: "Uchwyt prawy");
        var s1 = Sew(p, body, "B", body, "D", "Boki", 0);
        var s2 = Sew(p, body, "D2", body, "D2", "Dno", 0);
        Step(p, "Haft", "Wyhaftuj napis i listek na jednej ściance, zanim zszyjesz torbę.", [body]);
        Step(p, "Kieszeń i boki", "Przyszyj kieszeń do podszewki. Zszyj boki i dno ścianek, potem zszyj narożniki w poprzek, tworząc dno.", [body, pocket], [s1, s2]);
        Step(p, "Uchwyty i obłożenie", "Złóż uchwyty, przestebnuj. Podwiń obłożenie 4 cm, wsuwając pod nie końce uchwytów, przestebnuj w kwadrat z krzyżykiem.", [body, handle]).Pose(handle, lift: 6);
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
            - wełna lub flanela wełniana 30 × 180 cm.
            """);
        Mat(p, "wool", "Wełna w kratę", FabricTypes.Wool, "#7C1F2A", 300, "checks", "#1D2A3A");
        p.ThreadColor = "#7C1F2A";
        Vars(p, ("scarfW", "28", "Szerokość"), ("scarfL", "150", "Długość bez frędzli"));
        var scarf = Rect(p, "scarf", "Szalik", "wool", "scarfW", "scarfL").Allowance("0.5").Sa("A", "0").Sa("C", "0")
            .Place("front", top: 2);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Fringe, scarf.Id, "0", "scarfL", "scarfW", "scarfL", size: 8, color: "#7C1F2A", finish: "fabric", name: "Frędzle dół");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Fringe, scarf.Id, "scarfW", "0", "0", "0", size: 8, color: "#7C1F2A", finish: "fabric", name: "Frędzle góra");
        Text(p, scarf, "JK", 3, scarf.Piece.Points.Count > 0 ? 136 : 136, 5, "#E8D9A8", "chain", 1.2);
        Step(p, "Obrębienie", "Podwiń długie brzegi wąsko (2 × 5 mm) i przestebnuj. Krótkie brzegi przeszyj prosto 8 cm od końca.", [scarf]);
        Step(p, "Frędzle", "Wyciągnij nitki wątku aż do linii przeszycia, tworząc frędzle. Skręć je w pęczki po 8 nitek.", [scarf]);
        Step(p, "Monogram", "Wyhaftuj monogram ściegiem łańcuszkowym w rogu szalika.", [scarf]);
        return p;
    }

    // ------------------------------------------------------------------ 20. kids T-shirt with embroidery

    public static Project KidsTee()
    {
        var p = New("Koszulka dziecięca z rakietą", "Dzieci", "kids", 2,
            "Koszulka dla 8-latka z wyhaftowaną rakietą, gwiazdkami i imieniem.",
            """
            # Koszulka dziecięca z haftem

            T-shirt dla dziecka (wymiary 8-latka, wzrost 128 cm) z kolorowym **haftem rakiety** z gwiazdkami
            i imieniem na plecach. Imię zmienisz w zakładce *Wykrój* (narzędzie haft) albo przez agenta AI.

            ## Materiały
            - jersey 0,6 m, ściągacz 10 × 40 cm, mulina w 4 kolorach, flizelina zrywalna.
            """);
        Mat(p, "jersey", "Jersey żółty", FabricTypes.Jersey, "#F2C94C", 170);
        Mat(p, "rib", "Ściągacz granatowy", FabricTypes.Knit, "#1F3A68", 220);
        p.ThreadColor = "#1F3A68";
        Vars(p,
            ("q", "chest/4 + 3", "Ćwiartka obwodu"),
            ("length", "height*0.36", "Długość"),
            ("neckW", "neck/6 + 1.5", "Dekolt"),
            ("armDepth", "chest/8 + 7", "Pacha"),
            ("sw", "upperArm + 7", "Rękaw"),
            ("capH", "7", "Główka"),
            ("sleeveLen", "12", "Długość rękawa"),
            ("hemW", "sw - 3", "Dół rękawa"));
        var front = Bodice(p, "front", "Przód", "jersey", new BodiceOptions { NeckDepth = "neckW + 1.5", ShoulderSlope = "3", HemFlare = "0.5" }).Allowance("1").Sa("HS", "2");
        var back = Bodice(p, "back", "Tył", "jersey", new BodiceOptions { NeckDepth = "1.5", ShoulderSlope = "3", HemFlare = "0.5", Back = true }).Allowance("1").Sa("HS", "2");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "jersey").Allowance("1").Sa("WR", "2");
        var band = Rect(p, "band", "Ściągacz", "rib", "neck + 3", "4.5", "collar").Allowance("0.7");
        band.Piece.Placement.Folded = true;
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
        var s2 = Sew(p, band, "A", front, "CN", "Ściągacz");
        var s3 = Sew(p, sleeve, "CT", front, "SH", "Rękawy");
        var s4 = Sew(p, front, "AP", back, "AP", "Boki");
        Step(p, "Haft", """
            Podklej flizelinę zrywalną, wyhaftuj rakietę (najpierw wypełnienia, potem kontury), gwiazdki i imię na plecach.
            Zerwij flizelinę i zaprasuj haft od lewej strony na ręczniku.
            """, [front, back]).Pose(back, rotY: 180);
        Step(p, "Ramiona i ściągacz", "Zszyj ramiona, przyszyj ściągacz do dekoltu lekko naciągając.", [front, back, band], [s1, s2]);
        Step(p, "Rękawy i boki", "Wszyj rękawy na płasko i zszyj boki.", [front, back, sleeve], [s3, s4]);
        Step(p, "Dół", "Podłóż dół i rękawy 2 cm podwójną igłą.", [front, back, sleeve]);
        return p;
    }
}

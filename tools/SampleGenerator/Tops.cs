using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;
using static SampleGenerator.Blocks;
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
            - jersey bawełniany 160–180 g/m², ok. **1,1 m** przy szerokości 150 cm,
            - ściągacz (rib) 20 × 50 cm na wykończenie dekoltu,
            - nici poliestrowe w kolorze dzianiny, igła do dzianin (stretch) 80.

            ## Parametry
            Wykrój jest sparametryzowany: szerokość wynika z obwodu klatki (`q = chest/4 + 2.5`), długość z wzrostu,
            a długość ściągacza z obwodu szyi. Zmień wymiary w zakładce *Wymiary* lub wybierz rozmiar S–XL.

            > Wskazówka: przy cienkiej dzianinie zwiększ luz (`ease`) do 3 cm.
            """);
        Mat(p, "jersey", "Jersey bawełniany", FabricTypes.Jersey, "#2F4858", 170);
        Mat(p, "rib", "Ściągacz", FabricTypes.Knit, "#2F4858", 220, notes: "Rozciągliwość min. 50%");
        p.ThreadColor = "#2F4858";
        MenSizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("ease", "2.5", "Luz na ćwiartkę obwodu"),
            ("q", "chest/4 + ease", "Ćwiartka obwodu z luzem"),
            ("length", "height*0.4", "Długość od podstawy szyi"),
            ("neckW", "neck/6 + 1.5", "Połowa szerokości dekoltu"),
            ("armDepth", "chest/8 + 9.5", "Głębokość pachy"),
            ("sw", "upperArm + 5", "Szerokość rękawa"),
            ("capH", "9", "Wysokość główki rękawa"),
            ("sleeveLen", "21", "Długość rękawa"),
            ("hemW", "sw - 5", "Szerokość dołu rękawa"));

        var front = Bodice(p, "front", "Przód", "jersey", new BodiceOptions { NeckDepth = "neckW + 2", ShoulderLen = "shoulder + 1", HemFlare = "0.5" })
            .Allowance("1").Sa("HS", "2.5");
        var back = Bodice(p, "back", "Tył", "jersey", new BodiceOptions { NeckDepth = "2", ShoulderLen = "shoulder + 1", HemFlare = "0.5", Back = true })
            .Allowance("1").Sa("HS", "2.5");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "jersey").Allowance("1").Sa("WR", "2.5");
        var band = Rect(p, "band", "Ściągacz dekoltu", "rib", "neck + 5", "5", "collar").Allowance("0.7")
            .Note("Złóż wzdłuż na pół (prawą stroną na zewnątrz). Wszywaj lekko naciągając.");
        band.Piece.Placement.Folded = true;

        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = Sew(p, band, "A", front, "CN", "Ściągacz do dekoltu");
        var s3 = Sew(p, sleeve, "CT", front, "SH", "Główka – przód");
        var s4 = Sew(p, sleeve, "L", back, "SH", "Główka – tył");
        var s5 = Sew(p, front, "AP", back, "AP", "Boki");
        var s6 = Sew(p, sleeve, "R", sleeve, "WL", "Szew rękawa");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Label, back.Id, "1", "4", size: 3, color: "#FFFFFF", finish: "fabric", name: "Metka", text: "M");

        Step(p, "Krojenie", """
            Złóż dzianinę wzdłuż, prawą stroną do środka. Przód i tył przykładaj **krawędzią środka do złożenia**.
            Rękawy wytnij w parze (2 sztuki, lustrzane), ściągacz w poprzek kolumienek dzianiny.
            """, [front, back, sleeve, band]);
        Step(p, "Zszyj ramiona", """
            Złóż przód z tyłem prawymi stronami do siebie i zszyj ramiona owerlokiem.
            Wszyj w szew taśmę stabilizującą (np. tasiemkę 6 mm), żeby ramiona się nie wyciągały.
            """, [front, back], [s1]);
        Step(p, "Wszyj ściągacz", """
            1. Zszyj krótkie boki ściągacza w obwód i złóż go na pół wzdłuż.
            2. Podziel ściągacz i dekolt na ćwiartki i zaznacz szpilkami.
            3. Przyszyj ściągacz do dekoltu, **lekko go naciągając** – dekolt nie może być naciągany.
            4. Przestebnuj szew od strony tyłu podwójną igłą.
            """, [band, front, back], [s2]);
        Step(p, "Wszyj rękawy na płasko", """
            Dopasuj środek główki (nacięcie) do szwu ramienia. Wszyj rękawy, zanim zszyjesz boki – na płasko jest dużo łatwiej.
            """, [sleeve, front, back], [s3, s4]).Pose(sleeve, rotY: 20, lift: 6);
        Step(p, "Zszyj boki i rękawy", """
            Jednym ciągłym szwem zszyj szew rękawa i bok koszulki – od dołu rękawa do dołu koszulki.
            Uważaj, żeby szwy pod pachą się spotkały.
            """, [front, back, sleeve], [s5, s6]);
        Step(p, "Podłóż dół i rękawy", """
            Podwiń 2,5 cm dołu koszulki i 2,5 cm dołu rękawów. Przeszyj **podwójną igłą** albo ściegiem coverlock.
            Na koniec przyszyj metkę na środku tyłu i delikatnie zaprasuj przez tkaninę.
            """, [front, back, sleeve]);
        return p;
    }

    // ------------------------------------------------------------------ shared shirt back with yoke

    private static (PieceBuilder Yoke, PieceBuilder Back) ShirtBack(Project p, string material, string yokeMaterial)
    {
        var yoke = Piece(p, "yoke", "Karczek", yokeMaterial)
            .Pt("CN", "0", "2").Pt("NS", "neckW", "0").Pt("SH", "NS.x + shoulder", "4.5")
            .Pt("YA", "SH.x - 0.8", "yokeD").Pt("YC", "0", "yokeD").Pt("nc", "NS.x", "CN.y", true)
            .Outline("CN", "NS", "SH", "YA", "YC").Q("CN", "nc").Fold("YC")
            .Label("CN", "dekolt").Label("NS", "ramię").Label("SH", "pacha").Label("YA", "szew karczka")
            .Grain("NS.x + 3", "2", "yokeD - 2").Cut(2).Place("back")
            .Note("Wytnij 2 razy z zagięcia: wierzch i podszewka karczka.");
        var back = Piece(p, "back", "Tył", material)
            .Pt("YC", "0", "yokeD").Pt("YA", "SH0 - 0.8", "yokeD").Pt("AP", "q", "armDepth").Pt("HS", "q + 0.5", "length")
            .Pt("CH", "0", "length + tail")
            .Pt("a1", "YA.x - 0.2", "YA.y + (AP.y - YA.y)*0.55", true).Pt("a2", "AP.x - 2.2", "AP.y", true)
            .Pt("hc", "q*0.55", "length + tail", true)
            .Outline("YC", "YA", "AP", "HS", "CH").C("YA", "a1", "a2").Q("HS", "hc").Fold("CH")
            .Label("YC", "szew karczka").Label("YA", "pacha").Label("AP", "bok").Label("HS", "dół")
            .Sa("HS", "1.2", "dół").Notch("AP").Grain("q*0.45", "yokeD + 5", "length - 8")
            .Place("back", top: 0);
        return (yoke, back);
    }

    private static void ShirtVars(Project p, string ease, string lengthK)
    {
        Vars(p,
            ("ease", ease, "Luz na ćwiartkę obwodu"),
            ("q", "chest/4 + ease", "Ćwiartka obwodu z luzem"),
            ("length", $"height*{lengthK}", "Długość od podstawy szyi do boku"),
            ("tail", "5", "Wydłużenie poły na środku"),
            ("neckW", "neck/6 + 1", "Połowa szerokości dekoltu"),
            ("armDepth", "chest/8 + 11", "Głębokość pachy"),
            ("yokeD", "9", "Głębokość karczka"),
            ("SH0", "neckW + shoulder", "Szerokość do barku"),
            ("stand", "1.8", "Szerokość listwy (od środka)"),
            ("sw", "upperArm + 8", "Szerokość rękawa"),
            ("capH", "12", "Wysokość główki"),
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
            | Materiał | Ilość |
            |---|---|
            | oxford bawełniany 120–140 g/m² | 1,8 m × 150 cm |
            | flizelina klejowa średnia | 0,5 m |
            | guziki 11 mm | 11 szt. |

            ## Parametry
            - `ease` – luz (domyślnie 4 cm na ćwiartkę, czyli 16 cm w obwodzie: *regular fit*),
            - `tail` – o ile poły są dłuższe na środku,
            - `cuffW` – długość mankietu liczona z obwodu nadgarstka.

            Wymiary dobierzesz z listy rozmiarów S–XL albo wpiszesz własne.
            """);
        Mat(p, "oxford", "Oxford błękitny", FabricTypes.Oxford, "#A9C3E0", 130);
        Mat(p, "fuse", "Flizelina", FabricTypes.Cotton, "#FFFFFF", 40, notes: "Klejowa, do kołnierza i mankietów");
        p.ThreadColor = "#A9C3E0";
        MenSizes(p, "S", "M", "L", "XL");
        ShirtVars(p, "4", "0.43");

        var front = Bodice(p, "front", "Przód", "oxford", new BodiceOptions
        { NeckDepth = "neckW + 1", HemFlare = "0", Tail = "tail", Extension = "stand", ArmDepth = "armDepth", Q = "q" })
            .Allowance("1").Sa("HS", "1.2").Sa("EH", "3.5", "listwa (podwinięta 2×)")
            .Note("Lewy przód: listwa z dziurkami. Prawy przód: guziki.");
        var (yoke, back) = ShirtBack(p, "oxford", "oxford");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "oxford").Allowance("1");
        var cuff = Rect(p, "cuff", "Mankiet", "oxford", "cuffW + 3", "cuffH*2", "cuff-right").Cut(4, pair: true).Allowance("1")
            .Note("Złożony na pół, flizelina na połowę wierzchnią.");
        cuff.Piece.Placement.Folded = true;
        cuff.Pt("M1", "0", "cuffH").Pt("M2", "B.x", "cuffH").Line("M1", "M2", "linia złamania");
        var collar = Rect(p, "collar", "Kołnierz", "oxford", "neck + 3", "7", "collar").Cut(2).Allowance("1");
        var stand = Rect(p, "stand", "Stójka", "oxford", "neck + 3.6", "3.5", "collar").Cut(2).Allowance("1");
        p.FindPiece(stand.Id)!.Placement.Hidden = true;
        var pocket = Rect(p, "pocket", "Kieszeń", "oxford", "12", "13.5", "pocket").Allowance("1").Sa("A", "2.5", "obłożenie");
        pocket.Place("pocket", top: 21, offset: 5);

        var cs = ProjectEditor.AddAccessory(p, AccessoryTypes.Button, front.Id, "0", "CN.y + 6", "0", "length - 6", count: 7, size: 1.1,
            color: "#F4F4F0", finish: "pearl", name: "Guziki listwy");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, cuff.Id, "2", "cuffH/2", size: 1.1, color: "#F4F4F0", finish: "pearl", name: "Guzik mankietu");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Label, yoke.Id, "0.5", "3.5", size: 3, color: "#1E3A5F", finish: "fabric", name: "Metka", text: "SC");

        var w = "#A9C3E0";
        var sYoke = Sew(p, yoke, "YA", back, "YC", "Karczek – tył", 1, w);
        var sShoulder = Sew(p, yoke, "NS", front, "NS", "Ramiona", 1, w);
        var sCap1 = Sew(p, sleeve, "CT", front, "SH", "Główka – przód", 1, w);
        var sCap2 = Sew(p, sleeve, "L", back, "YA", "Główka – tył", 1, w);
        var sSide = Sew(p, front, "AP", back, "AP", "Boki (szew francuski)", 0, w);
        var sCuff = Sew(p, cuff, "C", sleeve, "WR", "Mankiet", 1, w);
        var sCollar = Sew(p, stand, "A", collar, "C", "Kołnierz do stójki", 1, w);
        var sNeck = Sew(p, stand, "C", front, "CN", "Stójka do dekoltu", 1, w);
        _ = cs;

        Step(p, "Przygotowanie", """
            Wytnij wszystkie elementy. Na kołnierz, stójkę i mankiety (części wierzchnie) naprasuj flizelinę.
            Zaznacz nacięcia: środek główki rękawa, zakładki na dole rękawa, środek tyłu.
            """, [front, back, yoke, sleeve, cuff, collar, stand, pocket]);
        Step(p, "Listwy i kieszeń", """
            Podwiń listwę przodu dwa razy po 1,75 cm i przestebnuj. Kieszeń: podwiń obłożenie, zaprasuj
            pozostałe brzegi i przyszyj na lewym przodzie **2 mm od krawędzi**, wzmacniając rogi trójkątem.
            """, [front, pocket]).Pose(pocket, lift: 3);
        Step(p, "Karczek metodą „burrito”", """
            Przyszyj tył między dwa karczki (wierzch i podszewkę). Następnie zwiń przody do środka, przypnij
            ramiona między warstwy karczka, zszyj i wywróć przez szyję. Wszystkie szwy są ukryte.
            """, [yoke, back, front], [sYoke, sShoulder]).Pose(yoke, rotX: -10, lift: 4);
        Step(p, "Kołnierz i stójka", """
            1. Zszyj dwie części kołnierza po trzech bokach, przytnij naddatki, wywróć i przestebnuj 6 mm od brzegu.
            2. Włóż kołnierz między dwie części stójki i zszyj.
            3. Przyszyj stójkę do dekoltu, podwiń drugą stronę i przestebnuj od prawej strony.
            """, [collar, stand, front, yoke], [sCollar, sNeck]).Pose(collar, rotX: 30, lift: 8).Pose(stand, lift: 4);
        Step(p, "Rękawy", """
            Wszyj rękawy szwem zakładkowym (*flat-felled*): główka do pachy, przestebnuj od prawej strony.
            Wykończ rozporek na dole rękawa i ułóż dwie zakładki zgodnie z nacięciami.
            """, [sleeve, front, back], [sCap1, sCap2]).Pose(sleeve, rotY: 15, lift: 5);
        Step(p, "Boki", """
            Zszyj boki koszuli i rękawy jednym szwem francuskim albo zakładkowym – od mankietu do dołu koszuli.
            """, [front, back, sleeve], [sSide]);
        Step(p, "Mankiety i dół", """
            Przyszyj mankiety jak stójkę: prawa strona do lewej strony rękawa, podwiń, przestebnuj.
            Podłóż dół koszuli wąskim podwinięciem (2 × 6 mm). Wykonaj dziurki na lewej listwie i przyszyj guziki.
            """, [cuff, sleeve, front, back], [sCuff]);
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
            - dzianina pique 200 g/m² – 1,2 m,
            - gotowy kołnierz dziany lub ściągacz 10 × 50 cm,
            - 3 guziki 11 mm, flizelina do listwy.
            """);
        Mat(p, "pique", "Pique granatowe", FabricTypes.Knit, "#1F2F4F", 200);
        Mat(p, "rib", "Ściągacz biały", FabricTypes.Knit, "#F4F4F4", 240, "stripes", "#1F2F4F");
        p.ThreadColor = "#1F2F4F";
        MenSizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("q", "chest/4 + 3", "Ćwiartka obwodu z luzem"),
            ("length", "height*0.4", "Długość"),
            ("neckW", "neck/6 + 1", "Połowa szer. dekoltu"),
            ("armDepth", "chest/8 + 10", "Głębokość pachy"),
            ("sw", "upperArm + 6", "Szerokość rękawa"),
            ("capH", "10", "Główka"),
            ("sleeveLen", "20", "Długość rękawa"),
            ("hemW", "sw - 4", "Dół rękawa"));
        var front = Bodice(p, "front", "Przód", "pique", new BodiceOptions { NeckDepth = "neckW + 1.5", HemFlare = "0.5" }).Allowance("1").Sa("HS", "2.5")
            .Pt("P1", "0", "CN.y").Pt("P2", "0", "CN.y + 14").Line("P1", "P2", "rozcięcie listwy");
        var back = Bodice(p, "back", "Tył", "pique", new BodiceOptions { NeckDepth = "2", HemFlare = "0.5", Tail = "3", Back = true }).Allowance("1").Sa("HS", "2.5");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "pique").Allowance("1").Sa("WR", "2");
        var collar = Rect(p, "collar", "Kołnierz dziany", "rib", "neck + 2", "8", "collar").Allowance("0.8");
        var placket = Rect(p, "placket", "Listwa", "pique", "3", "15").Cut(2).Allowance("1");

        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, front.Id, "0", "CN.y + 2", "0", "CN.y + 12", count: 3, size: 1.1, color: "#F2F2EE", finish: "pearl", name: "Guziki listwy");
        Stroke(p, front, "Logo", "#D4A72C", "satin", 1.2, true, Star(10, 24, 2.2));
        Text(p, front, "SC", 7.6, 27.2, 1.6, "#D4A72C", "satin", 0.8);

        var s1 = Sew(p, placket, "A", front, "CN", "Listwa");
        var s2 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s3 = Sew(p, collar, "C", front, "CN", "Kołnierz");
        var s4 = Sew(p, sleeve, "CT", front, "SH", "Główka – przód");
        var s5 = Sew(p, front, "AP", back, "AP", "Boki z rozporkami", 1);

        Step(p, "Listwa", """
            Naprasuj flizelinę na listwy. Przyszyj obie listwy wzdłuż linii rozcięcia, natnij przód z „jaskółką” na dole,
            przełóż listwy na lewą stronę i przestebnuj dół w prostokąt.
            """, [front, placket], [s1]).Pose(placket, lift: 4);
        Step(p, "Ramiona i kołnierz", """
            Zszyj ramiona. Przyszyj kołnierz do dekoltu, wsuwając jego końce między listwy. Szew na tyle przykryj tasiemką.
            """, [front, back, collar], [s2, s3]).Pose(collar, rotX: 25, lift: 6);
        Step(p, "Rękawy i boki", """
            Wszyj rękawy na płasko, potem zszyj boki, zostawiając 6 cm rozporków przy dole (tył jest dłuższy o 3 cm).
            """, [front, back, sleeve], [s4, s5]);
        Step(p, "Wykończenie", """
            Podłóż dół i rękawy, wykonaj trzy dziurki na lewej listwie, przyszyj guziki.
            Logo wyhaftuj ściegiem satynowym przed zszyciem boków – łatwiej na płasko.
            """, [front, back, sleeve]);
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
            - dresówka 280–320 g/m² – 1,8 m,
            - ściągacz 1 × 1 – 0,4 m,
            - sznurek 140 cm, 2 przelotki metalowe.

            ## Wskazówki
            Dresówka ma ograniczoną rozciągliwość, dlatego luz jest większy niż w T-shircie (`ease = 6`).
            """);
        Mat(p, "fleece", "Dresówka szara melanż", FabricTypes.Fleece, "#8C9096", 300);
        Mat(p, "rib", "Ściągacz", FabricTypes.Knit, "#7E8288", 260);
        p.ThreadColor = "#55595F";
        MenSizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("ease", "6", "Luz"),
            ("q", "chest/4 + ease", "Ćwiartka obwodu"),
            ("length", "height*0.37", "Długość bez ściągacza"),
            ("neckW", "neck/6 + 2", "Dekolt"),
            ("armDepth", "chest/8 + 12", "Pacha"),
            ("sw", "upperArm + 10", "Szerokość rękawa"),
            ("capH", "11", "Główka"),
            ("sleeveLen", "armLength - 4", "Długość rękawa"),
            ("hemW", "wrist + 8", "Dół rękawa"),
            ("hoodH", "head*0.62", "Wysokość kaptura"),
            ("hoodW", "head*0.45", "Głębokość kaptura"));
        var front = Bodice(p, "front", "Przód", "fleece", new BodiceOptions { NeckDepth = "neckW + 2.5", HemFlare = "-1", ShoulderLen = "shoulder + 2" }).Allowance("1");
        var back = Bodice(p, "back", "Tył", "fleece", new BodiceOptions { NeckDepth = "2", HemFlare = "-1", ShoulderLen = "shoulder + 2", Back = true }).Allowance("1");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "fleece").Allowance("1");
        var hood = Piece(p, "hood", "Kaptur", "fleece")
            .Pt("FT", "0", "0").Pt("FN", "0", "hoodH").Pt("BN", "hoodW - 3", "hoodH - 1").Pt("BT", "hoodW", "hoodH*0.3")
            .Pt("n1", "hoodW*0.5", "hoodH + 1", true).Pt("b1", "hoodW + 1", "hoodH*0.7", true)
            .Pt("t1", "hoodW*0.85", "-1", true).Pt("t2", "hoodW*0.3", "-2", true)
            .Outline("FT", "FN", "BN", "BT").Q("FN", "n1").Q("BN", "b1").C("BT", "t1", "t2")
            .Label("FT", "przód kaptura").Label("FN", "dekolt").Label("BT", "szew środkowy")
            .Sa("FT", "4", "tunel").Grain("hoodW*0.45", "5", "hoodH - 5").Cut(2, pair: true).Place("hood").Allowance("1");
        var pocket = Piece(p, "pocket", "Kieszeń kangurka", "fleece")
            .Pt("A", "4", "0").Pt("B", "q*1.5 - 4", "0").Pt("C", "q*1.5", "8").Pt("D", "q*1.5", "22").Pt("E", "0", "22").Pt("F", "0", "8")
            .Outline("A", "B", "C", "D", "E", "F").Sa("B", "2", "wejście").Sa("F", "2", "wejście")
            .Grain("q*0.75", "4", "18").Place("pocket", top: 44, offset: -18).Allowance("1");
        var cuff = Rect(p, "cuff", "Mankiet", "rib", "wrist + 3", "16", "cuff-right").Cut(2).Allowance("0.8");
        cuff.Piece.Placement.Folded = true;
        var band = Rect(p, "band", "Ściągacz dołu", "rib", "(q*4)*0.85", "16", "waistband").Allowance("0.8");
        band.Piece.Placement.Folded = true;
        band.Place("waistband", top: 0);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Drawstring, hood.Id, "1.5", "hoodH - 2", "1.5", "hoodH + 18", size: 0.8, color: "#F2F2F2", finish: "fabric", name: "Sznurek");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Rivet, hood.Id, "2", "hoodH - 4", size: 0.9, color: "#C8C8C8", finish: "metal", name: "Przelotki");
        Text(p, front, "TATRY", 2, 16, 3.2, "#F2F2F2", "satin", 2);
        Stroke(p, front, "Góry", "#F2F2F2", "running", 1.2, false, 2, 14, 5, 10, 7, 12, 10, 7.5, 13, 11, 15.5, 9, 18, 14);

        var sh = Sew(p, front, "NS", back, "NS", "Ramiona", 0);
        var hc = Sew(p, hood, "BT", hood, "BT", "Szew środkowy kaptura", 1);
        var hn = Sew(p, hood, "FN", front, "CN", "Kaptur do dekoltu");
        var sl = Sew(p, sleeve, "CT", front, "SH", "Rękawy");
        var sd = Sew(p, front, "AP", back, "AP", "Boki");
        var cf = Sew(p, cuff, "A", sleeve, "WR", "Mankiety");
        var bd = Sew(p, band, "A", front, "HS", "Ściągacz dołu");

        // place the hem band at the bottom of the body: after the bodice length
        band.Place("waistband", top: 66);
        Step(p, "Kieszeń kangurka", """
            Podwiń skośne wejścia kieszeni (2 cm) i przestebnuj. Zaprasuj górę i boki, przypnij na przodzie
            zgodnie z oznaczeniem i przyszyj od góry, dół zostaw otwarty – wejdzie w szew ściągacza.
            """, [pocket, front]).Pose(pocket, lift: 5);
        Step(p, "Haft", """
            Wyhaftuj napis i linię gór, zanim zszyjesz bluzę. Pod haft podłóż flizelinę zrywalną.
            """, [front]);
        Step(p, "Kaptur", """
            Zszyj obie części kaptura szwem środkowym i przestebnuj. Wykonaj przelotki, podwiń tunel 2 × 2 cm
            i przeciągnij sznurek. Przyszyj kaptur do dekoltu, środkami do siebie.
            """, [hood, front, back], [hc, hn]).Pose(hood, rotY: -30, lift: 10);
        Step(p, "Ramiona, rękawy, boki", """
            Zszyj ramiona, wszyj rękawy na płasko, a potem zszyj boki z rękawami jednym szwem.
            """, [front, back, sleeve], [sh, sl, sd]);
        Step(p, "Ściągacze", """
            Zszyj mankiety i ściągacz dołu w obwód, złóż na pół i wszyj, naciągając ściągacz do długości otworu.
            """, [cuff, band, sleeve, front, back], [cf, bd]);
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
            - satyna / nylon 1,6 m, podszewka 1,5 m,
            - ściągacz w paski 0,5 m,
            - zamek rozdzielczy metalowy 60 cm, naszywka termo.
            """);
        Mat(p, "satin", "Satyna oliwkowa", FabricTypes.Satin, "#4B5A2A", 120);
        Mat(p, "rib", "Ściągacz w paski", FabricTypes.Knit, "#1E1E1E", 280, "stripes", "#E07A1F");
        Mat(p, "lining", "Podszewka pomarańczowa", FabricTypes.Satin, "#E07A1F", 70);
        p.ThreadColor = "#3F4A22";
        MenSizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("q", "chest/4 + 6", "Ćwiartka obwodu"),
            ("length", "height*0.34", "Długość bez ściągacza"),
            ("neckW", "neck/6 + 1.5", "Dekolt"),
            ("armDepth", "chest/8 + 12.5", "Pacha"),
            ("sw", "upperArm + 12", "Rękaw"),
            ("capH", "12", "Główka"),
            ("sleeveLen", "armLength - 5", "Długość rękawa"),
            ("hemW", "wrist + 12", "Dół rękawa"));
        var front = Bodice(p, "front", "Przód", "satin", new BodiceOptions { NeckDepth = "neckW + 2", HemFlare = "-1.5", OpenCentre = true, ShoulderLen = "shoulder + 1.5" }).Allowance("1");
        var back = Bodice(p, "back", "Tył", "satin", new BodiceOptions { NeckDepth = "2", HemFlare = "-1.5", ShoulderLen = "shoulder + 1.5", Back = true }).Allowance("1");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "satin").Allowance("1");
        var cuff = Rect(p, "cuff", "Mankiet", "rib", "wrist + 2", "14", "cuff-right").Cut(2).Allowance("0.8");
        cuff.Piece.Placement.Folded = true;
        var band = Rect(p, "band", "Ściągacz dołu", "rib", "q*4*0.82", "14", "waistband").Allowance("0.8");
        band.Piece.Placement.Folded = true;
        band.Place("waistband", top: 60);
        var collar = Rect(p, "collar", "Kołnierz", "rib", "neck + 6", "12").Allowance("0.8").Place("collar");
        collar.Piece.Placement.Folded = true;
        var lining = Bodice(p, "liningFront", "Podszewka przodu", "lining", new BodiceOptions { NeckDepth = "neckW + 2", HemFlare = "-1.5", OpenCentre = true, ShoulderLen = "shoulder + 1.5" });
        p.FindPiece(lining.Id)!.Placement.Hidden = true;
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, front.Id, "0", "CN.y", "0", "length + 12", size: 0.8, color: "#B08D57", finish: "metal", name: "Zamek rozdzielczy");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Patch, sleeve.Id, "sw/2", "capH + 8", size: 7, color: "#C0392B", finish: "fabric", name: "Naszywka", text: "PL");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, sleeve.Id, "sw/2 - 3", "capH + 4", "sw/2 + 3", "capH + 4", size: 0.6, color: "#B08D57", finish: "metal", name: "Kieszonka na rękawie");

        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = Sew(p, sleeve, "CT", front, "SH", "Rękawy", 1);
        var s3 = Sew(p, front, "AP", back, "AP", "Boki");
        var s4 = Sew(p, band, "A", front, "HS", "Ściągacz dołu");
        var s5 = Sew(p, collar, "A", front, "CN", "Kołnierz");

        Step(p, "Kieszonka i naszywka", """
            Na lewym rękawie wszyj kieszonkę na zamek (wpuszczaną) i przyprasuj naszywkę. Robi się to na płasko, przed zszyciem rękawa.
            """, [sleeve]).Pose(sleeve, rotY: 90, lift: 4);
        Step(p, "Korpus", """
            Zszyj ramiona, wszyj rękawy i przestebnuj szwy pojedynczym ściegiem 6 mm. Zszyj boki i rękawy.
            """, [front, back, sleeve], [s1, s2, s3]);
        Step(p, "Ściągacze", """
            Złóż ściągacze na pół wzdłuż. Przyszyj ściągacz dołu i kołnierz, naciągając je równomiernie, potem mankiety.
            """, [band, collar, cuff, front, back, sleeve], [s4, s5]).Pose(collar, rotX: 20, lift: 6);
        Step(p, "Zamek i podszewka", """
            Wszyj zamek rozdzielczy między przód a podszewkę. Zszyj podszewkę analogicznie do kurtki,
            połącz z kurtką wzdłuż kołnierza i ściągacza, wywróć przez otwór w rękawie podszewki i zaszyj go.
            """, [front, lining], []).Pose(front, rotY: -25, lift: 4);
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
            Karczek i kieszenie można wykroić po skosie – efekt ukośnej kraty jest bardzo dekoracyjny.
            """);
        Mat(p, "flannel", "Flanela w kratę", FabricTypes.Flannel, "#9E2B25", 220, "checks", "#1C1C1C");
        p.ThreadColor = "#1C1C1C";
        MenSizes(p, "M", "L", "XL");
        ShirtVars(p, "6", "0.42");
        var front = Bodice(p, "front", "Przód", "flannel", new BodiceOptions { NeckDepth = "neckW + 1", HemFlare = "0", Extension = "2.5", Tail = "2" })
            .Allowance("1").Sa("EH", "4");
        var (yoke, back) = ShirtBack(p, "flannel", "flannel");
        var sleeve = Sleeve(p, "sleeve", "Rękaw", "flannel").Allowance("1");
        var cuff = Rect(p, "cuff", "Mankiet", "flannel", "cuffW + 3", "cuffH*2", "cuff-right").Cut(4, pair: true).Allowance("1");
        cuff.Piece.Placement.Folded = true;
        var collar = Rect(p, "collar", "Kołnierz", "flannel", "neck + 3", "8", "collar").Cut(2).Allowance("1");
        var pocket = Piece(p, "pocket", "Kieszeń", "flannel")
            .Pt("A", "0", "0").Pt("B", "14", "0").Pt("C", "14", "14").Pt("M", "7", "16").Pt("D", "0", "14")
            .Outline("A", "B", "C", "M", "D").Sa("A", "2.5").Grain("7", "2", "13").Cut(2, pair: true).Place("pocket", top: 19, offset: 4).Allowance("1");
        var flap = Piece(p, "flap", "Patka", "flannel")
            .Pt("A", "0", "0").Pt("B", "15", "0").Pt("C", "15", "4").Pt("M", "7.5", "6").Pt("D", "0", "4")
            .Outline("A", "B", "C", "M", "D").Grain("7.5", "1", "5").Cut(4, pair: true).Place("pocket", top: 17.5, offset: 3.5).Allowance("1");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, front.Id, "0", "CN.y + 5", "0", "length - 8", count: 7, size: 1.5, color: "#3B2A1E", finish: "horn", name: "Guziki z rogu");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, flap.Id, "7.5", "4", size: 1.3, color: "#3B2A1E", finish: "horn", name: "Guzik patki");

        var s1 = Sew(p, yoke, "YA", back, "YC", "Karczek", 1);
        var s2 = Sew(p, yoke, "NS", front, "NS", "Ramiona", 1);
        var s3 = Sew(p, sleeve, "CT", front, "SH", "Rękawy", 2);
        var s4 = Sew(p, front, "AP", back, "AP", "Boki", 2);
        Step(p, "Kieszenie z patkami", """
            Podwiń górę kieszeni, przyszyj ją na przodzie z dopasowaniem kraty. Patki zszyj prawymi stronami,
            wywróć, przestebnuj, wykonaj dziurkę i przyszyj 1,5 cm nad kieszenią.
            """, [front, pocket, flap]).Pose(flap, rotX: -35, lift: 4);
        Step(p, "Karczek i ramiona", "Zszyj karczek metodą „burrito” jak w klasycznej koszuli.", [yoke, back, front], [s1, s2]);
        Step(p, "Rękawy i boki", "Wszyj rękawy i zszyj boki szwem zakładkowym z podwójnym stebnowaniem.", [front, back, sleeve], [s3, s4]);
        Step(p, "Kołnierz, mankiety, dół", """
            Przyszyj kołnierz (tu bez stójki – kołnierz typu *camp*), mankiety i podłóż dół. Wykonaj dziurki i przyszyj guziki.
            """, [collar, cuff, front, back, sleeve]).Pose(collar, rotX: 20, lift: 5);
        return p;
    }

    // ------------------------------------------------------------------ 7. waistcoat

    public static Project Waistcoat()
    {
        var p = New("Kamizelka garniturowa", "Kamizelki", "men", 4,
            "Kamizelka z tweedu w jodełkę z satynowym tyłem, pięcioma guzikami i klamrą regulacyjną.",
            """
            # Kamizelka garniturowa

            Elegancka kamizelka z **tweedu w jodełkę**, z tyłem z podszewkowej satyny i regulacją klamrą.
            Przody zakończone szpicami, dwie kieszenie wpuszczane z listewką.

            ## Materiały
            - tweed 0,7 m, satyna podszewkowa 1,2 m (tył + podszewka przodów),
            - flizelina krawiecka, 5 guzików 15 mm, klamra kamizelkowa 3 cm.
            """);
        Mat(p, "tweed", "Tweed w jodełkę", FabricTypes.Tweed, "#6B5B4B", 380, "herringbone", "#4A3E33");
        Mat(p, "satin", "Satyna tył", FabricTypes.Satin, "#3A2E4A", 90);
        p.ThreadColor = "#4A3E33";
        MenSizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("q", "chest/4 + 1.5", "Ćwiartka obwodu"),
            ("length", "backLength + 15", "Długość do boku"),
            ("neckW", "neck/6 + 1.5", "Dekolt"),
            ("armDepth", "chest/8 + 15", "Głęboka pacha"),
            ("vDepth", "armDepth + 3", "Głębokość dekoltu V"));
        var front = Bodice(p, "front", "Przód", "tweed", new BodiceOptions
        { NeckDepth = "vDepth", HemFlare = "-1", Tail = "7", Extension = "1.8", ShoulderLen = "shoulder - 4", WaistIn = "2" }).Allowance("1");
        front.Piece.Outline[front.EdgeFrom("CN")].Kind = SegmentKind.Line;
        front.Pt("W1", "4", "armDepth + 10").Pt("W2", "15", "armDepth + 9").Line("W1", "W2", "kieszeń górna")
            .Pt("W3", "6", "length - 6").Pt("W4", "18", "length - 7").Line("W3", "W4", "kieszeń dolna");
        var back = Bodice(p, "back", "Tył", "satin", new BodiceOptions { NeckDepth = "2", HemFlare = "-1", Tail = "2", ShoulderLen = "shoulder - 4", WaistIn = "3", Back = true }).Allowance("1");
        var welt = Rect(p, "welt", "Listewka kieszeni", "tweed", "12", "5").Cut(4).Allowance("1");
        var strap = Rect(p, "strap", "Pasek regulacji", "satin", "16", "6").Cut(2).Allowance("1");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, front.Id, "0", "vDepth + 2", "0", "length + 2", count: 5, size: 1.5, color: "#2A211A", finish: "horn", name: "Guziki");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Buckle, back.Id, "q*0.5", "armDepth + 12", size: 3, color: "#B8B8B8", finish: "metal", name: "Klamra");

        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = Sew(p, front, "AP", back, "AP", "Boki");
        Step(p, "Kieszenie z listewką", """
            Naprasuj flizelinę na przody. Wykonaj kieszenie wpuszczane z listewką wzdłuż oznaczonych linii.
            """, [front, welt]).Pose(welt, lift: 4);
        Step(p, "Przód z podszewką", """
            Zszyj przód z podszewką wzdłuż dekoltu, krawędzi przodu, szpica i pachy. Przytnij naddatki, wywróć, zaprasuj.
            """, [front]).Pose(front, rotY: -20, lift: 5, flipped: true);
        Step(p, "Tył z paskiem", """
            Przyszyj paski regulacji z klamrą na tyle. Zszyj tył z podszewką tyłu, pozostawiając otwarte ramiona i boki.
            """, [back, strap]).Pose(back, rotY: 180);
        Step(p, "Łączenie", """
            Wsuń przody w tył między warstwy i zszyj ramiona oraz boki metodą „burrito”, wywróć przez otwór w boku.
            Wykonaj dziurki i przyszyj guziki.
            """, [front, back], [s1, s2]);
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
            - jersey lub dzianina wiskozowa 0,8 m,
            - lamówka z tej samej dzianiny (pas 4 cm wycięty w poprzek).
            """);
        Mat(p, "jersey", "Jersey melanż", FabricTypes.Jersey, "#D9D4CB", 150);
        p.ThreadColor = "#BDB6AA";
        MenSizes(p, "S", "M", "L", "XL");
        Vars(p,
            ("q", "chest/4 + 1.5", "Ćwiartka obwodu"),
            ("length", "height*0.41", "Długość"),
            ("neckW", "neck/6 + 4", "Szeroki dekolt"),
            ("armDepth", "chest/8 + 15", "Głęboka pacha"));
        var front = Bodice(p, "front", "Przód", "jersey", new BodiceOptions { NeckDepth = "neckW + 6", ShoulderLen = "4.5", ShoulderSlope = "3", HemFlare = "1" }).Allowance("1").Sa("HS", "2");
        var back = Bodice(p, "back", "Tył", "jersey", new BodiceOptions { NeckDepth = "4", ShoulderLen = "4.5", ShoulderSlope = "3", HemFlare = "1", Back = true }).Allowance("1").Sa("HS", "2");
        var bind = Rect(p, "binding", "Lamówka", "jersey", "neck*1.6", "4").Cut(3).Allowance("0");
        var s1 = Sew(p, front, "NS", back, "NS", "Ramiona");
        var s2 = Sew(p, front, "AP", back, "AP", "Boki");
        Step(p, "Ramiona", "Zszyj ramiona owerlokiem.", [front, back], [s1]);
        Step(p, "Lamówki", """
            Złóż lamówkę na pół, przyszyj do dekoltu i pach lekko naciągając, przełóż na lewą stronę i przestebnuj podwójną igłą.
            """, [front, back, bind]);
        Step(p, "Boki i dół", "Zszyj boki i podłóż dół 2 cm.", [front, back], [s2]);
        return p;
    }
}

using SewingCAD.Core.Editing;
using SewingCAD.Core.Model;
using static SampleGenerator.Blocks;
using static SampleGenerator.Kit;

namespace SampleGenerator;

/// <summary>Menswear trousers, shorts and the workshop apron.</summary>
public static partial class Samples
{
    private static void TrouserVars(Project p, string len, string knee, string hem)
    {
        Vars(p,
            ("pantLen", len, "Długość od talii do dołu"),
            ("kneeHalf", knee, "Połowa szerokości w kolanie"),
            ("hemHalf", hem, "Połowa szerokości dołu"),
            ("wbW", "waist + 8", "Długość paska"));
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
            - diagonal (twill) 240 g/m² – 1,4 m,
            - podszewka kieszeniowa 0,4 m, zamek spodniowy 18 cm, guzik 15 mm,
            - flizelina do paska.

            ## Parametry
            Długość nogawki to `inseam + rise`, szerokość dołu `hemHalf` (połowa szerokości jednej części nogawki).
            Dla kroju *slim* zmniejsz `kneeHalf` i `hemHalf` o 1 cm.
            """);
        Mat(p, "twill", "Diagonal beżowy", FabricTypes.Canvas, "#C8B48C", 240);
        Mat(p, "pocketing", "Podszewka kieszeni", FabricTypes.Cotton, "#E8E2D4", 110);
        p.ThreadColor = "#A89468";
        MenSizes(p, "S", "M", "L", "XL");
        TrouserVars(p, "inseam + rise - 2", "11.5", "10");
        var front = Trouser(p, "front", "Przód nogawki", "twill", back: false).Allowance("1")
            .Pt("P1", "waist/4 - 2", "0").Pt("P2", "H.x - 0.3", "17").Line("P1", "P2", "kieszeń skośna")
            .Pt("Z1", "0", "0").Pt("Z2", "0", "rise - 8").Pt("Z3", "3.5", "rise - 10").Line("Z1", "Z2", "rozporek");
        var back = Trouser(p, "back", "Tył nogawki", "twill", back: true).Allowance("1")
            .Pt("D1", "waist/8 + 2", "-1.5").Pt("D2", "waist/8 + 2.5", "10").Line("D1", "D2", "zaszewka")
            .Pt("K1", "5", "8").Pt("K2", "18", "7.5").Line("K1", "K2", "kieszeń wpuszczana");
        var wb = Rect(p, "waistband", "Pasek", "twill", "wbW", "8", "waistband").Allowance("1").Note("Złóż na pół, flizelina na całą długość.");
        wb.Piece.Placement.Folded = true;
        wb.Place("waistband", top: 44);
        var bag = Rect(p, "pocketBag", "Worek kieszeni", "pocketing", "17", "30").Cut(4).Allowance("1");
        var loop = Rect(p, "loops", "Szlufki (pas)", "twill", "3", "50").Allowance("0.5");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, wb.Id, "2.5", "2", size: 1.5, color: "#6B5A3C", finish: "horn", name: "Guzik paska");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, front.Id, "1.5", "1", "1.5", "rise - 9", size: 0.6, color: "#A89468", finish: "metal", name: "Zamek rozporka");
        var t = "#A89468";
        var s1 = Sew(p, front, "WS", back, "WS", "Szew boczny", 0, t);
        var s2 = Sew(p, front, "HI", back, "HI", "Szew wewnętrzny", 0, t);
        var s3 = Sew(p, front, "CX", back, "CX", "Krok", 2, t);
        var s4 = Sew(p, wb, "C", front, "W0", "Pasek", 1, t);
        Step(p, "Zaszewki i kieszenie tylne", "Zszyj zaszewki tyłu, wykonaj kieszenie wpuszczane z dwiema wypustkami.", [back]).Pose(back, rotY: 180);
        Step(p, "Kieszenie skośne", """
            Przyszyj worek kieszeni do skośnego wejścia, podkrój, przestebnuj 6 mm, dołóż drugą część worka z obłożeniem.
            """, [front, bag]).Pose(bag, lift: 5);
        Step(p, "Rozporek", "Wszyj zamek w rozporek z listewką – przestebnowanie zgodnie z linią rozporka.", [front]);
        Step(p, "Boki i nogawki", "Zszyj boki, zaprasuj na rozprasowanie, potem szwy wewnętrzne nogawek.", [front, back], [s1, s2]);
        Step(p, "Krok", "Wsuń jedną nogawkę w drugą i zszyj krok od rozporka do tyłu pasa, podwójnie w kroku.", [front, back], [s3]);
        Step(p, "Pasek i szlufki", "Przyszyj szlufki, pasek, wykonaj dziurkę, przyszyj guzik i podłóż nogawki 3 cm.", [wb, front, back, loop], [s4]).Pose(wb, lift: 4);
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
            - denim 13–14 oz (440 g/m²) – 1,5 m,
            - nici jeansowe nr 30 pomarańczowe, igła jeans 100,
            - guzik jeansowy, 6 nitów, zamek metalowy 18 cm, naszywka skórzana.

            ## Kolejność szycia
            Jeansy szyje się w kolejności *płaskiej*: najpierw kieszenie i karczek, potem szew wewnętrzny,
            krok i dopiero na końcu boki – to umożliwia przestebnowanie szwów na płasko.
            """);
        Mat(p, "denim", "Denim indygo", FabricTypes.Denim, "#2B3F66", 440);
        Mat(p, "pocketing", "Podszewka kieszeni", FabricTypes.Cotton, "#D9CBB0", 120);
        p.ThreadColor = "#D98E04";
        MenSizes(p, "S", "M", "L", "XL");
        TrouserVars(p, "inseam + rise - 1", "11", "10.5");
        var front = Trouser(p, "front", "Przód", "denim", back: false).Allowance("1")
            .Pt("P1", "waist/4 - 6", "0").Pt("P2", "H.x - 0.5", "9").Pt("pc", "waist/4 - 5", "8", true).Line("P1", "P2", "kieszeń");
        var back = Trouser(p, "back", "Tył", "denim", back: true).Allowance("1");
        var yoke = Piece(p, "yoke", "Karczek", "denim")
            .Pt("A", "2", "-2.5").Pt("B", "waist/4 + 3.5", "0").Pt("C", "waist/4 + 4", "4").Pt("D", "1.5", "8")
            .Outline("A", "B", "C", "D").Grain("waist/8", "1", "5").Cut(2, pair: true).Place("leg-back", top: 45).Allowance("1");
        yoke.Piece.Placement.Hidden = true;
        var bpocket = Piece(p, "backPocket", "Kieszeń tylna", "denim")
            .Pt("A", "0", "0").Pt("B", "15", "0").Pt("C", "15", "13").Pt("M", "7.5", "16").Pt("D", "0", "13")
            .Outline("A", "B", "C", "M", "D").Sa("A", "2.5").Grain("7.5", "2", "12").Cut(2, pair: true).Place("pocket", top: 56, offset: 36).Allowance("1");
        var coin = Rect(p, "coin", "Kieszonka na monety", "denim", "8", "9").Allowance("1");
        var wb = Rect(p, "waistband", "Pasek", "denim", "wbW", "8.5", "waistband").Allowance("1");
        wb.Piece.Placement.Folded = true;
        wb.Place("waistband", top: 44);
        var t = "#D98E04";
        Stroke(p, bpocket, "Ozdobne stebnowanie", t, "running", 0.8, false, 1.5, 5, 7.5, 9, 13.5, 5);
        Stroke(p, bpocket, "Ozdobne stebnowanie 2", t, "running", 0.8, false, 1.5, 6, 7.5, 10, 13.5, 6);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Rivet, front.Id, "P1.x", "P1.y + 0.7", size: 0.8, color: "#B87333", finish: "metal", name: "Nit kieszeni");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Rivet, front.Id, "P2.x - 0.5", "P2.y", size: 0.8, color: "#B87333", finish: "metal", name: "Nit kieszeni bok");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Button, wb.Id, "2.5", "2", size: 1.7, color: "#9A9A9A", finish: "metal", name: "Guzik jeansowy");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Patch, wb.Id, "wbW/2 + 5", "2", size: 6, color: "#8B5A2B", finish: "leather", name: "Naszywka skórzana", text: "SC");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Zipper, front.Id, "1.5", "1", "1.5", "rise - 9", size: 0.6, color: "#9A9A9A", finish: "metal", name: "Zamek");
        var s2 = Sew(p, front, "HI", back, "HI", "Szew wewnętrzny", 2, t);
        var s3 = Sew(p, front, "CX", back, "CX", "Krok", 2, t);
        var s4 = Sew(p, front, "WS", back, "WS", "Boki", 0, t);
        var s5 = Sew(p, wb, "C", front, "W0", "Pasek", 1, t);
        Step(p, "Kieszenie przednie", """
            Przyszyj kieszonkę na monety do worka, wszyj worki w wejścia kieszeni, przestebnuj podwójnie.
            """, [front, coin]).Pose(coin, lift: 4);
        Step(p, "Tył: karczek i kieszenie", """
            Przestebnuj ozdobny wzór na kieszeniach (przed przyszyciem!). Przyszyj karczek szwem zakładkowym,
            zszyj szew środkowy tyłu, przyszyj kieszenie i wzmocnij rogi ryglem.
            """, [back, yoke, bpocket]).Pose(back, rotY: 180).Pose(yoke, rotY: 180).Pose(bpocket, rotY: 180, lift: 3);
        Step(p, "Szew wewnętrzny i krok", "Zszyj szwy wewnętrzne szwem zakładkowym, następnie krok z rozporkiem.", [front, back], [s2, s3]);
        Step(p, "Boki", "Zszyj boki, obrzuć i przestebnuj pojedynczo do wysokości kieszeni.", [front, back], [s4]);
        Step(p, "Pasek, nity, guzik", """
            Przyszyj pasek, szlufki (5 szt.), wbij nity w rogi kieszeni, guzik jeansowy i naszywkę.
            Podłóż nogawki 2 × 1,5 cm.
            """, [wb, front, back], [s5]);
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
            - len 180 g/m² – 0,9 m, guma 3,5 cm × obwód talii, sznurek 120 cm.
            """);
        Mat(p, "linen", "Len granatowy", FabricTypes.Linen, "#2E4A62", 180);
        p.ThreadColor = "#2E4A62";
        MenSizes(p, "S", "M", "L", "XL");
        TrouserVars(p, "rise + inseam*0.25", "14", "14");
        var front = Trouser(p, "front", "Przód", "linen", back: false).Allowance("1").Sa("W0", "4.5", "tunel na gumę");
        var back = Trouser(p, "back", "Tył", "linen", back: true).Allowance("1").Sa("W0", "4.5", "tunel na gumę");
        var pocket = Piece(p, "pocket", "Kieszeń w szwie", "linen")
            .Pt("A", "0", "0").Pt("B", "0", "18").Pt("C", "12", "20").Pt("D", "14", "8").Pt("c1", "15", "18", true)
            .Outline("A", "B", "C", "D").Q("C", "c1").Cut(4, pair: true).Place("flat").Allowance("1");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Drawstring, front.Id, "1", "1", "6", "12", size: 0.6, color: "#F0EBDD", finish: "fabric", name: "Sznurek");
        var s1 = Sew(p, front, "WS", back, "WS", "Boki z kieszeniami");
        var s2 = Sew(p, front, "HI", back, "HI", "Szew wewnętrzny");
        var s3 = Sew(p, front, "CX", back, "CX", "Krok");
        Step(p, "Kieszenie", "Przyszyj worki kieszeni do boków przodu i tyłu, przestebnuj, zszyj boki omijając wejście.", [front, back, pocket], [s1]).Pose(pocket, rotY: 90, lift: 6);
        Step(p, "Nogawki i krok", "Zszyj szwy wewnętrzne, wsuń nogawkę w nogawkę i zszyj krok.", [front, back], [s2, s3]);
        Step(p, "Tunel i dół", """
            Wykonaj dwie dziurki na sznurek na przodzie, podwiń tunel 4 cm, przestebnuj zostawiając otwór, wciągnij gumę i sznurek.
            Podłóż nogawki 3 cm.
            """, [front, back]);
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
            - dresówka 280 g/m² – 1,2 m, ściągacz 0,3 m, guma 4 cm, sznurek.
            """);
        Mat(p, "fleece", "Dresówka grafitowa", FabricTypes.Fleece, "#3C3F44", 280);
        Mat(p, "rib", "Ściągacz", FabricTypes.Knit, "#35383C", 260);
        p.ThreadColor = "#2E3034";
        MenSizes(p, "S", "M", "L", "XL");
        TrouserVars(p, "rise + inseam - 7", "11", "7");
        var front = Trouser(p, "front", "Przód", "fleece", back: false).Allowance("1");
        var back = Trouser(p, "back", "Tył", "fleece", back: true).Allowance("1");
        var wb = Rect(p, "waistband", "Pasek", "fleece", "waist*0.95", "10", "waistband").Allowance("1");
        wb.Piece.Placement.Folded = true;
        wb.Place("waistband", top: 44);
        var cuff = Rect(p, "cuff", "Ściągacz nogawki", "rib", "hemHalf*4*0.8", "18").Cut(2).Allowance("0.8");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Drawstring, wb.Id, "waist*0.95/2 - 2", "2", "waist*0.95/2 - 5", "16", size: 0.7, color: "#E6E6E6", finish: "fabric", name: "Sznurek");
        var s1 = Sew(p, front, "WS", back, "WS", "Boki");
        var s2 = Sew(p, front, "HI", back, "HI", "Szew wewnętrzny");
        var s3 = Sew(p, front, "CX", back, "CX", "Krok");
        var s4 = Sew(p, wb, "C", front, "W0", "Pasek");
        Step(p, "Nogawki", "Zszyj boki (z kieszeniami w szwie) i szwy wewnętrzne.", [front, back], [s1, s2]);
        Step(p, "Krok", "Zszyj krok jednym szwem od przodu do tyłu.", [front, back], [s3]);
        Step(p, "Pasek i ściągacze", "Przyszyj pasek, wciągnij gumę i sznurek. Przyszyj ściągacze do nogawek naciągając je.", [wb, cuff, front, back], [s4]);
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
            - bawełna lub flanela 1,3 m (dla rozmiaru M), guma 2,5 cm.
            """);
        Mat(p, "cotton", "Bawełna w paski", FabricTypes.Cotton, "#E8EEF5", 130, "stripes", "#2D4F8A");
        p.ThreadColor = "#2D4F8A";
        MenSizes(p, "S", "M", "L", "XL");
        TrouserVars(p, "rise + inseam + 1", "14", "13");
        var front = Trouser(p, "front", "Przód", "cotton", back: false).Allowance("1").Sa("W0", "4", "tunel");
        var back = Trouser(p, "back", "Tył", "cotton", back: true).Allowance("1").Sa("W0", "4", "tunel");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Label, back.Id, "4", "2", size: 3, color: "#FFFFFF", finish: "fabric", name: "Metka", text: "ZZZ");
        var s1 = Sew(p, front, "WS", back, "WS", "Boki");
        var s2 = Sew(p, front, "HI", back, "HI", "Szew wewnętrzny");
        var s3 = Sew(p, front, "CX", back, "CX", "Krok");
        Step(p, "Nogawki", "Zszyj boki i szwy wewnętrzne każdej nogawki.", [front, back], [s1, s2]);
        Step(p, "Krok", "Wsuń nogawkę w nogawkę (prawymi stronami do siebie) i zszyj krok.", [front, back], [s3]);
        Step(p, "Tunel i podwinięcie", "Podwiń tunel 1 + 3 cm, przestebnuj zostawiając 5 cm, wciągnij gumę. Podwiń nogawki.", [front, back]);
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
            - canvas 400 g/m² – 1 m,
            - pasek skórzany 2,5 cm – 2,5 m, 8 nitów, 2 kółka/klamry.

            ## Parametry
            Szerokość i długość wynikają ze wzrostu i obwodu bioder – fartuch rośnie razem z właścicielem.
            """);
        Mat(p, "canvas", "Canvas woskowany", FabricTypes.Canvas, "#6E6248", 400);
        p.ThreadColor = "#E8DCC0";
        Vars(p,
            ("bibW", "26", "Szerokość śliniaka"),
            ("skirtW", "hip*0.6", "Szerokość dołu"),
            ("apronL", "height*0.5", "Długość"),
            ("bibH", "26", "Wysokość śliniaka"));
        var apron = Piece(p, "apron", "Fartuch", "canvas")
            .Pt("TL", "-bibW/2", "0").Pt("TR", "bibW/2", "0").Pt("SR", "skirtW/2", "bibH + 8").Pt("BR", "skirtW/2", "apronL")
            .Pt("BL", "-skirtW/2", "apronL").Pt("SL", "-skirtW/2", "bibH + 8")
            .Pt("r1", "bibW/2 + 1", "bibH*0.8", true).Pt("r2", "skirtW/2 - 6", "bibH + 6", true)
            .Pt("l1", "-skirtW/2 + 6", "bibH + 6", true).Pt("l2", "-bibW/2 - 1", "bibH*0.8", true)
            .Outline("TL", "TR", "SR", "BR", "BL", "SL").C("TR", "r1", "r2").C("SL", "l1", "l2")
            .Sa("TL", "3", "obłożenie").Sa("BR", "3", "dół").Allowance("2")
            .Grain("0", "8", "apronL - 10").Place("front", top: 8);
        var pocket = Rect(p, "pocket", "Kieszeń na narzędzia", "canvas", "skirtW - 10", "22").Allowance("1.5").Sa("A", "3");
        pocket.Place("pocket", top: 62, offset: -26)
            .Pt("Q1", "B.x/3", "0").Pt("Q2", "B.x/3", "C.y").Line("Q1", "Q2", "przeszycie przegródki")
            .Pt("Q3", "B.x*2/3", "0").Pt("Q4", "B.x*2/3", "C.y").Line("Q3", "Q4", "przeszycie przegródki");
        var chest = Rect(p, "chestPocket", "Kieszonka na piersi", "canvas", "13", "14").Allowance("1.5").Sa("A", "3");
        chest.Place("pocket", top: 18, offset: -6.5);
        ProjectEditor.AddAccessory(p, AccessoryTypes.Ribbon, apron.Id, "-bibW/2 + 2", "0", "-bibW/2 + 2", "-30", size: 2.5, color: "#5A3A22", finish: "leather", name: "Pasek na szyję");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Ribbon, apron.Id, "bibW/2 - 2", "0", "bibW/2 - 2", "-30", size: 2.5, color: "#5A3A22", finish: "leather", name: "Pasek na szyję 2");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Rivet, apron.Id, "-bibW/2 + 2", "2", "bibW/2 - 2", "2", count: 2, size: 1, color: "#B87333", finish: "metal", name: "Nity pasków");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Rivet, pocket.Id, "1", "1", "B.x - 1", "1", count: 4, size: 0.9, color: "#B87333", finish: "metal", name: "Nity kieszeni");
        ProjectEditor.AddAccessory(p, AccessoryTypes.Patch, chest.Id, "6.5", "8", size: 5, color: "#2B2B2B", finish: "leather", name: "Naszywka", text: "SC");
        Step(p, "Obrębienie", "Podwiń wszystkie brzegi fartucha podwójnie i przestebnuj podwójnym ściegiem jasną nicią.", [apron]);
        Step(p, "Kieszenie", """
            Podwiń górę kieszeni 3 cm, zaprasuj boki, przyszyj kieszeń i wykonaj przeszycia przegródek. Rogi wzmocnij nitami.
            """, [apron, pocket, chest]).Pose(pocket, lift: 4).Pose(chest, lift: 4);
        Step(p, "Paski", "Przynituj skórzane paski do śliniaka i do boków (paski wiązane w talii).", [apron]);
        return p;
    }
}

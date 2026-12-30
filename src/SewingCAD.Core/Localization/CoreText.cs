using System.Globalization;

namespace SewingCAD.Core.Localization;

/// <summary>
/// Translates messages produced by the core library (validation errors, evaluation errors).
/// The English template is the key; <see cref="Language"/> is set by the desktop app when the user switches language.
/// The MCP server keeps English.
/// </summary>
public static class CoreText
{
    private static volatile string _language = "en";
    private static readonly AsyncLocal<string?> Scoped = new();

    /// <summary>"en" or "pl". Setting it changes the language of the whole program; see <see cref="Use"/> for one operation.</summary>
    public static string Language
    {
        get => Scoped.Value ?? _language;
        set => _language = Known(value);
    }

    public static bool IsPolish => Language == "pl";

    /// <summary>Another language for this flow of execution only, until disposed. Work running side by side keeps its own.</summary>
    public static IDisposable Use(string language)
    {
        var scope = new Scope(Scoped.Value);
        Scoped.Value = Known(language);
        return scope;
    }

    private static string Known(string language) => language == "pl" ? "pl" : "en";

    private sealed class Scope(string? before) : IDisposable
    {
        public void Dispose() => Scoped.Value = before;
    }

    /// <summary>Translates a fixed English text.</summary>
    public static string T(string english) =>
        IsPolish && Polish.TryGetValue(english, out var pl) ? pl : english;

    /// <summary>Translates an English template and formats it with the arguments.</summary>
    public static string F(string englishTemplate, params object?[] args) =>
        string.Format(CultureInfo.InvariantCulture, T(englishTemplate), args);

    private static readonly Dictionary<string, string> Polish = new(StringComparer.Ordinal)
    {
        ["This project is not clothing, so body measurements do not change it"] = "Ten projekt nie jest ubraniem, więc wymiary ciała go nie zmieniają",
        ["{0} (person)"] = "{0} (osoba)",
        ["'{0}' has none of the measurements this pattern uses"] = "Osoba „{0}” nie ma żadnego z wymiarów, których używa ten wykrój",

        // name kinds (used inside other messages, genitive in Polish)
        ["measurement"] = "wymiaru",
        ["variable"] = "zmiennej",
        ["point"] = "punktu",
        ["piece id"] = "identyfikatora elementu",
        ["seam allowance"] = "naddatku na szew",

        // pattern check
        ["ease"] = "różnicy długości",
        ["Default"] = "Domyślne",
        ["No seam '{0}'"] = "Brak szwu „{0}”",
        ["Edge {0} of {1} already belongs to this seam"] = "Krawędź {0} elementu {1} już należy do tego szwu",
        ["The seam refers to an edge that no longer exists"] = "Szew wskazuje krawędź, której już nie ma",
        ["{0}: {1} is {2:0.0} cm too long"] = "{0}: {1} – o {2:0.0} cm za długo",
        ["{0}: the fold edge is curved, but fabric can only be folded along a straight line"] = "{0}: krawędź złożenia jest łukiem, a tkaninę można złożyć tylko wzdłuż linii prostej",
        ["{0}: the fold is not parallel to the grain line ({1:0.#}° off), so the unfolded piece would be crooked in the middle"] = "{0}: linia złożenia nie jest równoległa do nitki prostej (odchylenie {1:0.#}°) – po rozłożeniu środek elementu będzie krzywy",
        ["No notion '{0}'"] = "Brak dodatku „{0}”",
        ["{0}: the seam allowances differ ({1}), so the cut edges will not match"] = "{0}: różne naddatki na szew ({1}) – brzegi nie zejdą się przy zszywaniu",
        ["Choose edges that lie next to each other"] = "Wybierz krawędzie leżące obok siebie",
        ["A facing cannot be made along the fold"] = "Odszycia nie można zrobić wzdłuż złożenia",
        ["Choose some of the edges, not the whole outline"] = "Wybierz część krawędzi, nie cały kontur",
        ["The facing is wider than the edge next to it ({0:0.0} cm). Make it narrower"] = "Odszycie jest szersze niż sąsiednia krawędź ({0:0.0} cm). Podaj mniejszą szerokość",
        ["The facing would cross itself. Make it narrower"] = "Odszycie przecięłoby się samo ze sobą. Podaj mniejszą szerokość",
        ["{0} facing"] = "{0} – odszycie",
        ["Sew to {0} right sides together, turn and press. Interface the whole piece."] = "Przyszyj do elementu {0} prawymi stronami do siebie, wywiń i zaprasuj. Podklej flizeliną.",
        ["Fold the dart closed on the paper before cutting the facing."] = "Przed krojeniem odszycia złóż zaszewkę na papierze.",
        ["free edge"] = "wolny brzeg",
        ["How much of a full circle the skirt is (1, 0.75, 0.5 or 0.25)"] = "Jaka część koła tworzy spódnicę (1; 0,75; 0,5 lub 0,25)",
        ["Side seams"] = "Boki",
        ["front"] = "przód",
        ["back"] = "tył",
        ["Sizes without their own value (the default is used): {0}"] = "Rozmiary bez własnej wartości (użyto domyślnej): {0}",
        ["{0}: the seam allowances overlap at the slit – the piece can only be cut with narrower ones (open the slit wider or join the piece from two parts)"] =
            "{0}: naddatki na szew nachodzą na siebie przy rozcięciu – element da się wyciąć tylko z węższymi (rozsuń rozcięcie albo zszyj element z dwóch części)",
        ["{0}: the slit is narrower than its seam allowances. The cutting line runs along its middle: finish it with a facing or binding and set the allowance of its edges to 0, or open the slit wider"] =
            "{0}: rozcięcie jest węższe niż naddatki na szew. Linia cięcia biegnie jego środkiem: wykończ je odszyciem albo lamówką i ustaw na jego krawędziach naddatek 0 albo rozsuń rozcięcie szerzej",
        ["{0}: above the crotch the front is not sewn to the back. Make two seams: the two fronts together and the two backs together (each edge to itself)"] =
            "{0}: powyżej kroku przodu nie zszywa się z tyłem. Zrób dwa szwy: oba przody ze sobą i oba tyły ze sobą (każda krawędź ze swoim odbiciem)",
        ["{0}: the outline crosses itself"] = "{0}: kontur przecina sam siebie",
        ["{0} is wider ({1:0} cm) than the fabric {2} ({3:0} cm)"] = "{0} jest szerszy ({1:0} cm) niż tkanina {2} ({3:0} cm)",
        ["{0} – used in {1} places: {2}"] = "{0} – występuje w {1} miejscach: {2}",
        ["{0} must be greater than zero"] = "{0}: podaj wartość większą od zera",
        ["{0}: {1:0.##} cm is unusual (typically {2}–{3} cm)"] = "{0}: {1:0.##} cm to nietypowa wartość (zwykle {2}–{3} cm)",
        ["{0}: {1:0.##} cm is far too much"] = "{0}: {1:0.##} cm to o wiele za dużo",
        ["pieces"] = "elementy",
        ["materials"] = "materiały",
        ["seams"] = "szwy",
        ["images"] = "obrazki",
        ["Two {0} have the same id '{1}'"] = "Dwa obiekty z listy „{0}” mają ten sam identyfikator „{1}”",
        ["{0}: edge {1} of {2} is already sewn by the seam {3}"] = "{0}: krawędź {1} elementu {2} jest już zszyta szwem {3}",
        ["Edge {0} of {1} is already sewn by the seam '{2}'"] = "Krawędź {0} elementu {1} jest już zszyta szwem „{2}”",
        ["{0} is not sewn to anything (add its seams)"] = "{0} nie jest z niczym zszyty (dodaj szwy tego elementu)",
        ["{0}: the crotch ({1}) is not sewn: sew it to its mirror image"] = "{0}: krok ({1}) nie jest zszyty – zszyj tę krawędź z jej lustrzanym odbiciem",
        ["edge {0}"] = "krawędź {0}", ["edges {0}"] = "krawędzie {0}",
        ["{0}: the inseam ({1}) is not sewn"] = "{0}: wewnętrzny szew nogawki ({1}) nie jest zszyty",
        ["{0}: the side ({1}) is not sewn"] = "{0}: bok ({1}) nie jest zszyty",
        ["{0}: the shoulder ({1}) is not sewn"] = "{0}: ramię ({1}) nie jest zszyte",
        ["{0}: no sleeve is sewn into the armhole ({1})"] = "{0}: do podkroju pachy ({1}) nie wszyto rękawa",
        ["{0}: the centre back ({1}) is not sewn and nothing fastens it"] = "{0}: środek tyłu ({1}) nie jest zszyty ani zapinany",
        ["{0} on {1} has no end, so its length is not known (give x2 and y2)"] = "{0} na elemencie {1}: brak końca, więc nie wiadomo, jak ma być długi (podaj x2 i y2)",
        ["zipper"] = "zamek", ["ribbon"] = "wstążka", ["lace"] = "koronka", ["fringe"] = "frędzle", ["drawstring"] = "sznurek", ["elastic"] = "guma",
        ["{0} has no grain line"] = "{0} nie ma nitki prostej",

        // editing
        ["Invalid {0} name '{1}'. Use letters, digits and '_' (must not start with a digit)."] =
            "Nieprawidłowa nazwa {0}: „{1}”. Używaj liter, cyfr i „_” (nazwa nie może zaczynać się od cyfry).",
        ["Invalid formula for {0}: {1}"] = "Błędna formuła dla {0}: {1}",
        ["'{0}' is already a variable"] = "„{0}” jest już zmienną",
        ["'{0}' is already a measurement"] = "„{0}” jest już wymiarem",
        ["'{0}' already exists"] = "„{0}” już istnieje",
        ["No measurement '{0}'"] = "Brak wymiaru „{0}”",
        ["No variable '{0}'"] = "Brak zmiennej „{0}”",
        ["Profile name is required"] = "Podaj nazwę osoby / rozmiaru",
        ["Unknown measurement '{0}'"] = "Nieznany wymiar „{0}”",
        ["No profile '{0}'"] = "Brak osoby / rozmiaru „{0}”",
        ["No piece '{0}'"] = "Brak elementu „{0}”",
        ["Piece name is required"] = "Podaj nazwę elementu",
        ["Piece id '{0}' already exists"] = "Element o identyfikatorze „{0}” już istnieje",
        ["No material '{0}'"] = "Brak materiału „{0}”",
        ["No point '{0}' in {1}"] = "Brak punktu „{0}” w elemencie {1}",
        ["No point '{0}'"] = "Brak punktu „{0}”",
        ["Point '{0}' already exists"] = "Punkt „{0}” już istnieje",
        ["Quadratic curve needs control1"] = "Krzywa kwadratowa potrzebuje punktu kontrolnego",
        ["Cubic curve needs control1 and control2"] = "Krzywa sześcienna potrzebuje dwóch punktów kontrolnych",
        ["An outline needs at least 3 points"] = "Obrys musi mieć co najmniej 3 punkty",
        ["edge length"] = "długości krawędzi",
        ["Only a straight edge can be given a length"] = "Długość można nadać tylko prostej krawędzi",
        ["The length of an edge must be more than 0 cm"] = "Długość krawędzi musi być większa niż 0 cm",
        ["This edge has no direction yet: move one of its ends first"] = "Krawędź nie ma jeszcze kierunku: najpierw przesuń jeden z jej końców",
        ["The length between '{0}' and '{1}' follows from the formulas of other points: change those"] = "Długość między „{0}” i „{1}” wynika z formuł innych punktów: zmień tamte",
        ["The outline would have no area left: remove the piece instead"] = "Z konturu nic by nie zostało: usuń cały element",
        ["width"] = "szerokość",
        ["height"] = "wysokość",
        ["height of the point"] = "wysokość szpica",
        ["radius of the corners"] = "promień narożników",
        ["The {0} of the piece must be between 0 and {1} cm"] = "Wymiar elementu „{0}” musi być większy od 0 i nie większy niż {1} cm",
        ["Width of {0}"] = "Szerokość: {0}",
        ["Height of {0}"] = "Wysokość: {0}",
        ["Edge index {0} out of range"] = "Nie ma krawędzi o numerze {0}",
        ["Invalid colour '{0}' (use #RRGGBB)"] = "Nieprawidłowy kolor „{0}” (użyj #RRGGBB)",
        ["Invalid colour '{0}'"] = "Nieprawidłowy kolor „{0}”",
        ["Material id '{0}' already exists"] = "Materiał o identyfikatorze „{0}” już istnieje",
        ["Edge {0} out of range for {1}"] = "Element {1} nie ma krawędzi {0}",
        ["Embroidery stroke needs pairs of coordinates (at least 2 points)"] = "Ścieg haftu potrzebuje par współrzędnych (co najmniej 2 punkty)",
        ["No seam '{0}'"] = "Brak szwu „{0}”",
        ["Unknown fabric '{0}'. Known: {1}"] = "Nieznany rodzaj tkaniny „{0}”. Dostępne: {1}",
        ["Unknown accessory type '{0}'. Known: {1}"] = "Nieznany rodzaj dodatku „{0}”. Dostępne: {1}",
        ["Empty project file"] = "Pusty plik projektu",
        ["This is not a SewingCAD project"] = "To nie jest projekt SewingCAD",
        ["This project was created by a newer SewingCAD (format {0}). Please update the application."] = "Ten projekt zapisano w nowszej wersji SewingCAD (format {0}). Zaktualizuj program.",
        ["centre back"] = "środek tyłu",
        ["centre front"] = "środek przodu",
        ["front edge"] = "krawędź przodu",
        ["neckline"] = "dekolt",
        ["shoulder"] = "ramię",
        ["armhole"] = "pacha",
        ["side"] = "bok",
        ["cap back"] = "główka tył",
        ["cap front"] = "główka przód",
        ["underarm seam"] = "szew rękawa",
        ["waist"] = "talia",
        ["inseam"] = "szew wewnętrzny",
        ["back crotch"] = "krok tył",
        ["front crotch"] = "krok przód",
        ["hem"] = "dół",
        ["Unknown block '{0}'"] = "Nieznany blok „{0}”",
        ["Button extension"] = "Zakładka na guziki",
        ["Radius"] = "Promień",
        ["Edge {0} is not a curve"] = "Krawędź {0} nie jest krzywą",
        ["Edge {0} is already a curve"] = "Krawędź {0} jest już krzywą",
        ["Invalid name '{0}'"] = "Nieprawidłowa nazwa „{0}”",
        ["No image '{0}'"] = "Brak obrazka „{0}”",
        ["There is no photo under the pattern"] = "Pod wykrojem nie ma zdjęcia",
        ["The photo is locked"] = "Zdjęcie jest zablokowane",
        ["The two points must lie apart"] = "Te dwa punkty muszą leżeć w różnych miejscach",
        ["The distance must be greater than 0"] = "Odległość musi być większa od 0",
        ["The angle must be a number"] = "Kąt musi być liczbą",
        ["The picture is damaged"] = "Obrazek jest uszkodzony",
        ["Only JPEG and PNG pictures are supported"] = "Obsługiwane są tylko obrazy JPEG i PNG",
        ["No step {0}"] = "Brak kroku {0}",
        ["The project already has instructions"] = "Projekt ma już instrukcję",
        ["Draw or add a piece first"] = "Najpierw narysuj lub dodaj element",
        ["Unknown figure kind '{0}'"] = "Nieznany rodzaj ilustracji „{0}”",
        ["The point is used by an edge – delete the edge first"] = "Punkt jest używany przez krawędź – najpierw usuń krawędź",

        ["Point '{0}' is calculated from '{1}': align to '{1}' instead (select it last)"] =
            "Punkt „{0}” jest wyliczany z punktu „{1}”: wyrównaj do „{1}” (zaznacz go jako ostatni)",

        ["dart"] = "zaszewka",
        ["A dart cannot open on the fold"] = "Zaszewka nie może się otwierać na złożeniu",
        ["The dart must be longer than it is wide and fit on the edge"] = "Zaszewka musi być dłuższa niż szersza i mieścić się na krawędzi",
        ["There is no dart with its tip at '{0}' in {1}"] = "Nie ma zaszewki z czubkiem w punkcie „{0}” ({1})",
        ["Choose a place outside the dart"] = "Wybierz miejsce poza zaszewką",
        ["The cut must end on another edge"] = "Cięcie musi kończyć się na innej krawędzi",
        ["The fold edge must stay in one piece"] = "Krawędź na złożeniu musi zostać w całości",
        ["Close the outline of the piece first"] = "Najpierw zamknij obrys elementu",
        ["{0}: how far the cut {1}–{2} opens"] = "{0}: o ile rozsuwa się cięcie {1}–{2}",

        // sizes and assistants
        ["'{0}' is not a corner of the outline of {1}"] = "„{0}” nie jest narożnikiem konturu elementu {1}",
        ["distance"] = "odległości",
        ["overlap"] = "zakładki",
        ["{0:0.#} cm does not fit on the edge {1}–{2} ({3:0.0} cm)"] = "{0:0.#} cm nie mieści się na krawędzi {1}–{2} ({3:0.0} cm)",
        ["An index is only used for the outline"] = "Numer krawędzi podaje się tylko dla konturu",
        ["Choose at least one size"] = "Wybierz co najmniej jeden rozmiar",
        ["The project has none of the standard body measurements"] = "W projekcie nie ma żadnego standardowego wymiaru ciała",
        ["Unknown size table '{0}'. Known: {1}"] = "Nieznana tabela rozmiarów „{0}”. Dostępne: {1}",
        ["No size '{0}' in the table. Known: {1}"] = "W tabeli nie ma rozmiaru „{0}”. Dostępne: {1}",
        ["Choose the waist edges"] = "Wybierz krawędzie talii",
        ["The fold is not a waist edge"] = "Złożenie nie jest krawędzią talii",
        ["Waistband"] = "Pasek",
        ["Finished height of the waistband"] = "Wysokość gotowego paska",
        ["Overlap of the waistband for the button"] = "Zakładka paska na guzik",
        ["fold line"] = "linia złożenia",
        ["Sew the short ends together, then the band to the waist. Fold it in half."] = "Zszyj krótsze brzegi, przyszyj pasek do talii i złóż go wzdłuż na pół.",
        ["Interface the whole length, fold in half. The notches mark the overlap, the centres and the side seams."] = "Podklej flizeliną na całej długości i złóż wzdłuż na pół. Nacięcia oznaczają zakładkę, środki i szwy boczne.",
        ["{0} – ends"] = "{0} – końce",
        ["Waistband button"] = "Guzik paska",
        ["Interfacing"] = "Flizelina",
        ["Fusible"] = "Klejowa",
        ["{0} – interfacing"] = "{0} – flizelina",
        ["Fuse it to the wrong side along the slanted opening. It has no seam allowance."] = "Naprasuj od lewej strony wzdłuż skośnego wejścia. Bez naddatków na szwy.",
        ["Fuse it to the wrong side of {0}. It has no seam allowance."] = "Naprasuj na lewą stronę elementu {0}. Bez naddatków na szwy.",
        ["Fuse it to the outer half of the waistband, up to the fold line. It has no seam allowance."] = "Naprasuj na zewnętrzną połowę paska, do linii złożenia. Bez naddatków na szwy.",
        ["distance from the side"] = "odległości od boku",
        ["height of the opening"] = "wysokości wejścia",
        ["width of the bag"] = "szerokości worka",
        ["depth of the bag"] = "głębokości worka",
        ["'{0}' is not the corner between the waist and the side"] = "„{0}” nie jest narożnikiem między talią a bokiem",
        ["The bag must reach at least 6 cm below the opening"] = "Worek musi sięgać co najmniej 6 cm poniżej wejścia kieszeni",
        ["The bag must be at least 6 cm wider than the opening is slanted"] = "Worek musi być co najmniej o 6 cm szerszy niż odległość wejścia od boku",
        ["Slanted pocket: distance of the opening from the side, along the waist"] = "Kieszeń skośna: odległość wejścia od boku, mierzona wzdłuż talii",
        ["Slanted pocket: end of the opening, along the side"] = "Kieszeń skośna: koniec wejścia, mierzony wzdłuż boku",
        ["Slanted pocket: width of the bag"] = "Kieszeń skośna: szerokość worka",
        ["Slanted pocket: depth of the bag from the waist"] = "Kieszeń skośna: głębokość worka od talii",
        ["Pocket facing"] = "Obłożenie kieszeni",
        ["Pocket bag – back"] = "Worek kieszeni – tylny",
        ["Pocket bag – front"] = "Worek kieszeni – przedni",
        ["pocket facing"] = "obłożenie kieszeni",
        ["pocket opening"] = "wejście kieszeni",
        ["Pocket opening"] = "Wejście kieszeni",
        ["Pocket bag"] = "Worek kieszeni",
        ["Pocketing"] = "Podszewka kieszeni",
        ["Shows in the opening of the pocket. Topstitch its free edges on to the back bag, level at the waist and the side."] = "Widać je w wejściu kieszeni. Naszyj wolnymi brzegami na worek tylny, równo z talią i bokiem.",
        ["Lies against the body. The facing is sewn on to it, then it closes the pocket and is caught in the waist and side seams."] = "Leży od strony ciała. Najpierw naszyj na niego obłożenie, potem zszyj go z workiem przednim i wszyj w talię i bok.",
        ["Sew its slanted edge to the opening of the front right sides together, trim, understitch, turn and topstitch the opening."] = "Skośny brzeg przyszyj do wejścia kieszeni na przodzie prawymi stronami do siebie, przytnij naddatek i przeszyj worek 2 mm od szwu. Wywiń na lewą stronę i przestebnuj wejście.",
        ["A fly needs a front cut as a pair, with an edge at the centre"] = "Rozporek wymaga przodu krojonego w parze, z krawędzią na środku",
        ["Choose the centre front edge that ends at the waist"] = "Wybierz krawędź środka przodu, która dochodzi do talii",
        ["Length of the fly from the waist"] = "Długość rozporka od talii",
        ["Width of the fly facing"] = "Szerokość obłożenia rozporka",
        ["Fly facing"] = "Obłożenie rozporka",
        ["Fly shield"] = "Listewka rozporka",
        ["Interface it. Sew it to the front that lies on top, turn it inside, then sew one tape of the zip to it."] = "Podklej flizeliną. Przyszyj do przodu, który leży na wierzchu, wywiń do środka i przyszyj do niego jedną taśmę zamka.",
        ["Fold it lengthwise. It lies behind the zip, on the front that lies underneath."] = "Złóż wzdłuż na pół. Leży pod zamkiem, przy przodzie, który jest pod spodem.",
        ["fly"] = "rozporek",
        ["fly topstitching"] = "stębnowanie rozporka",
        ["Fly zip"] = "Zamek rozporka",
        ["There is a pocket at this corner already"] = "W tym narożniku jest już kieszeń",
        ["There is a zip here already"] = "W tym miejscu jest już zamek",
        ["Choose the side or the centre edge of a front or a back"] = "Wybierz bok albo środek przodu lub tyłu",
        ["A zip needs an edge that runs down from the top of the piece"] = "Zamek wszywa się w krawędź, która biegnie od góry elementu w dół",
        ["Sew this edge to the other piece first: the zip goes into the seam"] = "Najpierw połącz tę krawędź szwem z drugim elementem – zamek wszywa się w szew",
        ["There is a pocket in this side seam: put the zip into the centre seam of the back"] = "W tym szwie bocznym jest kieszeń – wszyj zamek w środek tyłu",
        ["Length of the zip opening"] = "Długość rozcięcia na zamek",
        ["Concealed zip"] = "Kryty zamek",
        ["Centre seam"] = "Szew środkowy",
        ["zip"] = "zamek",
        ["The waistband opens {0}, but the zip is {1}"] = "Pasek zapina się {0}, a zamek jest {1}",
        ["The waistband opens {0}, but {1} is cut on the fold and does not open there. Add a zip to that edge: it becomes a seam"] = "Pasek zapina się {0}, ale {1} jest krojony na złożeniu i tam się nie otwiera. Dodaj zamek na tej krawędzi – zmieni się wtedy w szew",
        ["The waistband opens {0}, but there is no zip yet: without one it does not go over the hips"] = "Pasek zapina się {0}, ale nie ma tam jeszcze zamka – bez niego nie przejdzie przez biodra",
        ["at the centre front"] = "na środku przodu",
        ["at the centre back"] = "na środku tyłu",
        ["at the side"] = "z boku",

        // drafting an own garment
        ["This edge is too short to give a direction"] = "Ta krawędź jest za krótka, żeby wyznaczyć kierunek",
        ["There is no room for a grain line in this piece"] = "W tym elemencie nie ma miejsca na nitkę prostą",
        ["Unknown region '{0}'. Known: {1}"] = "Nieznana część ciała „{0}”. Dostępne: {1}",
        ["The edge would have to be made upright first, but both its ends are tied to other points by formulas"] = "Tę krawędź trzeba najpierw wyprostować do pionu, ale oba jej końce są powiązane formułami z innymi punktami",
        ["The piece has no straight upright edge at its side that could lie on the fold"] = "Element nie ma z boku prostej, pionowej krawędzi, która mogłaby leżeć na złożeniu",
        ["There is nothing to tie here: this kind of piece usually keeps one size, or its points are formulas already"] = "Nie ma tu czego powiązać: taki element ma zwykle stały wymiar albo jego punkty są już formułami",
        ["This piece has no size '{0}'. Known: {1}"] = "Ten element nie ma wymiaru „{0}”. Dostępne: {1}",
        ["Give at least one place"] = "Podaj co najmniej jedno miejsce",
        ["Give at least one formula"] = "Podaj co najmniej jedną formułę",
        ["There is no usual measurement for this edge: write the formula"] = "Dla tej krawędzi nie ma typowego wymiaru – wpisz formułę",
        ["'{0}' uses no body measurement, so it would be the same in every size"] = "„{0}” nie korzysta z żadnego wymiaru ciała, więc byłoby takie samo w każdym rozmiarze",
        ["The point '{0}' would move: other formulas depend on this size"] = "Punkt „{0}” zmieniłby położenie: od tego wymiaru zależą inne formuły",
        ["Width at the widest place"] = "Szerokość w najszerszym miejscu",
        ["Width at the waist"] = "Szerokość w talii",
        ["Width of the neckline"] = "Szerokość dekoltu",
        ["Shoulder, measured across"] = "Ramię (w poziomie)",
        ["Depth of the armhole"] = "Głębokość pachy",
        ["Height of the sleeve cap"] = "Wysokość główki rękawa",
        ["Depth of the crotch"] = "Głębokość kroku",
        ["Length"] = "Długość",
        ["Height"] = "Wysokość",
        ["Choose a front: the piece must be marked as the front or a trouser front"] = "Wybierz przód: element musi być oznaczony jako przód albo przód nogawki",
        ["The seat needs more room than the front: move the crotch point of the back out by 3–5 cm"] = "Tył potrzebuje więcej miejsca niż przód: odsuń jego punkt kroku o 3–5 cm na zewnątrz",
        ["The neckline has several edges, so it was copied: raise it at the back by hand"] = "Dekolt składa się z kilku krawędzi, więc został skopiowany – podnieś go z tyłu ręcznie",
        ["Shoulder seams"] = "Ramiona",
        ["Inseams"] = "Szwy wewnętrzne nogawek",
        ["Front crotch seam"] = "Szew środka przodu",
        ["Back crotch seam"] = "Szew środka tyłu",
        ["This seam joins an edge to its own mirror image: it always matches"] = "Ten szew łączy krawędź z jej lustrzanym odbiciem – zawsze pasuje",
        ["The edges on one side of this seam do not follow each other: sew the pieces they belong to first"] = "Krawędzie po jednej stronie tego szwu nie leżą jedna za drugą: najpierw połącz szwem elementy, do których należą",
        ["One side of the seam must be a single piece with edges that follow each other, otherwise it cannot be walked"] = "Aby przyłożyć krawędzie, po jednej stronie szwu musi być jeden element, którego krawędzie leżą jedna za drugą",
        ["A notch must lie at least 0.3 cm from both ends of the seam ({0:0.0} cm)"] = "Nacięcie musi leżeć co najmniej 0,3 cm od obu końców szwu ({0:0.0} cm)",

        // evaluation
        ["Unknown point '{0}'"] = "Nieznany punkt „{0}”",
        ["Circular reference involving '{0}'"] = "Odwołanie cykliczne (formuła zależy sama od siebie): „{0}”",
        ["Result is not a finite number"] = "Wynik nie jest liczbą skończoną",
        ["Variable {0}"] = "Zmienna {0}",
        ["{0} seam allowance"] = "{0}: naddatek na szew",
        ["{0} edge {1}"] = "{0}: krawędź {1}",
        ["{0} edge {1} seam allowance"] = "{0}: naddatek na szew krawędzi {1}",
        ["{0} line {1}"] = "{0}: linia {1}",
        ["{0} outline"] = "{0}: obrys",
        ["Edge {0} ends at '{1}' but the next edge starts at '{2}' (outline must be a closed loop)"] =
            "Krawędź {0} kończy się w „{1}”, a następna zaczyna w „{2}” (obrys musi być zamknięty)",

        // expressions
        ["Unknown identifier '{0}' – did you mean '{1}'?"] = "Nieznana nazwa „{0}” – może chodzi o „{1}”?",
        ["Unknown identifier '{0}'"] = "Nieznana nazwa „{0}” (nie ma takiego wymiaru, zmiennej ani punktu)",
        ["Division by zero"] = "Dzielenie przez zero",
        ["Unknown operator '{0}'"] = "Nieznany operator „{0}”",
        ["sqrt of negative number"] = "Pierwiastek z liczby ujemnej",
        ["Unknown function '{0}'"] = "Nieznana funkcja „{0}”",
        ["Empty expression"] = "Pusta formuła",
        ["Unexpected '{0}' at position {1}"] = "Nieoczekiwany znak „{0}” na pozycji {1}",
        ["Unexpected end of expression"] = "Formuła urywa się w połowie",
        ["Expected '{0}'"] = "Brakuje „{0}”",
        ["round: the number of decimal places must be 0 to 15"] = "round: liczba miejsc po przecinku musi być od 0 do 15",
        ["Wrong number of arguments for '{0}'"] = "Zła liczba argumentów funkcji „{0}”",
    };
}

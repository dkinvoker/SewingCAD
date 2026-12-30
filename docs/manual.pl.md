# SewingCAD – krótka instrukcja

[English version](manual.en.md)

## 1. Start

![Strona startowa](images/pl-start.png)

**Nowy projekt** najpierw pyta, dla kogo szyjesz: dla kobiety, mężczyzny albo dziecka w wybranym rozmiarze lub dla osoby
z *Moich wymiarów*. Od tych wymiarów zaczyna się wykrój, a inne rozmiary dodasz w każdej chwili.

U góry strony startowej utworzysz **nowy projekt**, otworzysz plik `.swcad` i **Moje wymiary**. Niżej są *Ostatnie
projekty* z miniaturami wykrojów, a pod nimi **29 przykładowych projektów** pokazanych w 3D (kropki oznaczają
trudność). Przykłady zawęzisz kategorią, trudnością albo wyszukiwarką (polskich znaków nie trzeba pisać: „spodnica”
znajdzie spódnice). **Uszyj dla mnie** na karcie przykładu otwiera go od razu w Twoich wymiarach (przy kilku osobach
pyta, dla kogo). Przy angielskim interfejsie przykłady (nazwy, opisy, instrukcje i nazwy zmiennych) otwierają się po
angielsku, z tym samym wykrojem; już otwartego projektu zmiana języka nie tłumaczy. Przycisk ⚙ otwiera *Ustawienia*: język (polski/angielski), **wygląd** (systemowy, jasny lub ciemny –
przełącza go też przycisk ◐), aktualizacje, skojarzenie plików `.swcad` (w wersji przenośnej) i konfigurację **MCP**
dla agentów AI. Chcesz po prostu uszyć któryś wzór? Wybierz go i rozmiar (lista *Wymiary*) albo osobę, wydrukuj w skali
100% i kliknij **Szyję to** – na karcie przykładu albo u góry edytora. Jeśli program zamknął się przed zapisaniem projektu (awaria, brak prądu), na górze strony pojawi się
*Odnaleziona niezapisana praca* – kopia robiona co minutę – z przyciskami *Przywróć* i *Odrzuć*.

**Historia** (zegar na pasku edytora) pokazuje 20 ostatnich zapisów projektu z miniaturą i godziną. *Przywróć* wczytuje
wybraną wersję, a Ctrl+Z wraca do tej sprzed przywrócenia. Wersje leżą na tym komputerze, nie w pliku projektu. Zostają przy
projekcie także po zmianie nazwy lub przeniesieniu pliku, a kopia zrobiona przez *Zapisz jako…* dostaje też wersje oryginału.

### Moje wymiary

Przycisk **Moje wymiary** otwiera listę osób, dla których szyjesz. Dodaj osobę, wybierz sylwetkę i wpisz to, co masz
zmierzone – pola mogą zostać puste. Obok rysunek pokazuje, gdzie przyłożyć centymetr, i mówi jednym zdaniem, jak to
zrobić; wartość nietypowa dla ludzkiego ciała jest zaznaczona na czerwono. Zmiany zapisują się same. **Uszyj dla: …**
wpisuje wymiary do otwartego projektu jako profil o imieniu tej osoby (można to cofnąć). Lista zostaje na Twoim
komputerze (plik `people.json` obok ustawień programu) i nie trafia do żadnego projektu, dopóki sam jej nie użyjesz.
Pamiętaj, że przekazując taki projekt komuś, przekazujesz też wpisane w nim wymiary.
Rozmiar o takim samym imieniu (np. „M”) zostaje bez zmian, a profil osoby nazywa się wtedy „M (osoba)”. Wymiary
o własnych, niestandardowych nazwach nie są wypełniane – pasek stanu je wymienia. Gdy plik z osobami jest uszkodzony,
program mówi o tym i zachowuje jego kopię z datą. Kilka otwartych okien programu może działać naraz: listy osób
i ostatnich projektów łączą się, a niezapisana praca działającego okna nie jest pokazywana jako odnaleziona.

## 2. Wykrój

![Edytor wykroju](images/pl-pattern.png)

- **Lewy panel** – zakładki *Elementy, Wymiary, Materiały, Dodatki, Szwy*.
- **Środek** – kanwa. Kółko myszy: zoom, środkowy lub prawy przycisk, Spacja albo Alt + przeciąganie (poza uchwytami krzywych): przesuwanie,
  przycisk dopasowania (F): cały wykrój. Na dole kanwy jednowierszowa podpowiedź mówi, co robi wybrane narzędzie;
  przycisk **?** obok ją chowa i pokazuje (program to zapamiętuje), a po najechaniu na niego widać całą treść.
  Narzędzia i przyciski mają ikony – nazwa i skrót pojawiają się po najechaniu. W menu **Widok** włączysz nazwy
  punktów, naddatki, linie pomocnicze, dodatki i **wszystkie rozmiary** naraz (cienkie, kolorowe kontury), a przycisk obok chowa prawy panel, żeby zrobić więcej miejsca.
  Narzędzia: **Zaznacz** (V – przeciąganie punktów, uchwytów krzywych i elementów; dwuklik na krawędzi dodaje punkt),
  **Pióro** (P – rysowanie konturu), **Punkt**, **Linia**, **Krzywa**, **Haft** (rysowanie ściegu myszą).
- **Prawy panel** – właściwości wybranego elementu: materiał, liczba sztuk (*Sztuk ×*), na złożeniu / para lustrzana, naddatek
  na szew, **punkty** i **krawędzie**, umiejscowienie w 3D. Karta krawędzi rozwija się po kliknięciu, a punkty dodane przez
  narzędzia (kieszeń, pasek, rozporek) są schowane pod *Punkty pomocnicze* – korzystają z nich tylko formuły.

### Najszybszy start: bloki i pióro
- **Nowy element z bloku** wstawia gotowy, parametryczny element wyliczony z Twoich wymiarów: przód i tył korpusu,
  korpus damski z zaszewką piersiową i zaszewkami w talii (do talii; zszyty z panelami spódnicy daje sukienkę),
  przód koszuli z listwą, rękaw, przód i tył spodni, panel spódnicy, spódnica z pełnego koła, ¾ koła, półkola lub ćwiartki (przód i tył ze szwem bocznym), prostokąt, koło. Brakujące wymiary i zmienne
  (luz, długości) dodają się same – zmień je, a element przerysuje się.
- **Narysuj nowy element** tworzy pusty element i włącza **pióro**: kliknięcie stawia narożnik, *kliknij i przeciągnij*
  – krawędź wygina się w gładką krzywą, kliknięcie pierwszego punktu zamyka kontur, Enter/Esc kończy linię. Obok kursora
  widać długość i kąt krawędzi. **Wpisz liczbę** i naciśnij Enter, aby krawędź miała dokładnie taką długość w kierunku kursora.
  Krawędź za gładkim punktem wychodzi z niego gładko, nawet gdy tylko klikniesz; z **Altem** podczas wyciągania uchwytu powstaje
  załamanie. **Backspace** (lub Delete) cofa ostatni punkt. Niedokończony obrys możesz dorysować później: pióro zacznie od jego końca.
- **Własny element od zera**: po zamknięciu konturu program sam rozpoznaje, co to jest (przód, tył, rękaw…), kładzie połowę
  na złożeniu (środek odchylony od pionu najwyżej o 1,5° przy tym wyprostuje) i rysuje nitkę prostą. Jeśli się pomyli, popraw to nad rysunkiem w polu *To jest*, widocznym po kliknięciu elementu. Dalej:
  - *Powiąż z wymiarami…* zamienia narysowane liczby na formuły (np. `klatka/4 + 2`). W bieżącym rozmiarze kształt się nie
    zmienia, a w innych rośnie razem z ciałem. Pojedynczą prostą krawędź powiążesz przyciskiem *Z wymiaru…*.
  - *Zrób tył* tworzy z przodu tył z wyższym dekoltem, zszyty na ramionach i bokach. Tył zmienia się razem z przodem.
  - **Nitkę prostą** kliknij i przeciągnij (za koniec – obrócisz); menu krawędzi kładzie ją wzdłuż krawędzi.
- **Przyciąganie**: rysowany lub przeciągany punkt ustawia się w linii z innymi punktami (pokazuje to różowa linia) albo co
  0,5 cm. Z **Shiftem** linia biegnie poziomo, pionowo lub pod kątem 45°, z **Ctrl** przyciąganie nie działa, a **Esc** przerywa
  przeciąganie.
- **Kształt** (R): przeciągnij prostokąt i wpisz jego wymiary – tak najszybciej powstaje kieszeń, klapka, patka czy bok torby.
  Dół może być prosty, w szpic albo zaokrąglony. *Połowa na złożeniu* rysuje pół elementu, a *Nazwij wymiary* zapisuje szerokość
  i wysokość jako zmienne w zakładce Wymiary.
- **Przeciąganie punktu** od razu pokazuje nowy obrys, a dawny zostaje widoczny jako cienka linia. Uchwyty krzywych idą za swoim
  punktem, a gładkie przejście zostaje gładkie; z **Altem** przesuniesz jeden uchwyt niezależnie od drugiego. Pod zaznaczonym
  punktem na liście widać jego położenie w cm, a punkty użyte w jego formułach są wyróżnione na liście i na rysunku. Gdy
  przeciągnięcie zmieni formułę, pasek na dole okna pokaże, z czego na co.
- **Kilka punktów w jednym miejscu**: klik wybiera najbliższy, a kolejny klik następny, np. uchwyt krzywej leżący pod punktem.
- **Końce złożenia** przesuwają się tylko wzdłuż niego, dzięki czemu środek rozłożonego elementu pozostaje prosty. Z **Altem**
  zdejmiesz koniec z tej linii. Kontrola wykroju zgłasza złożenie, które nie jest równoległe do nitki prostej.
- **Dodatki, linie wewnętrzne i nacięcia** też można przeciągać. Klik w guzik lub zamek otwiera jego kartę w zakładce *Dodatki*,
  a klik w linię wewnętrzną wyróżnia ją na liście. Zaznaczony zamek lub wstążkę możesz przeciągnąć za jeden koniec; rząd guzików
  przesuwa się w całości.
- Po kliknięciu krawędzi pojawia się pasek **Zaznaczona krawędź**: długość (przy prostej krawędzi wpisz inną, np. `18,5` albo
  `talia/4 + 2`), *Dodaj punkt* (podział w połowie), *Zamień na
  krzywą* / *Wyprostuj* i *Na złożeniu*. Przeciągnięcie krawędzi przesuwa oba jej końce, a Delete ją usuwa i łączy sąsiednie. Shift+klik zaznacza kilka krawędzi: pasek pokazuje ich łączną długość, a przeciąganie, złożenie i usuwanie dotyczą wszystkich naraz. Gdy przeciągasz krawędź lub jej koniec, etykieta pokazuje, z czym jest zszyta: `25,9 cm · tył 24,1 → +1,8`. Pomarańczowe kwadraty to **uchwyty krzywej** – przeciągnij je, aby zmienić kształt.
  Nowe punkty i uchwyty są formułami istniejących punktów, więc kształt podąża za zmianą rozmiaru.
- Przycisk **Dodaj…** nad kanwą jest zawsze pod ręką. Gdy element ma krawędź, od której dana część może się zaczynać, program
  sam ją zaznacza i otwiera formularz; inaczej mówi, co zaznaczyć. Nowe elementy lądują na wolnym miejscu rysunku, a do instrukcji dopisuje się ilustrowany krok.
  - *Pasek…* (krawędź talii) rysuje pasek o długości całej talii po zszyciu zaszewek, z zakładką na guzik i nacięciami przy środkach
    i bokach, i od razu go przyszywa. Najpierw połącz szwem boki, wtedy pasek obejmie przód i tył. Zapięcie wypada tam, gdzie jest
    zamek; program ostrzeże, jeśli ubranie w tym miejscu się nie otwiera.
    Pasek z zapięciem dostaje też flizelinę na zewnętrzną połowę, dzięki czemu trafia ona na listę zakupów.
  - *Kieszeń…* (talia lub bok przodu) wycina skośne wejście kieszeni i tworzy obłożenie, oba worki i pasek flizeliny do wejścia. Jej wymiary znajdziesz potem
    w zmiennych.
  - *Rozporek…* (środek przodu krojonego w parze) tworzy obłożenie i listewkę razem z flizeliną, rysuje stębnowanie i dodaje zamek. Szew środkowy
    zaczyna się tam, gdzie rozporek się kończy.
  - *Zamek…* (bok albo środek przodu lub tyłu) wszywa kryty zamek i zaznacza nacięciem jego koniec. Element krojony na złożeniu
    zmienia się wtedy w parę ze szwem na środku. Z boku zamek jest tylko w lewym szwie.
  - *Odszycie…* (zaznacz najpierw krawędź: dekolt, pachę lub talię) tworzy odszycie o podanej szerokości jako nowy element
    zmieniający się z rozmiarem.
- **Kilka punktów naraz**: Shift+klik, ramka z Shiftem albo Ctrl+A. Zaznaczone punkty przeciągasz razem, a przyciski
  *W pionie* i *W poziomie* ustawiają je w linii z zaznaczonym jako ostatni.
- **Zaszewka** (D): kliknij krawędź, aby narysować zaszewkę o podanej szerokości i długości. Aby **przenieść** istniejącą
  (np. piersiową z boku na ramię), kliknij ją, a potem miejsce na innej krawędzi. Zszyty kształt się nie zmienia.
- **Rozcięcie** (X): kliknij krawędź, która ma się poszerzyć (np. dół), a potem koniec cięcia (np. talię). Części
  rozsuwają się w wachlarz albo, z opcją *na obu końcach*, równo (zakładki, marszczenie). Wielkość rozsunięcia trafia do
  zmiennych (`rozcięcie1`), więc możesz ją potem zmienić. W obu narzędziach wykrój nadal podąża za rozmiarem; pierwotne
  punkty zostają na końcu listy jako ukryte.
- **Miarka** (M): wskaż krawędź, aby zobaczyć jej długość, albo kliknij dwa miejsca, aby zmierzyć odległość w linii
  prostej i po obrysie. Z Shiftem miarka trzyma poziom lub pion.
- **Całe elementy**: Ctrl+C i Ctrl+V kopiują element z dodatkami i haftem, także do innego projektu, a Ctrl+D go powiela. Kliknięty
  element przesuniesz strzałkami i usuniesz klawiszem Delete. **Prawy przycisk myszy** na punkcie, krawędzi, dodatku lub elemencie
  otwiera menu z tym, co można z nim zrobić. W menu elementu są też *Odbij* i *Obróć o 90°*, które zachowują formuły. Podgląd 3D
  zakłada, że dół ubrania jest na dole rysunku, więc część ubrania obrócona lub odbita w pionie wygląda w nim źle.

### Odrysowanie gotowego wykroju ze zdjęcia

*Widok → Zdjęcie do odrysowania…* podkłada pod rysunek zdjęcie lub skan papierowego wykroju (zdjęcie rób z góry, na
wprost, z linijką w kadrze). Kliknij na zdjęciu oba końce znanej odległości – linijki albo kwadratu kontrolnego 5 cm – wpisz
ją na pasku i naciśnij Enter: od tej chwili zdjęcie jest w skali. *Wyprostuj* ustawia zaznaczoną linię, np. nitkę prostą,
w pionie lub poziomie. Zdjęcie przesuwasz myszą, a za narożnik obracasz. Gdy leży dobrze, *Zablokuj* je i odrysuj kontur
piórem (P). Zdjęcie zapisuje się w projekcie, ale się nie drukuje; ukryjesz je w menu *Widok*.

### Formuły
Każda współrzędna punktu to formuła, np. `talia/4 + 2`, `NS.x + ramię`, `max(klatka; biodra)/4`, `Tył.A.y`
(punkt z innego elementu), `front.SH.len` (długość krawędzi, która zaczyna się w punkcie SH – np. do dopasowania
rękawa albo kołnierza). Przeciągnięcie punktu myszą **poprawia formułę** (dodaje przesunięcie), nie zamienia jej
na liczbę. Krawędź może być linią, krzywą z uchwytami (krzywa Béziera) lub **złożeniem**; może mieć własny naddatek
(np. 3 cm na podwinięcie dołu). Punkty pomocnicze (kontrolne) nie są drukowane.
Ułamki możesz pisać z przecinkiem (`2,5`). Argumenty funkcji rozdzielaj średnikiem: `max(2,5; 3)` – bez średnika
`max(2,5)` oznacza dwie liczby, 2 i 5, a `min(talia; 2,5)` albo `min(talia, 2,5)` – talię i 2,5. Pole z formułą, której nie da się obliczyć, ma czerwoną ramkę; po najechaniu
widać powód.

## 3. Wymiary, rozmiary i zmienne

![Wymiary](images/pl-measurements.png)

Na górze zakładki **Wymiary** wybierzesz osobę z *Moich wymiarów* (*Uszyj dla*). Pod nią jest **Fason**: długości, poszerzenia
i luzy tego ubrania w centymetrach, z przyciskami − i +. Zmiana działa od razu i w każdym rozmiarze, bo dopisuje się do
formuły (`wzrost*0.4` → `wzrost*0.4 + 3`), więc wykrój nadal idzie za wymiarami. *Więcej szczegółów* pokazuje także drobne
wielkości (mankiety, listwy). Niżej są wymiary ciała (z opisem, jak je zdjąć; te, których wykrój nie używa, są schowane pod
*Pokaż nieużywane wymiary*), **zmienne** (formuły wspólne dla wykroju,
np. `ease` – luz) i **profile** – zestawy wymiarów osób lub rozmiarów. Profil wybierasz na górnym pasku
(*Wymiary:*), a wykrój, podgląd 3D i wydruk natychmiast się przeliczają. *Zapisz jako osobę* tworzy profil
z bieżących wartości. Wpisaną wartość zatwierdza Enter albo przejście do innego pola. Zero, liczba ujemna i tekst nie są
przyjmowane, a wartość nietypowa dla ludzkiego ciała (np. 860 zamiast 86) jest zaznaczona na czerwono.

**Rozmiary standardowe** na dole zakładki dodają gotowe wymiary: damskie 34–52, męskie XS–3XL i dziecięce 80–164. Zaznacz
potrzebne i kliknij *Dodaj rozmiary*; bez zaznaczenia dodasz całą tabelę. Rozmiary, które są już w projekcie, nie zmieniają się.

## 4. Materiały, dodatki, szwy

![Materiały](images/pl-materials.png)

- **Materiały**: rodzaj tkaniny (bawełna, denim, len, wełna, tweed, jedwab, dzianina…), kolor, wzór (paski, krata,
  kropki, jodełka) i gramatura g/m². Rodzaj **Flizelina** służy do flizeliny: jej elementy trafiają na osobny plan krojenia i na listę zakupów. Na dole panelu widać szacunkowe zużycie tkaniny, a *Kopiuj listę zakupów* kopiuje tkaniny, dodatki, nici i flizelinę pod haft, o której mówi instrukcja, jako
  tekst. *Skurcz %* (domyślnie 0) wydłuża odpowiednio długość do kupienia.
- **Dodatki**: guziki, zamki, wstążki, naszywki, napy, nity, klamry, sznurki, koronki, frędzle, metki, guma – z kolorem
  i wykończeniem (plastik, metal, drewno, róg, masa perłowa…). Pozycje też mogą być formułami; guziki rozkładasz
  równomiernie podając drugi punkt i liczbę. Wstążka narysowana poza krawędź elementu staje się w podglądzie 3D paskiem:
  para skierowana w górę łączy się za szyją, para skierowana na boki jest zawiązana z tyłu.
  **Guma, sznurki, wstążki i koronki** biegną od punktu do punktu, a ta odległość trafia wraz z szerokością na listę zakupów.
  Gdy potrzeba więcej, niż widać na wykroju (sznurek idzie dalej tunelem, guma obejmuje całą talię), wypełnij pole *długość do ucięcia*:
  `140` albo `talia - 5`. `0` oznacza, że nic nie kupujesz, np. gdy kokardę szyjesz z tkaniny.
- **Szwy**: wybierz narzędzie *Szew* (S) i kliknij na wykroju dwie krawędzie, które mają być zszyte. Przed drugim
  kliknięciem widać przy kursorze, czy długości pasują. Jeśli szew biegnie po kilku krawędziach (pasek wszyty do przodu
  i tyłu), dołóż je klikając z Shiftem. Dwa kliknięcia w tę samą krawędź zszywają ją z lustrzanym odbiciem. Na liście
  ustawisz kolor nici i liczbę rzędów przeszycia, a *Wskaż na wykroju* pozwala wybrać krawędzie od nowa. *Zamierzona różnica* to luz albo
  naciągnięcie: `3` (cm), formuła lub `-15%` dla ściągacza.
- **Przyłóż krawędzie…** (na karcie szwu i w menu zszytej krawędzi) kładzie drugi element przy pierwszym, jak papierowy wykrój.
  Przeciągaj wzdłuż krawędzi: widać różnicę na końcu i to, czy nacięcia się spotykają. Enter robi pasujące nacięcia na obu
  elementach – spotkają się w każdym rozmiarze. Gdy po jednej stronie szwu jest kilka elementów (pasek wokół przodu i tyłu, rękaw
  w pasze), przesuwają się one po kolei wzdłuż pojedynczego, a miejsca ich styku też są znacznikami. Pasek przykładasz wokół
  całego ubrania i jego nacięcie powstaje też dla drugiej połowy. *Odwróć* zaczyna wtedy po przeciwnej stronie.

### Kontrola wykroju
Na dole okna widać, czy wykrój pasuje **we wszystkich rozmiarach**. Program porównuje długości zszywanych krawędzi
(po zszyciu zaszewek i z obu stron złożenia), sprawdza kontury, szerokość tkaniny, nitkę prostą, naddatki, które nachodzą na siebie przy wąskim rozcięciu, i to, czy rozmiary mają
wszystkie potrzebne wymiary, a wymiary są prawdopodobne. Jeden błąd w formule to jedna pozycja, nawet gdy korzysta
z niej wiele punktów. Lista pokazuje też różne naddatki na krawędziach zszywanych ze sobą oraz krok, bok, ramię, podkrój
pachy i środek tyłu, których nie łączy żaden szew. Jeśli krawędź celowo zostaje otwarta, wpisz w jej etykiecie *rozcięcie*, *otwarte* lub *zamek*. Kliknij *Uwagi do wykroju*, a potem pozycję z listy, aby przejść do miejsca z problemem.

### Dopasowanie
*Dopasowanie* obok kontroli wykroju porównuje uszyte ubranie z ciałem w wybranym rozmiarze: obwód w klatce, talii
i biodrach, luz oraz prostą ocenę (*za ciasne*, *dopasowane*, *swobodne*, *luźne*; dzianina może być węższa niż ciało).
Podpowiada też, czy dekolt przejdzie przez głowę, a talia przez biodra – z uwzględnieniem rozciągliwości tkaniny, zamków,
rozcięć i listew z guzikami. Pod tabelą są problemy w innych rozmiarach. Gdy czegoś nie da się zmierzyć, na przykład
żaden szew boczny nie łączy przodu z tyłem, program mówi o tym i podaje powód. Taka sama tabela jest w książeczce szycia.

Aby otwór został rozpoznany, dodaj zamek albo guziki jako dodatki lub narysuj rozcięcie jako linię wewnętrzną od
krawędzi i nazwij ją *rozcięcie* albo *rozporek*.

## 5. Podgląd 3D

![Podgląd 3D](images/pl-3d.png)

Ubranie na manekinie (męskim lub damskim) zbudowanym z bieżących wymiarów. Program zszywa elementy wzdłuż szwów
i układa tkaninę na manekinie symulacją fizyczną – po zmianie wykroju zobaczysz przez kilka sekund, jak tkanina
„opada” (napis *Szycie i układanie tkaniny…*). Przeciągnij, aby obrócić; kółko myszy – zoom; przyciski
*Przód / Bok / Tył*. Widać zdjęciowe tekstury tkanin, nici na szwach, przeszycia, dodatki i haft – są „przyszyte” do
elementu, więc przy obracaniu zostają na swoim miejscu. Szwy, których projekt nie wymienia (np. tył główki rękawa),
program dopasowuje sam. Gdy ubranie ma kaptur, opcja *Kaptur opuszczony* pokazuje go złożonego na plecach zamiast
na głowie.
*Zapisz obraz…* zapisuje PNG w wysokiej rozdzielczości.

![Haft w 3D](images/pl-embroidery-3d.png)

**Haft** rysujesz narzędziem *Haft* na kanwie (kolor, rodzaj ściegu i szerokość ustawiasz na pasku narzędzi) albo
dodajesz napisy przez agenta AI. Gdzie element trafia na ciele, określa *Umiejscowienie w 3D* w panelu elementu
(część ciała, wysokość od podstawy szyi, przesunięcie, lustro, „składany” dla ściągaczy i mankietów). Część ciała
*Wokół szyi* układa szalik na karku z końcami z przodu.

![Jeansy – widok z tyłu](images/pl-jeans-3d.png)

### Przedmioty: torby, poduszki, kosmetyczki

Jeśli szyjesz coś, czego się nie nosi, w karcie *Opis* ustaw **Co szyjesz → Przedmiot**. Podgląd 3D pokazuje wtedy
rzecz samodzielnie, bez manekina: element krojony 2× staje się przodem i tyłem, program zszywa **dokładnie szwy
z listy** (górny brzeg torby zostaje otwarty), wypełnia kształt jak torbę z papierem w środku albo poduszkę z wkładem
i stawia go na podłodze. Szew między tą samą krawędzią łączy przód z tyłem; szew między dwiema krawędziami jednego
elementu zamyka go (np. narożniki dna torby). Uchwytom ustaw w *Położeniu na manekinie (3D)* część ciała **Uchwyt / pasek** i *Przesunięcie* (odległość końców
od środka, w cm) – staną łukiem nad górnym brzegiem. Element niezszyty z niczym (koc, podkładka) leży płasko.

## 6. Instrukcja szycia

![Instrukcja](images/pl-instructions.png)

Zakładka otwiera się **do czytania**: wszystkie kroki na całej szerokości. **Szyję to** pokazuje po jednym kroku na
ekran, dużym drukiem, z rysunkami i widokiem 3D. Strzałki ← → zmieniają krok, Enter odhacza go i przechodzi dalej,
spacja odhacza, ↑ ↓ przewijają, Esc kończy; *Wszystkie kroki* pokazuje listę z odhaczeniami. U góry widać postęp i czas
szycia. Odhaczenia i czas są Twoje: zapisują się w ustawieniach programu, nie w pliku projektu. **Edytuj** otwiera
edytor kroków.

Własny projekt nie ma jeszcze instrukcji. **Utwórz szkic instrukcji ze szwów** pisze ją z tego, co jest w wykroju: krojenie
z planem, flizelinę, zaszewki, po jednym ilustrowanym kroku na każdy szew (w kolejności z zakładki *Szwy*), dodatki
i podwinięcia. To szkic: popraw kolejność i treść. Agent robi to samo narzędziem `draft_instructions`.

Gotową instrukcję uzupełnisz przyciskiem **Uzupełnij instrukcję** (w edytorze kroków): Twoje kroki zostają, a brakujące trafiają
na swoje miejsce w kolejności szycia – zaszewki, kieszenie, rozporek lub zamek, szwy, pasek, podwinięcia. Nowe elementy pojawią
się też na liście do wykrojenia. Kroki, które dopisały asystenty kieszeni, rozporka, zamka i paska, nie powtórzą się. Kroki
napisane przez program, których nie poprawiano, nadążają za wykrojem: listy luźnych elementów, dodatków i podwinięć oraz wysokość
i zakładka w kroku o pasku. Agent używa do tego `draft_instructions` z parametrem `complete`; w odpowiedzi dostaje listę kroków
dodanych, zmienionych i usuniętych.

Usunięcie paska usuwa też jego flizelinę, krok instrukcji i pozycję na liście do wykrojenia.

Kroki instrukcji piszesz w **Markdown** (nagłówki, listy, pogrubienia, tabele). Dla każdego kroku zaznaczasz elementy,
które biorą w nim udział – podgląd 3D kroku pokazuje tylko je. W sekcji *Ułożenie w tym kroku* możesz każdy element
obrócić, pochylić, odsunąć od ciała albo pokazać lewą stroną, żeby zilustrować sposób zszycia.
Zakładka **Opis** to dłuższy, sformatowany opis projektu.

**Ilustracje jak w książce do szycia.** Do każdego kroku dodasz rysunki (sekcja *Ilustracje*):
- *Rysunek kroku* – elementy prawą stroną (kolor) lub lewą (białe, kreskowane), złożone prawymi stronami do siebie,
  z linią szycia, kierunkiem szycia i szpilkami; każdy element możesz obrócić, odwrócić, oznaczyć flizeliną,
- *Przekrój* – 21 przekrojów szwów i wykończeń (szew francuski, zakładkowy, podwinięcie podwójne, zamek kryty, lamówka…),
- *Ustawienia maszyny* – ścieg, długość, szerokość, igła, stopka, uwagi,
- *Plan krojenia* i *Zdjęcie / obrazek* (JPEG, PNG – np. zdjęcie zszywania).
Prawa kolumna pokazuje krok tak, jak wydrukuje się w książeczce (*Eksport → Książeczka PDF*). Wszystkie przykładowe
projekty mają takie instrukcje.

## 7. Druk

**Drukuj** (Ctrl+P) otwiera okno wydruku: papier, ustawienie kartki (w nawiasie liczba arkuszy – program sam wybiera to,
które zużyje ich mniej), rozmiary (kilka zaznaczonych drukuje się na jednym wykroju, każdy inną linią), elementy do
wydrukowania i strona tytułowa. Obok widać, ile będzie arkuszy i jak je skleić. *Drukuj* tworzy PDF 1:1 i otwiera go
w przeglądarce PDF (drukuj w skali **100%**), *Zapisz PDF…* zapisuje go do pliku, Esc zamyka okno. *Eksport* zapisuje SVG,
DXF albo plik do projektora.
Po zapisie na dole okna jest przycisk *Otwórz folder*. Jeśli plik o tej nazwie jest otwarty w innym programie, zamknij go tam
i wyeksportuj ponownie.
PDF ma stronę tytułową z wymiarami, listę elementów, mapę sklejania kartek i **kwadrat kontrolny 5 cm** – zmierz go
po wydruku. Elementy są układane tak, by zużyć jak najmniej kartek (niektóre
bywają obrócone o ćwierć obrotu), puste arkusze są pomijane (na mapie szare), a romby z numerem sąsiada pokazują,
jak je skleić. Nazwa elementu mieści się na jednej kartce, jeśli tylko element zostawia na nią miejsce. Dostępne formaty: A4, A3, Letter i jeden arkusz ploterowy.
W ustawieniach (⚙) opcja *Wszystkie rozmiary na jednym wykroju* dotyczy eksportu (np. DXF) i zaznacza wszystkie rozmiary
w oknie wydruku – jak arkusz z wykrojami w gazecie.

**Pomoc przy szyciu.** Okładka wydruku i strona *Zanim zaczniesz* w książeczce objaśniają linie wykroju, a słowniczek
tłumaczy użyte słowa. *Eksport → Kartka do ćwiczeń A4* daje proste, łuki i narożniki z naddatkiem 1 cm na próbę maszyny.
Jeśli tkaninę kroi się złożoną, zaznacz przy materiale *Krojona na złożonej tkaninie*. Plan krojenia pokaże jedno złożenie albo dwa (oba brzegi do środka) – to, które zużywa mniej tkaniny – i poda, ile wystarczy, gdy rozłożysz ją w jednej warstwie.
Przy guziku lub nicie pole *na ilu częściach* mnoży liczbę na liście zakupów (np. 2 mankiety).

**Krojenie z projektorem.** *Eksport → Plik do projektora* zapisuje PDF bez dzielenia na kartki. Zawieś projektor prosto
nad stołem, otwórz stronę 1 i zmieniaj powiększenie, aż każda kratka będzie miała 10 × 10 cm, a obie przekątne będą równe.
Potem, przy tym samym powiększeniu, przejdź do strony swojej tkaniny: leżą na niej wszystkie elementy, ułożone na tkaninie
rozłożonej w jednej warstwie, a elementy krojone na złożeniu są całe. Na ciemnej tkaninie włącz *jasne linie na czarnym
tle* (⚙).

**Ploter lub wycinarka.** *Eksport → DXF* zapisuje elementy 1:1 w milimetrach (wybierz mm, jeśli program o to pyta).
Warstwy: 1 linia cięcia, 4 nacinki, 7 nitka prosta, 8 linie wewnętrzne, 14 linia szycia, 15 opisy – wyłącz te, które nie
mają być cięte. Przy włączonej opcji *Wszystkie rozmiary* plik zawiera każdy rozmiar, osobny blok na element i rozmiar.

## 8. Agent AI (MCP)

Skopiuj konfigurację ze strony startowej (⚙ *Ustawienia*) do ustawień MCP swojego agenta (np. Claude Desktop) albo użyj
**Kopiuj instrukcję dla agenta i konfigurację MCP** i wklej całość agentowi. Agent może tworzyć
i edytować projekty, renderować podgląd i eksportować PDF. Jeśli ten sam plik jest otwarty w SewingCAD, zmiany
agenta pojawiają się w edytorze automatycznie, a agent przed każdym krokiem wczytuje to, co zapiszesz w edytorze. Swoje
zmiany potrafi cofnąć i nie zastąpi istniejącego pliku bez wyraźnego polecenia. Jeśli plik zmieni się na dysku,
gdy masz w programie niezapisane zmiany, nic nie zostanie nadpisane po cichu: na górze pojawi się pasek
*Wczytaj z dysku* / *Zachowaj moje* / *Zapisz jako…*. Stan pliku sprzed zmian agenta znajdziesz w *Historii*.

## Skróty

**F1** pokazuje tę listę w programie. Skróty narzędzi działają na karcie Wykrój niezależnie od tego, gdzie jest
kursor – poza polami, w których się pisze.

| Skrót | Działanie |
|---|---|
| Ctrl+S / Ctrl+Shift+S | zapisz / zapisz jako |
| Ctrl+Z / Ctrl+Y (Ctrl+Shift+Z) | cofnij / ponów |
| Ctrl+P | drukuj |
| Ctrl+N / Ctrl+O | nowy / otwórz projekt |
| Ctrl+1 … Ctrl+4 | karta Wykrój, Podgląd 3D, Instrukcja, Opis |
| F | dopasuj widok kanwy |
| F1 | lista skrótów |
| V / P / R / S / D / X / M | narzędzie Zaznacz / Pióro / Kształt / Szew / Zaszewka / Rozcięcie / Miarka |
| Shift (rysowanie, przeciąganie) | poziomo, pionowo lub pod kątem 45° |
| Ctrl (rysowanie, przeciąganie) | bez przyciągania |
| 0…9, Enter (pióro) | dokładna długość rysowanej krawędzi |
| Shift+klik, Shift+ramka, Ctrl+A | zaznacz kilka punktów (Shift+klik: także krawędzi) |
| Ctrl+C / Ctrl+V / Ctrl+D | kopiuj / wklej / powiel element |
| Alt podczas przeciągania | sam uchwyt krzywej; koniec poza linię złożenia |
| Backspace (pióro) | cofnij ostatni punkt |
| Prawy przycisk myszy | menu punktu, krawędzi, dodatku lub elementu |
| Spacja + przeciąganie | przesuń widok |
| Enter / Esc (pióro) | zakończ rysowaną linię |
| strzałki / Enter / Esc (przykładanie krawędzi) | przesuń o 1 mm (z Shiftem 1 cm) / zrób nacięcia / zakończ |
| Delete / strzałki (kanwa) | usuń / przesuń to, co zaznaczone (strzałki z Shiftem: dziesięć razy dalej) |
| Esc | anuluj rysowanie, wróć do zaznaczania |
| strzałki, +/− (podgląd 3D) | obrót, pochylenie, zoom |

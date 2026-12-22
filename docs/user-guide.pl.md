# Podręcznik użytkownika Typedown

Typedown to edytor Markdown dla Windows działający w trybie WYSIWYG: podczas pisania widzisz sformatowaną stronę, a zapisywany jest zwykły plik tekstowy `.md`, który otworzy każdy edytor.

Ten podręcznik dotyczy wersji 1.4. Nazwy menu i ustawień podajemy tak, jak wyglądają w polskim interfejsie; język interfejsu można zmienić w **Ustawienia → Ogólne**.

- [1. Szybki start](#1-szybki-start)
- [2. Cztery tryby](#2-cztery-tryby)
- [3. Formatowanie i skróty](#3-formatowanie-i-skróty)
- [4. Obrazy](#4-obrazy)
- [5. Przesyłanie obrazów](#5-przesyłanie-obrazów)
- [6. Motywy](#6-motywy)
- [7. Eksport, drukowanie i udostępnianie](#7-eksport-drukowanie-i-udostępnianie)
- [8. Foldery zdalne (WebDAV / S3)](#8-foldery-zdalne-webdav--s3)
- [9. Najczęstsze pytania](#9-najczęstsze-pytania)

---

## 1. Szybki start

**Otwieranie pliku**: Plik → Otwórz (Ctrl+O) albo przeciągnij plik `.md` do okna. Każdy dokument dostaje własną kartę; między kartami przełączasz się klawiszami Ctrl+Tab / Ctrl+Shift+Tab, a kartę zamyka Ctrl+W. Kółko myszy nad paskiem kart też przełącza karty: za ostatnią kartą wraca do pierwszej; po wyłączeniu **Ustawienia → Ogólne → Kółko myszy przechodzi po kartach w kółko** zatrzymuje się na obu końcach.

**Otwieranie folderu**: Plik → Otwórz folder. Pasek boczny po lewej (Ctrl+Shift+L pokazuje go i ukrywa; **Ustawienia → Wygląd → Pasek boczny po prawej** przenosi go na prawą stronę) ma dwie strony:

- **Pliki**: dokumenty w folderze. Pojedyncze kliknięcie otwiera podgląd pliku (karta zostaje zastąpiona, gdy otworzysz inny plik); podwójne kliknięcie otwiera go na dobre. Lupa u góry paska bocznego przeszukuje cały folder (Ctrl+Shift+F): najpierw, pod nagłówkiem Nazwy plików, pojawiają się nazwy pasujących plików i folderów, a potem, pod nagłówkiem Zawartość, pliki, których tekst zawiera szukane słowa, w miarę ich znajdowania. Plik, którego nazwa i tekst pasują jednocześnie, jest wymieniony raz, pod Nazwy plików, z dopiskiem „Pasuje też zawartość”. W Nazwy plików widać pięć wyników, dopóki nie wybierzesz Pokaż wszystkie; kliknięcie nagłówka grupy ją zwija. Kliknięcie folderu pokazuje go w drzewie Pliki; kliknięcie pliku go otwiera i, jeśli dopasowanie było w tekście, wyszukuje w nim te słowa. Wyszukiwanie zaczyna od folderu dokumentu na pierwszym planie, a potem przeszukuje folder pokazany w drzewie Pliki; gdy dokument nie leży w tym folderze, pliki obok niego są wymienione z nazwą ich folderu na początku Dwa przyciski na prawo od nazwy folderu u góry panelu bocznego tworzą w tym folderze **Nowy plik** lub **Nowy folder**; wolne miejsce pod ostatnim wierszem drzewa daje to samo po kliknięciu prawym przyciskiem.
- **Konspekt**: nagłówki bieżącego dokumentu; kliknij nagłówek, aby do niego przejść. Podczas pisania (także w trybie kodu źródłowego) wyróżniony jest nagłówek, pod którym się znajdujesz

**Zapisywanie**: Ctrl+S; Zapisz jako to Ctrl+Shift+S. Przy pierwszym zapisie nowego dokumentu proponowana nazwa pliku to jego pierwszy nagłówek pierwszego poziomu (`# Tytuł`). Niezapisane zmiany są regularnie archiwizowane, a jeśli aplikacja nieoczekiwanie się zamknie, przy następnym uruchomieniu zostaną przywrócone. Po ponownym uruchomieniu automatycznie wracają karty otwarte poprzednio. Zamknięcie dokumentu z niezapisanymi zmianami wywołuje pytanie, czy je zapisać; gdy włączona jest opcja **Ustawienia → Ogólne → Zachowuj niezapisane zmiany przy zamykaniu**, pytania nie ma, a niezapisane dokumenty wracają takie, jakie były, nadal oznaczone jako niezapisane.

**Plik zmieniony przez inny program**: zostaje wczytany ponownie (**Automatycznie wczytuj ponownie po zmianie zewnętrznej**), ale najpierw pojawia się pytanie (**Pytaj przed ponownym wczytaniem**). Po wyłączeniu pytania dokument bez Twoich niezapisanych zmian zostaje od razu wczytany z dysku, bez żadnego okna; jeśli masz niezapisane zmiany, pytanie i tak się pojawi, więc nie stracisz żadnego tekstu. Aby nawet wtedy wczytać wersję z dysku bez pytania, włącz **Wczytaj ponownie plik zmieniony na dysku nawet przy niezapisanych zmianach** (domyślnie wyłączone): Twoje zmiany zostaną zachowane jako kopia, którą przywraca Ctrl+Z. Gdy pytanie się pojawia, a masz własne zmiany, żadna wersja nie przepada: domyślny jest przycisk **Zachowaj moją** (Enter), a wersja z dysku zostaje zapisana jako kopia; po wybraniu **Wczytaj ponownie** jako kopia zapisywana jest Twoja wersja, a Ctrl+Z ją przywraca. Kopie trafiają do folderu Backup\Kept w danych aplikacji; pytanie podaje pełną ścieżkę. Jeśli przy zapisie okaże się, że plik zmienił inny program, a nie zostało to zauważone (bo na przykład **Automatycznie wczytuj ponownie po zmianie zewnętrznej** było wtedy wyłączone), aplikacja również najpierw pyta, zamiast go nadpisać, a autozapis niczego nie zapisuje, dopóki czeka na odpowiedź. Ponownie otwarty dokument wraca do miejsca, w którym go edytowałeś (**Zapamiętuj pozycję kursora**). Wszystkie trzy opcje są w **Ustawienia → Ogólne**.

**Kodowanie plików**: plik bez BOM jest odczytywany w kodowaniu wskazanym przez jego zawartość: UTF-8, GBK / GB18030, Big5, Shift-JIS, EUC-KR, Windows-1251 / 1252 lub UTF-16 bez znacznika. Pliku, którego nie da się dokładnie odtworzyć, autozapis nigdy nie nadpisuje, a ręczny zapis najpierw pyta, czy zapisać go jako UTF-8; pozycja kodowania na pasku stanu pozwala otworzyć go ponownie w innym kodowaniu.

**Ustawienia**: Ctrl+, albo koło zębate w prawym górnym rogu okna.

**Aplikacja domyślna**: instalator pozwala wybrać, czy pliki `.md` mają się domyślnie otwierać w tej aplikacji; tak czy inaczej pojawia się ona w menu „Otwórz za pomocą” i w Aplikacjach domyślnych systemu Windows. Odinstalowanie usuwa ją z tych miejsc.

Menu **Pomoc**: **Podręcznik użytkownika** (ten podręcznik), **Skróty klawiaturowe** (strona skrótów w ustawieniach), opinie (zob. rozdział 9) oraz **Informacje**.

**Strona startowa**: pusta karta pokazuje stronę startową: nowy dokument, otwieranie pliku lub folderu, ulubione oraz ostatnio otwierane pliki i foldery. Wystarczy zacząć pisać, aby pisać w pustym dokumencie. Plik → Start (Ctrl+Shift+H) lub ⌂ po lewej stronie paska kart przywraca ją bez zamykania czegokolwiek. Można ją wyłączyć w Ustawienia → Ogólne → Uruchamianie.

**Ostatnie pliki i ulubione**: Plik → Otwórz ostatnie pokazuje pliki, a w podmenu Foldery – foldery. Każda pozycja podaje nazwę i folder, w którym się znajduje; pełną ścieżkę widać po najechaniu kursorem. Plik lub folder, którego już nie ma, jest wyszarzony. Kliknij pozycję prawym przyciskiem (lub naciśnij Delete), aby ją usunąć; **Wyczyść ostatnio używane pliki** oraz **Wyczyść ostatnie foldery** w podmenu Foldery opróżniają te listy, każdą osobno. W **Ustawienia → Ogólne** możesz wyłączyć **Zapamiętuj ostatnio otwierane pliki** albo opróżnić obie listy naraz przyciskiem **Wyczyść ostatnie pliki i foldery**. Kliknij prawym przyciskiem plik lub folder na pasku bocznym albo kartę, aby dodać je do ulubionych, które pojawiają się nad drzewem plików; folder pokazany w drzewie dodasz, klikając prawym przyciskiem wolne miejsce drzewa lub nazwę folderu u góry paska bocznego → **Dodaj do ulubionych**. Plik lub folder usunięty z drzewa (prawy przycisk → **Usunąć**) trafia do Kosza i znika z drzewa, także jeśli był otwarty jako dokument. Nazwa folderu u góry paska bocznego otwiera menu, z którego przejdziesz poziom wyżej, do folderu nadrzędnego albo do ulubionego lub ostatniego folderu.

**Inne przydatne ustawienia**:

- **Ustawienia → Wygląd → Tryb kompaktowy**: pasek menu i tytuł w jednym wierszu
- **Ustawienia → Wygląd → Animacje okien** (domyślnie wyłączone): wyłączone – strony, pasek boczny i menu pojawiają się od razu, a ustawienia otwierają się i zamykają szybciej; włączone – strony wsuwają się, a menu płynnie się pojawiają
- **Ustawienia → Ogólne → Zezwalaj na lokalną automatyzację** (domyślnie wyłączone): programy uruchomione na tym komputerze mogą odczytywać i edytować otwarte dokumenty; tytuł okna pokazuje, kiedy któryś jest połączony. **Wyróżniaj zmiany wprowadzone przez programy** na chwilę wyróżnia tekst zmieniony przez taki program
- **Ustawienia → Ogólne → Zwalniaj pamięć po zminimalizowaniu** (domyślnie wyłączone): edytor zminimalizowanego okna oddaje tyle pamięci, ile może (około 1 GB przy długim dokumencie); przywrócenie okna może potrwać nieco dłużej
- **Ustawienia → Ogólne → Domyślny edytor Markdown**: **Otwórz Aplikacje domyślne** otwiera Aplikacje domyślne w Ustawieniach systemu Windows, gdzie wybierasz tę aplikację dla plików `.md` (Windows nie pozwala aplikacji samej ustawić się jako domyślna: wybierasz ją tam raz)

---

## 2. Cztery tryby

| Tryb | Jak go włączyć | Do czego służy |
|---|---|---|
| Edycja wizualna | Domyślnie | WYSIWYG: piszesz bezpośrednio na sformatowanej stronie |
| Tryb kodu źródłowego | Widok → Tryb kodu źródłowego, Ctrl+/ | Edycja surowego Markdown |
| Tryb czytania | Widok → Tryb czytania, Ctrl+Shift+R | Tylko do odczytu, więc niczego nie zmienisz przypadkiem; nadal można zaznaczać i kopiować |
| Tryb skupienia / Tryb maszyny do pisania | F8 / F9 | Tryb skupienia przyciemnia pozostałe akapity; tryb maszyny do pisania utrzymuje bieżący wiersz na środku ekranu |

W zwykłych plikach tekstowych (`.txt`, `.text`, `.log` oraz plikach konfiguracji i danych: `.ini`, `.cfg`, `.conf`, `.json`, `.toml`, `.yaml`, `.yml`, `.xml`, `.csv`, `.tsv`) Markdown nie jest interpretowany: w edycji wizualnej są składane jak proza (bez numerów wierszy), w trybie kodu źródłowego jak kod (z numerami wierszy), w żadnym nie są wyróżniane `#` ani `*`, a między trybami przełączasz się jak zwykle; zapisywane są dokładnie tak, jak były, poza tym, co zmienisz. Fragment ujęty w ` ```md ` lub ` ```markdown ` jest w edycji wizualnej rysowany jako Markdown, a jego wiersze pojawiają się ponownie, gdy wejdziesz do niego kursorem; jeśli wewnątrz ma być blok kodu, ujmij fragment w dłuższe ogrodzenie (` ````md `) albo w tyldy (`~~~md`).

**Powiadomienie przy pierwszej edycji wizualnej**: niektóre sposoby zapisu są przepisywane przy edycji w edytorze wizualnym (surowy HTML, niektóre formy list lub tabel). Gdy po raz pierwszy edytujesz taki dokument wizualnie, karta w prawym dolnym rogu informuje, co może zostać przepisane; aby zachować dokument bez zmian, edytuj go w trybie źródłowym. **Nie pokazuj ponownie dla tego dokumentu** na karcie wyłącza ją dla tego dokumentu; wyłączenie opcji **Powiadamiaj, gdy pierwsza edycja w trybie wizualnym może przepisać treść** w ustawieniach wyłącza ją dla wszystkich.

**Edycja wielu miejsc naraz (tryb źródłowy)**: Ctrl+kliknięcie dodaje kursor w klikniętym miejscu; przeciągnięcie z Alt w górę lub w dół stawia kursor w każdym przeciągniętym wierszu; Ctrl+D zaznacza słowo przy kursorze, a każde kolejne naciśnięcie dodaje jego następne wystąpienie. To, co potem wpiszesz lub usuniesz, dzieje się we wszystkich miejscach; jedno Ctrl+Z cofa całość, a Esc wraca do jednego kursora. Ctrl+D działa też w edycji wizualnej: zaznacza słowo przy kursorze, każde kolejne naciśnięcie dodaje jego następne wystąpienie (także w pogrubieniu, listach i tabelach), a Ctrl+Shift+D puszcza ostatnio dodane i bierze następne; to, co potem wpiszesz, zastępuje każde z nich z zachowaniem formatowania (pogrubione słowo zostaje pogrubione), jedno Ctrl+Z to cofa, a Esc, kliknięcie lub ruch kursora kończy. W edycji wizualnej każde miejsce dostaje ten sam tekst: to nie są kursory do osobnej edycji. Gdy na pasku wyszukiwania włączone jest „Tylko w zaznaczeniu”, Ctrl+D szuka tylko w tym zakresie. W trybie źródłowym Ctrl+Shift+D też pomija. Alt+↑/↓ przesuwa wiersz z kursorem (lub zaznaczone wiersze) o jeden w górę lub w dół, a Shift+Alt+↑/↓ kopiuje je nad lub pod. W edycji wizualnej Alt+↑/↓ przesuwa blok z kursorem (akapit, nagłówek, tabelę, blok kodu itd.; w liście element listy z jego podpunktami, w obrębie tej listy) za blok powyżej lub poniżej, a Shift+Alt+↑/↓ kopiuje go nad lub pod.

F11 włącza i wyłącza tryb pełnoekranowy.

W **Ustawienia → Edytor** kilka ustawień zmienia to, co widzisz:

- **Czcionka**: **Wybierz…** obok niej pokazuje wszystkie czcionki zainstalowane na komputerze, każdą jej własnym krojem, z polem wyszukiwania nad listą; wybrana czcionka trafia na początek, a czcionki zastępcze zapisane po niej (np. czcionka chińska) pozostają
- **Zawsze pokazuj znaczniki Markdown**: znaczniki Markdown (`**`, `#`, adres linku) są widoczne w każdym akapicie, nie tylko tam, gdzie jest kursor
- **Pokazuj dodatkowe puste wiersze**: puste wiersze między akapitami zajmują miejsce także w trybie czytania oraz w eksporcie do HTML i PDF, tak jak podczas edycji; sam plik się nie zmienia
- **Łącz wiersze akapitu**: jak pojedyncze złamanie wiersza wewnątrz akapitu (np. wstawione klawiszami Shift+Enter) wygląda w trybie czytania i w każdym eksporcie (HTML, PDF, obraz, kopiowanie jako HTML). Gdy opcja jest wyłączona (domyślnie), pozostaje złamaniem wiersza, tak jak widzisz je podczas edycji; gdy włączona, wyświetla się jako spacja, zgodnie ze specyfikacją Markdown, bez spacji między znakami chińskimi lub japońskimi. W obu przypadkach, aby zachować złamanie, zakończ wiersz dwiema spacjami lub ukośnikiem odwrotnym. Podczas edycji wiersze zawsze wyglądają tak jak w pliku, a plik się nie zmienia
- **\( \) i \[ \] jako ograniczniki wzorów**: oprócz `$…$` i `$$…$$` jako wzory wyświetlają się (i eksportują) także LaTeX-owe `\(…\)` (w tekście) i `\[…\]` (blok: `\[` i `\]` w osobnych wierszach albo cały wiersz `\[ … \]`); przy zapisie ograniczniki pozostają takie, jak je wpisano. Domyślnie wyłączone: wtedy `\(` i `\[` to nawiasy poprzedzone znakiem ucieczki, jak w Markdown. Wzoru bez żadnych ograniczników (np. skopiowanego z OCR) nie da się odróżnić od tekstu: otocz go `$$` lub `\[ \]`
- **Indeks górny i dolny** (domyślnie wyłączone): po włączeniu `^tekst^` jest indeksem górnym, a `~tekst~` dolnym (bez spacji w środku: `x^2^`, `H~2~O`), także w eksportach i kopiach; `~~tekst~~` pozostaje przekreślony, a plik się nie zmienia. Domyślnie wyłączone, bo pojedyncze `~` lub `^` jest częste w zwykłym tekście (`1~6`)
- **Nowy ze schowka** (menu Plik, Alt+Shift+N): nowa karta z wklejonym tekstem ze schowka, wklejonym tak jak przy Ctrl+V (formatowanie strony internetowej jako Markdown); gdy w schowku nie ma tekstu, aplikacja to zgłasza i nie tworzy karty. Ustawienia > Ogólne > **„Nowy ze schowka” także w innych programach** (domyślnie wyłączone): skrót działa wtedy w każdym programie, a okno wychodzi na pierwszy plan; skrót zmienia się w sekcji Skróty klawiaturowe, a jeśli zajmuje go inny program, aplikacja to zgłasza. Aplikacja musi być uruchomiona (gdy nie jest otwarte żadne okno, włącz Działaj w tle – ustawienie utrzymujące aplikację w działaniu)
- **Sprawdź aktualizacje** (Ustawienia > Informacje): czy jest nowsza wersja, z odnośnikiem do strony pobierania; nic nie jest pobierane ani instalowane. „Sprawdzaj aktualizacje automatycznie (raz dziennie)” jest domyślnie wyłączone; po włączeniu aplikacja przy uruchomieniu sprawdza raz dziennie, a o nowszej wersji informuje w prawym dolnym rogu okna. Tylko w kompilacjach z kanałem wydań; wersję zainstalowaną z Microsoft Store aktualizuje Store i nic z tego się w niej nie pokazuje
- **Numery wierszy w blokach kodu**: numery obok wierszy bloku kodu. Po ich włączeniu długi wiersz w bloku kodu nie jest już zawijany, tylko przewija się w poziomie. Numery nie są zapisywane w pliku, kopiowane ani drukowane
- **Przewijaj poza koniec**: stronę można przewijać dalej, aż ostatni wiersz znajdzie się na środku okna, więc podczas pisania nie tkwi już na samym dole (tryb maszyny do pisania robi to już sam)
- **Zaznacz wszystko etapami**: Ctrl+A najpierw zaznacza akapit z kursorem, potem otaczającą go listę, cytat lub inny blok, poziom po poziomie, a na końcu cały dokument (w trybie źródłowym: akapit, potem dokument). Domyślnie włączone; po wyłączeniu Ctrl+A od razu zaznacza wszystko
- **Klawisze Vim**: Vim w trybie kodu źródłowego (`:w` zapisuje, `:q` zamyka kartę); j/k, gg/G, ]] i / do poruszania się w trybie czytania. Nie działa w edycji wizualnej

W trybie czytania menu kontekstowe zawiera tylko kopiowanie i Zaznacz wszystko:

- **Kopiuj**: zachowuje formatowanie po wklejeniu do Worda lub wiadomości e-mail
- **Kopiuj jako zwykły tekst**: pomija znaczniki Markdown i kopiuje tekst tak, jak wygląda na stronie

Podczas edycji menu kontekstowe ma też **Kopiuj jako Markdown** (Ctrl+Shift+C), które kopiuje surowy Markdown. Z klawiatury menu kontekstowe w miejscu kursora otwiera klawisz menu lub Shift+F10.

**Kopiowanie diagramów, wzorów i tabel**: gdy najedziesz kursorem na diagram, blok matematyczny lub tabelę, w prawym górnym rogu pojawi się przycisk kopiowania. Diagram jest kopiowany jako obraz: w Wordzie to obraz, a po wklejeniu z powrotem tutaj znów jest Markdownem. Wzór wklejony do Worda jest równaniem, które można dalej edytować; tabela wklejona do Worda lub innego edytora tekstu sformatowanego jest tabelą. Kliknij tabelę prawym przyciskiem, aby skorzystać także z **Kopiuj tabelę** (nie w trybie kodu źródłowego).

**Kopiowanie tabeli jako tekstu**: kliknij tabelę prawym przyciskiem myszy i wybierz **Kopiuj tabelę jako** > **Zwykły tekst**, **CSV** lub **TSV** – w edytorze wizualnym, trybie czytania i trybie kodu źródłowego. Zwykły tekst wyrównuje kolumny spacjami i rysuje linię pod wierszem nagłówka, do e-maili, czatów i komentarzy w kodzie; CSV i TSV są dla arkuszy kalkulacyjnych i programów (arkusz wkleja TSV jako komórki). Linki, kod i pogrubienie w komórkach dają swój tekst, `\|` staje się `|`, a `<br>` jest podziałem wiersza w zwykłym tekście i CSV oraz spacją w TSV. Zaznacz najpierw kilka komórek (przeciągając po nich lub zaznaczając od jednej komórki do drugiej), a pozycja zmieni się na **Kopiuj zaznaczone komórki jako** i skopiuje tylko je.

**Pasek stanu** (na dole okna; Widok → Pasek stanu go włącza i wyłącza):

- **Przycisk trybu**: jego ikona pokazuje bieżący tryb (wizualny, kod źródłowy, czytanie); kliknięcie wyświetla listę trybów. Oko obok jednym kliknięciem przełącza do trybu czytania, a etykieta „Tryb czytania” wraca do trybu, z którego przyszedłeś (do trybu kodu źródłowego, jeśli w nim byłeś)
- **Bieżący nagłówek**: nagłówek, pod którym jest kursor; kliknięcie otwiera konspekt
- **Kodowanie i końce wierszy**: na przykład „UTF-8 · LF”. Kliknięcie pozwala zmienić końce wierszy (LF / CRLF), przekonwertować plik na UTF-8 albo otworzyć plik bez BOM ponownie w innym kodowaniu, np. GB18030 lub Big5 (nie przy niezapisanych zmianach). Domyślnie ukryte: kliknij pasek stanu prawym przyciskiem, aby je pokazać
- **Stan zapisu**: Zapisano / Nie zapisano / Automatyczne zapisywanie wstrzymane. Najedź kursorem, aby zobaczyć, dlaczego autozapis został wstrzymany (np. plik, którego nie dało się odczytać bez strat); kliknięcie zapisuje
- **Liczba słów**: liczona na podstawie tekstu widocznego na stronie (bez znaczników Markdown i adresów linków; każdy znak chiński lub kana liczy się jako słowo); przy zaznaczeniu dotyczy zaznaczonej części. Kliknięcie pokazuje szczegóły: znaki ze spacjami i bez, znaki CJK, akapity, nagłówki, obrazy, linki i szacowany czas czytania, oraz pozwala wybrać, czy pasek stanu pokazuje znaki, czy słowa
- **Powiadomienia** (dzwonek): powiadomienia, które w tej sesji pojawiły się w prawym dolnym rogu – zapisany eksport, nieudane kopiowanie, przepisanie przy pierwszej edycji, nowsze wydanie – od najnowszych, z ich przyciskami (np. Otwórz lokalizację pliku); kropka na dzwonku oznacza, że są nieprzeczytane. Powiadomienie, które wyłączyłeś („Nie pokazuj ponownie dla tego dokumentu”), już się nie pojawia, ale nadal jest na tej liście. Lista jest przechowywana do zamknięcia aplikacji.

Kliknij pasek stanu prawym przyciskiem, aby wybrać widoczne pozycje; jeśli okno jest za wąskie na wszystkie, te, które się nie mieszczą, trafiają do menu „...” po prawej.

---

## 3. Formatowanie i skróty

W edycji wizualnej wpisana składnia Markdown od razu zamienia się w formatowanie: `## ` na początku wiersza tworzy nagłówek 2. poziomu, `- ` zaczyna listę, `> ` cytat, trzy grawisy blok kodu, a `$$` blok matematyczny.

**Przeciąganie elementów listy**: gdy wskaźnik jest nad elementem listy, po jego lewej stronie pojawia się uchwyt (⋮⋮); chwyć go i przeciągnij element w górę lub w dół listy razem z zagnieżdżonymi w nim elementami; podczas przeciągania przesuń w prawo, aby umieścić go pod elementem powyżej, a w lewo, aby wysunąć go o poziom. Można go też przenieść do innej listy w dokumencie (ponad akapitami i nagłówkami albo do listy w cytacie), gdzie przyjmuje punktor lub numerację tej listy; upuszczony poza listami, między dwoma akapitami, staje się osobną, jednoelementową listą. Upuszczony tuż obok listy z tym samym znacznikiem dołącza do niej (po zapisaniu i tak czytałyby się jako jedna). Przy górnej lub dolnej krawędzi okna strona się przewija, tym szybciej, im bliżej krawędzi. Linia pokazuje, gdzie i na jakim poziomie element wyląduje (poza listami linia zaczyna się przy lewej krawędzi tekstu); Esc przerywa przeciąganie, a jedno Ctrl+Z cofa przeniesienie, przywracając obie listy.

**Tabele**: zaznacz kilka komórek, przeciągając, a następnie Ctrl+C / Ctrl+X je skopiuje lub wytnie; wklejenie na zaznaczone komórki (np. wiersze i kolumny skopiowane z Excela) wypełnia je komórka po komórce. Ctrl+A w komórce najpierw zaznacza tekst tej komórki.

**Pogrubienie, kursywa i inne formaty** (w menu kontekstowym, w menu **Format** i w skrótach tak samo):

- Na słowie z kilkoma formatami (`***pogrubiona kursywa***`, `<u>**pogrubienie**</u>`) każdy z nich jest pokazany jako wciśnięty, a ten, który naciśniesz, zostaje zdjęty – wewnętrzny lub zewnętrzny – a pozostałe zostają. Tak samo, gdy zaznaczone są także ukryte znaczniki (np. po Ctrl+A).
- Gdy nic nie jest zaznaczone, a jest tylko kursor, Pogrubienie (a także Kursywa, Podkreślenie, Przekreślenie, Kod w tekście i podobne) niczego nie wstawia do dokumentu: przycisk jest wciśnięty, a to, co wpiszesz dalej, ma ten format, jak w Wordzie; po ponownym naciśnięciu lub przesunięciu kursora format zostaje porzucony. Jedno Ctrl+Z usuwa wpisany tekst razem z formatem.
- Enter (lub Shift+Enter) na końcu formatu HTML, takiego jak `<u>…</u>`, `<sub>` lub `<sup>`, zostawia znacznik zamykający przy tekście w jego wierszu; nowy wiersz jest bez formatowania.

| Działanie | Skrót |
|---|---|
| Nagłówek 1–6 / Akapit | Ctrl+1 … Ctrl+6 / Ctrl+0 |
| Podwyższ / obniż poziom nagłówka | Ctrl+= / Ctrl+- |
| Pogrubienie / kursywa / podkreślenie | Ctrl+B / Ctrl+I / Ctrl+U |
| Przekreślenie | Alt+Shift+5 |
| Kod w tekście | Ctrl+Shift+` |
| Link / obraz | Ctrl+K / Ctrl+Shift+I |
| Wyczyść formatowanie | Ctrl+\ |
| Lista numerowana / punktory / lista zadań | Ctrl+Shift+[ / Ctrl+Shift+] / Ctrl+Shift+X |
| Cytat / blok kodu / blok matematyczny / tabela | Ctrl+Shift+Q / Ctrl+Shift+K / Ctrl+Shift+M / Ctrl+Shift+T |
| Wstaw akapit przed / po | Ctrl+Shift+Enter / Ctrl+Enter |
| Tabela: dodaj wiersz poniżej / złamanie wiersza w komórce / wyjdź z tabeli | Enter / Shift+Enter lub Alt+Enter / Ctrl+Enter |
| Znajdź / zamień / znajdź następny | Ctrl+F / Ctrl+H / F3 |
| Zamień bieżące dopasowanie / zamień wszystkie | Ctrl+Shift+1 / Ctrl+Alt+Enter |
| Przełącz znacznik / następny znacznik / poprzedni znacznik | Ctrl+F2 / F2 / Shift+F2 |
| Wklej jako zwykły tekst | Ctrl+Shift+V |
| Powiększ / pomniejsz / resetuj powiększenie | Ctrl+Shift+= / Ctrl+Shift+- / Ctrl+Shift+0 (kółko myszy z wciśniętym Ctrl też powiększa) |
| Ostatnio używana karta / karta 1–9 | Alt+0 / Alt+1 … Alt+9 |
| Drukuj | Alt+Shift+P |

Każdy skrót możesz zmienić w **Ustawienia → Ogólne → Skróty klawiaturowe**. Przy przełączaniu na kartę według jej pozycji wybierasz tylko klawisze modyfikujące; cyfry to zawsze 1–9.

Ostatnia grupa na stronie skrótów to **Klawisze edycji (zmiana niezalecana)**: wcięcie / następna komórka tabeli (Tab), zmniejszenie wcięcia / poprzednia komórka tabeli (Shift+Tab), złamanie wiersza w akapicie (Shift+Enter), złamanie wiersza w komórce tabeli (Alt+Enter), przejście na początek / koniec dokumentu (Ctrl+Home / Ctrl+End), zamknięcie paska wyszukiwania, okna dialogowego lub panelu (Esc), podgląd zaznaczonego obrazu (Space), otwarcie linku (Ctrl+kliknięcie podczas edycji; wybierasz tylko klawisze modyfikujące przytrzymywane przy kliknięciu, a w trybie czytania link otwiera zwykłe kliknięcie) oraz wyjście z tabeli (Ctrl+Enter; domyślnie ten sam klawisz co **Wstaw akapit poniżej**, a zmiana jednego nie zmienia drugiego). Je też możesz zmienić, nawet na pojedynczy klawisz bez modyfikatorów; okno wyboru ostrzega wtedy: „Ten klawisz jest często używany podczas edycji. Zmiana może kolidować z Twoimi nawykami lub z innymi programami.”, ale nadal pozwala potwierdzić; **Przywróć domyślny** w oknie wyboru przywraca klawisz (ma go każdy skrót). Gdy cofaniu, ponawianiu, zaznaczaniu wszystkiego i podobnym przypiszesz inne klawisze, stare Ctrl+Z, Ctrl+Y i Ctrl+A przestają działać.

**Szukaj w dokumencie**: pasek wyszukiwania pokazuje, na którym dopasowaniu jesteś i ile ich jest. Jego przycisk „Pokaż wszystkie wyniki” otwiera na pasku bocznym stronę Szukaj w dokumencie: liczbę dopasowań i tekst wokół każdego z nich (do 500; jeśli jest ich więcej, prosi o dalsze wpisywanie). Kliknij wynik albo wybierz go strzałkami i naciśnij Enter, aby do niego przejść z zaznaczonym dopasowaniem. Przycisk zamykania strony przywraca pasek boczny do strony, na której był (albo znów go zamyka, jeśli był zamknięty); zamknięcie paska wyszukiwania zamyka też tę stronę.

**Tylko w zaznaczeniu**: gdy przycisk „Tylko w zaznaczeniu” na pasku wyszukiwania jest włączony, licznik, poprzedni/następny, Zamień i Zamień wszystko działają tylko w tekście zaznaczonym w chwili włączenia (pokazanym bladym tłem; może obejmować kilka akapitów, elementów listy i komórek tabeli), a zakres rośnie lub maleje razem z zamienianym tekstem. Zaznacz kilka wierszy lub dłuższy fragment i naciśnij Ctrl+F lub Ctrl+H, a włączy się sam (słowo w polu wyszukiwania zostaje); bez zaznaczenia się nie włącza, a wyłącza się po zamknięciu paska wyszukiwania. Zamień wszystko to w obu trybach jedna zmiana: jedno Ctrl+Z ją cofa.

**Znaczniki**: miejsca, do których wracasz w długim dokumencie, możesz oznaczyć i przechodzić między nimi klawiszami. Z kursorem w akapicie (także w nagłówku, elemencie listy lub bloku kodu) naciśnij **Ctrl+F2**: na marginesie obok bloku pojawi się mała wstążka zakładki; ponowne naciśnięcie usuwa znacznik. **F2** przechodzi do następnego znacznika, a **Shift+F2** do poprzedniego, od ostatniego z powrotem do pierwszego; kursor przechodzi do tego bloku, a strona się do niego przewija. Polecenia są w **Edytuj → Znaczniki**, razem z **Usuń wszystkie znaczniki w tym dokumencie**. W trybie źródłowym znaczniki widać przy numerach wierszy, a w trybie czytania F2 i Shift+F2 też przeskakują.

- Znaczniki nie są zapisywane w pliku: Markdown w ogóle się nie zmienia. Są przechowywane w danych aplikacji na tym komputerze według ścieżki pliku, więc są na miejscu po ponownym otwarciu dokumentu. Zmiana nazwy lub przeniesienie go na pasku bocznym albo **Zapisz jako** zabiera je ze sobą.
- Podczas edycji znacznik trzyma się swojego bloku (gdy powyżej dodajesz lub usuwasz akapity albo zmieniasz jego tekst). Jeśli plik zmieniono gdzie indziej, jego znaczniki są przy otwarciu odnajdywane na podstawie tekstu, a znacznik, którego tekstu już nie ma, zostaje usunięty.
- Nowy, nigdy niezapisany dokument też może mieć znaczniki, zachowywane przy zapisie; ale przełączenie na inną kartę i powrót przed zapisem je usuwa.

Menu **Akapit** pozwala też wstawiać wykresy (Schemat blokowy, Diagram sekwencji, Mermaid, PlantUML Diagram, Wykres Vega), przypisy, linię poziomą, nagłówek YAML (front matter) i inne.

**Bloki zwijane (`<details>`)**: zapisany tak jak na GitHubie – `<details>`, wiersz `<summary>Tytuł</summary>`, pusty wiersz, Markdown w środku, pusty wiersz, `</details>` – wyświetla się jako blok, który można rozwijać i zwijać, a listy, cytaty, kod, tabele i obrazy w nim wyglądają i edytują się tak jak wszędzie indziej.

- **Rozwijanie i zwijanie**: kliknij jego tytuł lub trójkąt po lewej. Zmienia to sposób wyświetlania, nie plik; blok zapisany jako `<details open>` jest pokazany jako rozwinięty.
- **Zmiana tytułu**: kliknij tytuł dwukrotnie. Enter w tytule nie łamie wiersza: rozwija blok i umieszcza w nim kursor.
- **Tworzenie**: **Akapit > Blok zwijany** umieszcza akapit z kursorem (albo zaznaczone akapity) w nowym bloku, a kursor w jego pustym tytule, abyś mógł go nazwać; możesz też wpisać `<details>` w pustym wierszu i nacisnąć Enter. Ponowne **Akapit > Blok zwijany** wewnątrz bloku albo Backspace na początku jego tytułu rozbiera blok, zostawiając jego zawartość na miejscu.
- **Pozostałe**: strzałki zatrzymują się tylko na tytule zwiniętego bloku; wyszukiwanie, konspekt lub cofnięcie, które trafia do zwiniętego bloku, rozwija go; konspekt pokazuje także nagłówki w blokach. Skopiowany blok albo blok skopiowany ze strony internetowej (z GitHuba) po wklejeniu znów jest blokiem. W eksporcie do HTML każdy zachowuje stan zapisany w pliku; w PDF, jako obraz i na wydruku wszystkie są rozwinięte; w eksporcie do Worda (Pro) tytuł jest pogrubionym akapitem, a po nim następuje zawartość bloku.
- Blok jest zapisywany tak, jak go napisano: po otwarciu i ponownym zapisaniu plik się nie zmienia. Rozpoznawana jest tylko ta forma; `<details>` z innymi atrybutami (np. `class`) albo bez osobnego wiersza `</details>` wyświetla się jak dotąd jako blok HTML. Aby wszystkie wyświetlały się jak dawniej, wyłącz **Ustawienia > Edytor > Zwijane bloki `<details>`**.

Diagramy PlantUML są rysowane dopiero po włączeniu **Ustawienia → Edytor → Rysuj diagramy PlantUML**, co wysyła źródło diagramu do plantuml.com w celu narysowania. Wpisz adres własnego serwera w polu **Serwer PlantUML** poniżej, a źródło diagramów zostanie u Ciebie.

Diagramy Mermaid rysuje Pele: znacznie szybciej (około milisekundy na diagram), z większą liczbą rodzajów diagramów (np. agentflow i usecase), w kolorach motywu. Wybierz **Mermaid** w **Ustawienia → Edytor → Rysuj diagramy Mermaid za pomocą**, aby rysował je Mermaid, z układem takim, jaki tworzy sam Mermaid. Eksport i przycisk kopiowania używają wybranego mechanizmu.

---

## 4. Obrazy

### 4.1 Sposoby wstawiania obrazu

| Metoda | Jak |
|---|---|
| Wklej zrzut ekranu | Obraz w schowku (z narzędzia do zrzutów ekranu, z polecenia przeglądarki „Kopiuj obraz” itp.): naciśnij Ctrl+V |
| Wklej plik obrazu | Skopiuj plik obrazu w Eksploratorze plików, a potem naciśnij Ctrl+V |
| Przeciągnij | Przeciągnij pliki obrazów do okna; jeśli przeciągniesz kilka naraz, każdy dostaje własny akapit, w kolejności, a jedno cofnięcie usuwa je wszystkie |
| Menu | Format → Obraz (Ctrl+Shift+I); w oknie „Edytuj obraz” wpisz ścieżkę lub kliknij „Przeglądaj...” (można wybrać kilka plików) |
| Ręcznie | Wpisz `![说明文字](路径)` |

Obsługiwane formaty obrazów: `.png .jpg .jpeg .gif .svg .webp .jfif`.

### 4.2 Co dzieje się z obrazem po wstawieniu

Otwórz **Ustawienia → Obraz → Akcja przy wstawianiu obrazu**. Obrazy dzielą się na trzy rodzaje i dla każdego wybierasz osobne działanie:

- **Obraz ze schowka**: zrzuty ekranu i podobne; nie skopiowane pliki obrazów i nie obrazy z sieci
- **Obraz lokalny**: pliki obrazów na Twoim komputerze (wklejone, przeciągnięte lub wybrane w oknie dialogowym)
- **Obraz internetowy**: adresy obrazów zaczynające się od `http(s)://`

| Działanie | Obraz schowka | Obraz lokalny | Obraz internetowy |
|---|---|---|---|
| **Brak działania** (domyślnie) | Zapisywany jako PNG w „Domyślnym katalogu głównym obrazu”; dokument dostaje ścieżkę bezwzględną (`file:///...`) | Dokument wskazuje oryginalny plik | Dokument wskazuje adres internetowy |
| **Kopiuj do ścieżki** | Zapisywany jako PNG w wybranym folderze | Kopia trafia do wybranego folderu | Pobierany do wybranego folderu |
| **Prześlij obraz** | Przesyłany na Twój hosting obrazów; dokument dostaje adres internetowy | Przesyłany; dokument dostaje adres internetowy | Pobierany, a potem przesyłany; dokument dostaje adres internetowy |

Gdy wybierzesz „Kopiuj do ścieżki”, poniżej pojawi się pole folderu; domyślnie `./images`. Ścieżka względna jest liczona względem **folderu, w którym leży dokument**. Możesz używać tych zmiennych:

| Zmienna | Znaczenie | Przykład (dokument `D:\笔记\周报.md`, data 2026-10-07) |
|---|---|---|
| `${filename}` | Nazwa pliku dokumentu bez rozszerzenia | `周报` |
| `${filedir}` | Folder, w którym leży dokument | `D:\笔记` |
| `${year}` `${month}` `${day}` | Dzisiejszy rok, miesiąc i dzień | `2026` `10` `07` |

**Przykłady:**

| Ustawienie folderu | Obrazy trafiają do | Zapis w dokumencie |
|---|---|---|
| `./images` | `D:\笔记\images\` | `![](./images/截图.png)` |
| `./${filename}.assets` | `D:\笔记\周报.assets\` | `![](./周报.assets/截图.png)` |
| `./images/${year}-${month}` | `D:\笔记\images\2026-10\` | `![](./images/2026-10/截图.png)` |
| `D:\图库\${year}` | `D:\图库\2026\` | Ścieżka bezwzględna |

`./${filename}.assets` to konwencja Typory: jeden folder obrazów na dokument. Przenosząc dokument, przenieś razem z nim ten folder.

**Inne powiązane ustawienia** (na tej samej stronie):

- **Domyślny katalog główny obrazów**: podstawa ścieżek względnych, dopóki dokument nie został zapisany; trafiają tu też obrazy ze schowka, gdy ich działaniem jest „Brak działania”. Domyślnie `Obrazy\Typedown`.
- **Preferuj ścieżki względne**: gdy działaniem dla obrazów lokalnych jest „Brak działania”, ścieżki bezwzględne są przepisywane jako względne wobec dokumentu. Przydatne, gdy obrazy i dokumenty leżą w jednym folderze, który przenosisz w całości lub trzymasz w Git.
- **Dodaj "./" przed ścieżką względną**: dodaje `./` na początku ścieżek względnych z poprzedniego ustawienia.

> Spacje w ścieżce są zapisywane jako `%20`; znaki spoza ASCII, np. chińskie, pozostają bez zmian, na przykład `![](./images/我的%20截图.png)`.

### 4.3 Zalecane konfiguracje

**Notatki przechowywane lokalnie lub w synchronizowanym folderze (OneDrive, Nutstore itp.)**: obrazy podróżują razem z dokumentem.

- Obraz schowka: Kopiuj do ścieżki, `./${filename}.assets`
- Obraz lokalny: Kopiuj do ścieżki, `./${filename}.assets`
- Obraz internetowy: Brak działania

**Blog lub publikowanie w sieci**: umieść wszystkie obrazy na hostingu obrazów (zob. rozdział 5).

- Dla wszystkich trzech rodzajów wybierz „Prześlij obraz”
- Albo pisz z konfiguracją z poprzedniego przykładu, a przed publikacją użyj **Plik → Prześlij obrazy lokalne**, aby przesłać wszystko za jednym razem

### 4.4 Menu kontekstowe obrazu

Kliknij obraz prawym przyciskiem → **Obraz**:

| Pozycja menu | Co robi |
|---|---|
| Zapisz obraz jako... | Zapisuje kopię; dokument pozostaje bez zmian |
| Kopiuj i zaktualizuj odwołanie... | Kopiuje obraz w wybrane miejsce, **a dokument wskazuje odtąd nową lokalizację** |
| Przenieś i zaktualizuj odwołanie... | Jak wyżej, a do tego usuwa oryginalny plik (tylko obrazy lokalne) |
| Prześlij obraz | Wybierz konfigurację przesyłania; przesyła ten obraz i zastępuje jego adres adresem internetowym |
| Otwórz lokalizację obrazu | Otwiera folder obrazu w Eksploratorze plików (tylko obrazy lokalne) |
| Usuń plik obrazu... | Usuwa plik obrazu i usuwa obraz z dokumentu (tylko obrazy lokalne) |

W trybie czytania dostępne są tylko **Zapisz obraz jako** i **Otwórz lokalizację obrazu**; pozycji zmieniających dokument lub pliki nie ma.

Kliknięcie obrazu pokazuje pływający pasek narzędzi: Edytuj, W tekście / Wyrównaj do lewej / Wyśrodkuj / Wyrównaj do prawej, Powiększenie (25%–200%) i Usuń. Wyrównanie i powiększenie zapisują obraz jako znacznik `<img>`. Po zaznaczeniu obrazu można też przeciągnąć mały kwadrat w prawym dolnym rogu, aby swobodnie zmienić rozmiar (proporcje zostają zachowane, zapis jest taki sam jak powiększenie).

---

## 5. Przesyłanie obrazów

### 5.1 Konfiguracja w trzech krokach

1. **Ustawienia → Obraz → Konfiguracje przesyłania obrazów → Dodaj**: nadaj nazwę i wybierz metodę przesyłania
2. Wypełnij parametry na stronie konfiguracji, a potem kliknij **Testuj przesyłanie → Wybierz plik** i wybierz obraz, aby to wypróbować. Po powodzeniu pokazany zostanie adres przesłanego obrazu. (Gdy przełącznik „Włącz” u góry strony konfiguracji jest wyłączony, konfiguracja nie pojawia się w menu przesyłania)
3. Wróć do **Ustawienia → Obraz** i wybierz tę konfigurację w polu **Przesyłaj za pomocą**

Od tej pory:

- Obrazy, których działaniem przy wstawianiu jest „Prześlij obraz”, są przesyłane od razu po wstawieniu
- **Plik → Prześlij obrazy lokalne** przesyła naraz wszystkie lokalne obrazy w bieżącym dokumencie
- Prawy przycisk na obrazie → Obraz → Prześlij obraz przesyła tylko ten jeden

Obecnie dostępne są trzy metody przesyłania: **S3 / R2 / OSS / COS** (magazyn obiektowy zgodny z S3), **WebDAV** (NAS, Nextcloud itp.) i **PowerShell** (własny skrypt, który może współpracować z dowolnym hostingiem obrazów). S3 i WebDAV mogą korzystać z konta zapisanego w **Ustawienia → Magazyn w chmurze**: to samo konto służy do przesyłania obrazów i do funkcji Wyślij na telefon, a jego hasło lub klucze są przechowywane w postaci zaszyfrowanej na tym komputerze i może je odczytać tylko Twoje konto Windows.

### 5.2 S3 / R2 / OSS / COS

Dla magazynów obiektowych z API S3: Cloudflare R2, Amazon S3, Alibaba Cloud OSS, Tencent Cloud COS, MinIO itp.

**Magazyn w chmurze** u góry strony konfiguracji wybiera konto, którego używa to przesyłanie:

- Połączenie S3 zapisane w **Ustawienia → Magazyn w chmurze**: Endpoint, Region, klucze dostępu i ustawienie adresów w stylu ścieżki pochodzą z połączenia; strona pyta tylko o **Bucket**, **Folder w zasobniku** i **Publiczny URL**
- „Własne ustawienia tego przesyłania (poniżej)”: wypełniasz wszystkie pola poniżej, jak dotąd
- **Dodaj magazyn w chmurze…** otwiera **Ustawienia → Magazyn w chmurze**; po dodaniu magazynu kliknij **Wróć do przesyłania obrazów** u góry tej strony, a dodane połączenie zostanie wybrane

Przy pierwszym uruchomieniu wersji z magazynem w chmurze każda w pełni wypełniona konfiguracja przesyłania S3 staje się zapisanym połączeniem (o nazwie konfiguracji, z tajnym kluczem przechowywanym na tym komputerze, zaszyfrowanym dla Twojego konta Windows) i odtąd z niego korzysta; jej własne pola zostają, więc po powrocie do starszej wersji przesyłanie nadal działa. Jeśli to samo konto jest już zapisane, używane jest istniejące połączenie, a nie tworzone drugie. Konfiguracja, której Endpoint jest zwykłym adresem `http://` w internecie (nie https i nie w sieci lokalnej), nie jest konwertowana i zachowuje własne pola.

| Pole | Opis |
|---|---|
| Endpoint | Adres usługi; jeśli go pominiesz, dodawane jest `https://` |
| Region | Region; pusty oznacza `us-east-1`; dla R2 wpisz `auto` |
| Bucket | Nazwa zasobnika (bucketu) |
| Access Key ID / Secret Access Key | Klucze dostępu. Tajny klucz jest przechowywany zaszyfrowany dla Twojego konta Windows, nigdy jawnym tekstem |
| Adresy w stylu ścieżki | Włącz dla MinIO i niektórych dostawców |
| Folder w Bucket | Na przykład `images/${year}/${month}`; te same zmienne co w 4.2; puste pole umieszcza pliki w katalogu głównym zasobnika |
| Publiczny URL | Domena, pod którą inni oglądają obrazy, np. `https://img.example.com`; puste pole oznacza adres Endpoint |

Przesłane pliki mają nazwy w postaci `原文件名-8位哈希.扩展名` (oryginalna nazwa, 8-znakowy skrót, rozszerzenie), np. `截图-3fa2c91b.png`; wklejony zrzut ekranu dostaje nazwę `image-哈希.png` (`image-` i skrót). Ten sam obraz zawsze dostaje tę samą nazwę, więc nigdy nie jest przesyłany w kilku kopiach.

**Przykład: Cloudflare R2**

| Pole | Wartość |
|---|---|
| Endpoint | `https://<账户ID>.r2.cloudflarestorage.com` |
| Region | `auto` |
| Bucket | `blog-images` |
| Access Key ID / Secret | Utwórz je w R2 → Manage R2 API Tokens z uprawnieniem „Object Read & Write” |
| Folder w Bucket | `images/${year}/${month}` |
| Publiczny URL | Własna domena przypisana do zasobnika albo `https://pub-xxxx.r2.dev` po włączeniu dostępu publicznego |

Po wstawieniu `截图.png` dokument zawiera:
`![截图](https://img.example.com/images/2026/10/截图-3fa2c91b.png)`

**Przykład: Tencent Cloud COS**

| Pole | Wartość |
|---|---|
| Endpoint | `https://cos.ap-guangzhou.myqcloud.com` (użyj regionu zasobnika) |
| Region | `ap-guangzhou` |
| Bucket | Pełna nazwa zasobnika, np. `blog-1250000000` |
| Publiczny URL | Przypisana domena CDN albo `https://blog-1250000000.cos.ap-guangzhou.myqcloud.com` |

**Przykład: MinIO (na własnym serwerze)**

| Pole | Wartość |
|---|---|
| Endpoint | `http://192.168.1.10:9000` |
| Region | Zostaw puste |
| Adresy w stylu ścieżki | Włączone |
| Publiczny URL | Zostaw puste albo podaj domenę swojego odwrotnego proxy |

> Zasobnik musi zezwalać na publiczny odczyt, inaczej inni nie zobaczą obrazów w Twoim dokumencie. Dokładny format Endpoint i Region znajdziesz w dokumentacji zgodności z S3 swojego dostawcy.

### 5.3 WebDAV

Umieszcza obrazy w połączeniu WebDAV zapisanym w **Ustawienia → Magazyn w chmurze** (Synology lub inny NAS, Nextcloud, Jianguoyun itp.).

| Pole | Opis |
|---|---|
| Magazyn w chmurze | Zapisane połączenie WebDAV; jeśli jeszcze go nie masz, kliknij **Dodaj magazyn w chmurze…**, dodaj je, a potem kliknij **Wróć do przesyłania obrazów** |
| Folder na obrazy | Folder pod adresem połączenia, np. `images/${year}/${month}`; te same zmienne co w 4.2; brakujące foldery są tworzone |
| Publiczny URL | **Wymagany.** Adres, pod którym te pliki można odczytać bez logowania, np. `https://img.example.com/` |

**Dlaczego publiczny URL jest wymagany**: WebDAV wymaga nazwy użytkownika i hasła do odczytu pliku, ale edytor, Twoje inne urządzenia i Twoi czytelnicy otwierają obrazy bez Twojego hasła WebDAV, więc obraz podlinkowany do adresu WebDAV by się nie wyświetlił (a Typedown nigdy nie zapisuje hasła w dokumencie). Wpisz adres, który udostępnia te same pliki bez logowania, np. witrynę Web Station na NAS wskazującą ten sam folder albo odwrotne proxy pozwalające na anonimowy odczyt (każdy plik musi się otwierać pod adresem + folder + nazwa pliku; link udostępniania z tokenem, jaki tworzy Nextcloud, się nie nada). Link w dokumencie to **publiczny URL + folder na obrazy + nazwa pliku**; publiczny URL odpowiada samemu adresowi połączenia (nie folderowi na obrazy).

**Przykład**: adres połączenia `https://nas.example.com:5006/photo/`, folder na obrazy `blog/${year}`, publiczny URL `https://img.example.com/` (witryna, której katalogiem głównym jest udostępniony folder photo na NAS). Po wstawieniu `截图.png` plik trafia pod `https://nas.example.com:5006/photo/blog/2026/截图-3fa2c91b.png`, a dokument zawiera `![截图](https://img.example.com/blog/2026/截图-3fa2c91b.png)`.

Pliki są nazywane tak jak w S3 (oryginalna nazwa, 8-znakowy skrót, rozszerzenie). Gdy serwer odpowiada kodem 503 lub 429 (za dużo żądań, np. limit darmowych kont Jianguoyun), komunikat to mówi i podaje, jak długo czekać, a do tego czasu żadne żądanie nie jest do niego wysyłane.

### 5.4 Skrypt PowerShell

Skrypt definiuje funkcję `Upload-Image`. Typedown wywołuje ją dla każdego przesyłanego obrazu, przekazując pełną ścieżkę obrazu; **ostatni wiersz zwrócony przez funkcję** jest adresem obrazu.

```powershell
# Upload file and return URL
function Upload-Image($FilePath)
{
    return $FilePath
}
```

Warto wiedzieć:

- Skrypt działa w Windows PowerShell 5.1 (`powershell.exe`), dołączonym do Windows, a nie w PowerShell 7
- Każdy obraz ma najwyżej 60 sekund; przekroczenie czasu liczy się jako niepowodzenie
- Jako adres brany jest tylko ostatni niepusty wiersz wyjścia; wszystko wypisane wcześniej jest ignorowane
- Aby zgłosić błąd, niech skrypt zgłosi wyjątek (`throw "..."`); komunikat pojawi się w oknie błędu
- Do zarządzania skryptem służą **Importuj z pliku / Zapisz do pliku**

**Przykład 1: wiersz poleceń PicGo**

Najpierw zainstaluj [Node.js](https://nodejs.org/), potem uruchom `npm install picgo -g`, aby zainstalować wersję wiersza poleceń PicGo (PicGo-Core), i skonfiguruj hosting obrazów poleceniem `picgo set uploader`. **Aplikacja desktopowa** PicGo nie zawiera polecenia `picgo`, więc ten przykład nie zadziała z nią bez zmian.

```powershell
function Upload-Image($FilePath)
{
    $out = picgo upload "$FilePath" 2>&1 | Out-String
    $url = ($out -split "`r?`n" | Where-Object { $_ -match '^https?://' } | Select-Object -Last 1)
    if (-not $url) { throw "PicGo 没有返回网址：$out" }
    $url.Trim()
}
```

**Przykład 2: API HTTP własnego hostingu obrazów** (tu API zwracające JSON `{"url": "..."}`)

`curl.exe` jest dołączony do Windows 10 (1803 i nowszych) oraz Windows 11; nie trzeba niczego instalować. Pamiętaj, że trzeba pisać `curl.exe`: w PowerShell samo `curl` to inne polecenie. Zastąp `YOUR_TOKEN` tokenem otrzymanym od swojego hostingu obrazów.

```powershell
function Upload-Image($FilePath)
{
    $json = curl.exe -sS -F "file=@$FilePath" -H "Authorization: Bearer YOUR_TOKEN" https://img.example.com/api/upload
    if ($LASTEXITCODE -ne 0) { throw "curl 上传失败（退出码 $LASTEXITCODE）" }
    $result = $json | ConvertFrom-Json
    if (-not $result.url) { throw "接口没有返回网址：$json" }
    $result.url
}
```

**Przykład 3: kopiowanie do folderu witryny lub folderu synchronizowanego**

Używa tylko wbudowanych poleceń PowerShell; nie trzeba niczego instalować.

```powershell
function Upload-Image($FilePath)
{
    $month = Get-Date -Format yyyy-MM
    $dir = "D:\site\static\img\$month"
    New-Item -ItemType Directory -Force $dir | Out-Null
    $name = [IO.Path]::GetFileName($FilePath)
    Copy-Item -LiteralPath $FilePath -Destination $dir -Force
    "https://example.com/img/$month/" + [Uri]::EscapeDataString($name)
}
```

**Przykład 4: rclone (współpracuje z dziesiątkami dysków w chmurze i usług przechowywania)**

Najpierw pobierz rclone z [rclone.org](https://rclone.org/downloads/), dodaj go do PATH i za pomocą `rclone config` skonfiguruj zdalny magazyn o nazwie `myremote`.

```powershell
function Upload-Image($FilePath)
{
    $name = [IO.Path]::GetFileName($FilePath)
    rclone copyto "$FilePath" "myremote:images/$name" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "rclone 上传失败" }
    "https://img.example.com/images/$name"
}
```

### 5.5 Plik → Prześlij obrazy lokalne

Przesyła wszystkie **obrazy lokalne** w bieżącym dokumencie i zastępuje ich adresy w dokumencie adresami internetowymi:

- Obejmuje `![](...)`, obrazy w stylu odwołań i `<img src="...">`; adresy internetowe, obrazy `data:` i wszystko w blokach kodu pozostaje bez zmian
- Plik występujący w dokumencie kilka razy jest przesyłany tylko raz
- Zamiana odbywa się w jednym kroku, więc **jedno cofnięcie (Ctrl+Z) przywraca wszystkie ścieżki lokalne**
- Obrazy, których nie udało się przesłać, pozostają bez zmian, a przyczyny są wymienione na końcu

**Historia przesyłania**: obraz już przesłany z tą samą konfiguracją nie jest przesyłany ponownie; używany jest jego wcześniejszy adres. Jeśli usuniesz pliki na hostingu obrazów, przejdź do **Ustawienia → Obraz → Historia przesyłania** i kliknij „Wyczyść”, aby następnym razem zostały przesłane ponownie.

Gdy wybierasz **Udostępnij w HedgeDoc** dla dokumentu z lokalnymi obrazami, Typedown najpierw pyta, czy je przesłać: czytelnicy notatki nie widzą plików na Twoim komputerze.

---

## 6. Motywy

Motyw zmienisz w **Widok → Motyw**: Jasny, Ciemny, Czarny (OLED) oraz kilka wbudowanych schematów kolorów (Sepia, Solarized Light, Solarized Dark, Nord, Dracula, Gruvbox Dark).

**Własne motywy**:

- **Widok → Motyw → Własny motyw…** otwiera projektant motywów; dostosuj kolory i wyeksportuj CSS
- Umieść plik CSS w folderze motywów (w wersji z instalatora i przenośnej to `文档\Typedown\themes\`, czyli `Dokumenty\Typedown\themes\`; wersja ze Store trzyma go w swoich danych aplikacji, w `LocalState\themes\`; **Ustawienia → Wygląd → Otwórz folder motywów** otwiera go bezpośrednio), a potem kliknij **Widok → Motyw → Wczytaj ponownie motywy** – nowy motyw pojawi się w menu
- Kolor akcentu ustawiony w motywie służy też do znaczników zaznaczenia w konspekcie i drzewie plików oraz do przełączników, przycisków i pól wyboru w ustawieniach i oknach dialogowych; motyw bez niego używa koloru akcentu Windows

---

## 7. Eksport, drukowanie i udostępnianie

- **Plik → Eksportuj**: HTML, PDF (z zakładkami), zwykły tekst. Formaty i opcje eksportu ustawia się w **Ustawienia → Eksport**. Po zakończeniu eksportu okno informuje, gdzie zapisano plik, z przyciskami **Otwórz** i **Otwórz lokalizację pliku**; **Ustawienia → Eksport → Po eksporcie** może zamiast tego otworzyć plik lub jego folder
- **Plik → Drukuj**: Alt+Shift+P
- **Plik → Udostępnij w HedgeDoc…**: publikuje dokument na serwerze HedgeDoc i daje Ci link

### 7.1 Wyślij na telefon

Czytaj edytowany dokument na telefonie: na komputerze wybierz **Plik → Eksportuj → Wyślij na telefon** (albo ikonę telefonu na pasku stanu), a aplikacja Typeleaf Markdown na telefonie go odbierze. Wzory i diagramy są składane na komputerze przed wysłaniem, więc telefon wyświetla je bez sieci.

- **Kilka naraz**: przeciągnij dokumenty z Eksploratora plików lub paska bocznego na obszar edycji i upuść je na pasku **Wyślij na telefon** u jego dołu albo zaznacz kilka na pasku bocznym i z menu prawego przycisku wybierz **Wyślij zaznaczone (n) na telefon…**. Najpierw pyta karta; potem są wysyłane po kolei w tle.
- **Dodawanie telefonu**: **Plik → Eksportuj → Czytanie na telefonie…** pokazuje kod QR; zeskanuj go aplikacją na telefonie. Jeśli telefon nie może go zeskanować, wybierz **Nie możesz zeskanować? Użyj kodu parowania** i wpisz na telefonie 8 liter. Kod QR chowa się po mniej więcej minucie i działa jeden raz, przez 10 minut.
- **Szyfrowanie**: dokumenty są szyfrowane na komputerze i przechodzą przez przekaźnik Typeleaf, który przechowuje wyłącznie zaszyfrowane dane i usuwa je, gdy tylko odbiorą je wszystkie telefony, najpóźniej po 15 dniach.
- **Przed pierwszym wysłaniem**: przekaźnik prowadzi Typeleaf (wersja tej aplikacji opublikowana w Microsoft Store) i w ramach limitów jest bezpłatny, ale ani jego dostępność, ani niezawodność nie są gwarantowane; możesz też wysyłać przez własny magazyn WebDAV lub S3 (bez limitów przekaźnika): w oknie **Czytanie na telefonie…** w sekcji „Dokąd trafiają dokumenty” kliknij **Zmień…**. Za pierwszym razem aplikacja o tym informuje i łączy się dopiero po wybraniu **Włącz**.
- **Kilka wersji na jednym komputerze** (Typedown i Typeleaf albo wersja z instalatora i ze Store): każda ma własną skrzynkę i własne parowania, niezależne od pozostałych; ten sam telefon może dodać każdą z nich i wyświetla je jako różne komputery.
- **Wyłączanie**: wyłączenie **Ustawienia → Eksport → Wyślij na telefon** ukrywa wszystkie wejścia (menu, menu karty i pliku, ikonę na pasku stanu); nic nie jest wtedy wysyłane do przekaźnika.
- **Usuwanie telefonu**: wybierz **Usuń** obok niego w oknie **Czytanie na telefonie…**. Klucz się wtedy zmienia: usunięty telefon nie odczyta niczego, co zostanie wysłane później.

Instalacja aplikacji na telefon, działanie wysyłania i odbierania, limity i rozwiązywanie problemów: [Przewodnik: Wyślij na telefon](user-guide.phone.pl.md).

---

## 8. Foldery zdalne (WebDAV / S3)

Przeglądaj, otwieraj i zapisuj pliki Markdown na serwerze NAS, w Jianguoyun, Nextcloud lub magazynie zgodnym z S3 (R2, OSS, COS, MinIO i innych) bezpośrednio na pasku bocznym.

### 8.1 Dodawanie folderu zdalnego

1. Kliknij strzałkę obok nazwy folderu u góry paska bocznego i wybierz **Dodaj folder zdalny…**.
2. Nie masz jeszcze zapisanego połączenia? Okno dialogowe ma wtedy tylko **Nowe połączenie…**: wpisz adres serwera, nazwę użytkownika i hasło, wybierz **Testuj połączenie**, a potem **Zapisz**; wrócisz do okna dialogowego z tym połączeniem już wybranym.
3. Wybierz połączenie (a dla S3 także zasobnik) i kliknij folder, aby do niego wejść; **Dodaj** używa folderu pokazanego nad listą. Sprawdź nazwę, którą pokaże pasek boczny, i wybierz **Dodaj**. Przy dodawaniu sprawdzane jest, czy serwer potrafi zapobiec temu, by dwa urządzenia nadpisały sobie nawzajem zmiany.
4. Folder otworzy się na pasku bocznym.

Gdy coś stoi na przeszkodzie, komunikat zawiera przycisk, który to załatwia: **Edytuj połączenie…** (błędne hasło, błędny adres) lub **Spróbuj ponownie** (serwer nie odpowiedział). Folder, który można czytać, ale nie można w nim zapisywać, i tak da się dodać: przycisk zmienia się wtedy na **Dodaj tylko do odczytu**. W **Ustawienia → Magazyn w chmurze** każde połączenie ma też **Dodaj folder do paska bocznego…**.

Od tej chwili folder jest w tym menu razem z ostatnio używanymi folderami: jedno kliknięcie przełącza na niego pasek boczny; po kliknięciu prawym przyciskiem możesz wybrać **Usuń z listy** (pliki na serwerze pozostają nietknięte). Także **Ustawienia → Magazyn w chmurze** pokazuje foldery zdalne pod każdym połączeniem.

### 8.2 Przeglądanie

- Folder jest wczytywany, gdy go otworzysz, po jednym poziomie naraz; „Wczytywanie…” pojawia się tylko wtedy, gdy trwa to dłużej niż sekundę, a zamknięcie folderu przerywa wczytywanie.
- Nic nie odświeża się samo według harmonogramu: przycisk odświeżania u góry paska bocznego albo F5 wczytuje otwarte poziomy ponownie; gdy okno wraca na pierwszy plan, poziomy niewczytywane od ponad 2 minut są wczytywane ponownie.
- Poziom z ponad 1000 elementów pokazuje najpierw 1000; **Pokaż jeszcze …** na końcu pokazuje resztę.
- Gdy serwer jest nieosiągalny, zostaje ostatnia lista z informacją, kiedy powstała; kliknij ten wiersz, aby spróbować ponownie. Po ponownym uruchomieniu bez sieci nadal widzisz ostatnią listę i możesz otwierać pobrane pliki.

### 8.3 Otwieranie i zapisywanie

- Kliknij lub kliknij dwukrotnie, aby otworzyć, tak jak pliki lokalne. Plik jest pobierany do kopii roboczej na tym komputerze; obrazy, do których dokument odwołuje się ścieżką względną, są pobierane razem z nim.
- Zapis zawsze trafia najpierw na ten komputer, a przesyłanie odbywa się w tle: **Ctrl+S** przesyła od razu; przy włączonym autozapisie przesyłanie następuje 3 sekundy po tym, jak przestaniesz pisać, i nie częściej niż co 30 sekund dla tego samego dokumentu. Podczas przesyłania piszesz dalej; nic nie czeka na sieć.
- Mała plakietka z chmurą przed nazwą karty oznacza dokument zdalny (ma ją też przycisk folderu na pasku bocznym); ↑ oznacza przesyłanie oczekujące lub trwające, ! coś, co wymaga Twojej uwagi. Pasek stanu pokazuje „Zapisano w X · godzina”, „Zapisano na tym komputerze, czeka na przesłanie (powód)” itp.; kliknij go, aby spróbować ponownie.
- Gdy serwer jest nieosiągalny, tekst zostaje na tym komputerze i zostanie przesłany później sam; zamykanie aplikacji czeka najwyżej 5 sekund dłużej, a to, co zostało, zostanie przesłane przy następnym uruchomieniu.
- Gdy ktoś inny (lub inne urządzenie) zmienił plik na serwerze, pojawi się pytanie: **Zachowaj moją** czy **Wczytaj ponownie**; wersja, której nie zachowasz, trafia do folderu Kept, a po Wczytaj ponownie Ctrl+Z przywraca Twoje zmiany. Jeśli niczego nie zmieniłeś, nowsza wersja z serwera zostanie wczytana sama; gdy w Ustawieniach wyłączone jest **Automatycznie wczytuj ponownie po zmianie zewnętrznej**, powiadomienie informuje o nowszej wersji i ma przycisk **Wczytaj ponownie**.
- **Plik → Zapisz zdalnie jako…** zapisuje bieżący dokument w folderze zdalnym (gdy nie ma jeszcze żadnego, najpierw proponuje **Dodaj folder zdalny…**).

### 8.4 Pliki i wyszukiwanie

- Kliknij folder zdalny prawym przyciskiem, aby wybrać Nowy plik, Nowy folder, Zmień nazwę i Usuń (usuwane na serwerze, nie do Kosza; kopia na tym komputerze jest najpierw zachowywana w Kept). Plik ma też **Pobierz kopię…** i **Kopiuj adres zdalny** (bez hasła).
- Przeciągnięcie pliku zdalnego na inny folder w tej samej lokalizacji przenosi go; przeciągnięcie plików z Eksploratora plików na folder zdalny przesyła ich kopie, a przy nazwie, która już istnieje, pojawia się pytanie (Zamień, Zachowaj oba lub Pomiń).
- Wyszukiwanie na pasku bocznym działa także w folderach zdalnych: nazwy plików są szukane również w jeszcze nieotwartych folderach (najwyżej 200 folderów, i możesz je zatrzymać); zawartość jest przeszukiwana tylko w już pobranych plikach, dopóki nie wybierzesz **Przeszukaj zawartość całego folderu zdalnego…**, co pobiera resztę, by ją przeszukać, a gdy plików jest dużo, najpierw podaje, ile mniej więcej to jest.
- **Szybkie otwieranie** (Ctrl+P) w folderze zdalnym podsuwa jego pliki z już otwartych folderów, bez ponownego pytania serwera.

---

## 9. Najczęstsze pytania

**Obrazy się nie wyświetlają**

- Obrazy lokalne: sprawdź, czy ścieżka jest poprawna względem folderu dokumentu; dopóki dokument nie został zapisany, ścieżki względne są liczone od „Domyślnego katalogu głównego obrazu”
- Obrazy z sieci: sprawdź, czy adres otwiera się w przeglądarce

**Przesyłanie obrazów się nie udaje**

- Najpierw spróbuj **Testuj przesyłanie** na stronie konfiguracji i przeczytaj komunikat o błędzie
- Upewnij się, że przełącznik „Włącz” konfiguracji jest włączony i że jest ona wybrana w **Ustawienia → Obraz → Przesyłaj za pomocą**
- S3: sprawdź Endpoint, Region, uprawnienia kluczy i ustawienie publicznego odczytu zasobnika; przy zapisanym połączeniu użyj **Edytuj → Testuj połączenie** w **Ustawienia → Magazyn w chmurze**
- WebDAV: gdy komunikat mówi, że nie znaleziono folderu, sprawdź, czy adres połączenia kończy się nazwą udostępnionego folderu i `/` (np. `https://nas:5006/share/`); gdy serwer chwilowo odrzuca żądania, spróbuj ponownie po podanym czasie
- Gdy komunikat mówi, że magazyn w chmurze używany przez to przesyłanie nie jest już zapisany: połączenie usunięto w **Ustawienia → Magazyn w chmurze**; wybierz inne w konfiguracji przesyłania
- PowerShell: upewnij się, że ostatnim wyjściem skryptu jest adres; możesz najpierw ręcznie uruchomić `Upload-Image 'C:\某张图片.png'` w oknie PowerShell i obejrzeć wynik

**Długie dokumenty otwierają się wolno lub wyglądają nieprawidłowo**

- Długi dokument jest rysowany stopniowo: otwiera się w miejscu, w którym skończyłeś, a reszta jest rysowana w tle. Jeśli podczas otwierania coś wygląda nieprawidłowo, wyłącz **Ustawienia → Edytor → Rysuj długie dokumenty stopniowo**, aby rysować całość od razu
- **Przewiduj układ długich dokumentów (eksperymentalne)** (ta sama strona): pasek przewijania i skoki z konspektu są w długich dokumentach dokładniejsze

**Zgłaszanie problemu**

Użyj pozycji do przesyłania opinii w menu **Pomoc** (dostępnych też pod przyciskiem **Wyślij opinię** w **Ustawienia → Informacje**). Podaj numer wersji i kroki prowadzące do problemu: wersja jest na stronie **Ustawienia → Informacje**; kliknij na tej stronie **Otwórz folder dzienników** i dołącz znajdujący się tam plik `debug.log`. Dziennik pozostaje na Twoim komputerze i nigdy nie jest przesyłany automatycznie.

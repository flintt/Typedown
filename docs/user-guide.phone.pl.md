# Przewodnik: Wyślij na telefon

Typedown może wysłać edytowany dokument Markdown na telefon, żebyś mógł go tam przeczytać. Skład wykonuje komputer (wzory, Mermaid i inne diagramy, podświetlanie kodu), a telefon tylko wyświetla wynik, więc to, co czytasz na telefonie, odpowiada eksportowi z komputera, a po odebraniu działa też bez sieci. Aplikacja na telefonie służy wyłącznie do czytania; nie edytuje.

Aplikacja na telefon jest na razie dostępna tylko po angielsku i chińsku, dlatego jej przyciski podajemy tu po angielsku.

## Przygotowanie

1. Zainstaluj na telefonie aplikację **Typeleaf Markdown** (Android 8.0 lub nowszy). Gdzie ją pobrać (Google Play lub bezpośrednio APK): https://typeleaf.uk/phone
2. Na komputerze otwórz Typedown i wybierz **Plik → Eksportuj → Czytanie na telefonie…**. Jeśli nie dodano jeszcze żadnego telefonu, okno od razu przechodzi do **Dodaj telefon** i pokazuje kod QR (mały kod pod nim tylko otwiera stronę pobierania aplikacji; nie służy do parowania). Jeśli telefony są już dodane, najpierw pokazuje ich listę; **Dodaj telefon** wyświetla kod QR.
3. W aplikacji na telefonie wybierz **Scan pairing code** (Zeskanuj kod parowania) i zeskanuj kod QR z komputera. Gdy telefon potwierdzi dodanie, a okno na komputerze pokaże, że dodano telefon, wszystko jest gotowe.

Kod QR to klucz do skrzynki tego komputera: chowa się po mniej więcej minucie (**Pokaż nowy kod QR** pokazuje kolejny) i działa jeden raz, przez 10 minut. Nie rób jego zrzutu ekranu i nikomu go nie wysyłaj. Kod QR i kod parowania są wyświetlane pojedynczo, a link pod spodem przełącza między nimi; **Anuluj** wraca do listy telefonów.

### Jeśli telefon nie może zeskanować kodu

- **Kod parowania**: w oknie **Czytanie na telefonie…** na komputerze wybierz **Nie możesz zeskanować? Użyj kodu parowania**; zamiast kodu QR pojawi się 8 liter, np. `KQPM-TXRD` (**Użyj zamiast tego kodu QR** przełącza z powrotem). Na telefonie wybierz **Enter pairing code** (Wpisz kod parowania) i wpisz je (wielkość liter nie ma znaczenia, myślnik jest opcjonalny). Kod parowania działa jeden raz, przez 10 minut; jedna błędna próba go zużywa i trzeba pobrać nowy na komputerze. Podczas parowania nie zamykaj okna na komputerze.
- **Paste pairing text** (Wklej tekst parowania): tekst kodu QR można też przekazać na telefon w inny sposób i wkleić przez **Paste pairing text**.

Komputer może dodać kilka telefonów, a telefon kilka komputerów (do 8 urządzeń na skrzynkę, wliczając komputer). Ołówek obok telefonu na liście pozwala nadać mu nazwę (zapisaną tylko na tym komputerze).

### Wysyłanie przez własny magazyn w chmurze

Zamiast domyślnego przekaźnika możesz użyć własnego magazynu WebDAV (Nextcloud, NAS, Jianguoyun…) lub zgodnego z S3 (Cloudflare R2, MinIO, Aliyun OSS, Tencent COS…):

1. W **Ustawienia → Magazyn w chmurze** wybierz **Dodaj magazyn w chmurze…**, wpisz nazwę, adres, nazwę użytkownika i hasło (dla S3: punkt końcowy, region i klucz dostępu), wybierz **Testuj połączenie**, a potem **Zapisz**. Hasła i klucze są przechowywane na tym komputerze, zaszyfrowane dla Twojego konta Windows; usunięcie połączenia na tej stronie niczego nie kasuje w samym magazynie.
2. W oknie **Czytanie na telefonie…** wybierz u góry **Zmień…**, w sekcji **Dokąd trafiają dokumenty** wybierz ten magazyn, podaj folder skrzynki telefonów (dla S3 także zasobnik) – zalecane są osobne dane logowania dla telefonów – i wybierz **Zapisz i używaj**. Jeśli nie dodano jeszcze żadnego magazynu, **Dodaj magazyn w chmurze…** otwiera stronę ustawień, a po jego dodaniu **Wróć do czytania na telefonie** pozwala kontynuować.
3. Przy dodawaniu telefonu najpierw ustalasz hasło kodu QR (co najmniej 6 znaków), a potem wybierasz **Pokaż kod QR**; po zeskanowaniu wpisujesz to samo hasło na telefonie. Kod jest gęsty: jeśli telefon nie może go odczytać, **Pokaż większy** (albo kliknięcie kodu) rozciąga go na całe okno; kliknięcie w dowolnym miejscu lub Esc go zamyka.

Niektóre usługi ograniczają liczbę żądań (darmowe konta Jianguoyun – około 600 na 30 minut) i po przekroczeniu limitu przez jakiś czas odpowiadają kodem 503. Komputer co 5 sekund sprawdza, czy jest nowy telefon, ale tylko wtedy, gdy wyświetlany jest kod QR lub kod parowania; po odpowiedzi 503 przestaje, podaje przyczynę u góry okna, a po kilku minutach wszystko znów działa.

## Wysyłanie

- Przy otwartym dokumencie wybierz **Plik → Eksportuj → Wyślij na telefon** albo ikonę telefonu na pasku stanu (podczas wysyłania zmienia się w kółko). Karta w prawym górnym rogu informuje o wysyłaniu, a potem pokazuje wynik.
- Ponowne wysłanie tego samego dokumentu aktualizuje go na telefonie, który zachowuje poprzednią wersję (**Previous version** (Poprzednia wersja) w menu dokumentu).
- **Obrazy**: obrazy obok dokumentu i w innych miejscach na tym komputerze są wysyłane razem z nim (maksymalnie 8 MB każdy, łącznie około 9 MB; te ponad limit są pomijane, o czym informuje wynik). Obrazy z sieci nie są dołączane, a telefon pobiera je dopiero po wybraniu **Load web pictures** (Wczytaj obrazy z sieci) w menu czytnika.
- **Nowy, niezapisany dokument** też można wysłać; ponowne wysłanie, dopóki jest otwarty, aktualizuje ten sam dokument.

### Kilka naraz

- **Przeciąganie na obszar edycji**: przeciągnij jeden lub więcej plików Markdown lub tekstowych (albo folder: pliki leżące bezpośrednio w nim) z Eksploratora plików lub paska bocznego na obszar edycji. Pojawiają się na nim dwa pola, **Otwórz** i pasek **Wyślij na telefon** wzdłuż dołu; to pod wskaźnikiem jest podświetlone. Upuszczone na **Wyślij na telefon** pliki trafiają najpierw na kartę, nigdy prosto na telefon; upuszczone na **Otwórz** otwierają się jak dotąd.
- **Kilka na pasku bocznym**: Ctrl+kliknięcie zaznacza pliki pojedynczo, Shift+kliknięcie ciąg plików; kliknij jeden z nich prawym przyciskiem i wybierz **Wyślij zaznaczone (n) na telefon…**.
- **Karta**: każdy dokument z nazwą i rozmiarem. Każdy jest najpierw sprawdzany (składany, z obrazami spakowanymi), a wysyłanie jest gotowe, gdy wszystkie są gotowe; ten, którego nie da się wysłać, jest wyszarzony z podaniem powodu (za duży, nie da się go odczytać, ponad limit rozmiaru dokumentu lub dzisiejszą liczbę). Przy wysyłaniu przez przekaźnik karta podaje też, ile z nich można wysłać. Dokument z niezapisanymi zmianami idzie w takiej postaci, jaką ma w edytorze. Przy dwóch telefonach lub więcej zaznacz te, na które wysłać. Wybierz **Wyślij (n)**.
- **Podczas wysyłania**: dokumenty są składane i wysyłane w tle, po kolei, bez przełączania kart, a Ty dalej edytujesz. Na pasku stanu obok ikony telefonu widać „Wysyłanie 2/5” z przyciskiem do zatrzymania. Po zakończeniu powiadomienie wymienia każdy wynik; **Wyślij ponownie niewysłane (n)** wysyła resztę. Zamknięcie ostatniego okna podczas wysyłania najpierw pyta: wysyłać dalej czy zatrzymać i zamknąć.
- Do 20 naraz: po upuszczeniu ponad 20 nie zostaje wysłany żaden, więc upuszczaj je w mniejszych grupach. Pliki, które nie są plikami Markdown ani tekstowymi, są pomijane.

## Odbieranie i czytanie na telefonie

- **Odbieranie**: telefon sprawdza, czy są nowe dokumenty, gdy otwierasz aplikację lub do niej wracasz oraz gdy przeciągasz listę w dół.
- **Lista**: najnowsze na górze, ulubione na samej górze; wyszukiwanie w tytułach, komputerach, nazwach plików i treści; przesunięcie w lewo usuwa (z możliwością cofnięcia przyciskiem **Undo** (Cofnij)); menu każdego dokumentu zawiera **Favourite** (Ulubione), **Previous version** (Poprzednia wersja), **Share Markdown** (Udostępnij Markdown) i **Delete** (Usuń).
- **Czytanie**: pasek chowa się podczas przewijania w dół i wraca po przewinięciu w górę lub dotknięciu tekstu; zawiera spis treści i menu. W ustawieniach czytania wybierasz rozmiar tekstu, interlinię i motyw (systemowy, jasny, ciemny, sepia). Dotknij obrazu, aby zobaczyć go na pełnym ekranie, i rozsuń palce, aby powiększyć; linki internetowe otwierają się w przeglądarce telefonu. Dokument otwiera się w miejscu, w którym skończyłeś.

## Prywatność i bezpieczeństwo

- Dokumenty są szyfrowane na komputerze losowo wygenerowanym kluczem (AES-256-GCM) i przechodzą przez przekaźnik Typeleaf, który przechowuje tylko zaszyfrowane dane i nie może ich odczytać; nie trzeba zakładać konta.
- Serwer pośredniczący usuwa zaszyfrowane dane, gdy wszystkie sparowane telefony potwierdzą odbiór. W ramach bezpłatnego limitu nieodebrane dokumenty są przechowywane do 3 dni.
- Klucze, tokeny i dokumenty pozostają na komputerze i telefonie; dane na telefonie są wyłączone z kopii zapasowych systemu. Opcja **App lock** (Blokada aplikacji) w aplikacji na telefonie wymaga przy otwieraniu blokady ekranu telefonu i ukrywa treść na liście ostatnich aplikacji i na zrzutach ekranu.

## Usuwanie i ponowne dodawanie

- **Usuwanie telefonu na komputerze**: wybierz **Usuń** obok niego w oknie **Czytanie na telefonie…**. Komputer zmienia klucz i wysyła nowy do pozostałych telefonów; usunięty telefon nie odczyta niczego, co zostanie wysłane później. Jego lista informuje, że komputer go usunął; aby dodać go ponownie, zeskanuj nowy kod.
- **Usuwanie komputera na telefonie**: **Settings → PCs → Remove** (Ustawienia → Komputery → Usuń): telefon przestaje odbierać z tego komputera.

## Limity

- **Bezpłatnie**: skrzynka mieści do 5 MB nieodebranych danych, przechowywanych do 3 dni; dokument (z obrazami) może mieć po zaszyfrowaniu do 2 MB; do 20 dokumentów dziennie.
- To są limity bezpłatne; edycja oferująca większe limity opisuje je we własnym przewodniku.
- Wysyłanie i odbieranie wymagają sieci; czytanie tego, co już przyszło, nie.

## Rozwiązywanie problemów

- **Kod został już użyty lub wygasł**: wybierz na komputerze **Pokaż nowy kod QR** albo **Pobierz nowy kod**.
- **Magazyn chwilowo odrzuca żądania (503)**: najpewniej wysłano więcej żądań, niż pozwala limit usługi; spróbuj ponownie za kilka minut.
- **Telefon informuje, że komputer go usunął**: wyświetl ponownie kod QR na tym komputerze i zeskanuj go.
- **Nic nie przychodzi**: przeciągnij listę w dół, aby sprawdzić ponownie; jeśli nadal nic nie ma, upewnij się, że komputer potwierdził wysłanie i że ten telefon nadal jest na liście w **Czytanie na telefonie…** na komputerze.
- **Telefon informuje, że niektóre dokumenty wymagają aktualizacji aplikacji**: komputer użył nowszego formatu; zaktualizuj aplikację na telefonie.
- **Komputer informuje, że po usunięciu telefonu kończy zmianę klucza**: nowego klucza nie udało się jeszcze wysłać; wysyłanie czeka, aż to nastąpi, a próba jest ponawiana po połączeniu z siecią.
- **Komputer informuje, że utracił parowanie, i proponuje zacząć od nowa**: nie można odczytać klucza skrzynki zapisanego na tym komputerze; po wybraniu **Zacznij od nowa** dodaj swoje telefony ponownie.

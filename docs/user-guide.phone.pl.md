# Przewodnik: Wyślij na telefon

Typedown może wysłać edytowany dokument Markdown na telefon, żebyś mógł go tam przeczytać. Skład wykonuje komputer (wzory, Mermaid i inne diagramy, podświetlanie kodu), a telefon tylko wyświetla wynik, więc to, co czytasz na telefonie, odpowiada eksportowi z komputera, a po odebraniu działa też bez sieci. Aplikacja na telefonie służy wyłącznie do czytania; nie edytuje.

Aplikacja na telefon jest na razie dostępna tylko po angielsku i chińsku, dlatego jej przyciski podajemy tu po angielsku.

## Przygotowanie

1. Zainstaluj na telefonie aplikację **Typeleaf Markdown** (Android 8.0 lub nowszy). Gdzie ją pobrać (Google Play lub bezpośrednio APK): https://typeleaf.uk/phone
2. Na komputerze otwórz Typedown i wybierz **Plik → Eksport → Czytanie na telefonie…**: pojawi się okno z kodem QR.
3. W aplikacji na telefonie wybierz **Scan pairing code** (Zeskanuj kod parowania) i zeskanuj kod QR z komputera. Gdy telefon potwierdzi dodanie, a okno na komputerze pokaże, że dodano telefon, wszystko jest gotowe.

Kod QR to klucz do skrzynki tego komputera: chowa się po mniej więcej minucie (**Nowy kod** pokazuje go ponownie) i działa jeden raz, przez 10 minut. Nie rób jego zrzutu ekranu i nikomu go nie wysyłaj.

### Jeśli telefon nie może zeskanować kodu

- **Kod parowania**: w oknie **Czytanie na telefonie…** na komputerze wybierz **Nie możesz zeskanować? Użyj kodu parowania**; okno pokaże 8 liter (np. `KQPM-TXRD`). Na telefonie wybierz **Enter pairing code** (Wpisz kod parowania) i wpisz je (wielkość liter nie ma znaczenia, myślnik jest opcjonalny). Kod parowania działa jeden raz, przez 10 minut; jedna błędna próba go zużywa i trzeba pobrać nowy na komputerze. Podczas parowania nie zamykaj okna na komputerze.
- **Paste pairing text** (Wklej tekst parowania): tekst kodu QR można też przekazać na telefon w inny sposób i wkleić przez **Paste pairing text**.

Komputer może dodać kilka telefonów, a telefon kilka komputerów (do 8 urządzeń na skrzynkę, wliczając komputer).

## Wysyłanie

- Przy otwartym dokumencie wybierz **Plik → Eksport → Wyślij na telefon** albo ikonę telefonu na pasku stanu (podczas wysyłania zmienia się w kółko). Karta w prawym górnym rogu informuje o wysyłaniu, a potem pokazuje wynik.
- Ponowne wysłanie tego samego dokumentu aktualizuje go na telefonie, który zachowuje poprzednią wersję (**Previous version** (Poprzednia wersja) w menu dokumentu).
- **Obrazy**: obrazy obok dokumentu i w innych miejscach na tym komputerze są wysyłane razem z nim (maksymalnie 8 MB każdy, łącznie około 9 MB; te ponad limit są pomijane, o czym informuje wynik). Obrazy z sieci nie są dołączane, a telefon pobiera je dopiero po wybraniu **Load web pictures** (Wczytaj obrazy z sieci) w menu czytnika.
- **Nowy, niezapisany dokument** też można wysłać; ponowne wysłanie, dopóki jest otwarty, aktualizuje ten sam dokument.

## Odbieranie i czytanie na telefonie

- **Odbieranie**: telefon sprawdza, czy są nowe dokumenty, gdy otwierasz aplikację lub do niej wracasz oraz gdy przeciągasz listę w dół.
- **Lista**: najnowsze na górze, ulubione na samej górze; wyszukiwanie w tytułach, komputerach, nazwach plików i treści; przesunięcie w lewo usuwa (z możliwością cofnięcia przyciskiem **Undo** (Cofnij)); menu każdego dokumentu zawiera **Favourite** (Ulubione), **Previous version** (Poprzednia wersja), **Share Markdown** (Udostępnij Markdown) i **Delete** (Usuń).
- **Czytanie**: pasek chowa się podczas przewijania w dół i wraca po przewinięciu w górę lub dotknięciu tekstu; zawiera spis treści i menu. W ustawieniach czytania wybierasz rozmiar tekstu, interlinię i motyw (systemowy, jasny, ciemny, sepia). Dotknij obrazu, aby zobaczyć go na pełnym ekranie, i rozsuń palce, aby powiększyć; linki internetowe otwierają się w przeglądarce telefonu. Dokument otwiera się w miejscu, w którym skończyłeś.

## Prywatność i bezpieczeństwo

- Dokumenty są szyfrowane na komputerze losowo wygenerowanym kluczem (AES-256-GCM) i przechodzą przez przekaźnik Typeleaf, który przechowuje tylko zaszyfrowane dane i nie może ich odczytać; nie trzeba zakładać konta.
- Przekaźnik usuwa zaszyfrowane dane, gdy tylko odbiorą je wszystkie telefony; nieodebrane znikają po 3–15 dniach, zależnie od limitów.
- Klucze, tokeny i dokumenty pozostają na komputerze i telefonie; dane na telefonie są wyłączone z kopii zapasowych systemu. Opcja **App lock** (Blokada aplikacji) w aplikacji na telefonie wymaga przy otwieraniu blokady ekranu telefonu i ukrywa treść na liście ostatnich aplikacji i na zrzutach ekranu.

## Usuwanie i ponowne dodawanie

- **Usuwanie telefonu na komputerze**: wybierz **Usuń** obok niego w oknie **Czytanie na telefonie…**. Komputer zmienia klucz i wysyła nowy do pozostałych telefonów; usunięty telefon nie odczyta niczego, co zostanie wysłane później. Jego lista informuje, że komputer go usunął; aby dodać go ponownie, zeskanuj nowy kod.
- **Usuwanie komputera na telefonie**: **Settings → PCs → Remove** (Ustawienia → Komputery → Usuń): telefon przestaje odbierać z tego komputera.

## Limity

- **Bezpłatnie**: skrzynka mieści do 5 MB nieodebranych danych, przechowywanych do 3 dni; dokument (z obrazami) może mieć po zaszyfrowaniu do 2 MB; do 20 dokumentów dziennie. Z tego poziomu mogą korzystać także użytkownicy Typedown.
- **Pro**: 25 MB, przechowywane 7 dni; dokument do 10 MB; do 100 dziennie.
- **Store Plus** (wkrótce): 50 MB, przechowywane 15 dni; dokument do 25 MB; do 200 dziennie.
- **W okresie testów** (do końca 2026 r.) wszyscy mają co najmniej limity Pro.
- Wysyłanie i odbieranie wymagają sieci; czytanie tego, co już przyszło, nie.

## Rozwiązywanie problemów

- **Kod został już użyty lub wygasł**: wyświetl nowy kod QR albo pobierz nowy kod parowania na komputerze.
- **Telefon informuje, że komputer go usunął**: wyświetl ponownie kod QR na tym komputerze i zeskanuj go.
- **Nic nie przychodzi**: przeciągnij listę w dół, aby sprawdzić ponownie; jeśli nadal nic nie ma, upewnij się, że komputer potwierdził wysłanie i że ten telefon nadal jest na liście w **Czytanie na telefonie…** na komputerze.
- **Telefon informuje, że niektóre dokumenty wymagają aktualizacji aplikacji**: komputer użył nowszego formatu; zaktualizuj aplikację na telefonie.
- **Komputer informuje, że po usunięciu telefonu kończy zmianę klucza**: nowego klucza nie udało się jeszcze wysłać; wysyłanie czeka, aż to nastąpi, a próba jest ponawiana po połączeniu z siecią.
- **Komputer informuje, że utracił parowanie, i proponuje zacząć od nowa**: nie można odczytać klucza skrzynki zapisanego na tym komputerze; po wybraniu **Zacznij od nowa** dodaj swoje telefony ponownie.

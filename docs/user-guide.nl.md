# Typedown-gebruikershandleiding

Typedown is een WYSIWYG-Markdown-editor voor Windows: terwijl je schrijft, zie je de opgemaakte pagina, en wat wordt opgeslagen is een gewoon `.md`-tekstbestand dat elke editor kan openen.

Deze handleiding gaat over versie 1.4. Menu's en instellingen worden genoemd zoals ze in de Nederlandse interface heten; de taal van de interface wijzig je onder **Instellingen → Algemeen**.

- [1. Snel aan de slag](#1-snel-aan-de-slag)
- [2. Vier modi](#2-vier-modi)
- [3. Opmaak en sneltoetsen](#3-opmaak-en-sneltoetsen)
- [4. Afbeeldingen](#4-afbeeldingen)
- [5. Afbeeldingen uploaden](#5-afbeeldingen-uploaden)
- [6. Thema's](#6-themas)
- [7. Exporteren, afdrukken en delen](#7-exporteren-afdrukken-en-delen)
- [8. Externe mappen (WebDAV / S3)](#8-externe-mappen-webdav--s3)
- [9. Veelgestelde vragen](#9-veelgestelde-vragen)

---

## 1. Snel aan de slag

**Een bestand openen**: Bestand → Openen (Ctrl+O), of sleep een `.md`-bestand naar het venster. Elk document krijgt een eigen tabblad; wissel van tabblad met Ctrl+Tab / Ctrl+Shift+Tab en sluit er een met Ctrl+W. Ook het muiswiel boven de tabbalk wisselt van tabblad: voorbij het laatste tabblad gaat het rond naar het eerste; staat **Instellingen → Algemeen → Muiswiel loopt rond door de tabbladen** uit, dan stopt het aan beide uiteinden.

**Een map openen**: Bestand → Map openen. De zijbalk links (Ctrl+Shift+L toont/verbergt hem; **Instellingen → Uiterlijk → Zijbalk rechts** zet hem rechts) heeft twee pagina's:

- **Bestanden**: de documenten in de map. Eén klik toont een voorbeeld van een bestand (het tabblad wordt vervangen als je een ander bestand opent); dubbelklikken opent het echt. Het vergrootglas bovenaan de zijbalk doorzoekt de hele map (Ctrl+Shift+F): eerst worden de namen van bestanden en mappen getoond, onder Bestandsnamen, daarna, zodra ze gevonden worden, de bestanden waarvan de tekst de woorden bevat, onder Inhoud. Een bestand waarvan zowel de naam als de tekst overeenkomt, staat er één keer, onder Bestandsnamen, met de vermelding "Inhoud komt ook overeen". Bestandsnamen toont er vijf tot je Alle tonen kiest; de kop van een groep klapt die in. Klik je op een map, dan wordt die getoond in de boom van Bestanden; klik je op een bestand, dan opent het, en als de tekst overeenkwam, worden de woorden erin gezocht. De zoekopdracht kijkt eerst in de map van het document dat vooraan staat en daarna in de map die de boom van Bestanden toont; staat het document niet in die map, dan worden de bestanden ernaast getoond met de naam van hun map ervoor De twee knoppen rechts van de mapnaam boven in het zijpaneel maken een **Nieuw bestand** of een **Nieuwe map** in die map; de vrije ruimte onder de laatste regel van de boom biedt hetzelfde met een rechtermuisklik.
- **Overzicht**: de koppen van het huidige document; klik op een kop om ernaartoe te springen. Terwijl je schrijft (ook in de broncodemodus), is de kop waaronder je staat gemarkeerd

**Opslaan**: Ctrl+S; Opslaan als is Ctrl+Shift+S. Wanneer je een nieuw document voor het eerst opslaat, wordt de eerste kop van niveau 1 (`# Titel`) als bestandsnaam voorgesteld. Niet-opgeslagen wijzigingen worden regelmatig geback-upt, en als de app onverwacht sluit, worden ze hersteld wanneer je hem weer opent. Bij de volgende start komen de tabbladen die je de vorige keer open had automatisch terug. Sluit je een document met niet-opgeslagen wijzigingen, dan wordt gevraagd of je ze wilt opslaan; staat **Instellingen → Algemeen → Niet-opgeslagen wijzigingen bewaren bij sluiten** aan, dan wordt niets gevraagd en komen niet-opgeslagen documenten terug zoals ze waren, nog steeds gemarkeerd als niet opgeslagen.

**Een bestand dat door een ander programma is gewijzigd**: het wordt opnieuw geladen (**Automatisch opnieuw laden bij externe wijziging**), nadat eerst is gevraagd (**Vragen voor opnieuw laden**). Staat dat laatste uit, dan wordt een document zonder niet-opgeslagen wijzigingen van jou meteen van schijf geladen, zonder venster; met niet-opgeslagen wijzigingen wordt nog steeds eerst gevraagd, zodat er niets van je tekst verloren gaat. Wil je ook dan de versie op schijf laden, zonder vraag, zet dan **Een bestand dat op schijf is gewijzigd opnieuw laden, ook met niet-opgeslagen wijzigingen** aan (standaard uit): je wijzigingen worden bewaard als kopie die je met Ctrl+Z terughaalt. Komt de vraag wel en heb je eigen wijzigingen, dan gaat geen van beide versies verloren: **Mijn versie behouden** is de standaard (Enter), en de versie op schijf wordt als kopie opgeslagen; met **Opnieuw laden** wordt jouw versie als kopie opgeslagen en haalt Ctrl+Z hem terug. De kopieën staan in de map Backup\Kept van de gegevens van de app; de vraag toont het volledige pad. Ook een opslagactie die merkt dat het bestand ongemerkt door een ander programma is gewijzigd (bijvoorbeeld omdat **Automatisch opnieuw laden bij externe wijziging** op dat moment uit stond), vraagt eerst in plaats van het te overschrijven, en automatisch opslaan schrijft niets zolang de vraag openstaat. Een document dat je opnieuw opent, gaat terug naar waar je aan het bewerken was (**Cursorpositie onthouden**). Alle drie staan onder **Instellingen → Algemeen**.

**Tekencoderingen**: een bestand zonder BOM wordt gelezen in de codering die de inhoud laat zien: UTF-8, GBK / GB18030, Big5, Shift-JIS, EUC-KR, Windows-1251 / 1252, of UTF-16 zonder markering. Een bestand dat niet exact kan worden teruggelezen, wordt nooit overschreven door automatisch opslaan, en bij handmatig opslaan wordt eerst gevraagd of het als UTF-8 moet worden opgeslagen; met het coderingsitem in de statusbalk open je het opnieuw in een andere codering.

**Instellingen**: Ctrl+, of het tandwiel rechtsboven in het venster.

**Standaard-app**: in het installatieprogramma kies je of `.md`-bestanden standaard met deze app worden geopend; hoe dan ook staat hij onder "Openen met" en in Standaard-apps van Windows. Bij het verwijderen van de app verdwijnt hij daar weer.

Het menu **Help**: **Gebruikershandleiding** (deze handleiding), **Sneltoetsen** (de pagina met sneltoetsen in de instellingen), feedback (zie hoofdstuk 9) en **Over**.

**Startpagina**: een leeg tabblad toont de startpagina: een nieuw document, een bestand of map openen, je favorieten, en de bestanden en mappen die je onlangs hebt geopend. Begin gewoon te typen om in het lege document te schrijven. Bestand → Start (Ctrl+Shift+H) of de ⌂ links in de tabbalk brengt haar terug zonder iets te sluiten. Je kunt haar uitzetten onder Instellingen → Algemeen → Opstarten.

**Recente bestanden en favorieten**: Bestand → Recent openen toont bestanden en, in het submenu Mappen, mappen. Elk item toont de naam en de map waarin het staat; houd de muis erboven voor het volledige pad. Een bestand of map die er niet meer is, is grijs. Klik met de rechtermuisknop op een item (of druk op Delete) om het te verwijderen; **Recente bestanden wissen**, en **Recente mappen wissen** in het submenu Mappen, maken de twee lijsten elk afzonderlijk leeg. Onder **Instellingen → Algemeen** kun je **Recent geopende bestanden onthouden** uitzetten, of beide lijsten tegelijk leegmaken met **Recente bestanden en mappen wissen**. Klik met de rechtermuisknop op een bestand of map in de zijbalk, of op een tabblad, om het aan je favorieten toe te voegen; die staan boven de bestandsboom. Voor de map die de boom toont: klik met de rechtermuisknop op de lege ruimte van de boom of op de mapnaam bovenaan de zijbalk → **Toevoegen aan favorieten**. Een bestand of map die je uit de boom verwijdert (rechtermuisknop → **Verwijderen**), gaat naar de Prullenbak en verdwijnt uit de boom, ook als het een geopend document is. De mapnaam bovenaan de zijbalk opent een menu om een niveau omhoog te gaan, naar een bovenliggende map, of naar een favoriete of recente map.

**Andere handige instellingen**:

- **Instellingen → Uiterlijk → Compacte modus**: de menubalk en de titel op dezelfde rij
- **Instellingen → Uiterlijk → Vensteranimaties** (standaard uit): uit verschijnen pagina's, de zijbalk en menu's meteen, en openen en sluiten de instellingen sneller; aan schuiven pagina's in en vervagen menu's
- **Instellingen → Algemeen → Lokale automatisering toestaan** (standaard uit): programma's die je op deze computer uitvoert, kunnen de geopende documenten lezen en bewerken; de venstertitel laat zien wanneer er een verbonden is. **Wijzigingen door programma's markeren** markeert even de tekst die zo'n programma heeft gewijzigd
- **Instellingen → Algemeen → Geheugen vrijgeven bij minimaliseren** (standaard uit): de editor van een geminimaliseerd venster geeft het geheugen terug dat hij kan missen (ongeveer 1 GB bij een lang document); het venster kan dan iets langer nodig hebben om terug te komen
- **Instellingen → Algemeen → Standaard Markdown-editor**: **Standaard-apps openen** opent Standaard-apps in de Windows-instellingen, waar u deze app kiest voor `.md`-bestanden (Windows laat een app zichzelf niet als standaard instellen: u kiest hem daar één keer)

---

## 2. Vier modi

| Modus | Hoe je hem aanzet | Waarvoor hij dient |
|---|---|---|
| Visueel bewerken | Standaard | WYSIWYG: je schrijft rechtstreeks op de opgemaakte pagina |
| Broncodemodus | Beeld → Broncodemodus, Ctrl+/ | De ruwe Markdown bewerken |
| Leesmodus | Beeld → Leesmodus, Ctrl+Shift+R | Alleen-lezen, zodat er niets per ongeluk verandert; selecteren en kopiëren kan nog wel |
| Focusmodus / Typemachinemodus | F8 / F9 | Focusmodus dimt de andere alinea's; Typemachinemodus houdt de huidige regel midden op het scherm |

In platte-tekstbestanden (`.txt`, `.text`, `.log`, en configuratie- en gegevensbestanden: `.ini`, `.cfg`, `.conf`, `.json`, `.toml`, `.yaml`, `.yml`, `.xml`, `.csv`, `.tsv`) wordt geen Markdown verwerkt: bij visueel bewerken worden ze opgemaakt als lopende tekst (zonder regelnummers), in de broncodemodus als code (met regelnummers), in geen van beide met `#` of `*` gemarkeerd, en je wisselt zoals gewoonlijk tussen de twee; ze worden precies zo opgeslagen als ze waren, afgezien van wat je wijzigt. Een stuk dat is omheind met ` ```md ` of ` ```markdown ` wordt bij visueel bewerken als Markdown weergegeven, en de regels ervan worden weer getoond als de cursor erin komt; wil je er een codeblok in, omhein het stuk dan met een langere omheining (` ````md `) of met tildes (`~~~md`).

**De melding bij je eerste visuele bewerking**: sommige schrijfwijzen worden herschreven als je ze in de visuele editor bewerkt (ruwe HTML, sommige vormen van lijsten of tabellen). De eerste keer dat je zo'n document visueel bewerkt, meldt een kaart rechtsonder wat er herschreven kan worden; wil je het houden zoals het is, bewerk het dan in de broncodemodus. **Niet meer weergeven voor dit document** op de kaart zet de melding uit voor dat document; als je **Melden wanneer de eerste bewerking in de visuele modus inhoud kan herschrijven** in de instellingen uitzet, geldt dat voor alle documenten.

**Meerdere plekken tegelijk bewerken (bronmodus)**: Ctrl+klik voegt een cursor toe waar je klikt; Alt+slepen omhoog of omlaag zet een cursor op elke regel waar je overheen sleept; Ctrl+D selecteert het woord bij de cursor en elke volgende druk voegt het volgende voorkomen toe. Wat je daarna typt of verwijdert, gebeurt op al die plekken; één Ctrl+Z maakt alles ongedaan en Esc gaat terug naar één cursor. Ctrl+D werkt ook bij visueel bewerken: het selecteert het woord bij de cursor, elke volgende druk voegt het volgende voorkomen toe (ook in vet, lijsten en tabellen), en Ctrl+Shift+D laat het laatst toegevoegde los en neemt het volgende; wat je dan typt vervangt elk ervan met behoud van de opmaak (een vet woord blijft vet), één Ctrl+Z maakt het ongedaan, en Esc, een klik of de cursor verplaatsen beëindigt het. Bij visueel bewerken krijgt elke plek dezelfde tekst: het zijn geen cursors die je los van elkaar bewerkt. Staat „Alleen in selectie” aan in de zoekbalk, dan zoekt Ctrl+D alleen binnen dat bereik. In de bronmodus slaat Ctrl+Shift+D ook over. Alt+↑/↓ verplaatst de regel bij de cursor (of de geselecteerde regels) één omhoog of omlaag, en Shift+Alt+↑/↓ kopieert ze erboven of eronder. Bij visueel bewerken verplaatst Alt+↑/↓ het blok bij de cursor (een alinea, kop, tabel, codeblok enzovoort; in een lijst het lijstitem met zijn subitems, binnen zijn lijst) voorbij het blok erboven of eronder, en Shift+Alt+↑/↓ kopieert het erboven of eronder.

F11 schakelt volledig scherm in en uit.

Onder **Instellingen → Editor** veranderen een paar instellingen wat je ziet:

- **Lettertype**: **Kiezen…** ernaast toont alle lettertypen die op de computer zijn geïnstalleerd, elk in zijn eigen letter, met daarboven een vak om erin te zoeken; het gekozen lettertype komt vooraan, en de reservelettertypen die erna staan (bijvoorbeeld een Chinees lettertype) blijven staan
- **Markdown-tekens altijd tonen**: de Markdown-tekens (`**`, `#`, het adres van een link) zijn in elke alinea zichtbaar, niet alleen waar de cursor staat
- **Extra lege regels tonen**: lege regels tussen alinea's nemen ook in de Leesmodus en in HTML- en PDF-exports ruimte in, zoals tijdens het bewerken; het bestand zelf verandert niet
- **Regels van een alinea samenvoegen**: hoe een enkele regeleinde binnen een alinea (bijvoorbeeld gemaakt met Shift+Enter) wordt getoond in de Leesmodus en in elke export (HTML, PDF, afbeelding, kopiëren als HTML). Uit (de standaard) blijft het een regeleinde, zoals je het ziet tijdens het bewerken; aan wordt het een spatie, zoals Markdown voorschrijft, zonder spatie tussen Chinese of Japanse tekens. Wil je in beide gevallen een regeleinde behouden, eindig de regel dan met twee spaties of een backslash. Tijdens het bewerken worden de regels altijd getoond zoals ze in het bestand staan, en het bestand verandert niet
- **\( \) en \[ \] als formulescheidingstekens**: naast `$…$` en `$$…$$` worden ook LaTeX' `\(…\)` (inline) en `\[…\]` (een blok: `\[` en `\]` elk op een eigen regel, of een hele regel `\[ … \]`) als formules getoond en als formules geëxporteerd; bij opslaan blijven de scheidingstekens zoals ze geschreven zijn. Standaard uit: dan zijn `\(` en `\[` geëscapete haakjes, zoals in Markdown. Een formule zonder scheidingstekens (bijvoorbeeld gekopieerd uit OCR) is niet van tekst te onderscheiden: zet er `$$` of `\[ \]` omheen
- **Superscript en subscript** (standaard uit): aan wordt `^tekst^` superscript en `~tekst~` subscript (zonder spaties erin: `x^2^`, `H~2~O`), ook bij exporteren en kopiëren; `~~tekst~~` blijft doorgehaald en het bestand verandert niet. Standaard uit omdat een losse `~` of `^` in gewone tekst vaak voorkomt (`1~6`)
- **Nieuw van klembord** (menu Bestand, Alt+Shift+N): een nieuw tabblad met de tekst van het klembord erin geplakt en getoond - geplakt zoals Ctrl+V plakt (de opmaak van een webpagina als Markdown); staat er geen tekst op het klembord, dan wordt dat gemeld en komt er geen tabblad. Instellingen > Algemeen > "Nieuw van klembord ook in andere programma's" (standaard uit): de toets werkt dan in elk programma, en het venster komt naar voren; de toets wijzig je bij Sneltoetsen, en een toets die al door een ander programma wordt gebruikt, wordt gemeld. De app moet daarvoor draaien (zet zonder geopend venster Actief blijven aan)
- **Controleren op updates** (Instellingen > Over): of er een nieuwere versie is, met de downloadpagina ervan; er wordt niets gedownload of geïnstalleerd. "Automatisch controleren op updates (één keer per dag)" staat standaard uit; staat het aan, dan wordt bij het starten één keer per dag gekeken en wordt een nieuwere versie rechtsonder in het venster gemeld. Alleen in builds met een releasefeed; een versie die uit de Microsoft Store is geïnstalleerd, wordt door de Store bijgewerkt en toont hier niets van
- **Regelnummers in codeblokken**: nummers naast de regels van een codeblok. Staan ze aan, dan loopt een lange regel in een codeblok niet meer door op de volgende regel; je scrolt dan horizontaal. De nummers worden niet in het bestand geschreven, niet gekopieerd en niet afgedrukt
- **Voorbij het einde scrollen**: de pagina scrolt door tot de laatste regel midden in het venster staat, zodat die tijdens het schrijven niet meer onderaan zit (de Typemachinemodus doet dat al)
- **Alles stapsgewijs selecteren**: Ctrl+A selecteert eerst de alinea waarin de cursor staat, daarna de lijst, het citaat of een ander blok eromheen, telkens één niveau, en ten slotte het hele document (in de broncodemodus: de alinea, daarna het document). Standaard aan; staat het uit, dan selecteert Ctrl+A alles in één keer
- **Vim-toetsen**: Vim in de broncodemodus (`:w` slaat op, `:q` sluit het tabblad); j/k, gg/G, ]] en / om je te verplaatsen in de Leesmodus. Niet bij visueel bewerken

In de Leesmodus bevat het rechtermuisknopmenu alleen kopiëren en Alles selecteren:

- **Kopiëren**: behoudt de opmaak als je in Word of een e-mail plakt
- **Kopiëren als platte tekst**: laat de Markdown-opmaaktekens weg en kopieert de tekst zoals die er op de pagina uitziet

Tijdens het bewerken bevat het rechtermuisknopmenu ook **Kopiëren als Markdown** (Ctrl+Shift+C), dat de ruwe Markdown kopieert. Met het toetsenbord opent de menutoets of Shift+F10 het rechtermuisknopmenu bij de cursor.

**Diagrammen, formules en tabellen kopiëren**: houd de muis boven een diagram, een formuleblok of een tabel, en rechtsboven verschijnt een kopieerknop. Een diagram wordt als afbeelding gekopieerd: in Word een afbeelding, en als je het hier terugplakt weer de Markdown ervan. Een formule die je in Word plakt, is een vergelijking die je verder kunt bewerken; een tabel die je in Word of een andere RTF-editor plakt, is een tabel. Klik met de rechtermuisknop op een tabel voor ook **Tabel kopiëren** (niet in de broncodemodus).

**Een tabel als tekst kopiëren**: klik met de rechtermuisknop in een tabel en kies **Tabel kopiëren als** > **Platte tekst**, **CSV** of **TSV**, in de visuele editor, de leesmodus en de broncodemodus. Platte tekst zet de kolommen met spaties onder elkaar en trekt een lijn onder de koprij, voor e-mail, chat en codecommentaar; CSV en TSV zijn voor spreadsheets en programma's (een spreadsheet plakt TSV als cellen). Koppelingen, code en vet in de cellen geven hun tekst, `\|` wordt `|`, en een `<br>` is een regeleinde in platte tekst en CSV en een spatie in TSV. Selecteer eerst een paar cellen (sleep eroverheen, of selecteer van de ene cel naar de andere) en het menu wordt **Geselecteerde cellen kopiëren als**, dat alleen die kopieert.

**De statusbalk** (onderaan het venster; Beeld → Statusbalk zet hem aan en uit):

- **Modusknop**: het pictogram toont de huidige modus (visueel, broncode, lezen); een klik toont de modi. Het oog ernaast gaat met één klik naar de Leesmodus, en het label "Leesmodus" brengt je terug naar de modus waar je vandaan kwam (de broncodemodus als je daar was)
- **Huidige kop**: de kop waaronder de cursor staat; een klik opent het overzicht
- **Codering en regeleinden**: bijvoorbeeld "UTF-8 · LF". Met een klik wijzig je de regeleinden (LF / CRLF), converteer je het bestand naar UTF-8, of open je een bestand zonder BOM opnieuw in een andere codering, zoals GB18030 of Big5 (niet zolang er niet-opgeslagen wijzigingen zijn). Standaard verborgen: klik met de rechtermuisknop op de statusbalk om het te tonen
- **Opslagstatus**: Opgeslagen / Niet opgeslagen / Automatisch opslaan gepauzeerd. Houd de muis erboven om te zien waarom automatisch opslaan is gepauzeerd (bijvoorbeeld een bestand dat niet zonder verlies kon worden gelezen); een klik slaat op
- **Woordentelling**: geteld over de tekst die je op de pagina ziet (zonder Markdown-opmaaktekens of linkadressen; elk Han-teken of kana telt als een woord); met een selectie toont hij het geselecteerde deel. Een klik toont de details: tekens met en zonder spaties, CJK-tekens, alinea's, koppen, afbeeldingen, links en een geschatte leestijd, en laat je kiezen of de statusbalk tekens of woorden toont
- **Meldingen** (de bel): de meldingen die tijdens deze sessie rechtsonder verschenen - een export die is geschreven, een kopie die niet is gemaakt, het herschrijven bij de eerste bewerking, een nieuwere release - nieuwste eerst, met hun knoppen (bijvoorbeeld Bestandslocatie openen); een stip op de bel zolang er ongelezen zijn. Een melding die je hebt uitgezet ("Niet meer weergeven voor dit document") verschijnt niet meer, maar staat hier nog wel. Ze blijven bewaard tot de app wordt gesloten.

Klik met de rechtermuisknop op de statusbalk om te kiezen welke items hij toont; in een venster dat te smal is voor alle items, gaan de items die niet passen naar het menu "..." rechts.

---

## 3. Opmaak en sneltoetsen

Bij visueel bewerken wordt Markdown-syntaxis die je typt meteen opmaak: `## ` aan het begin van een regel maakt een kop van niveau 2, `- ` begint een lijst, `> ` een citaat, drie backticks een codeblok en `$$` een formuleblok.

**Lijstitems slepen**: als de aanwijzer boven een lijstitem staat, verschijnt er links ervan een greep (⋮⋮); houd de greep vast en sleep het item omhoog of omlaag in zijn lijst, samen met de items die erin genest zijn; beweeg tijdens het slepen naar rechts om het onder het item erboven te zetten, naar links om het een niveau naar buiten te halen. Het kan ook naar een andere lijst in het document (voorbij alinea's en koppen, of naar een lijst in een citaat), waar het het opsommingsteken of de nummering van die lijst krijgt; laat je het buiten de lijsten los, tussen twee alinea's, dan wordt het een eigen lijst van één item. Laat je het direct naast een lijst met hetzelfde teken los, dan wordt het deel van die lijst (opgeslagen zouden de twee toch als één worden gelezen). Bij de boven- of onderrand van het venster scrolt de pagina, sneller naarmate je dichter bij de rand bent. Een lijn toont waar het terechtkomt en op welk niveau (buiten de lijsten begint de lijn bij de linkerrand van de tekst); Esc breekt het slepen af, en één keer Ctrl+Z maakt een verplaatsing ongedaan, met beide lijsten zoals ze waren.

**Tabellen**: selecteer meerdere cellen door te slepen; Ctrl+C / Ctrl+X kopieert of knipt ze dan; plakken op geselecteerde cellen (bijvoorbeeld rijen en kolommen gekopieerd uit Excel) vult ze cel voor cel. Ctrl+A in een cel selecteert eerst de tekst van die cel.

**Vet, cursief en de andere opmaak** (het rechtermuisknopmenu, het menu **Opmaak** en de sneltoetsen werken allemaal zo):

- Op een woord met meerdere opmaken (`***vet cursief***`, `<u>**vet**</u>`) wordt elke opmaak als ingedrukt getoond, en de opmaak waarop je drukt, verdwijnt, binnen of buiten, terwijl de andere blijven. Hetzelfde geldt als de verborgen tekens ook geselecteerd zijn (bijvoorbeeld met Ctrl+A).
- Is er niets geselecteerd, alleen de cursor, dan zet Vet (en ook Cursief, Onderstrepen, Doorhalen, Inlinecode en dergelijke) niets in het document: de knop wordt als ingedrukt getoond en wat je daarna typt, krijgt die opmaak, zoals in Word; druk je er nog eens op, of verplaats je de cursor, dan vervalt het. Eén keer Ctrl+Z haalt het getypte met zijn opmaak weg.
- Enter (of Shift+Enter) aan het einde van een HTML-opmaak zoals `<u>…</u>`, `<sub>` of `<sup>` houdt de sluittag bij de tekst op zijn regel; de nieuwe regel is zonder opmaak.

| Actie | Sneltoets |
|---|---|
| Kop 1–6 / Alinea | Ctrl+1 … Ctrl+6 / Ctrl+0 |
| Kopniveau verhogen / verlagen | Ctrl+= / Ctrl+- |
| Vet / cursief / onderstrepen | Ctrl+B / Ctrl+I / Ctrl+U |
| Doorhalen | Alt+Shift+5 |
| Inline code | Ctrl+Shift+` |
| Link / afbeelding | Ctrl+K / Ctrl+Shift+I |
| Opmaak wissen | Ctrl+\ |
| Genummerde lijst / opsomming / takenlijst | Ctrl+Shift+[ / Ctrl+Shift+] / Ctrl+Shift+X |
| Citaat / codeblok / formuleblok / tabel | Ctrl+Shift+Q / Ctrl+Shift+K / Ctrl+Shift+M / Ctrl+Shift+T |
| Alinea ervoor / erna invoegen | Ctrl+Shift+Enter / Ctrl+Enter |
| Tabel: rij eronder toevoegen / regeleinde in een cel / de tabel verlaten | Enter / Shift+Enter of Alt+Enter / Ctrl+Enter |
| Zoeken / vervangen / volgende zoeken | Ctrl+F / Ctrl+H / F3 |
| Huidige overeenkomst vervangen / alles vervangen | Ctrl+Shift+1 / Ctrl+Alt+Enter |
| Markering aan/uit / volgende markering / vorige markering | Ctrl+F2 / F2 / Shift+F2 |
| Plakken als platte tekst | Ctrl+Shift+V |
| Inzoomen / uitzoomen / zoom herstellen | Ctrl+Shift+= / Ctrl+Shift+- / Ctrl+Shift+0 (Ctrl+muiswiel zoomt ook) |
| Laatst gebruikte tabblad / tabblad 1–9 | Alt+0 / Alt+1 … Alt+9 |
| Afdrukken | Alt+Shift+P |

Elke sneltoets kun je wijzigen onder **Instellingen → Algemeen → Sneltoetsen**. Voor het wisselen naar een tabblad op positie kies je alleen de modificatietoetsen; de cijfers zijn altijd 1–9.

De laatste groep op de pagina met sneltoetsen is **Bewerkingstoetsen (wijzigen afgeraden)**: inspringen / volgende tabelcel (Tab), uitspringen / vorige tabelcel (Shift+Tab), regeleinde binnen een alinea (Shift+Enter), regeleinde in een tabelcel (Alt+Enter), naar het begin / einde van het document (Ctrl+Home / Ctrl+End), de zoekbalk, een dialoogvenster of een paneel sluiten (Esc), een voorbeeld van de geselecteerde afbeelding (Space), een link openen (Ctrl+klik tijdens het bewerken; je kiest alleen de modificatietoetsen die je bij het klikken ingedrukt houdt, en in de leesmodus opent een gewone klik de link), en een tabel verlaten (Ctrl+Enter; standaard dezelfde toets als **Alinea erna invoegen**, en als je de ene wijzigt, blijft de andere zoals hij was). Ook deze kun je wijzigen, zelfs naar één toets zonder modificatietoetsen; de kiezer waarschuwt dan "Deze toets wordt veel gebruikt bij het bewerken. Wijzigen kan botsen met je gewoonten of met andere programma's." en laat je toch bevestigen; **Standaard herstellen** in de kiezer zet de toets terug (elke sneltoets heeft die knop). Zodra ongedaan maken, opnieuw, alles selecteren en dergelijke andere toetsen hebben, doen de oude Ctrl+Z, Ctrl+Y en Ctrl+A niets meer.

**Zoeken in document**: de zoekbalk toont bij welke overeenkomst je bent en hoeveel er zijn. De knop "Alle resultaten tonen" opent de pagina Zoeken in document in de zijbalk: het aantal overeenkomsten en de tekst rond elke overeenkomst (tot 500; zijn het er meer, dan wordt gevraagd verder te typen). Klik op een resultaat, of kies het met de pijltoetsen en druk op Enter, om erheen te gaan met de overeenkomst geselecteerd. De sluitknop van de pagina brengt de zijbalk terug naar de pagina waarop hij stond (of sluit hem weer als hij gesloten was); als je de zoekbalk sluit, sluit de pagina ook.

**Alleen in selectie**: staat de knop „Alleen in selectie” in de zoekbalk aan, dan werken de telling, vorige/volgende, Vervangen en Alles vervangen alleen binnen de tekst die geselecteerd was toen hij aanging (met een lichte achtergrond getoond; die mag over meerdere alinea’s, lijstitems en tabelcellen lopen), en het bereik groeit of krimpt mee met de vervangen tekst. Selecteer meerdere regels of een langer stuk en druk op Ctrl+F of Ctrl+H, dan gaat hij vanzelf aan (het woord in het zoekvak blijft); zonder selectie gaat hij niet aan, en hij gaat uit als de zoekbalk sluit. Alles vervangen is in beide modi één wijziging: één Ctrl+Z maakt die ongedaan.

**Markeringen**: plekken in een lang document waar je naar terug wilt, kun je markeren, en met toetsen ga je van de ene naar de volgende. Zet de cursor in een alinea (ook een kop, een lijstitem of een codeblok) en druk op **Ctrl+F2**: in de marge naast het blok verschijnt een klein bladwijzerlint; druk nog eens om de markering weg te halen. **F2** gaat naar de volgende markering en **Shift+F2** naar de vorige, rond van de laatste naar de eerste; de cursor gaat naar dat blok en de pagina scrolt erheen. De opdrachten staan in **Bewerken → Markeringen**, samen met **Markeringen in dit document wissen**. In de broncodemodus staan de markeringen bij de regelnummers, en in de leesmodus springen F2 en Shift+F2 ook.

- Markeringen worden niet in het bestand geschreven: de Markdown verandert helemaal niet. Ze worden in de gegevens van de app op deze computer bewaard bij het pad van het bestand, zodat ze er nog zijn als je het document opnieuw opent. Hernoemen of verplaatsen in de zijbalk, of **Opslaan als**, neemt ze mee.
- Tijdens het bewerken blijft een markering bij haar blok (als er erboven alinea's bijkomen of verdwijnen, of als de tekst van het blok zelf verandert). Is het bestand elders gewijzigd, dan worden de markeringen bij het openen teruggevonden aan de hand van hun tekst, en een markering waarvan de tekst er niet meer is, vervalt.
- Ook een nieuw document dat nog nooit is opgeslagen, kan markeringen hebben; die blijven als je het opslaat, maar als je vóór het opslaan naar een ander tabblad gaat en terug, raak je ze kwijt.

Via het menu **Alinea** voeg je ook diagrammen in (Stroomdiagram, Sequentiediagram, Mermaid, PlantUML-diagram, Vega-grafiek), voetnoten, een horizontale lijn, YAML Front Matter en meer.

**Inklapbare blokken (`<details>`)**: geschreven zoals GitHub ze schrijft - `<details>`, een regel `<summary>Titel</summary>`, een lege regel, de Markdown erin, een lege regel, `</details>` - wordt zo'n blok getoond als een blok dat opent en sluit; de lijsten, citaten, code, tabellen en afbeeldingen erin worden getoond en bewerkt zoals overal.

- **Openen en sluiten**: klik op de titel of op het driehoekje links ervan. Dat verandert hoe het wordt getoond, niet het bestand; een blok dat als `<details open>` is geschreven, wordt open getoond.
- **De naam wijzigen**: dubbelklik op de titel. Enter in de titel maakt geen regeleinde: het opent het blok en zet de cursor erin.
- **Er een maken**: **Alinea > Inklapbaar blok** zet de alinea waarin de cursor staat (of de geselecteerde alinea's) in een nieuw blok, met de cursor in de lege titel zodat je het een naam kunt geven; of typ `<details>` op een lege regel en druk op Enter. **Alinea > Inklapbaar blok** nog eens binnen een blok, of Backspace aan het begin van de titel, haalt het uit elkaar en laat de inhoud staan waar die was.
- **De rest**: de pijltoetsen stoppen bij een gesloten blok alleen op de titel; een zoekopdracht, het overzicht of een ongedaanmaking die in een gesloten blok uitkomt, opent het; het overzicht toont ook de koppen in blokken. Een gekopieerd blok, of een blok gekopieerd van een webpagina (van GitHub), is na het plakken weer een blok. Bij export naar HTML blijft elk blok zoals het in het bestand staat; naar PDF, als afbeelding en afgedrukt zijn ze allemaal open; naar Word (Pro) is de titel een vetgedrukte alinea met de inhoud van het blok erna.
- Het wordt opgeslagen zoals het geschreven is: geopend en opnieuw opgeslagen blijft het bestand ongewijzigd. Alleen die vorm wordt herkend; een `<details>` met andere attributen (bijvoorbeeld een `class`) of zonder eigen regel `</details>` wordt zoals voorheen als HTML-blok getoond. Wil je ze allemaal zoals voorheen, zet dan **Instellingen > Editor > Inklapbare `<details>`-blokken** uit.

PlantUML-diagrammen worden niet getekend tenzij je **Instellingen → Editor → PlantUML-diagrammen tekenen** aanzet; dan wordt de bron van het diagram naar plantuml.com gestuurd om te worden getekend. Vul het adres van een eigen server in bij **PlantUML-server** eronder, en de bron van de diagrammen blijft bij jou.

Mermaid-diagrammen worden getekend door Pele: veel sneller (ongeveer een milliseconde per diagram), meer soorten diagrammen (bijvoorbeeld agentflow en usecase), en gekleurd volgens het thema. Kies **Mermaid** bij **Instellingen → Editor → Mermaid-diagrammen tekenen met** om ze door Mermaid te laten tekenen, met de opmaak die Mermaid zelf maakt. De exports en de kopieerknop gebruiken wat je hebt gekozen.

---

## 4. Afbeeldingen

### 4.1 Manieren om een afbeelding in te voegen

| Methode | Hoe |
|---|---|
| Een schermafbeelding plakken | Een afbeelding op het klembord (van een schermafbeeldingsprogramma, "Afbeelding kopiëren" in een browser enzovoort): druk op Ctrl+V |
| Een afbeeldingsbestand plakken | Kopieer het afbeeldingsbestand in Verkenner en druk dan op Ctrl+V |
| Erin slepen | Sleep afbeeldingsbestanden naar het venster; sleep je er meerdere tegelijk, dan krijgt elk op volgorde een eigen alinea, en één keer ongedaan maken haalt ze allemaal weer weg |
| Menu | Opmaak → Afbeelding (Ctrl+Shift+I); typ in het venster "Afbeelding bewerken" een pad of klik op "Bladeren..." (je kunt meerdere bestanden kiezen) |
| Met de hand | Typ `![说明文字](路径)` |

Ondersteunde afbeeldingsformaten: `.png .jpg .jpeg .gif .svg .webp .jfif`.

### 4.2 Wat er met een afbeelding gebeurt als je hem invoegt

Open **Instellingen → Afbeelding → Actie bij invoegen van afbeelding**. Afbeeldingen zijn er in drie soorten, en voor elke soort kies je een eigen actie:

- **Klembordafbeelding**: schermafbeeldingen en dergelijke; geen gekopieerde afbeeldingsbestanden en geen webafbeeldingen
- **Lokale afbeelding**: afbeeldingsbestanden op je computer (geplakt, erin gesleept of in een venster gekozen)
- **Webafbeelding**: afbeeldingsadressen die beginnen met `http(s)://`

| Actie | Klembordafbeelding | Lokale afbeelding | Webafbeelding |
|---|---|---|---|
| **Geen actie** (standaard) | Opgeslagen als PNG in de "Standaardafbeeldingsmap"; het document krijgt een absoluut pad (`file:///...`) | Het document verwijst naar het oorspronkelijke bestand | Het document verwijst naar het webadres |
| **Kopiëren naar pad** | Opgeslagen als PNG in de map die je kiest | Er gaat een kopie naar de map die je kiest | Gedownload naar de map die je kiest |
| **Afbeelding uploaden** | Geüpload naar je afbeeldingshost; het document krijgt het webadres | Geüpload; het document krijgt het webadres | Gedownload en dan geüpload; het document krijgt het webadres |

Kies je "Kopiëren naar pad", dan verschijnt eronder een vak voor de map; de standaard is `./images`. Een relatief pad is relatief ten opzichte van **de map waarin het document staat**. Je kunt deze variabelen gebruiken:

| Variabele | Betekenis | Voorbeeld (document `D:\笔记\周报.md`, datum 2026-10-07) |
|---|---|---|
| `${filename}` | Bestandsnaam van het document zonder extensie | `周报` |
| `${filedir}` | Map waarin het document staat | `D:\笔记` |
| `${year}` `${month}` `${day}` | Jaar, maand en dag van vandaag | `2026` `10` `07` |

**Voorbeelden:**

| Mapinstelling | Afbeeldingen gaan naar | In het document geschreven als |
|---|---|---|
| `./images` | `D:\笔记\images\` | `![](./images/截图.png)` |
| `./${filename}.assets` | `D:\笔记\周报.assets\` | `![](./周报.assets/截图.png)` |
| `./images/${year}-${month}` | `D:\笔记\images\2026-10\` | `![](./images/2026-10/截图.png)` |
| `D:\图库\${year}` | `D:\图库\2026\` | Absoluut pad |

`./${filename}.assets` volgt de conventie van Typora: één afbeeldingenmap per document. Verplaats je het document, verplaats de map dan mee.

**Andere instellingen die hiermee te maken hebben** (op dezelfde pagina):

- **Standaardafbeeldingsmap**: wordt als basis voor relatieve paden gebruikt zolang het document nog niet is opgeslagen; ook klembordafbeeldingen komen hier terecht als hun actie "Geen actie" is. De standaard is `Afbeeldingen\Typedown`.
- **Voorkeur geven aan relatief pad**: is de actie voor lokale afbeeldingen "Geen actie", dan worden absolute paden herschreven relatief ten opzichte van het document. Handig als afbeeldingen en documenten in dezelfde map staan die je als geheel verplaatst of in Git bijhoudt.
- **"./" toevoegen vóór een relatief pad**: zet `./` voor de relatieve paden van de vorige instelling.

> Spaties in een pad worden geschreven als `%20`; niet-ASCII-tekens zoals Chinese tekens blijven zoals ze zijn, bijvoorbeeld `![](./images/我的%20截图.png)`.

### 4.3 Aanbevolen instellingen

**Notities lokaal of in een gesynchroniseerde map (OneDrive, Nutstore enzovoort)**: afbeeldingen reizen mee met het document.

- Klembordafbeelding: Kopiëren naar pad, `./${filename}.assets`
- Lokale afbeelding: Kopiëren naar pad, `./${filename}.assets`
- Webafbeelding: Geen actie

**Bloggen of online publiceren**: zet elke afbeelding op een afbeeldingshost (zie hoofdstuk 5).

- Kies "Afbeelding uploaden" voor alle drie de soorten
- Of schrijf zoals bij de instellingen hierboven en gebruik vóór het publiceren **Bestand → Lokale afbeeldingen uploaden** om alles in één keer te uploaden

### 4.4 Het rechtermuisknopmenu van een afbeelding

Klik met de rechtermuisknop op een afbeelding → **Afbeelding**:

| Menu-item | Wat het doet |
|---|---|
| Afbeelding opslaan als... | Slaat een kopie op; het document blijft zoals het is |
| Kopiëren en verwijzing bijwerken... | Kopieert de afbeelding naar een plek die je kiest, **en het document verwijst voortaan naar de nieuwe locatie** |
| Verplaatsen en verwijzing bijwerken... | Hetzelfde als hierboven, en verwijdert het oorspronkelijke bestand (alleen lokale afbeeldingen) |
| Afbeelding uploaden | Kies een uploadconfiguratie; uploadt deze afbeelding en vervangt het adres door het webadres |
| Afbeeldingslocatie openen | Opent de map van de afbeelding in Verkenner (alleen lokale afbeeldingen) |
| Afbeeldingsbestand verwijderen... | Verwijdert het afbeeldingsbestand en haalt de afbeelding uit het document (alleen lokale afbeeldingen) |

In de leesmodus zijn alleen **Afbeelding opslaan als** en **Afbeeldingslocatie openen** beschikbaar; de items die het document of bestanden wijzigen niet.

Klik je op een afbeelding, dan verschijnt een zwevende werkbalk: Bewerken, Inline / Links uitlijnen / Centreren / Rechts uitlijnen, In-/uitzoomen (25%–200%) en Verwijderen. Uitlijnen en zoomen schrijven de afbeelding als `<img>`-tag. Met een geselecteerde afbeelding kun je ook het kleine vierkantje rechtsonder slepen om het formaat vrij aan te passen (de verhoudingen blijven gelijk; het wordt als dezelfde zoom geschreven).

---

## 5. Afbeeldingen uploaden

### 5.1 Instellen in drie stappen

1. **Instellingen → Afbeelding → Uploadconfiguraties voor afbeeldingen → Toevoegen**: geef de configuratie een naam en kies een uploadmethode
2. Vul de parameters in op de configuratiepagina, klik dan op **Upload testen → Bestand kiezen** en kies een afbeelding om het te proberen. Lukt het, dan wordt het geüploade adres getoond. (Staat de schakelaar "Inschakelen" bovenaan de configuratiepagina uit, dan verschijnt de configuratie niet in de uploadmenu's)
3. Kies terug op **Instellingen → Afbeelding** deze configuratie onder **Uploaden met**

Vanaf dan:

- Afbeeldingen waarvan de invoegactie "Afbeelding uploaden" is, worden geüpload als je ze invoegt
- **Bestand → Lokale afbeeldingen uploaden** uploadt alle lokale afbeeldingen in het huidige document in één keer
- Rechtermuisknop op een afbeelding → Afbeelding → Afbeelding uploaden uploadt alleen die ene

Er zijn nu drie uploadmethoden: **S3 / R2 / OSS / COS** (S3-compatibele objectopslag), **WebDAV** (een NAS, Nextcloud enzovoort) en **PowerShell** (je eigen script, dat met elke afbeeldingshost kan praten). S3 en WebDAV kunnen een account gebruiken dat is opgeslagen in **Instellingen → Cloudopslag**: hetzelfde account dient dan voor het uploaden van afbeeldingen en voor Naar telefoon sturen, en het wachtwoord of de sleutels ervan worden versleuteld op deze pc bewaard en zijn alleen met je Windows-account te lezen.

### 5.2 S3 / R2 / OSS / COS

Voor objectopslag met een S3-API: Cloudflare R2, Amazon S3, Alibaba Cloud OSS, Tencent Cloud COS, MinIO enzovoort.

**Cloudopslag** bovenaan de configuratiepagina kiest het account dat deze upload gebruikt:

- Een S3-verbinding die is opgeslagen in **Instellingen → Cloudopslag**: het eindpunt, de regio, de toegangssleutels en de padstijlinstelling komen van de verbinding; de pagina vraagt alleen om **Bucket**, **Map in bucket** en **Openbare URL**
- "De eigen instellingen van deze upload (hieronder)": vul zoals voorheen alle velden hieronder in
- **Cloudopslag toevoegen…** opent **Instellingen → Cloudopslag**; heb je er een toegevoegd, klik dan bovenaan die pagina op **Terug naar afbeeldingen uploaden**, en de verbinding die je hebt toegevoegd, is gekozen

De eerste keer dat een versie met Cloudopslag start, wordt elke S3-uploadconfiguratie die volledig is ingevuld een opgeslagen verbinding (met de naam van de configuratie, en de geheime sleutel op deze pc bewaard, versleuteld voor je Windows-account) en gebruikt ze die voortaan; haar eigen velden blijven bewaard, zodat uploaden ook werkt als je teruggaat naar een oudere versie. Is hetzelfde account al opgeslagen, dan wordt dat gebruikt in plaats van een tweede. Een configuratie waarvan het eindpunt een gewoon `http://`-adres op internet is (niet https, niet het lokale netwerk), wordt niet omgezet en houdt haar eigen velden.

| Veld | Beschrijving |
|---|---|
| Eindpunt | Adres van de dienst; `https://` wordt toegevoegd als je het weglaat |
| Regio | Regio; leeg betekent `us-east-1`; vul voor R2 `auto` in |
| Bucket | Naam van de bucket |
| Toegangssleutel-ID / Geheime toegangssleutel | Toegangssleutels. Het geheim wordt versleuteld met je Windows-account opgeslagen, nooit als platte tekst |
| Adressen in padstijl | Zet dit aan voor MinIO en sommige providers |
| Map in bucket | Bijvoorbeeld `images/${year}/${month}`; dezelfde variabelen als in 4.2; leeg zet de bestanden in de hoofdmap van de bucket |
| Openbare URL | Het domein waarop anderen de afbeeldingen zien, bijvoorbeeld `https://img.example.com`; leeg gebruikt het adres van het eindpunt |

Geüploade bestanden krijgen als naam `原文件名-8位哈希.扩展名` (de oorspronkelijke naam, een hash van 8 tekens, de extensie), bijvoorbeeld `截图-3fa2c91b.png`; een geplakte schermafbeelding heet `image-哈希.png` (`image-` plus de hash). Dezelfde afbeelding krijgt altijd dezelfde naam, zodat ze nooit als meerdere kopieën wordt geüpload.

**Voorbeeld: Cloudflare R2**

| Veld | Waarde |
|---|---|
| Eindpunt | `https://<账户ID>.r2.cloudflarestorage.com` |
| Regio | `auto` |
| Bucket | `blog-images` |
| Toegangssleutel-ID / geheim | Maak ze aan in R2 → Manage R2 API Tokens, met de machtiging "Object Read & Write" |
| Map in bucket | `images/${year}/${month}` |
| Openbare URL | Het eigen domein dat aan de bucket is gekoppeld, of `https://pub-xxxx.r2.dev` nadat je openbare toegang hebt ingeschakeld |

Nadat je `截图.png` hebt ingevoegd, staat in het document:
`![截图](https://img.example.com/images/2026/10/截图-3fa2c91b.png)`

**Voorbeeld: Tencent Cloud COS**

| Veld | Waarde |
|---|---|
| Eindpunt | `https://cos.ap-guangzhou.myqcloud.com` (gebruik de regio van de bucket) |
| Regio | `ap-guangzhou` |
| Bucket | De volledige naam van de bucket, bijvoorbeeld `blog-1250000000` |
| Openbare URL | Het gekoppelde CDN-domein, of `https://blog-1250000000.cos.ap-guangzhou.myqcloud.com` |

**Voorbeeld: MinIO (zelf gehost)**

| Veld | Waarde |
|---|---|
| Eindpunt | `http://192.168.1.10:9000` |
| Regio | Leeg laten |
| Adressen in padstijl | Aan |
| Openbare URL | Leeg laten, of het domein van je reverse proxy |

> De bucket moet openbare leestoegang toestaan, anders zien anderen de afbeeldingen in je document niet. Volg voor de precieze vorm van het eindpunt en de regio de documentatie over S3-compatibiliteit van je provider.

### 5.3 WebDAV

Zet afbeeldingen op een WebDAV-verbinding die is opgeslagen in **Instellingen → Cloudopslag** (een Synology- of andere NAS, Nextcloud, Jianguoyun enzovoort).

| Veld | Beschrijving |
|---|---|
| Cloudopslag | Een opgeslagen WebDAV-verbinding; is er nog geen, klik dan op **Cloudopslag toevoegen…**, voeg er een toe en klik daarna op **Terug naar afbeeldingen uploaden** |
| Map voor afbeeldingen | De map onder het adres van de verbinding, bijvoorbeeld `images/${year}/${month}`; dezelfde variabelen als in 4.2; ontbrekende mappen worden aangemaakt |
| Openbare URL | **Verplicht.** Een adres waarop deze bestanden zonder inloggen te lezen zijn, bijvoorbeeld `https://img.example.com/` |

**Waarom de openbare URL verplicht is**: WebDAV vraagt een gebruikersnaam en wachtwoord om een bestand te lezen, maar de editor, je andere apparaten en je lezers openen afbeeldingen zonder je WebDAV-wachtwoord, dus een afbeelding met een link naar het WebDAV-adres zou niet worden getoond (en Typedown schrijft het wachtwoord nooit in het document). Vul een adres in dat dezelfde bestanden zonder inloggen aanbiedt, zoals een Web Station-site op de NAS die naar dezelfde map wijst, of een reverse proxy die anoniem lezen toestaat (elk bestand moet openen op adres + map + bestandsnaam; een deellink met een token, zoals Nextcloud die maakt, werkt niet). De link in het document is **openbare URL + map voor afbeeldingen + bestandsnaam**; de openbare URL staat voor het adres van de verbinding zelf (niet voor de map voor afbeeldingen).

**Voorbeeld**: verbindingsadres `https://nas.example.com:5006/photo/`, map voor afbeeldingen `blog/${year}`, openbare URL `https://img.example.com/` (een website waarvan de hoofdmap de gedeelde map photo van de NAS is). Nadat je `截图.png` hebt ingevoegd, staat het bestand op `https://nas.example.com:5006/photo/blog/2026/截图-3fa2c91b.png` en bevat het document `![截图](https://img.example.com/blog/2026/截图-3fa2c91b.png)`.

Bestanden krijgen hun naam zoals bij S3 (de oorspronkelijke naam, een hash van 8 tekens, de extensie). Antwoordt de server met 503 of 429 (te veel verzoeken, zoals de limiet van Jianguoyun voor gratis accounts), dan zegt de melding dat, en hoe lang je moet wachten, en tot dan gaat er geen verzoek naartoe.

### 5.4 PowerShell-script

Het script definieert een functie `Upload-Image`. Typedown roept die aan voor elke afbeelding die het uploadt en geeft het volledige pad van de afbeelding mee; **de laatste regel die de functie uitvoert**, is het adres van de afbeelding.

```powershell
# Upload file and return URL
function Upload-Image($FilePath)
{
    return $FilePath
}
```

Goed om te weten:

- Het draait in Windows PowerShell 5.1 (`powershell.exe`), dat bij Windows zit, niet in PowerShell 7
- Elke afbeelding krijgt maximaal 60 seconden; een time-out telt als mislukt
- Alleen de laatste niet-lege regel van de uitvoer wordt als adres genomen; alles wat daarvoor wordt afgedrukt, wordt genegeerd
- Wil je een fout melden, laat het script dan een uitzondering opwerpen (`throw "..."`); de melding verschijnt in het foutvenster
- Gebruik **Importeren vanuit bestand / Opslaan in bestand** om het script te beheren

**Voorbeeld 1: PicGo-opdrachtregel**

Installeer eerst [Node.js](https://nodejs.org/), voer dan `npm install picgo -g` uit om de opdrachtregelversie van PicGo (PicGo-Core) te installeren, en stel je afbeeldingshost in met `picgo set uploader`. De **desktop-app** van PicGo bevat de opdracht `picgo` niet, dus dit voorbeeld werkt daar niet zomaar mee.

```powershell
function Upload-Image($FilePath)
{
    $out = picgo upload "$FilePath" 2>&1 | Out-String
    $url = ($out -split "`r?`n" | Where-Object { $_ -match '^https?://' } | Select-Object -Last 1)
    if (-not $url) { throw "PicGo 没有返回网址：$out" }
    $url.Trim()
}
```

**Voorbeeld 2: de HTTP-API van een zelf gehoste afbeeldingshost** (hier een API die JSON `{"url": "..."}` teruggeeft)

`curl.exe` zit bij Windows 10 (1803 en later) en Windows 11; je hoeft niets te installeren. Let op: je moet `curl.exe` schrijven: in PowerShell is gewoon `curl` een andere opdracht. Vervang `YOUR_TOKEN` door het token dat je van je afbeeldingshost hebt gekregen.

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

**Voorbeeld 3: kopiëren naar een websitemap of een gesynchroniseerde map**

Gebruikt alleen ingebouwde PowerShell-opdrachten; je hoeft niets te installeren.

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

**Voorbeeld 4: rclone (werkt met tientallen clouddrives en opslagdiensten)**

Download rclone eerst van [rclone.org](https://rclone.org/downloads/), zet het in je PATH en stel met `rclone config` een remote in met de naam `myremote`.

```powershell
function Upload-Image($FilePath)
{
    $name = [IO.Path]::GetFileName($FilePath)
    rclone copyto "$FilePath" "myremote:images/$name" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "rclone 上传失败" }
    "https://img.example.com/images/$name"
}
```

### 5.5 Bestand → Lokale afbeeldingen uploaden

Uploadt elke **lokale afbeelding** in het huidige document en vervangt het adres ervan in het document door het webadres:

- Omvat `![](...)`, afbeeldingen in referentiestijl en `<img src="...">`; webadressen, `data:`-afbeeldingen en alles in codeblokken blijven ongemoeid
- Een bestand dat meerdere keren in het document voorkomt, wordt maar één keer geüpload
- Het vervangen gebeurt in één stap, dus **één keer ongedaan maken (Ctrl+Z) zet alle lokale paden terug**
- Afbeeldingen waarvan het uploaden mislukt, blijven zoals ze waren, en de redenen worden aan het eind opgesomd

**Uploadgeschiedenis**: een afbeelding die al met dezelfde configuratie is geüpload, wordt niet opnieuw geüpload; het eerdere adres wordt gebruikt. Verwijder je bestanden op je afbeeldingshost, ga dan naar **Instellingen → Afbeelding → Uploadgeschiedenis** en klik op "Wissen", zodat ze de volgende keer opnieuw worden geüpload.

Kies je **Delen met HedgeDoc** voor een document met lokale afbeeldingen, dan vraagt Typedown eerst of ze geüpload moeten worden: lezers van de notitie kunnen geen bestanden op je computer zien.

---

## 6. Thema's

Wissel van thema onder **Beeld → Thema**: Licht, Donker, Zwart (OLED), plus een aantal ingebouwde kleurenschema's (Sepia, Solarized Light, Solarized Dark, Nord, Dracula, Gruvbox Dark).

**Eigen thema's**:

- **Beeld → Thema → Aangepast thema…** opent de thema-ontwerper; pas de kleuren aan en exporteer de CSS
- Zet het CSS-bestand in de themamap (bij de installatie- en draagbare versie is dat `文档\Typedown\themes\`, oftewel `Documenten\Typedown\themes\`; de Store-versie bewaart hem in haar app-gegevens onder `LocalState\themes\`; **Instellingen → Uiterlijk → Themamap openen** opent hem direct), klik dan op **Beeld → Thema → Thema's opnieuw laden**, en het nieuwe thema verschijnt in het menu
- De accentkleur die in een thema is ingesteld, wordt ook gebruikt voor de selectiemarkeringen in het overzicht en de bestandsboom, en voor de schakelaars, knoppen en selectievakjes in de instellingen en dialoogvensters; een thema zonder accentkleur gebruikt de accentkleur van Windows

---

## 7. Exporteren, afdrukken en delen

- **Bestand → Exporteren**: HTML, PDF (met bladwijzers), platte tekst. Exportformaten en -opties stel je in onder **Instellingen → Exporteren**. Als een export klaar is, meldt het venster waar die is opgeslagen, met **Openen** en **Bestandslocatie openen**; met **Instellingen → Exporteren → Na exporteren** kun je in plaats daarvan het bestand of de map ervan laten openen
- **Bestand → Afdrukken**: Alt+Shift+P
- **Bestand → Delen met HedgeDoc…**: publiceert het document op een HedgeDoc-server en geeft je een link

### 7.1 Naar telefoon sturen

Lees het document dat je bewerkt op je telefoon: kies op de pc **Bestand → Exporteren → Naar telefoon sturen** (of het telefoonpictogram in de statusbalk), en de app Typeleaf Markdown op de telefoon ontvangt het. Formules en diagrammen worden op de pc opgemaakt voordat ze vertrekken, zodat de telefoon ze offline toont.

- **Meerdere tegelijk**: sleep documenten vanuit Verkenner of de zijbalk naar het bewerkingsgebied en zet ze neer op de strook **Naar telefoon sturen** onderaan, of selecteer er meerdere in de zijbalk en kies met de rechtermuisknop **n documenten naar telefoon sturen…**. Een kaart vraagt het eerst; daarna worden ze op de achtergrond een voor een verstuurd.
- **Een telefoon toevoegen**: **Bestand → Exporteren → Lezen op telefoon…** toont een QR-code; scan die met de telefoonapp. Kan de telefoon hem niet scannen, kies dan **Kun je niet scannen? Gebruik een koppelcode** en typ de 8 letters op de telefoon. De QR-code verdwijnt na ongeveer een minuut en werkt één keer, 10 minuten lang.
- **Versleuteling**: documenten worden op de pc versleuteld en gaan via de Typeleaf-relay, die altijd alleen versleutelde gegevens bewaart en ze verwijdert zodra elke telefoon ze heeft, uiterlijk na 15 dagen.
- **Voor de eerste keer versturen**: de relay wordt beheerd door Typeleaf (een versie van deze app die in de Microsoft Store is uitgebracht) en is gratis binnen zijn limieten, maar beschikbaarheid en betrouwbaarheid worden niet gegarandeerd; je kunt ook via je eigen WebDAV- of S3-opslag versturen (zonder de limieten van de relay): klik in **Lezen op telefoon…** bij ‘Waar documenten heen gaan’ op **Wijzigen…**. De eerste keer meldt de app dat en maakt hij pas verbinding als je **Inschakelen** kiest.
- **Meerdere versies op één pc** (Typedown en Typeleaf, of die van het installatieprogramma en die van de Store): elke versie heeft haar eigen inbox en koppelingen, los van de andere; dezelfde telefoon kan elke versie toevoegen en toont ze als verschillende pc's.
- **Uitzetten**: zet je **Instellingen → Exporteren → Naar telefoon sturen** uit, dan verdwijnt elke ingang (de menu's, het tabblad- en bestandsmenu, het pictogram in de statusbalk); er wordt dan niets naar de relay gestuurd.
- **Een telefoon verwijderen**: kies **Verwijderen** ernaast in **Lezen op telefoon…**. De sleutel verandert dan: een verwijderde telefoon kan niets lezen wat daarna wordt verstuurd.

De telefoonapp installeren, hoe versturen en ontvangen werkt, limieten en problemen oplossen: [Handleiding Naar telefoon sturen](user-guide.phone.nl.md).

---

## 8. Externe mappen (WebDAV / S3)

Blader door, open en sla de Markdown-bestanden op een NAS, Jianguoyun, Nextcloud of S3-compatibele opslag (R2, OSS, COS, MinIO en andere) op, rechtstreeks in de zijbalk.

### 8.1 Een externe map toevoegen

1. Klik op de pijl naast de mapnaam bovenaan de zijbalk en kies **Externe map toevoegen…**.
2. Nog geen verbinding opgeslagen? Dan heeft het dialoogvenster alleen **Nieuwe verbinding…**: vul het adres van de server, de gebruikersnaam en het wachtwoord in, kies **Verbinding testen** en daarna **Opslaan**; je komt terug in het dialoogvenster met die verbinding gekozen.
3. Kies de verbinding (en bij S3 de bucket) en klik op een map om erin te gaan; **Toevoegen** gebruikt de map die boven de lijst staat. Controleer de naam die de zijbalk zal tonen en kies **Toevoegen**. Bij het toevoegen wordt gecontroleerd of de server kan voorkomen dat twee apparaten elkaars wijzigingen overschrijven.
4. De map wordt geopend in de zijbalk.

Zit er iets in de weg, dan heeft de melding de knop die het oplost: **Verbinding bewerken…** (een verkeerd wachtwoord, een verkeerd adres) of **Opnieuw proberen** (de server gaf geen antwoord). Een map die je wel kunt lezen maar niet beschrijven, kun je toch toevoegen: de knop wordt dan **Alleen-lezen toevoegen**. In **Instellingen → Cloudopslag** heeft elke verbinding ook **Map aan de zijbalk toevoegen…**.

Vanaf dan staat de map in dat menu bij de recente mappen: één klik zet de zijbalk erop; klik er met de rechtermuisknop op voor **Uit lijst verwijderen** (de bestanden op de server blijven onaangeroerd). **Instellingen → Cloudopslag** toont de externe mappen ook onder elke verbinding.

### 8.2 Bladeren

- Een map wordt opgehaald wanneer je hem opent, één niveau tegelijk; ‘Laden…’ verschijnt alleen als dat langer dan een seconde duurt, en de map sluiten stopt het.
- Niets wordt op een timer vernieuwd: de vernieuwknop bovenaan de zijbalk, of F5, haalt de geopende niveaus opnieuw op; komt het venster weer op de voorgrond, dan worden niveaus die langer dan 2 minuten niet zijn opgehaald opnieuw opgehaald.
- Een niveau met meer dan 1.000 items toont eerst 1.000; **Nog … weergeven** aan het eind toont de rest.
- Is de server niet bereikbaar, dan blijft de laatste lijst staan, met wanneer die is gemaakt; klik op die regel om het opnieuw te proberen. Na een herstart zonder netwerk zie je nog steeds de laatste lijst en kun je de bestanden openen die je hebt gedownload.

### 8.3 Openen en opslaan

- Klik of dubbelklik om te openen, net als bij lokale bestanden. Het bestand wordt gedownload naar een werkkopie op deze pc; afbeeldingen waar het document met een relatief pad naar verwijst, komen mee.
- Opslaan gaat altijd eerst naar deze pc en wordt op de achtergrond geüpload: **Ctrl+S** uploadt meteen; met automatisch opslaan aan volgt de upload 3 seconden nadat je stopt met typen, en hoogstens elke 30 seconden voor hetzelfde document. Je blijft bewerken terwijl er geüpload wordt; niets wacht op het netwerk.
- Een kleine wolkbadge vóór de naam van een tabblad markeert een extern document (de mapknop van de zijbalk heeft hem ook); ↑ markeert een upload die wacht of bezig is, ! iets waar jij naar moet kijken. De statusbalk meldt ‘Opgeslagen in X · tijd’, ‘Opgeslagen op deze pc, wacht op upload (reden)’ enzovoort; klik erop om het opnieuw te proberen.
- Is de server niet bereikbaar, dan blijft de tekst op deze pc en wordt hij later vanzelf geüpload; afsluiten wacht hoogstens 5 seconden extra, en wat overblijft gaat bij de volgende start omhoog.
- Heeft iemand anders (of een ander apparaat) het bestand op de server gewijzigd, dan krijg je de vraag: **Mijn versie behouden** of **Opnieuw laden**; de versie die je niet hebt behouden gaat naar de map Kept, en na Opnieuw laden haalt Ctrl+Z je wijzigingen terug. Heb je niets gewijzigd, dan wordt een nieuwere versie op de server vanzelf geladen; staat **Automatisch opnieuw laden bij externe wijziging** uit in Instellingen, dan zegt een melding dat die er is, met de knop **Opnieuw laden**.
- **Bestand → Opslaan als extern…** slaat het huidige document op in een externe map (is er nog geen, dan biedt het eerst **Externe map toevoegen…** aan).

### 8.4 Bestanden en zoeken

- Klik met de rechtermuisknop op een externe map voor Nieuw bestand, Nieuwe map, Naam wijzigen en Verwijderen (verwijderd op de server, niet naar de Prullenbak; de kopie op deze pc wordt eerst in Kept bewaard). Een bestand heeft ook **Een kopie downloaden…** en **Extern adres kopiëren** (zonder wachtwoord erin).
- Een extern bestand naar een andere map op dezelfde locatie slepen verplaatst het; bestanden vanuit Verkenner naar een externe map slepen uploadt kopieën, met een vraag bij een naam die er al is (Vervangen, Beide behouden of Overslaan).
- Het zoeken in de zijbalk werkt ook in externe mappen: bestandsnamen worden gezocht in de mappen die nog niet zijn geopend (hoogstens 200 mappen, en je kunt het stoppen); inhoud wordt alleen doorzocht in de bestanden die al zijn gedownload, totdat je **De inhoud van de hele externe map doorzoeken…** kiest, dat de rest downloadt om die te doorzoeken en je eerst ongeveer zegt hoeveel dat is als het er veel zijn.
- **Snel openen** (Ctrl+P) in een externe map biedt de bestanden uit de mappen die al zijn geopend, zonder de server opnieuw te vragen.

---

## 9. Veelgestelde vragen

**Afbeeldingen worden niet getoond**

- Lokale afbeeldingen: controleer of het pad klopt ten opzichte van de map van het document; zolang het document niet is opgeslagen, zijn relatieve paden gebaseerd op de "Standaardafbeeldingsmap"
- Webafbeeldingen: controleer of het adres in een browser opent

**Afbeeldingen uploaden mislukt**

- Probeer eerst **Upload testen** op de configuratiepagina en lees de foutmelding
- Controleer of de schakelaar "Inschakelen" van de configuratie aan staat en of ze is gekozen onder **Instellingen → Afbeelding → Uploaden met**
- S3: controleer het eindpunt, de regio, de rechten van de sleutels en de openbare leesinstelling van de bucket; gebruik bij een opgeslagen verbinding **Bewerken → Verbinding testen** in **Instellingen → Cloudopslag**
- WebDAV: zegt de melding dat de map niet is gevonden, controleer dan of het adres van de verbinding eindigt op de naam van de gedeelde map en `/` (bijvoorbeeld `https://nas:5006/share/`); weigert de server voorlopig verzoeken, probeer het dan opnieuw na de tijd die hij opgeeft
- Zegt de melding dat de cloudopslag die deze upload gebruikt niet meer is opgeslagen: de verbinding is verwijderd in **Instellingen → Cloudopslag**; kies een andere in de uploadconfiguratie
- PowerShell: controleer of de laatste uitvoer van het script het adres is; je kunt eerst `Upload-Image 'C:\某张图片.png'` met de hand uitvoeren in een PowerShell-venster en de uitvoer bekijken

**Lange documenten openen langzaam of zien er verkeerd uit**

- Een lang document wordt geleidelijk weergegeven: het opent op de plek waar je was gebleven, en de rest wordt op de achtergrond weergegeven. Ziet iets er bij het openen verkeerd uit, zet dan **Instellingen → Editor → Lange documenten geleidelijk weergeven** uit om alles in één keer weer te geven
- **Indeling van lange documenten voorspellen (experimenteel)** (zelfde pagina): de schuifbalk en sprongen vanuit het overzicht zijn nauwkeuriger in lange documenten

**Een probleem melden**

Gebruik de feedbackitems in het menu **Help** (ook onder de knop **Feedback verzenden** in **Instellingen → Over**). Vermeld het versienummer en de stappen om het probleem te reproduceren: de versie staat op de pagina **Instellingen → Over**; klik op die pagina op **Logboekmap openen** en voeg het bestand `debug.log` daaruit bij. Het logboek blijft op je computer en wordt nooit automatisch geüpload.

# Typedown Benutzerhandbuch

Typedown ist ein WYSIWYG-Markdown-Editor für Windows: Beim Schreiben sehen Sie die fertig formatierte Seite, gespeichert wird aber eine schlichte `.md`-Textdatei, die jeder Editor öffnen kann.

Dieses Handbuch beschreibt Version 1.4. Menü- und Einstellungsnamen werden so angegeben, wie sie in der deutschen Oberfläche erscheinen; die Sprache der Oberfläche ändern Sie unter **Einstellungen → Allgemein**.

- [1. Schnellstart](#1-schnellstart)
- [2. Vier Modi](#2-vier-modi)
- [3. Formatierung und Tastenkombinationen](#3-formatierung-und-tastenkombinationen)
- [4. Bilder](#4-bilder)
- [5. Bilder hochladen](#5-bilder-hochladen)
- [6. Designs](#6-designs)
- [7. Exportieren, drucken und teilen](#7-exportieren-drucken-und-teilen)
- [8. Remoteordner (WebDAV / S3)](#8-remoteordner-webdav--s3)
- [9. Häufige Fragen](#9-häufige-fragen)

---

## 1. Schnellstart

**Datei öffnen**: Datei → Öffnen (Ctrl+O), oder ziehen Sie eine `.md`-Datei ins Fenster. Jedes Dokument bekommt einen eigenen Tab; mit Ctrl+Tab / Ctrl+Shift+Tab wechseln Sie zwischen Tabs, mit Ctrl+W schließen Sie einen. Auch das Mausrad über der Tableiste wechselt die Tabs: Nach dem letzten Tab geht es wieder beim ersten los; ist **Einstellungen → Allgemein → Mausrad wechselt zyklisch zwischen Tabs** ausgeschaltet, bleibt es am jeweiligen Ende stehen.

**Ordner öffnen**: Datei → Ordner öffnen. Die Seitenleiste links (Ctrl+Shift+L blendet sie ein und aus; **Einstellungen → Aussehen → Seitenleiste rechts** verlegt sie nach rechts) hat zwei Seiten:

- **Dateien**: die Dokumente im Ordner. Ein einfacher Klick zeigt eine Datei in der Vorschau (der Tab wird ersetzt, sobald Sie eine andere Datei öffnen); ein Doppelklick öffnet sie richtig. Die Lupe oben in der Seitenleiste durchsucht den ganzen Ordner (Ctrl+Shift+F): Zuerst werden die Namen von Dateien und Ordnern unter „Dateinamen“ aufgeführt, dann – sobald sie gefunden werden – unter „Inhalt“ die Dateien, deren Text die Suchwörter enthält. Eine Datei, bei der Name und Text passen, erscheint nur einmal, unter „Dateinamen“, mit dem Hinweis „Inhalt stimmt auch überein“. Unter „Dateinamen“ stehen fünf Treffer, bis Sie „Alle anzeigen“ wählen; ein Klick auf die Überschrift einer Gruppe klappt sie zu. Ein Klick auf einen Ordner zeigt ihn in der Dateiansicht; ein Klick auf eine Datei öffnet sie und sucht die Wörter darin, wenn ihr Text gepasst hat. Die Suche schaut zuerst im Ordner des vorne liegenden Dokuments nach, dann in dem Ordner, den die Dateiansicht zeigt; liegt das Dokument nicht in diesem Ordner, werden die Dateien daneben mit vorangestelltem Ordnernamen aufgeführt Die zwei Schaltflächen rechts neben dem Ordnernamen oben in der Seitenleiste legen in diesem Ordner eine **Neue Datei** oder einen **Neuen Ordner** an; der freie Platz unter der letzten Zeile der Baumansicht bietet dasselbe per Rechtsklick.
- **Gliederung**: die Überschriften des aktuellen Dokuments; ein Klick springt dorthin. Beim Schreiben (auch im Quellcode-Modus) ist die Überschrift hervorgehoben, unter der Sie sich gerade befinden

**Speichern**: Ctrl+S; Speichern unter ist Ctrl+Shift+S. Beim ersten Speichern eines neuen Dokuments wird die erste Überschrift der Ebene 1 (`# Titel`) als Dateiname vorgeschlagen. Nicht gespeicherte Änderungen werden regelmäßig gesichert und nach einem unerwarteten Beenden beim nächsten Öffnen wiederhergestellt. Beim nächsten Start kommen die zuletzt geöffneten Tabs automatisch zurück. Schließen Sie ein Dokument mit ungespeicherten Änderungen, werden Sie gefragt, ob gespeichert werden soll; ist **Einstellungen → Allgemein → Nicht gespeicherte Änderungen beim Schließen behalten** eingeschaltet, entfällt die Frage, und ungespeicherte Dokumente kommen so zurück, wie sie waren, weiterhin als ungespeichert markiert.

**Eine von einem anderen Programm geänderte Datei**: Sie wird neu geladen (**Bei externer Änderung automatisch neu laden**), nachdem zuvor gefragt wurde (**Vor dem Neuladen fragen**). Ist die Frage ausgeschaltet, wird ein Dokument ohne eigene ungespeicherte Änderungen sofort und ohne Fenster vom Datenträger geladen; mit ungespeicherten Änderungen wird trotzdem zuerst gefragt, damit nichts von Ihrem Text verloren geht. Wenn auch dann ohne Rückfrage die Fassung vom Datenträger geladen werden soll, schalten Sie **Auf dem Datenträger geänderte Datei auch bei ungespeicherten Änderungen neu laden** ein (standardmäßig aus): Ihre Änderungen werden als Kopie aufbewahrt, die Ctrl+Z zurückholt. Kommt die Frage und haben Sie eigene Änderungen, geht keine der beiden Fassungen verloren: **Meine behalten** ist die Vorgabe (Enter), und die Fassung vom Datenträger wird als Kopie gespeichert; mit **Neu laden** wird Ihre Fassung als Kopie gespeichert, und Ctrl+Z holt sie zurück. Die Kopien liegen im Ordner Backup\Kept in den Daten der App; die Frage nennt den vollständigen Pfad. Stellt ein Speichervorgang fest, dass die Datei unbemerkt von einem anderen Programm geändert wurde (etwa weil **Bei externer Änderung automatisch neu laden** gerade aus war), fragt er ebenfalls zuerst, statt sie zu überschreiben, und das automatische Speichern schreibt nichts, solange die Frage offen ist. Ein erneut geöffnetes Dokument springt dorthin zurück, wo Sie zuletzt bearbeitet haben (**Cursorposition merken**). Alle drei finden Sie unter **Einstellungen → Allgemein**.

**Dateicodierungen**: Eine Datei ohne BOM wird in der Codierung gelesen, die ihr Inhalt erkennen lässt: UTF-8, GBK / GB18030, Big5, Shift-JIS, EUC-KR, Windows-1251 / 1252 oder UTF-16 ohne Kennzeichen. Eine Datei, die sich nicht exakt zurückschreiben lässt, wird vom automatischen Speichern nie überschrieben, und beim manuellen Speichern wird zuerst gefragt, ob sie als UTF-8 gespeichert werden soll; über den Codierungseintrag in der Statusleiste öffnen Sie sie in einer anderen Codierung neu.

**Einstellungen**: Ctrl+, oder das Zahnrad oben rechts im Fenster.

**Standard-App**: Im Installationsprogramm können Sie wählen, ob `.md`-Dateien standardmäßig mit dieser App geöffnet werden; so oder so erscheint sie unter „Öffnen mit“ und in den Standard-Apps von Windows. Bei der Deinstallation wird sie dort wieder entfernt.

Das Menü **Hilfe**: **Benutzerhandbuch** (dieses Handbuch), **Tastenkombinationen** (die Seite mit den Tastenkombinationen in den Einstellungen), Feedback (siehe Abschnitt 9) und **Über**.

**Startseite**: Ein leerer Tab zeigt die Startseite: neues Dokument, Datei oder Ordner öffnen, Ihre Favoriten sowie die zuletzt geöffneten Dateien und Ordner. Fangen Sie einfach an zu tippen, um im leeren Dokument zu schreiben. Datei → Start (Ctrl+Shift+H) oder das ⌂ links in der Tableiste holt sie zurück, ohne etwas zu schließen. Abschalten lässt sie sich unter Einstellungen → Allgemein → Start.

**Zuletzt geöffnete Dateien und Favoriten**: Datei → Zuletzt geöffnet listet Dateien und im Untermenü „Ordner“ auch Ordner auf. Jeder Eintrag zeigt den Namen und den Ordner, in dem er liegt; fahren Sie mit der Maus darüber, um den vollständigen Pfad zu sehen. Eine Datei oder ein Ordner, die es nicht mehr gibt, erscheinen ausgegraut. Mit einem Rechtsklick auf einen Eintrag (oder mit Entf) entfernen Sie ihn; **Zuletzt geöffnete Dateien löschen** und im Untermenü „Ordner“ **Zuletzt geöffnete Ordner löschen** leeren die beiden Listen einzeln. Unter **Einstellungen → Allgemein** können Sie **Zuletzt geöffnete Dateien merken** ausschalten oder mit **Zuletzt geöffnete Dateien und Ordner löschen** beide Listen auf einmal leeren. Mit einem Rechtsklick auf eine Datei oder einen Ordner in der Seitenleiste oder auf einen Tab fügen Sie sie Ihren Favoriten hinzu, die über der Dateiansicht erscheinen; für den Ordner, den die Dateiansicht zeigt, klicken Sie mit der rechten Maustaste auf eine freie Stelle der Ansicht oder auf den Ordnernamen oben in der Seitenleiste → **Zu Favoriten hinzufügen**. Eine in der Dateiansicht gelöschte Datei oder ein gelöschter Ordner (Rechtsklick → **Löschen**) wandert in den Papierkorb und verschwindet aus der Ansicht, ein geöffnetes Dokument ebenso. Der Ordnername oben in der Seitenleiste öffnet ein Menü, mit dem Sie eine Ebene nach oben, zu einem übergeordneten Ordner oder zu einem Favoriten- oder zuletzt geöffneten Ordner wechseln.

**Weitere nützliche Einstellungen**:

- **Einstellungen → Aussehen → Kompaktmodus**: Menüleiste und Titel in einer Zeile
- **Einstellungen → Aussehen → Fensteranimationen** (standardmäßig aus): Ausgeschaltet erscheinen Seiten, Seitenleiste und Menüs sofort, und die Einstellungen öffnen und schließen sich schneller; eingeschaltet gleiten Seiten herein und Menüs werden eingeblendet
- **Einstellungen → Allgemein → Lokale Automatisierung zulassen** (standardmäßig aus): Programme, die Sie auf diesem Computer ausführen, können die geöffneten Dokumente lesen und bearbeiten; die Titelleiste zeigt an, wenn eines verbunden ist. **Änderungen durch Programme hervorheben** hebt den Text, den ein solches Programm geändert hat, kurz hervor
- **Einstellungen → Allgemein → Speicher beim Minimieren freigeben** (standardmäßig aus): Der Editor eines minimierten Fensters gibt so viel Speicher frei, wie er kann (bei einem langen Dokument etwa 1 GB); das Fenster braucht dann womöglich etwas länger, bis es wieder da ist
- **Einstellungen → Allgemein → Standard-Markdown-Editor**: **Standard-Apps öffnen** öffnet die Standard-Apps in den Windows-Einstellungen; dort wählen Sie diese App für `.md`-Dateien (Windows lässt eine App sich nicht selbst zum Standard machen: Sie wählen sie dort einmal)

---

## 2. Vier Modi

| Modus | So schalten Sie ihn ein | Wofür er gedacht ist |
|---|---|---|
| Visuelle Bearbeitung | Standard | WYSIWYG: Sie schreiben direkt auf der formatierten Seite |
| Quellcode-Modus | Ansicht → Quellcode-Modus, Ctrl+/ | Das rohe Markdown bearbeiten |
| Lesemodus | Ansicht → Lesemodus, Ctrl+Shift+R | Nur lesen, damit sich nichts versehentlich ändert; markieren und kopieren geht trotzdem |
| Fokus- / Schreibmaschinenmodus | F8 / F9 | Der Fokusmodus blendet die übrigen Absätze ab; der Schreibmaschinenmodus hält die aktuelle Zeile in der Bildschirmmitte |

In reinen Textdateien (`.txt`, `.text`, `.log` sowie Konfigurations- und Datendateien: `.ini`, `.cfg`, `.conf`, `.json`, `.toml`, `.yaml`, `.yml`, `.xml`, `.csv`, `.tsv`) wird kein Markdown ausgewertet: In der visuellen Bearbeitung werden sie als Fließtext gesetzt (ohne Zeilennummern), im Quellcode-Modus als Code (mit Zeilennummern), in keinem von beiden werden `#` oder `*` hervorgehoben, und Sie wechseln wie gewohnt zwischen beiden; gespeichert werden sie genau so, wie sie waren, abgesehen von Ihren Änderungen. Ein mit ` ```md ` oder ` ```markdown ` eingezäunter Teil wird in der visuellen Bearbeitung als Markdown dargestellt; seine Zeilen erscheinen wieder, sobald die Einfügemarke hineingeht. Für einen Code-Block darin zäunen Sie den Teil mit einem längeren Zaun (` ````md `) oder mit Tilden (`~~~md`) ein.

**Der Hinweis bei der ersten visuellen Bearbeitung**: Manche Schreibweisen werden beim Bearbeiten im visuellen Editor umgeschrieben (rohes HTML, manche Listen- oder Tabellenformen). Wenn Sie ein solches Dokument zum ersten Mal visuell bearbeiten, nennt eine Karte unten rechts, was umgeschrieben werden kann; soll es unverändert bleiben, bearbeiten Sie es im Quellcode-Modus. **Für dieses Dokument nicht mehr anzeigen** auf der Karte schaltet den Hinweis für dieses Dokument ab; wenn Sie in den Einstellungen **Hinweisen, wenn die erste Bearbeitung im visuellen Modus Inhalte umschreiben kann** ausschalten, für alle.

**Mehrere Stellen gleichzeitig bearbeiten (Quellcodemodus)**: Ctrl+Klick fügt an der Klickstelle einen Cursor hinzu; Alt+Ziehen nach oben oder unten setzt auf jede überstrichene Zeile einen Cursor; Ctrl+D markiert das Wort am Cursor, jeder weitere Druck nimmt das nächste gleiche Wort hinzu. Was Sie dann tippen oder löschen, geschieht an allen Stellen; ein Ctrl+Z macht alles rückgängig, Esc kehrt zu einem Cursor zurück. Ctrl+D funktioniert auch in der visuellen Bearbeitung: Es markiert das Wort am Cursor, jeder weitere Druck nimmt das nächste Vorkommen hinzu (auch in Fettschrift, Listen und Tabellen), und Ctrl+Shift+D lässt das zuletzt hinzugenommene los und nimmt stattdessen das nächste; was Sie dann tippen, ersetzt jede dieser Stellen, die Formatierung bleibt (ein fettes Wort bleibt fett), ein Ctrl+Z macht es rückgängig, und Esc, ein Klick oder eine Cursorbewegung beendet es. In der visuellen Bearbeitung erhält jede Stelle denselben Text: Es sind keine Cursor, an denen Sie getrennt bearbeiten können. Ist in der Suchleiste „Nur in Auswahl“ an, sucht Ctrl+D nur in diesem Bereich. Im Quellcodemodus überspringt Ctrl+Shift+D ebenfalls. Alt+↑/↓ verschiebt die Zeile am Cursor (oder die markierten Zeilen) um eine nach oben oder unten, Shift+Alt+↑/↓ kopiert sie darüber oder darunter. In der visuellen Bearbeitung verschiebt Alt+↑/↓ den Block am Cursor (Absatz, Überschrift, Tabelle, Codeblock usw.; in einer Liste das Listenelement mit seinen Unterpunkten, innerhalb seiner Liste) am Block darüber oder darunter vorbei, und Shift+Alt+↑/↓ kopiert ihn darüber oder darunter.

F11 schaltet den Vollbildmodus ein und aus.

Unter **Einstellungen → Editor** beeinflussen einige Einstellungen, was Sie sehen:

- **Schriftart**: **Auswählen…** daneben listet alle auf dem Computer installierten Schriften auf, jede in ihrem eigenen Schriftbild, mit einem Suchfeld darüber; die gewählte Schrift kommt an die erste Stelle, und die dahinter angegebenen Ersatzschriften (etwa eine chinesische Schrift) bleiben erhalten
- **Markdown-Zeichen immer anzeigen**: Die Markdown-Zeichen (`**`, `#`, die Adresse eines Links) erscheinen in jedem Absatz, nicht nur dort, wo die Einfügemarke steht
- **Zusätzliche Leerzeilen anzeigen**: Leerzeilen zwischen Absätzen nehmen auch im Lesemodus sowie in HTML- und PDF-Exporten Platz ein, wie beim Bearbeiten; die Datei selbst wird nicht geändert
- **Zeilen eines Absatzes verbinden**: wie ein einzelner Zeilenumbruch innerhalb eines Absatzes (etwa einer mit Shift+Enter) im Lesemodus und in jedem Export (HTML, PDF, Bild, Als HTML kopieren) erscheint. Ausgeschaltet (Standard) bleibt er ein Zeilenumbruch, so wie beim Bearbeiten; eingeschaltet wird er, wie Markdown es vorsieht, als Leerzeichen dargestellt, zwischen chinesischen oder japanischen Zeichen ohne Leerzeichen. Um einen Umbruch in jedem Fall zu behalten, beenden Sie die Zeile mit zwei Leerzeichen oder einem Backslash. Beim Bearbeiten erscheinen die Zeilen immer so, wie sie in der Datei stehen, und die Datei wird nicht geändert
- **\( \) und \[ \] als Formelbegrenzer**: Neben `$…$` und `$$…$$` werden auch LaTeX-Formeln mit `\(…\)` (im Text) und `\[…\]` (als Block: `\[` und `\]` in eigenen Zeilen, oder eine ganze Zeile `\[ … \]`) als Formeln dargestellt und als Formeln exportiert; beim Speichern bleiben die Begrenzer so, wie sie geschrieben wurden. Standardmäßig aus: Dann sind `\(` und `\[` maskierte Klammern, wie in Markdown üblich. Eine Formel ganz ohne Begrenzer (etwa aus einer Texterkennung kopiert) lässt sich nicht von Text unterscheiden: Setzen Sie `$$` oder `\[ \]` darum
- **Hoch- und Tiefstellung** (standardmäßig aus): eingeschaltet wird `^text^` hochgestellt und `~text~` tiefgestellt (ohne Leerzeichen darin: `x^2^`, `H~2~O`), auch in Exporten und Kopien; `~~text~~` bleibt durchgestrichen, die Datei wird nicht verändert. Standardmäßig aus, weil ein einzelnes `~` oder `^` in normalem Text häufig ist (`1~6`)
- **Neu aus Zwischenablage** (Menü Datei, Alt+Shift+N): ein neuer Tab mit dem Text aus der Zwischenablage, eingefügt wie mit Ctrl+V (die Formatierung einer Webseite als Markdown); ist kein Text in der Zwischenablage, wird das gemeldet und kein Tab angelegt. Einstellungen > Allgemein > „Neu aus Zwischenablage“ auch in anderen Programmen (standardmäßig aus): Die Tastenkombination funktioniert dann in jedem Programm, und das Fenster kommt nach vorne; geändert wird sie unter Tastenkombinationen, und ist sie schon von einem anderen Programm belegt, wird das gemeldet. Die App muss dazu laufen (ist kein Fenster offen, schalten Sie „Weiterlaufen lassen“ ein)
- **Nach Updates suchen** (Einstellungen > Über): ob eine neuere Version erschienen ist, mit ihrer Download-Seite; heruntergeladen oder installiert wird nichts. „Automatisch nach Updates suchen (einmal täglich)“ ist standardmäßig aus; eingeschaltet wird beim Start einmal am Tag nachgesehen, und eine neuere Version wird unten rechts im Fenster gemeldet. Nur in Builds mit Release-Feed; eine aus dem Microsoft Store installierte Version wird vom Store aktualisiert und zeigt nichts davon
- **Zeilennummern in Code-Blöcken**: Nummern neben den Zeilen eines Code-Blocks. Sind sie eingeschaltet, wird eine lange Zeile in einem Code-Block nicht mehr umbrochen, sondern seitlich gescrollt. Die Nummern werden weder in die Datei geschrieben noch kopiert oder gedruckt
- **Über das Ende hinaus scrollen**: Die Seite scrollt weiter, bis die letzte Zeile in der Fenstermitte steht, damit sie beim Schreiben nicht am unteren Rand klebt (der Schreibmaschinenmodus tut das ohnehin)
- **Alles schrittweise auswählen**: Ctrl+A markiert zuerst den Absatz, in dem die Einfügemarke steht, dann Ebene für Ebene die Liste, das Zitat oder den sonstigen Block darum und schließlich das ganze Dokument (im Quellcode-Modus: den Absatz, dann das Dokument). Standardmäßig an; ausgeschaltet markiert Ctrl+A sofort alles
- **Vim-Tasten**: Vim im Quellcode-Modus (`:w` speichert, `:q` schließt den Tab); j/k, gg/G, ]] und / zum Bewegen im Lesemodus. Nicht in der visuellen Bearbeitung

Im Lesemodus enthält das Kontextmenü nur Kopieren und Alles auswählen:

- **Kopieren**: Die Formatierung bleibt erhalten, wenn Sie in Word oder eine E-Mail einfügen
- **Als reinen Text kopieren**: Lässt die Markdown-Auszeichnung weg und kopiert den Text so, wie er auf der Seite aussieht

Beim Bearbeiten enthält das Kontextmenü außerdem **Als Markdown kopieren** (Ctrl+Shift+C), das das rohe Markdown kopiert. Mit der Tastatur öffnen die Menütaste oder Shift+F10 das Kontextmenü an der Einfügemarke.

**Diagramme, Formeln und Tabellen kopieren**: Fahren Sie mit der Maus über ein Diagramm, einen Formelblock oder eine Tabelle, erscheint oben rechts eine Schaltfläche zum Kopieren. Ein Diagramm wird als Bild kopiert: in Word als Bild, und hier wieder eingefügt als sein Markdown. Eine in Word eingefügte Formel ist eine Gleichung, die Sie dort weiter bearbeiten können; eine in Word oder einen anderen Rich-Text-Editor eingefügte Tabelle ist eine Tabelle. Mit einem Rechtsklick auf eine Tabelle gibt es auch **Tabelle kopieren** (nicht im Quellcode-Modus).

**Eine Tabelle als Text kopieren**: Klicken Sie mit der rechten Maustaste in eine Tabelle und wählen Sie **Tabelle kopieren als** > **Nur-Text**, **CSV** oder **TSV** – im visuellen Editor, im Lesemodus und im Quellcodemodus. Nur-Text richtet die Spalten mit Leerzeichen aus und setzt eine Linie unter die Kopfzeile, für E-Mails, Chats und Code-Kommentare; CSV und TSV sind für Tabellenkalkulationen und Programme (eine Tabellenkalkulation fügt TSV als Zellen ein). Links, Code und Fettdruck in den Zellen ergeben ihren Text, `\|` wird zu `|`, und ein `<br>` ist in Nur-Text und CSV ein Zeilenumbruch, in TSV ein Leerzeichen. Markieren Sie zuerst einige Zellen (ziehen Sie darüber oder markieren Sie von einer Zelle zur anderen), dann heißt der Eintrag **Ausgewählte Zellen kopieren als** und kopiert nur diese.

**Die Statusleiste** (unten im Fenster; Ansicht → Statusleiste blendet sie ein und aus):

- **Modus-Schaltfläche**: Ihr Symbol zeigt den aktuellen Modus (visuell, Quellcode, Lesen); ein Klick listet die Modi auf. Das Auge daneben wechselt mit einem Klick in den Lesemodus, und die Beschriftung „Lesemodus“ bringt Sie zurück in den Modus, aus dem Sie kamen (den Quellcode-Modus, wenn Sie dort waren)
- **Aktuelle Überschrift**: die Überschrift, unter der die Einfügemarke steht; ein Klick öffnet die Gliederung
- **Codierung und Zeilenenden**: zum Beispiel „UTF-8 · LF“. Mit einem Klick können Sie die Zeilenenden ändern (LF / CRLF), die Datei in UTF-8 umwandeln oder eine Datei ohne BOM in einer anderen Codierung wie GB18030 oder Big5 neu öffnen (nicht, solange es ungespeicherte Änderungen gibt). Standardmäßig ausgeblendet: Klicken Sie mit der rechten Maustaste auf die Statusleiste, um sie einzublenden
- **Speicherstatus**: Gespeichert / Nicht gespeichert / Automatisches Speichern pausiert. Fahren Sie mit der Maus darüber, um zu sehen, warum das automatische Speichern pausiert (etwa bei einer Datei, die sich nicht verlustfrei lesen ließ); ein Klick speichert
- **Wortzahl**: gezählt am Text, den Sie auf der Seite sehen (ohne Markdown-Auszeichnung und Link-Adressen; jedes Han-Schriftzeichen und jedes Kana zählt als ein Wort); bei einer Markierung wird der markierte Teil gezählt. Ein Klick zeigt Einzelheiten: Zeichen mit und ohne Leerzeichen, CJK-Zeichen, Absätze, Überschriften, Bilder, Links und eine geschätzte Lesezeit, und Sie können wählen, ob die Statusleiste Zeichen oder Wörter anzeigt
- **Benachrichtigungen** (die Glocke): die Hinweise, die während dieser Sitzung unten rechts erschienen sind – ein geschriebener Export, eine nicht erstellte Kopie, das Umschreiben bei der ersten Bearbeitung, eine neuere Version –, die neuesten zuerst, mit ihren Schaltflächen (etwa Dateispeicherort öffnen); ein Punkt auf der Glocke zeigt Ungelesenes an. Ein Hinweis, den Sie abgeschaltet haben („Für dieses Dokument nicht mehr anzeigen“), erscheint nicht mehr, steht aber weiterhin hier. Sie bleiben erhalten, bis die App geschlossen wird.

Mit einem Rechtsklick auf die Statusleiste wählen Sie, welche Einträge sie zeigt; ist das Fenster zu schmal für alle, wandern die überzähligen ins Menü „...“ ganz rechts.

---

## 3. Formatierung und Tastenkombinationen

In der visuellen Bearbeitung wird eingetippte Markdown-Syntax sofort zur Formatierung: `## ` am Zeilenanfang macht eine Überschrift der Ebene 2, `- ` beginnt eine Liste, `> ` ein Zitat, drei Backticks einen Code-Block und `$$` einen Formelblock.

**Listeneinträge ziehen**: Steht der Mauszeiger über einem Listeneintrag, erscheint links davon ein Griff (⋮⋮); halten Sie den Griff fest und ziehen Sie den Eintrag samt den darin verschachtelten Einträgen in seiner Liste nach oben oder unten. Während des Ziehens ordnen Sie ihn mit einer Bewegung nach rechts unter den Eintrag darüber ein, mit einer Bewegung nach links holen Sie ihn eine Ebene heraus. Er kann auch in eine andere Liste im Dokument wandern (über Absätze und Überschriften hinweg oder in eine Liste in einem Zitat) und übernimmt dort deren Aufzählungszeichen oder Nummerierung; außerhalb der Listen zwischen zwei Absätzen abgelegt, wird er zu einer eigenen Liste mit nur einem Eintrag. Direkt neben einer Liste mit demselben Zeichen abgelegt, schließt er sich dieser an (gespeichert würden die beiden ohnehin als eine gelesen). Nahe am oberen oder unteren Fensterrand scrollt die Seite, umso schneller, je näher Sie dem Rand kommen. Eine Linie zeigt, wo und auf welcher Ebene er landet (außerhalb der Listen beginnt die Linie am linken Textrand); Esc bricht das Ziehen ab, und ein einziges Ctrl+Z macht eine Verschiebung rückgängig, beide Listen wie vorher.

**Tabellen**: Markieren Sie mehrere Zellen durch Ziehen; Ctrl+C / Ctrl+X kopiert oder schneidet sie aus. Beim Einfügen auf markierte Zellen (etwa aus Excel kopierte Zeilen und Spalten) werden sie Zelle für Zelle gefüllt. Ctrl+A in einer Zelle markiert zuerst den Text dieser Zelle.

**Fett, kursiv und die übrigen Formate** (über das Kontextmenü, das Menü **Format** und die Tastenkombinationen gleichermaßen):

- Bei einem Wort mit mehreren Formaten (`***fett kursiv***`, `<u>**fett**</u>`) erscheint jedes als gedrückt, und das Format, das Sie drücken, wird entfernt – ob innen oder außen –, die anderen bleiben. Das gilt auch, wenn die verborgenen Zeichen mitmarkiert sind (etwa mit Ctrl+A).
- Ist nichts markiert, nur die Einfügemarke gesetzt, fügt Fett (ebenso Kursiv, Unterstrichen, Durchgestrichen, Inline-Code und Ähnliches) nichts ins Dokument ein: Die Schaltfläche erscheint gedrückt, und was Sie als Nächstes tippen, erhält das Format, wie in Word; erneut gedrückt oder nach dem Bewegen der Einfügemarke wird es verworfen. Ein Ctrl+Z nimmt das Getippte samt Format wieder heraus.
- Enter (oder Shift+Enter) am Ende eines HTML-Formats wie `<u>…</u>`, `<sub>` oder `<sup>` lässt das schließende Tag beim Text in seiner Zeile; die neue Zeile ist unformatiert.

| Aktion | Tastenkombination |
|---|---|
| Überschrift 1–6 / Absatz | Ctrl+1 … Ctrl+6 / Ctrl+0 |
| Überschriftenebene erhöhen / verringern | Ctrl+= / Ctrl+- |
| Fett / kursiv / unterstrichen | Ctrl+B / Ctrl+I / Ctrl+U |
| Durchgestrichen | Alt+Shift+5 |
| Inline-Code | Ctrl+Shift+` |
| Link / Bild | Ctrl+K / Ctrl+Shift+I |
| Formatierung entfernen | Ctrl+\ |
| Nummerierte Liste / Aufzählung / Aufgabenliste | Ctrl+Shift+[ / Ctrl+Shift+] / Ctrl+Shift+X |
| Zitat / Code-Block / Formelblock / Tabelle | Ctrl+Shift+Q / Ctrl+Shift+K / Ctrl+Shift+M / Ctrl+Shift+T |
| Absatz davor / danach einfügen | Ctrl+Shift+Enter / Ctrl+Enter |
| Tabelle: Zeile darunter einfügen / Zeilenumbruch in einer Zelle / Tabelle verlassen | Enter / Shift+Enter oder Alt+Enter / Ctrl+Enter |
| Suchen / ersetzen / weitersuchen | Ctrl+F / Ctrl+H / F3 |
| Aktuellen Treffer ersetzen / alle ersetzen | Ctrl+Shift+1 / Ctrl+Alt+Enter |
| Markierung setzen/entfernen / nächste / vorherige Markierung | Ctrl+F2 / F2 / Shift+F2 |
| Als reinen Text einfügen | Ctrl+Shift+V |
| Vergrößern / verkleinern / Zoom zurücksetzen | Ctrl+Shift+= / Ctrl+Shift+- / Ctrl+Shift+0 (auch Ctrl+Mausrad zoomt) |
| Zuletzt benutzter Tab / Tab 1–9 | Alt+0 / Alt+1 … Alt+9 |
| Drucken | Alt+Shift+P |

Jede Tastenkombination können Sie unter **Einstellungen → Allgemein → Tastenkombinationen** ändern. Für das Wechseln zu einem Tab nach seiner Position wählen Sie nur die Zusatztasten; die Ziffern sind immer 1–9.

Die letzte Gruppe auf der Seite der Tastenkombinationen heißt **Bearbeitungstasten (Ändern nicht empfohlen)**: einrücken / nächste Tabellenzelle (Tab), ausrücken / vorherige Tabellenzelle (Shift+Tab), Zeilenumbruch innerhalb eines Absatzes (Shift+Enter), Zeilenumbruch in einer Tabellenzelle (Alt+Enter), zum Anfang / Ende des Dokuments (Ctrl+Home / Ctrl+End), Suchleiste, Dialog oder Bereich schließen (Esc), Vorschau des markierten Bildes (Space), Link öffnen (Ctrl+Klick beim Bearbeiten; Sie wählen nur die beim Klicken gehaltenen Zusatztasten, und im Lesemodus öffnet ein einfacher Klick den Link) und Tabelle verlassen (Ctrl+Enter; standardmäßig dieselbe Taste wie **Absatz danach einfügen**, und wenn Sie eine davon ändern, bleibt die andere, wie sie war). Auch diese lassen sich ändern, sogar auf eine einzelne Taste ohne Zusatztasten; die Auswahl warnt dann „Diese Taste wird beim Bearbeiten häufig verwendet. Eine Änderung kann mit Ihren Gewohnheiten oder anderen Programmen in Konflikt geraten.“ und lässt Sie trotzdem bestätigen; **Standard wiederherstellen** in der Auswahl stellt die Taste zurück (das gibt es für jede Tastenkombination). Sobald Rückgängig, Wiederherstellen, Alles auswählen und Ähnliches auf andere Tasten gelegt sind, bewirken die alten Ctrl+Z, Ctrl+Y und Ctrl+A nichts mehr.

**Im Dokument suchen**: Die Suchleiste zeigt, bei welchem Treffer Sie sind und wie viele es gibt. Ihre Schaltfläche „Alle Ergebnisse anzeigen“ öffnet in der Seitenleiste die Seite „Im Dokument suchen“: die Zahl der Treffer und den Text um jeden herum (bis zu 500; bei mehr werden Sie gebeten, weiterzutippen). Klicken Sie auf einen oder wählen Sie ihn mit den Pfeiltasten und drücken Sie Enter, um mit markiertem Treffer dorthin zu springen. Die Schließen-Schaltfläche der Seite bringt die Seitenleiste zur vorherigen Seite zurück (oder schließt sie wieder, wenn sie geschlossen war); das Schließen der Suchleiste schließt auch die Seite.

**Nur in Auswahl**: Ist in der Suchleiste die Schaltfläche „Nur in Auswahl“ an, wirken Zählung, Vorheriger/Nächster, Ersetzen und Alle ersetzen nur in dem Text, der beim Einschalten markiert war (mit einem blassen Hintergrund gezeigt; er kann über mehrere Absätze, Listenpunkte und Tabellenzellen reichen), und der Bereich wächst oder schrumpft mit dem ersetzten Text. Markieren Sie mehrere Zeilen oder einen längeren Abschnitt und drücken Sie Ctrl+F oder Ctrl+H, schaltet sie sich von selbst ein (das Wort im Suchfeld bleibt); ohne Markierung bleibt sie aus, und beim Schließen der Suchleiste geht sie aus. Alle ersetzen ist in beiden Modi eine Änderung: ein Ctrl+Z macht sie rückgängig.

**Markierungen**: Stellen, zu denen Sie in einem langen Dokument zurückkehren wollen, lassen sich markieren, und mit Tasten springen Sie von einer zur nächsten. Steht die Einfügemarke in einem Absatz (auch einer Überschrift, einem Listeneintrag oder einem Code-Block), drücken Sie **Ctrl+F2**: Am Rand neben dem Block erscheint ein kleines Lesezeichen-Band; erneutes Drücken entfernt die Markierung. **F2** springt zur nächsten Markierung, **Shift+F2** zur vorherigen, nach der letzten wieder zur ersten; die Einfügemarke geht zu diesem Block, und die Seite scrollt dorthin. Die Befehle stehen unter **Bearbeiten → Markierungen**, zusammen mit **Alle Markierungen in diesem Dokument entfernen**. Im Quellcode-Modus erscheinen die Markierungen bei den Zeilennummern, und auch im Lesemodus springen F2 und Shift+F2.

- Markierungen werden nicht in die Datei geschrieben: Das Markdown ändert sich überhaupt nicht. Sie werden in den Daten der App auf diesem Computer nach dem Pfad der Datei gespeichert und sind deshalb noch da, wenn Sie das Dokument erneut öffnen. Umbenennen oder Verschieben in der Seitenleiste sowie **Speichern unter** nehmen sie mit.
- Beim Bearbeiten bleibt eine Markierung bei ihrem Block (auch wenn darüber Absätze hinzukommen oder wegfallen oder sich ihr eigener Text ändert). Wurde die Datei anderswo geändert, werden ihre Markierungen beim Öffnen anhand ihres Textes wiedergefunden; eine Markierung, deren Text nicht mehr vorhanden ist, entfällt.
- Auch ein neues, nie gespeichertes Dokument kann Markierungen haben; sie bleiben beim Speichern erhalten, gehen aber verloren, wenn Sie vor dem Speichern zu einem anderen Tab und zurück wechseln.

Über das Menü **Absatz** fügen Sie außerdem Diagramme ein (Flussdiagramm, Sequenzdiagramm, Mermaid, PlantUML-Diagramm, Vega Chart), Fußnoten, eine horizontale Linie, YAML-Front-Matter und mehr.

**Aufklappbare Blöcke (`<details>`)**: So geschrieben, wie GitHub sie schreibt – `<details>`, eine Zeile `<summary>Titel</summary>`, eine Leerzeile, das Markdown darin, eine Leerzeile, `</details>` –, erscheint ein solcher Block als Block, der sich öffnen und schließen lässt; Listen, Zitate, Code, Tabellen und Bilder darin werden wie überall sonst angezeigt und bearbeitet.

- **Öffnen und schließen**: Klicken Sie auf seinen Titel oder das Dreieck links davon. Das ändert nur die Anzeige, nicht die Datei; ein als `<details open>` geschriebener Block erscheint geöffnet.
- **Umbenennen**: Doppelklicken Sie auf den Titel. Enter im Titel erzeugt keinen Zeilenumbruch, sondern öffnet den Block und setzt die Einfügemarke hinein.
- **Einen anlegen**: **Absatz > Aufklappbarer Block** setzt den Absatz mit der Einfügemarke (oder die markierten Absätze) in einen neuen Block und stellt die Einfügemarke in dessen leeren Titel, damit Sie ihn benennen können; oder tippen Sie `<details>` in eine leere Zeile und drücken Sie Enter. **Absatz > Aufklappbarer Block** innerhalb eines Blocks oder Backspace am Anfang seines Titels löst ihn auf, und sein Inhalt bleibt an Ort und Stelle.
- **Übriges**: Die Pfeiltasten halten bei einem geschlossenen Block nur auf dem Titel an; eine Suche, die Gliederung oder ein Rückgängig, die in einem geschlossenen Block landen, öffnen ihn; die Gliederung listet auch die Überschriften in Blöcken auf. Ein kopierter Block oder einer, der von einer Webseite (von GitHub) kopiert wurde, ist nach dem Einfügen wieder ein Block. Beim HTML-Export behält jeder seinen Zustand aus der Datei; im PDF, als Bild und gedruckt sind alle geöffnet; in Word (Pro) wird der Titel ein fetter Absatz, gefolgt vom Inhalt des Blocks.
- Gespeichert wird er so, wie er geschrieben wurde: Geöffnet und erneut gespeichert, bleibt die Datei unverändert. Nur diese Form wird erkannt; ein `<details>` mit anderen Attributen (etwa einer `class`) oder ohne eigene `</details>`-Zeile erscheint wie bisher als HTML-Block. Wenn Sie sie wie bisher haben möchten, schalten Sie **Einstellungen > Editor > Aufklappbare `<details>`-Blöcke** aus.

PlantUML-Diagramme werden nur gezeichnet, wenn Sie **Einstellungen → Editor → PlantUML-Diagramme zeichnen** einschalten; dabei wird der Quelltext des Diagramms zum Zeichnen an plantuml.com gesendet. Tragen Sie darunter bei **PlantUML-Server** die Adresse eines eigenen Servers ein, dann bleibt der Quelltext Ihrer Diagramme bei Ihnen.

Mermaid-Diagramme zeichnet Pele: viel schneller (etwa eine Millisekunde pro Diagramm), mehr Diagrammarten (zum Beispiel agentflow und usecase) und in den Farben des Designs. Wählen Sie unter **Einstellungen → Editor → Mermaid-Diagramme zeichnen mit** die Option **Mermaid**, wenn Mermaid selbst sie zeichnen soll, mit dem Layout von Mermaid. Die Exporte und die Kopieren-Schaltfläche verwenden die gewählte Variante.

---

## 4. Bilder

### 4.1 So fügen Sie ein Bild ein

| Methode | So geht's |
|---|---|
| Screenshot einfügen | Ein Bild in der Zwischenablage (von einem Screenshot-Werkzeug, „Bild kopieren“ im Browser usw.): Ctrl+V drücken |
| Bilddatei einfügen | Die Bilddatei im Datei-Explorer kopieren, dann Ctrl+V drücken |
| Hineinziehen | Bilddateien ins Fenster ziehen; ziehen Sie mehrere auf einmal, bekommt jede der Reihe nach einen eigenen Absatz, und ein einziges Rückgängig nimmt sie alle wieder heraus |
| Menü | Format → Bild (Ctrl+Shift+I); im Dialog „Bild bearbeiten“ einen Pfad eingeben oder auf „Durchsuchen...“ klicken (mehrere Dateien möglich) |
| Von Hand | `![说明文字](路径)` tippen |

Unterstützte Bildformate: `.png .jpg .jpeg .gif .svg .webp .jfif`.

### 4.2 Was beim Einfügen mit einem Bild geschieht

Öffnen Sie **Einstellungen → Bild → Aktion beim Einfügen von Bildern**. Bilder werden in drei Arten eingeteilt, und für jede wählen Sie eine eigene Aktion:

- **Zwischenablage-Bild**: Screenshots und Ähnliches; keine kopierten Bilddateien und keine Webbilder
- **Lokales Bild**: Bilddateien auf Ihrem Computer (eingefügt, hineingezogen oder in einem Dialog gewählt)
- **Webbild**: Bildadressen, die mit `http(s)://` beginnen

| Aktion | Zwischenablage-Bild | Lokales Bild | Webbild |
|---|---|---|---|
| **Keine Aktion** (Standard) | Als PNG im „Standard-Bilderstammverzeichnis“ gespeichert; das Dokument erhält einen absoluten Pfad (`file:///...`) | Das Dokument verweist auf die Originaldatei | Das Dokument verweist auf die Webadresse |
| **In Pfad kopieren** | Als PNG im gewählten Ordner gespeichert | Eine Kopie kommt in den gewählten Ordner | In den gewählten Ordner heruntergeladen |
| **Bild hochladen** | Zu Ihrem Bildhoster hochgeladen; das Dokument erhält die Webadresse | Hochgeladen; das Dokument erhält die Webadresse | Heruntergeladen, dann hochgeladen; das Dokument erhält die Webadresse |

Wählen Sie „In Pfad kopieren“, erscheint darunter ein Feld für den Ordner; Standard ist `./images`. Ein relativer Pfad bezieht sich auf **den Ordner, in dem das Dokument liegt**. Folgende Variablen sind möglich:

| Variable | Bedeutung | Beispiel (Dokument `D:\笔记\周报.md`, Datum 2026-10-07) |
|---|---|---|
| `${filename}` | Dateiname des Dokuments ohne Erweiterung | `周报` |
| `${filedir}` | Ordner, in dem das Dokument liegt | `D:\笔记` |
| `${year}` `${month}` `${day}` | Jahr, Monat und Tag von heute | `2026` `10` `07` |

**Beispiele:**

| Ordnereinstellung | Bilder landen in | Im Dokument steht |
|---|---|---|
| `./images` | `D:\笔记\images\` | `![](./images/截图.png)` |
| `./${filename}.assets` | `D:\笔记\周报.assets\` | `![](./周报.assets/截图.png)` |
| `./images/${year}-${month}` | `D:\笔记\images\2026-10\` | `![](./images/2026-10/截图.png)` |
| `D:\图库\${year}` | `D:\图库\2026\` | Absoluter Pfad |

`./${filename}.assets` folgt der Konvention von Typora: ein Bildordner pro Dokument. Wenn Sie das Dokument verschieben, verschieben Sie den Ordner mit.

**Weitere zugehörige Einstellungen** (auf derselben Seite):

- **Standard-Bilderstammverzeichnis**: Basis für relative Pfade, solange das Dokument noch nicht gespeichert ist; auch Bilder aus der Zwischenablage landen hier, wenn ihre Aktion „Keine Aktion“ ist. Standard ist `Bilder\Typedown`.
- **Relative Pfade bevorzugen**: Ist die Aktion für lokale Bilder „Keine Aktion“, werden absolute Pfade relativ zum Dokument umgeschrieben. Praktisch, wenn Bilder und Dokumente im selben Ordner liegen, den Sie als Ganzes verschieben oder in Git verwalten.
- **„./“ vor relativen Pfaden einfügen**: Setzt `./` vor die relativen Pfade aus der vorigen Einstellung.

> Leerzeichen in einem Pfad werden als `%20` geschrieben; Nicht-ASCII-Zeichen wie Chinesisch bleiben, wie sie sind, zum Beispiel `![](./images/我的%20截图.png)`.

### 4.3 Empfohlene Einstellungen

**Notizen, die lokal oder in einem synchronisierten Ordner liegen (OneDrive, Nutstore usw.)**: Die Bilder reisen mit dem Dokument.

- Zwischenablage-Bild: In Pfad kopieren, `./${filename}.assets`
- Lokales Bild: In Pfad kopieren, `./${filename}.assets`
- Webbild: Keine Aktion

**Bloggen oder online veröffentlichen**: Legen Sie alle Bilder auf einen Bildhoster (siehe Abschnitt 5).

- Wählen Sie für alle drei Arten „Bild hochladen“
- Oder schreiben Sie wie bei der Einstellung oben und laden Sie vor dem Veröffentlichen mit **Datei → Lokale Bilder hochladen** alles auf einmal hoch

### 4.4 Das Kontextmenü eines Bildes

Rechtsklick auf ein Bild → **Bild**:

| Menüeintrag | Was er tut |
|---|---|
| Bild speichern unter... | Speichert eine Kopie; das Dokument bleibt, wie es ist |
| Kopieren und Verweis aktualisieren... | Kopiert das Bild an einen Ort Ihrer Wahl, **und das Dokument verweist jetzt auf den neuen Ort** |
| Verschieben und Verweis aktualisieren... | Wie oben, löscht aber zusätzlich die Originaldatei (nur lokale Bilder) |
| Bild hochladen | Upload-Konfiguration wählen; lädt dieses Bild hoch und ersetzt seine Adresse durch die Webadresse |
| Bildspeicherort öffnen | Öffnet den Ordner des Bildes im Datei-Explorer (nur lokale Bilder) |
| Bilddatei löschen... | Löscht die Bilddatei und entfernt das Bild aus dem Dokument (nur lokale Bilder) |

Im Lesemodus stehen nur **Bild speichern unter** und **Bildspeicherort öffnen** zur Verfügung; die Einträge, die das Dokument oder Dateien ändern, nicht.

Ein Klick auf ein Bild zeigt eine schwebende Werkzeugleiste: Bearbeiten, Inline / Links ausrichten / Zentrieren / Rechts ausrichten, Zoomen (25 %–200 %) und Löschen. Ausrichtung und Zoom schreiben das Bild als `<img>`-Tag. Bei ausgewähltem Bild können Sie auch das kleine Quadrat an der unteren rechten Ecke ziehen, um die Größe frei zu ändern (das Seitenverhältnis bleibt, geschrieben wird derselbe Zoom).

---

## 5. Bilder hochladen

### 5.1 Einrichtung in drei Schritten

1. **Einstellungen → Bild → Bild-Upload-Konfigurationen → Hinzufügen**: Geben Sie einen Namen ein und wählen Sie eine Upload-Methode
2. Füllen Sie die Parameter auf der Konfigurationsseite aus, klicken Sie dann auf **Upload testen → Dateiauswahl** und wählen Sie zum Ausprobieren ein Bild. Bei Erfolg wird die hochgeladene Adresse angezeigt. (Ist der Schalter „Aktivieren“ oben auf der Konfigurationsseite aus, erscheint die Konfiguration nicht in den Upload-Menüs)
3. Wählen Sie zurück unter **Einstellungen → Bild** bei **Hochladen mit** diese Konfiguration

Von da an gilt:

- Bilder, deren Einfügeaktion „Bild hochladen“ ist, werden beim Einfügen hochgeladen
- **Datei → Lokale Bilder hochladen** lädt alle lokalen Bilder im aktuellen Dokument auf einmal hoch
- Rechtsklick auf ein Bild → Bild → Bild hochladen lädt nur dieses eine hoch

Derzeit gibt es drei Upload-Methoden: **S3 / R2 / OSS / COS** (S3-kompatibler Objektspeicher), **WebDAV** (ein NAS, Nextcloud usw.) und **PowerShell** (ein eigenes Skript, das mit jedem Bildhoster sprechen kann). S3 und WebDAV können ein unter **Einstellungen → Cloudspeicher** gespeichertes Konto verwenden: Dasselbe Konto dient für den Bild-Upload und für „An Handy senden“, und sein Kennwort bzw. seine Schlüssel werden verschlüsselt auf diesem PC gespeichert und sind nur mit Ihrem Windows-Konto lesbar.

### 5.2 S3 / R2 / OSS / COS

Für Objektspeicher mit S3-API: Cloudflare R2, Amazon S3, Alibaba Cloud OSS, Tencent Cloud COS, MinIO usw.

**Cloudspeicher** oben auf der Konfigurationsseite legt fest, welches Konto dieser Upload verwendet:

- Eine unter **Einstellungen → Cloudspeicher** gespeicherte S3-Verbindung: Endpunkt, Region, Zugriffsschlüssel und Pfadstil-Einstellung kommen von der Verbindung; die Seite fragt nur nach **Bucket**, **Ordner im Bucket** und **Öffentliche URL**
- „Eigene Einstellungen dieses Uploads (unten)“: Füllen Sie wie bisher alle Felder darunter aus
- **Cloudspeicher hinzufügen…** öffnet **Einstellungen → Cloudspeicher**; sobald Sie einen hinzugefügt haben, klicken Sie oben auf dieser Seite auf **Zurück zum Bild-Upload**, und die eben hinzugefügte Verbindung ist ausgewählt

Beim ersten Start einer Version mit Cloudspeicher wird jede vollständig ausgefüllte S3-Upload-Konfiguration zu einer gespeicherten Verbindung (benannt wie die Konfiguration, ihr geheimer Schlüssel auf diesem PC für Ihr Windows-Konto verschlüsselt abgelegt) und verwendet von da an diese; ihre eigenen Felder bleiben erhalten, sodass eine ältere Version weiterhin hochladen kann. Ist dasselbe Konto bereits gespeichert, wird dieses verwendet statt eines zweiten. Eine Konfiguration, deren Endpunkt eine einfache `http://`-Adresse im Internet ist (kein https, nicht im lokalen Netz), wird nicht umgewandelt und behält ihre eigenen Felder.

| Feld | Beschreibung |
|---|---|
| Endpunkt | Adresse des Dienstes; `https://` wird ergänzt, wenn Sie es weglassen |
| Region | Region; leer bedeutet `us-east-1`; für R2 geben Sie `auto` ein |
| Bucket | Name des Buckets |
| Access Key ID / Secret Access Key | Zugriffsschlüssel. Der geheime Schlüssel wird mit Ihrem Windows-Konto verschlüsselt gespeichert, nie im Klartext |
| Pfadbasierte Adressen | Für MinIO und manche Anbieter einschalten |
| Ordner im Bucket | Zum Beispiel `images/${year}/${month}`; dieselben Variablen wie in 4.2; leer legt die Dateien ins Stammverzeichnis des Buckets |
| Öffentliche URL | Die Domain, unter der andere die Bilder sehen, zum Beispiel `https://img.example.com`; leer verwendet die Adresse des Endpunkts |

Hochgeladene Dateien heißen `原文件名-8位哈希.扩展名` (ursprünglicher Name, ein 8-stelliger Hash, die Erweiterung), zum Beispiel `截图-3fa2c91b.png`; ein eingefügter Screenshot heißt `image-哈希.png` (`image-` plus Hash). Dasselbe Bild bekommt immer denselben Namen und wird deshalb nie mehrfach hochgeladen.

**Beispiel: Cloudflare R2**

| Feld | Wert |
|---|---|
| Endpunkt | `https://<账户ID>.r2.cloudflarestorage.com` |
| Region | `auto` |
| Bucket | `blog-images` |
| Access Key ID / Secret | Unter R2 → Manage R2 API Tokens mit der Berechtigung „Object Read & Write“ anlegen |
| Ordner im Bucket | `images/${year}/${month}` |
| Öffentliche URL | Die an den Bucket gebundene eigene Domain oder nach dem Aktivieren des öffentlichen Zugriffs `https://pub-xxxx.r2.dev` |

Nach dem Einfügen von `截图.png` enthält das Dokument:
`![截图](https://img.example.com/images/2026/10/截图-3fa2c91b.png)`

**Beispiel: Tencent Cloud COS**

| Feld | Wert |
|---|---|
| Endpunkt | `https://cos.ap-guangzhou.myqcloud.com` (die Region des Buckets verwenden) |
| Region | `ap-guangzhou` |
| Bucket | Der vollständige Bucket-Name, zum Beispiel `blog-1250000000` |
| Öffentliche URL | Die gebundene CDN-Domain oder `https://blog-1250000000.cos.ap-guangzhou.myqcloud.com` |

**Beispiel: MinIO (selbst gehostet)**

| Feld | Wert |
|---|---|
| Endpunkt | `http://192.168.1.10:9000` |
| Region | Leer lassen |
| Pfadbasierte Adressen | Ein |
| Öffentliche URL | Leer lassen oder die Domain Ihres Reverse-Proxys |

> Der Bucket muss öffentlichen Lesezugriff erlauben, sonst sehen andere die Bilder in Ihrem Dokument nicht. Das genaue Format von Endpunkt und Region entnehmen Sie der S3-Kompatibilitätsdokumentation Ihres Anbieters.

### 5.3 WebDAV

Legt Bilder auf einer unter **Einstellungen → Cloudspeicher** gespeicherten WebDAV-Verbindung ab (ein Synology- oder anderes NAS, Nextcloud, Jianguoyun usw.).

| Feld | Beschreibung |
|---|---|
| Cloudspeicher | Eine gespeicherte WebDAV-Verbindung; gibt es noch keine, klicken Sie auf **Cloudspeicher hinzufügen…**, fügen Sie eine hinzu und klicken Sie dann auf **Zurück zum Bild-Upload** |
| Ordner für Bilder | Der Ordner unterhalb der Adresse der Verbindung, zum Beispiel `images/${year}/${month}`; dieselben Variablen wie in 4.2; fehlende Ordner werden angelegt |
| Öffentliche URL | **Pflichtfeld.** Eine Adresse, unter der diese Dateien ohne Anmeldung gelesen werden können, zum Beispiel `https://img.example.com/` |

**Warum die öffentliche URL Pflicht ist**: WebDAV verlangt zum Lesen einer Datei Benutzername und Kennwort, aber der Editor, Ihre anderen Geräte und Ihre Leser öffnen Bilder ohne Ihr WebDAV-Kennwort, sodass ein auf die WebDAV-Adresse verlinktes Bild nicht angezeigt würde (und Typedown schreibt das Kennwort nie ins Dokument). Geben Sie eine Adresse an, die dieselben Dateien ohne Anmeldung ausliefert, etwa eine Web-Station-Website auf dem NAS, die auf denselben Ordner zeigt, oder einen Reverse-Proxy, der anonymes Lesen erlaubt (jede Datei muss unter Adresse + Ordner + Dateiname zu öffnen sein; ein Freigabelink mit Token, wie Nextcloud ihn erzeugt, genügt nicht). Der Link im Dokument lautet **öffentliche URL + Ordner für Bilder + Dateiname**; die öffentliche URL steht dabei für die Adresse der Verbindung selbst (nicht für den Ordner für Bilder).

**Beispiel**: Adresse der Verbindung `https://nas.example.com:5006/photo/`, Ordner für Bilder `blog/${year}`, öffentliche URL `https://img.example.com/` (eine Website, deren Stammverzeichnis der freigegebene Ordner „photo“ des NAS ist). Nach dem Einfügen von `截图.png` liegt die Datei unter `https://nas.example.com:5006/photo/blog/2026/截图-3fa2c91b.png`, und das Dokument enthält `![截图](https://img.example.com/blog/2026/截图-3fa2c91b.png)`.

Die Dateien werden wie bei S3 benannt (ursprünglicher Name, ein 8-stelliger Hash, die Erweiterung). Antwortet der Server mit 503 oder 429 (zu viele Anfragen, etwa wegen der Begrenzung kostenloser Jianguoyun-Konten), sagt die Meldung das und nennt die Wartezeit, und bis dahin geht keine Anfrage an ihn.

### 5.4 PowerShell-Skript

Das Skript definiert eine Funktion `Upload-Image`. Typedown ruft sie für jedes hochzuladende Bild auf und übergibt den vollständigen Pfad des Bildes; **die letzte Zeile, die die Funktion ausgibt**, ist die Adresse des Bildes.

```powershell
# Upload file and return URL
function Upload-Image($FilePath)
{
    return $FilePath
}
```

Gut zu wissen:

- Es läuft in Windows PowerShell 5.1 (`powershell.exe`), das zu Windows gehört, nicht in PowerShell 7
- Jedes Bild bekommt höchstens 60 Sekunden; eine Zeitüberschreitung gilt als Fehlschlag
- Nur die letzte nicht leere Ausgabezeile wird als Adresse genommen; alles davor Ausgegebene wird ignoriert
- Um einen Fehler zu melden, lassen Sie das Skript eine Ausnahme werfen (`throw "..."`); die Meldung erscheint im Fehlerdialog
- Mit **Aus Datei importieren / In Datei speichern** verwalten Sie das Skript

**Beispiel 1: PicGo-Kommandozeile**

Installieren Sie zuerst [Node.js](https://nodejs.org/), führen Sie dann `npm install picgo -g` aus, um die Kommandozeilenversion von PicGo (PicGo-Core) zu installieren, und richten Sie Ihren Bildhoster mit `picgo set uploader` ein. Die **Desktop-App** von PicGo enthält den Befehl `picgo` nicht, daher funktioniert dieses Beispiel mit ihr nicht ohne Weiteres.

```powershell
function Upload-Image($FilePath)
{
    $out = picgo upload "$FilePath" 2>&1 | Out-String
    $url = ($out -split "`r?`n" | Where-Object { $_ -match '^https?://' } | Select-Object -Last 1)
    if (-not $url) { throw "PicGo 没有返回网址：$out" }
    $url.Trim()
}
```

**Beispiel 2: die HTTP-API eines selbst gehosteten Bildhosters** (hier eine API, die JSON `{"url": "..."}` zurückgibt)

`curl.exe` gehört zu Windows 10 (ab 1803) und Windows 11; es muss nichts installiert werden. Beachten Sie, dass Sie `curl.exe` schreiben müssen: In PowerShell ist ein einfaches `curl` ein anderer Befehl. Ersetzen Sie `YOUR_TOKEN` durch das Token, das Ihnen Ihr Bildhoster gegeben hat.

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

**Beispiel 3: in einen Website-Ordner oder einen synchronisierten Ordner kopieren**

Verwendet nur eingebaute PowerShell-Befehle; es muss nichts installiert werden.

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

**Beispiel 4: rclone (funktioniert mit Dutzenden Cloud-Laufwerken und Speicherdiensten)**

Laden Sie rclone zuerst von [rclone.org](https://rclone.org/downloads/) herunter, legen Sie es in Ihren PATH und richten Sie mit `rclone config` ein Remote namens `myremote` ein.

```powershell
function Upload-Image($FilePath)
{
    $name = [IO.Path]::GetFileName($FilePath)
    rclone copyto "$FilePath" "myremote:images/$name" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "rclone 上传失败" }
    "https://img.example.com/images/$name"
}
```

### 5.5 Datei → Lokale Bilder hochladen

Lädt jedes **lokale Bild** im aktuellen Dokument hoch und ersetzt seine Adresse im Dokument durch die Webadresse:

- Erfasst `![](...)`, Bilder im Referenzstil und `<img src="...">`; Webadressen, `data:`-Bilder und alles in Code-Blöcken bleiben unberührt
- Eine Datei, die mehrfach im Dokument vorkommt, wird nur einmal hochgeladen
- Das Ersetzen geschieht in einem Schritt, daher **holt ein einziges Rückgängig (Ctrl+Z) alle lokalen Pfade zurück**
- Bilder, deren Upload fehlschlägt, bleiben, wie sie waren, und die Gründe werden am Ende aufgelistet

**Upload-Verlauf**: Ein Bild, das mit derselben Konfiguration schon hochgeladen wurde, wird nicht erneut hochgeladen; stattdessen wird seine frühere Adresse verwendet. Wenn Sie Dateien bei Ihrem Bildhoster löschen, öffnen Sie **Einstellungen → Bild → Upload-Verlauf** und klicken Sie auf „Löschen“, damit sie beim nächsten Mal wieder hochgeladen werden.

Wenn Sie ein Dokument mit lokalen Bildern **Auf HedgeDoc teilen**, fragt Typedown zuerst, ob sie hochgeladen werden sollen: Die Leser der Notiz können keine Dateien auf Ihrem Computer sehen.

---

## 6. Designs

Das Design wechseln Sie unter **Ansicht → Design**: Hell, Dunkel, Schwarz (OLED) sowie mehrere eingebaute Farbschemata (Sepia, Solarized Light, Solarized Dark, Nord, Dracula, Gruvbox Dark).

**Eigene Designs**:

- **Ansicht → Design → Eigenes Design…** öffnet den Design-Editor; passen Sie die Farben an und exportieren Sie das CSS
- Legen Sie die CSS-Datei in den Design-Ordner (bei der Installations- und der portablen Version ist das `文档\Typedown\themes\`, also `Dokumente\Typedown\themes\`; die Store-Version legt ihn in ihren App-Daten unter `LocalState\themes\` ab; **Einstellungen → Aussehen → Design-Ordner öffnen** öffnet ihn direkt) und klicken Sie dann auf **Ansicht → Design → Designs neu laden**; das neue Design erscheint im Menü
- Die in einem Design festgelegte Akzentfarbe wird auch für die Auswahlmarkierungen in der Gliederung und der Dateiansicht verwendet sowie für Schalter, Schaltflächen und Kontrollkästchen in den Einstellungen und Dialogen; ein Design ohne Akzentfarbe verwendet die Akzentfarbe von Windows

---

## 7. Exportieren, drucken und teilen

- **Datei → Exportieren**: HTML, PDF (mit Lesezeichen), reiner Text. Exportformate und -optionen legen Sie unter **Einstellungen → Exportieren** fest. Ist ein Export fertig, zeigt das Fenster an, wo er gespeichert wurde, mit **Öffnen** und **Dateispeicherort öffnen**; über **Einstellungen → Exportieren → Nach dem Export** lässt sich stattdessen gleich die Datei oder ihr Ordner öffnen
- **Datei → Drucken**: Alt+Shift+P
- **Datei → Auf HedgeDoc teilen…**: veröffentlicht das Dokument auf einem HedgeDoc-Server und gibt Ihnen einen Link

### 7.1 An Handy senden

Lesen Sie das Dokument, das Sie gerade bearbeiten, auf dem Handy: Wählen Sie am PC **Datei → Exportieren → An Handy senden** (oder das Handy-Symbol in der Statusleiste), und die App Typeleaf Markdown auf dem Handy empfängt es. Formeln und Diagramme werden vorher auf dem PC gesetzt, sodass das Handy sie auch offline anzeigt.

- **Mehrere auf einmal**: Ziehen Sie Dokumente aus dem Datei-Explorer oder der Seitenleiste in den Bearbeitungsbereich und legen Sie sie auf dem Streifen **An Handy senden** an dessen unterem Rand ab, oder markieren Sie mehrere in der Seitenleiste und wählen Sie per Rechtsklick **n Dokumente an Handy senden…**. Zuerst fragt eine Karte nach; dann werden sie im Hintergrund nacheinander gesendet.
- **Ein Handy hinzufügen**: **Datei → Exportieren → Auf dem Handy lesen…** zeigt einen QR-Code; scannen Sie ihn mit der Handy-App. Kann das Handy ihn nicht scannen, wählen Sie **Kein Scannen möglich? Kopplungscode verwenden** und tippen Sie die 8 Buchstaben auf dem Handy ein. Der QR-Code wird nach etwa einer Minute ausgeblendet und gilt einmal, für 10 Minuten.
- **Verschlüsselung**: Dokumente werden auf dem PC verschlüsselt und laufen über das Typeleaf-Relay, das immer nur Geheimtext speichert und ihn löscht, sobald alle Handys ihn haben, spätestens nach 15 Tagen.
- **Vor dem ersten Senden**: Das Relay wird von Typeleaf betrieben (einer im Microsoft Store veröffentlichten Version dieser App) und ist im Rahmen seiner Kontingente kostenlos, aber weder Verfügbarkeit noch Zuverlässigkeit sind garantiert; Sie können stattdessen auch über Ihren eigenen WebDAV- oder S3-Speicher senden (ohne Kontingente des Relays): in **Auf dem Handy lesen…** unter „Wohin Dokumente gehen“ auf **Ändern…** klicken. Beim ersten Mal weist die App darauf hin und verbindet sich erst, wenn Sie **Einschalten** wählen.
- **Mehrere Versionen auf einem PC** (Typedown und Typeleaf oder die Installations- und die Store-Version): Jede hat ihr eigenes Postfach und ihre eigenen Kopplungen, getrennt von den anderen; dasselbe Handy kann jede hinzufügen und führt sie als verschiedene PCs.
- **Ausschalten**: Ist **Einstellungen → Exportieren → An Handy senden** aus, sind alle Einträge ausgeblendet (die Menüs, die Tab- und Dateimenüs, das Symbol in der Statusleiste); dann wird nichts an das Relay gesendet.
- **Ein Handy entfernen**: Wählen Sie in **Auf dem Handy lesen…** daneben **Entfernen**. Der Schlüssel wechselt dann: Ein entferntes Handy kann nichts mehr lesen, was danach gesendet wird.

Handy-App installieren, Senden und Empfangen im Einzelnen, Kontingente und Fehlerbehebung: [Anleitung: An Handy senden](user-guide.phone.de.md).

---

## 8. Remoteordner (WebDAV / S3)

Markdown-Dateien auf einem NAS, bei Jianguoyun, in Nextcloud oder in S3-kompatiblem Speicher (R2, OSS, COS, MinIO und andere) direkt in der Seitenleiste durchblättern, öffnen und speichern.

### 8.1 Einen Remoteordner hinzufügen

1. Klicken Sie oben in der Seitenleiste auf den Pfeil neben dem Ordnernamen und wählen Sie **Remoteordner hinzufügen…**.
2. Noch keine Verbindung gespeichert? Dann bietet der Dialog nur **Neue Verbindung…**: Geben Sie die Adresse des Servers, den Benutzernamen und das Passwort ein, wählen Sie **Verbindung testen** und dann **Speichern**; Sie kehren zum Dialog zurück, in dem diese Verbindung ausgewählt ist.
3. Wählen Sie die Verbindung (bei S3 auch den Bucket) und klicken Sie auf einen Ordner, um ihn zu öffnen; **Hinzufügen** verwendet den Ordner, der über der Liste angezeigt wird. Prüfen Sie den Namen, den die Seitenleiste anzeigen wird, und wählen Sie **Hinzufügen**. Beim Hinzufügen wird geprüft, ob der Server verhindern kann, dass zwei Geräte gegenseitig ihre Änderungen überschreiben.
4. Der Ordner öffnet sich in der Seitenleiste.

Steht etwas im Weg, enthält die Meldung die Schaltfläche, die es behebt: **Verbindung bearbeiten…** (ein falsches Passwort, eine falsche Adresse) oder **Erneut versuchen** (der Server hat nicht geantwortet). Ein Ordner, der gelesen, aber nicht beschrieben werden kann, lässt sich trotzdem hinzufügen: Die Schaltfläche heißt dann **Schreibgeschützt hinzufügen**. Unter **Einstellungen → Cloudspeicher** hat außerdem jede Verbindung **Ordner zur Seitenleiste hinzufügen…**.

Danach steht er in diesem Menü bei den zuletzt verwendeten Ordnern: Ein Klick stellt die Seitenleiste auf ihn um; mit einem Rechtsklick wählen Sie **Aus der Liste entfernen** (die Dateien auf dem Server bleiben unberührt). Auch **Einstellungen → Cloudspeicher** listet unter jeder Verbindung ihre Remoteordner auf.

### 8.2 Durchblättern

- Ein Ordner wird aufgelistet, wenn Sie ihn öffnen, jeweils eine Ebene; „Wird geladen…“ erscheint nur, wenn das länger als eine Sekunde dauert, und das Schließen des Ordners bricht es ab.
- Nichts wird nach Zeitplan aktualisiert: Die Schaltfläche „Aktualisieren“ oben in der Seitenleiste oder F5 listet die geöffneten Ebenen neu auf; kommt das Fenster wieder in den Vordergrund, werden Ebenen, die seit über 2 Minuten nicht aufgelistet wurden, erneut aufgelistet.
- Eine Ebene mit mehr als 1.000 Einträgen zeigt zuerst 1.000; **… weitere anzeigen** am Ende zeigt den Rest.
- Ist der Server nicht erreichbar, bleibt die letzte Liste stehen und zeigt an, wann sie erstellt wurde; klicken Sie auf diese Zeile, um es erneut zu versuchen. Nach einem Neustart ohne Netzwerk sehen Sie weiterhin die letzte Liste und können die heruntergeladenen Dateien öffnen.

### 8.3 Öffnen und speichern

- Zum Öffnen klicken oder doppelklicken Sie wie bei lokalen Dateien. Die Datei wird in eine Arbeitskopie auf diesem PC heruntergeladen; Bilder, die das Dokument über einen relativen Pfad einbindet, kommen mit.
- Gespeichert wird immer zuerst auf diesem PC, hochgeladen im Hintergrund: **Ctrl+S** lädt sofort hoch; bei eingeschaltetem automatischem Speichern folgt der Upload 3 Sekunden, nachdem Sie aufgehört haben zu tippen, und für dasselbe Dokument höchstens alle 30 Sekunden. Während des Uploads schreiben Sie weiter; nichts wartet auf das Netzwerk.
- Ein kleines Wolkensymbol vor dem Namen eines Tabs kennzeichnet ein Remotedokument (auch die Ordnerschaltfläche der Seitenleiste trägt es); ↑ kennzeichnet einen wartenden oder laufenden Upload, ! etwas, das Ihr Eingreifen braucht. Die Statusleiste zeigt „Gespeichert in X · Uhrzeit“, „Auf diesem PC gespeichert, wartet auf Upload (Grund)“ usw.; klicken Sie darauf, um es erneut zu versuchen.
- Ist der Server nicht erreichbar, bleibt der Text auf diesem PC und wird später von selbst hochgeladen; beim Beenden wird höchstens 5 Sekunden länger gewartet, und was dann noch übrig ist, wird beim nächsten Start hochgeladen.
- Hat jemand anderes (oder ein anderes Gerät) die Datei auf dem Server geändert, werden Sie gefragt: **Meine behalten** oder **Neu laden**; die Fassung, die Sie nicht behalten, kommt in den Ordner Kept, und nach Neu laden holt Ctrl+Z Ihre Änderungen zurück. Haben Sie nichts geändert, wird eine neuere Fassung vom Server von selbst geladen; ist **Bei externer Änderung automatisch neu laden** in den Einstellungen ausgeschaltet, weist ein Hinweis darauf hin und bietet **Neu laden** an.
- **Datei → Remote speichern unter…** speichert das aktuelle Dokument in einen Remoteordner (gibt es noch keinen, wird zuerst **Remoteordner hinzufügen…** angeboten).

### 8.4 Dateien und Suche

- Ein Rechtsklick auf einen Remoteordner bietet Neue Datei, Neuer Ordner, Umbenennen und Löschen (gelöscht wird auf dem Server, nicht in den Papierkorb; die Kopie auf diesem PC wird vorher in Kept aufbewahrt). Eine Datei hat außerdem **Kopie herunterladen…** und **Remoteadresse kopieren** (ohne Passwort darin).
- Eine Remotedatei, die Sie auf einen anderen Ordner desselben Speicherorts ziehen, wird verschoben; Dateien, die Sie aus dem Explorer auf einen Remoteordner ziehen, werden als Kopien hochgeladen, mit Rückfrage bei einem schon vorhandenen Namen (Ersetzen, Beide behalten oder Überspringen).
- Die Suche der Seitenleiste funktioniert auch in Remoteordnern: Dateinamen werden auch in noch nicht geöffneten Ordnern gesucht (höchstens 200 Ordner, und Sie können sie abbrechen); Inhalte werden nur in bereits heruntergeladenen Dateien durchsucht, bis Sie **Den Inhalt des ganzen Remoteordners durchsuchen…** wählen – das lädt den Rest zum Durchsuchen herunter und sagt Ihnen bei vielen Dateien vorher ungefähr, wie viel das ist.
- **Schnell öffnen** (Ctrl+P) bietet in einem Remoteordner dessen Dateien aus den bereits geöffneten Ordnern an, ohne den Server erneut zu fragen.

---

## 9. Häufige Fragen

**Bilder werden nicht angezeigt**

- Lokale Bilder: Prüfen Sie, ob der Pfad relativ zum Ordner des Dokuments stimmt; solange das Dokument nicht gespeichert ist, beziehen sich relative Pfade auf das „Standard-Bilderstammverzeichnis“
- Webbilder: Prüfen Sie, ob sich die Adresse im Browser öffnen lässt

**Der Bild-Upload schlägt fehl**

- Probieren Sie zuerst **Upload testen** auf der Konfigurationsseite und lesen Sie die Fehlermeldung
- Stellen Sie sicher, dass der Schalter „Aktivieren“ der Konfiguration an ist und dass sie unter **Einstellungen → Bild → Hochladen mit** ausgewählt ist
- S3: Prüfen Sie Endpunkt, Region, Berechtigungen der Schlüssel und die Einstellung für öffentlichen Lesezugriff des Buckets; bei einer gespeicherten Verbindung verwenden Sie **Bearbeiten → Verbindung testen** unter **Einstellungen → Cloudspeicher**
- WebDAV: Heißt es, der Ordner sei nicht gefunden worden, prüfen Sie, ob die Adresse der Verbindung mit dem Namen des freigegebenen Ordners und `/` endet (zum Beispiel `https://nas:5006/share/`); lehnt der Server Anfragen vorerst ab, versuchen Sie es nach der genannten Zeit erneut
- Heißt es, der Cloudspeicher dieses Uploads sei nicht mehr gespeichert: Die Verbindung wurde unter **Einstellungen → Cloudspeicher** entfernt; wählen Sie in der Upload-Konfiguration eine andere
- PowerShell: Stellen Sie sicher, dass die letzte Ausgabe des Skripts die Adresse ist; Sie können `Upload-Image 'C:\某张图片.png'` zuerst von Hand in einem PowerShell-Fenster ausführen und sich die Ausgabe ansehen

**Lange Dokumente öffnen sich langsam oder sehen falsch aus**

- Ein langes Dokument wird schrittweise dargestellt: Es öffnet sich an der Stelle, an der Sie aufgehört haben, und der Rest wird im Hintergrund gezeichnet. Sieht beim Öffnen etwas falsch aus, schalten Sie **Einstellungen → Editor → Lange Dokumente schrittweise darstellen** aus, damit alles auf einmal dargestellt wird
- **Layout langer Dokumente vorausberechnen (experimentell)** (auf derselben Seite): Die Bildlaufleiste und Sprünge aus der Gliederung sind in langen Dokumenten genauer

**Ein Problem melden**

Verwenden Sie die Feedback-Einträge im Menü **Hilfe** (auch über die Schaltfläche **Feedback senden** unter **Einstellungen → Über**). Geben Sie die Versionsnummer und die Schritte zum Nachstellen an: Die Version steht auf der Seite **Einstellungen → Über**; klicken Sie dort auf **Protokollordner öffnen** und hängen Sie die Datei `debug.log` daraus an. Das Protokoll bleibt auf Ihrem Computer und wird nie automatisch hochgeladen.

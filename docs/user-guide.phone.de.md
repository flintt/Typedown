# Anleitung: An Handy senden

Typedown kann das Markdown-Dokument, das Sie gerade bearbeiten, zum Lesen an Ihr Handy senden. Der PC übernimmt den Satz (Formeln, Mermaid und andere Diagramme, Code-Hervorhebung), das Handy zeigt nur das Ergebnis an. Was Sie dort lesen, entspricht also einem Export vom PC, und nach dem Empfang funktioniert es auch offline. Die Handy-App zeigt Dokumente nur an; bearbeiten kann sie nicht.

Die Handy-App gibt es derzeit nur auf Englisch und Chinesisch, daher sind ihre Schaltflächen hier auf Englisch angegeben.

## Vorbereitung

1. Installieren Sie die App **Typeleaf Markdown** auf dem Handy (Android 8.0 oder neuer). Wo es sie gibt (Google Play oder direkt als APK): https://typeleaf.uk/phone
2. Öffnen Sie Typedown auf dem PC und wählen Sie **Datei → Exportieren → Auf dem Handy lesen…**. Ist noch kein Handy hinzugefügt, wechselt das Fenster direkt zu **Handy hinzufügen** und zeigt einen QR-Code (ein kleiner darunter öffnet nur die Download-Seite der App; zum Koppeln ist er nicht gedacht). Sind schon Handys hinzugefügt, listet es zuerst diese auf; **Handy hinzufügen** zeigt den QR-Code.
3. Wählen Sie in der Handy-App **Scan pairing code** (Kopplungscode scannen) und scannen Sie den QR-Code des PCs. Sobald das Handy meldet, dass der PC hinzugefügt ist, und das Fenster am PC anzeigt, dass ein Handy hinzugefügt wurde, ist alles bereit.

Der QR-Code ist der Schlüssel zum Postfach dieses PCs: Er wird nach etwa einer Minute ausgeblendet (**Neuen QR-Code anzeigen** zeigt einen anderen) und gilt einmal, für 10 Minuten. Machen Sie keinen Screenshot davon und schicken Sie ihn niemandem. QR-Code und Kopplungscode werden nur einzeln angezeigt, der Link darunter wechselt zwischen ihnen; **Abbrechen** führt zurück zur Liste der Handys.

### Wenn das Handy den Code nicht scannen kann

- **Kopplungscode**: Wählen Sie im Fenster **Auf dem Handy lesen…** am PC **Kein Scannen möglich? Kopplungscode verwenden**; statt des QR-Codes erscheinen dann 8 Buchstaben, etwa `KQPM-TXRD` (**Stattdessen den QR-Code verwenden** wechselt zurück). Wählen Sie auf dem Handy **Enter pairing code** (Kopplungscode eingeben) und tippen Sie sie ein (Groß- und Kleinschreibung egal, der Bindestrich ist optional). Ein Kopplungscode gilt einmal, für 10 Minuten; schon eine falsche Eingabe verbraucht ihn, und Sie holen sich am PC einen neuen. Lassen Sie das Fenster am PC während des Koppelns offen.
- **Paste pairing text** (Kopplungstext einfügen): Der Text des QR-Codes kann auch auf anderem Weg aufs Handy gelangen und dort mit **Paste pairing text** eingefügt werden.

Ein PC kann mehrere Handys hinzufügen und ein Handy mehrere PCs (bis zu 8 Geräte pro Postfach, den PC mitgezählt). Mit dem Stift neben einem Handy in der Liste geben Sie ihm einen Namen (er wird nur auf diesem PC gespeichert).

### Über Ihren eigenen Cloudspeicher senden

Statt über das standardmäßige Relay können Sie über Ihren eigenen WebDAV-Speicher (Nextcloud, ein NAS, Jianguoyun …) oder einen S3-kompatiblen Speicher (Cloudflare R2, MinIO, Aliyun OSS, Tencent COS …) senden:

1. Wählen Sie unter **Einstellungen → Cloudspeicher** **Cloudspeicher hinzufügen…**, geben Sie einen Namen, die Adresse, den Benutzernamen und das Kennwort ein (bei S3: Endpunkt, Region und Zugriffsschlüssel), wählen Sie **Verbindung testen** und dann **Speichern**. Kennwörter und Schlüssel werden auf diesem PC für Ihr Windows-Konto verschlüsselt abgelegt; entfernen Sie auf dieser Seite eine Verbindung, wird auf dem Speicher nichts gelöscht.
2. Wählen Sie in **Auf dem Handy lesen…** oben **Ändern…**, wählen Sie unter **Wohin Dokumente gehen** diesen Speicher, geben Sie den Ordner für das Postfach der Handys an (bei S3 auch den Bucket) – eigene Zugangsdaten für die Handys sind empfehlenswert – und wählen Sie **Speichern und verwenden**. Ist noch kein Speicher hinzugefügt, öffnet **Cloudspeicher hinzufügen…** die Einstellungsseite, und mit **Zurück zum Lesen auf dem Handy** geht es weiter, sobald er hinzugefügt ist.
3. Beim Hinzufügen eines Handys legen Sie zuerst eine Passphrase für den QR-Code fest (mindestens 6 Zeichen) und wählen dann **QR-Code anzeigen**; nach dem Scannen geben Sie auf dem Handy dieselbe Passphrase ein. Der Code ist sehr dicht: Kann das Handy ihn nicht lesen, füllt **Größer anzeigen** (oder ein Klick auf den Code) das ganze Fenster damit; ein Klick irgendwohin oder Esc schließt die Vergrößerung.

Manche Dienste begrenzen die Zahl der Anfragen (kostenlose Jianguoyun-Konten etwa 600 in 30 Minuten) und antworten darüber hinaus eine Weile mit 503. Der PC sucht nur, solange ein QR-Code oder Kopplungscode angezeigt wird, alle 5 Sekunden nach einem neuen Handy; bei 503 hört er damit auf, nennt oben im Fenster den Grund, und ein paar Minuten später geht es wieder.

## Senden

- Wählen Sie bei geöffnetem Dokument **Datei → Exportieren → An Handy senden** oder das Handy-Symbol in der Statusleiste (während des Sendens wird es zu einem Ring). Eine Karte oben rechts zeigt an, dass gesendet wird, und danach das Ergebnis.
- Wird dasselbe Dokument erneut gesendet, wird es auf dem Handy aktualisiert; die vorherige Fassung bleibt erhalten (**Previous version** (Vorherige Version) im Menü des Dokuments).
- **Bilder**: Bilder neben dem Dokument und an anderen Orten auf diesem PC werden mitgeschickt (höchstens 8 MB pro Bild, insgesamt etwa 9 MB; was darüber hinausgeht, bleibt weg, und das Ergebnis weist darauf hin). Bilder aus dem Web werden nicht mitgepackt, und das Handy lädt sie erst, wenn Sie im Menü des Lesers **Load web pictures** (Webbilder laden) wählen.
- **Ein neues, nicht gespeichertes Dokument** lässt sich ebenfalls senden; solange es geöffnet bleibt, aktualisiert erneutes Senden dasselbe Dokument.

### Mehrere auf einmal

- **In den Bearbeitungsbereich ziehen**: Ziehen Sie eine oder mehrere Markdown- oder Textdateien (oder einen Ordner: die Dateien direkt darin) aus dem Datei-Explorer oder der Seitenleiste in den Bearbeitungsbereich. Darauf erscheinen zwei Flächen, **Öffnen** und ein Streifen **An Handy senden** am unteren Rand; die Fläche unter dem Mauszeiger ist hervorgehoben. Auf **An Handy senden** abgelegt, kommen die Dateien zuerst auf eine Karte, nie direkt aufs Handy; auf **Öffnen** abgelegt, werden sie wie bisher geöffnet.
- **Mehrere in der Seitenleiste**: Ctrl+Klick markiert Dateien einzeln, Shift+Klick eine ganze Reihe; klicken Sie mit der rechten Maustaste auf eine davon und wählen Sie **n Dokumente an Handy senden…**.
- **Die Karte**: jedes Dokument mit Name und Größe. Jedes wird zuerst geprüft (gesetzt, Bilder gepackt), und Senden ist bereit, sobald alle so weit sind; eines, das nicht gesendet werden kann, ist ausgegraut, mit dem Grund (zu groß, nicht lesbar, über der Größengrenze pro Dokument oder der heutigen Anzahl). Über das Relay steht dort auch, wie viele davon gesendet werden können. Ein Dokument mit ungespeicherten Änderungen geht so, wie es im Editor steht. Bei zwei oder mehr Handys haken Sie die an, an die gesendet werden soll. Wählen Sie **n senden**.
- **Während des Sendens**: Die Dokumente werden im Hintergrund gesetzt und nacheinander gesendet, ohne Tabwechsel, und Sie bearbeiten weiter. Die Statusleiste zeigt „Wird gesendet: 2/5“ neben dem Handy-Symbol, mit einer Schaltfläche zum Abbrechen. Danach listet ein Hinweis jedes Ergebnis auf; **Nicht gesendete erneut senden (n)** sendet den Rest. Wird während des Sendens das letzte Fenster geschlossen, fragt die App zuerst: weiter senden oder abbrechen und schließen.
- Bis zu 20 auf einmal: Werden mehr als 20 abgelegt, wird keines gesendet; legen Sie sie also in kleineren Gruppen ab. Dateien, die weder Markdown noch Text sind, bleiben außen vor.

## Empfangen und Lesen auf dem Handy

- **Empfangen**: Das Handy sucht nach neuen Dokumenten, wenn Sie die App öffnen oder zu ihr zurückkehren und wenn Sie die Liste herunterziehen.
- **Die Liste**: Neueste zuerst, Favoriten oben; durchsuchbar nach Titeln, PCs, Dateinamen und Text; zum Löschen nach links wischen (mit **Undo** (Rückgängig)); das Menü jedes Dokuments enthält **Favourite** (Favorit), **Previous version** (Vorherige Version), **Share Markdown** (Markdown teilen) und **Delete** (Löschen).
- **Lesen**: Die Leiste verschwindet, wenn Sie nach unten lesen, und kommt zurück, wenn Sie nach oben scrollen oder auf den Text tippen; sie enthält das Inhaltsverzeichnis und ein Menü. In den Leseeinstellungen legen Sie Schriftgröße, Zeilenabstand und Design fest (System, hell, dunkel, Sepia). Tippen Sie auf ein Bild, um es im Vollbild zu sehen, und zoomen Sie mit zwei Fingern; Weblinks öffnen sich im Browser des Handys. Ein Dokument öffnet sich dort, wo Sie aufgehört haben.

## Datenschutz und Sicherheit

- Dokumente werden auf dem PC mit einem zufällig erzeugten Schlüssel verschlüsselt (AES-256-GCM) und laufen über das Typeleaf-Relay, das nur den Geheimtext speichert und ihn nicht lesen kann; ein Konto ist nicht nötig.
- Das Relay löscht den Geheimtext, sobald alle gekoppelten Handys den Empfang bestätigt haben. Im kostenlosen Kontingent bleiben nicht abgeholte Dokumente höchstens 3 Tage gespeichert.
- Schlüssel, Tokens und Dokumente bleiben auf dem PC und dem Handy; die Daten auf dem Handy sind von Systemsicherungen ausgenommen. Die Funktion **App lock** (App-Sperre) der Handy-App verlangt beim Öffnen die Displaysperre des Handys und verbirgt den Inhalt in den zuletzt verwendeten Apps und auf Screenshots.

## Entfernen und erneut hinzufügen

- **Ein Handy am PC entfernen**: Wählen Sie in **Auf dem Handy lesen…** daneben **Entfernen**. Der PC wechselt den Schlüssel und sendet den neuen an die übrigen Handys; das entfernte Handy kann nichts mehr lesen, was danach gesendet wird. Seine Liste meldet, dass der PC es entfernt hat; scannen Sie einen neuen Code, um es wieder hinzuzufügen.
- **Einen PC auf dem Handy entfernen**: **Settings → PCs → Remove** (Einstellungen → PCs → Entfernen): Das Handy empfängt nichts mehr von diesem PC.

## Kontingente

- **Kostenlos**: Ein Postfach fasst bis zu 5 MB noch nicht Abgeholtes, aufbewahrt bis zu 3 Tage; ein Dokument (samt Bildern) darf verschlüsselt bis zu 2 MB groß sein; bis zu 20 Dokumente pro Tag.
- Das sind die kostenlosen Kontingente; eine Ausgabe mit größeren Kontingenten beschreibt sie in ihrer eigenen Anleitung.
- Senden und Empfangen brauchen eine Netzverbindung; das Lesen bereits empfangener Dokumente nicht.

## Fehlerbehebung

- **Der Code ist verbraucht oder abgelaufen**: Wählen Sie am PC **Neuen QR-Code anzeigen** oder **Neuen Code holen**.
- **Der Speicher lehnt Anfragen vorerst ab (503)**: Wahrscheinlich wurden mehr Anfragen gestellt, als der Dienst zulässt; versuchen Sie es in ein paar Minuten erneut.
- **Das Handy meldet, dass ein PC es entfernt hat**: Zeigen Sie an diesem PC erneut einen QR-Code an und scannen Sie ihn.
- **Es kommt nichts an**: Ziehen Sie die Liste herunter, um erneut zu prüfen. Kommt immer noch nichts an, prüfen Sie, ob der PC das Senden bestätigt hat und ob dieses Handy am PC noch in **Auf dem Handy lesen…** aufgeführt ist.
- **Das Handy meldet, dass einige Dokumente ein App-Update brauchen**: Der PC hat ein neueres Format verwendet; aktualisieren Sie die Handy-App.
- **Der PC meldet nach dem Entfernen eines Handys, dass er einen Schlüsselwechsel abschließt**: Der neue Schlüssel konnte noch nicht gesendet werden; das Senden wartet, bis das geschehen ist, und es wird erneut versucht, sobald eine Verbindung besteht.
- **Der PC meldet, dass seine Kopplung verloren ist, und bietet einen Neuanfang an**: Der auf diesem PC gespeicherte Postfachschlüssel lässt sich nicht lesen; fügen Sie nach **Neu beginnen** Ihre Handys erneut hinzu.

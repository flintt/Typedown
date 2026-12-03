# Anleitung: An Handy senden

Typedown kann das Markdown-Dokument, das Sie gerade bearbeiten, zum Lesen an Ihr Handy senden. Der PC übernimmt den Satz (Formeln, Mermaid und andere Diagramme, Code-Hervorhebung), das Handy zeigt nur das Ergebnis an. Was Sie dort lesen, entspricht also einem Export vom PC, und nach dem Empfang funktioniert es auch offline. Die Handy-App zeigt Dokumente nur an; bearbeiten kann sie nicht.

Die Handy-App gibt es derzeit nur auf Englisch und Chinesisch, daher sind ihre Schaltflächen hier auf Englisch angegeben.

## Vorbereitung

1. Installieren Sie die App **Typeleaf Markdown** auf dem Handy (Android 8.0 oder neuer). Wo es sie gibt (Google Play oder direkt als APK): https://typeleaf.uk/phone
2. Öffnen Sie Typedown auf dem PC und wählen Sie **Datei → Exportieren → Auf dem Handy lesen…**: Ein Fenster zeigt einen QR-Code.
3. Wählen Sie in der Handy-App **Scan pairing code** (Kopplungscode scannen) und scannen Sie den QR-Code des PCs. Sobald das Handy meldet, dass der PC hinzugefügt ist, und das Fenster am PC anzeigt, dass ein Handy hinzugefügt wurde, ist alles bereit.

Der QR-Code ist der Schlüssel zum Postfach dieses PCs: Er wird nach etwa einer Minute ausgeblendet (**Neuer Code** zeigt ihn wieder an) und gilt einmal, für 10 Minuten. Machen Sie keinen Screenshot davon und schicken Sie ihn niemandem.

### Wenn das Handy den Code nicht scannen kann

- **Kopplungscode**: Wählen Sie im Fenster **Auf dem Handy lesen…** am PC **Kein Scannen möglich? Kopplungscode verwenden**; das Fenster zeigt 8 Buchstaben (etwa `KQPM-TXRD`). Wählen Sie auf dem Handy **Enter pairing code** (Kopplungscode eingeben) und tippen Sie sie ein (Groß- und Kleinschreibung egal, der Bindestrich ist optional). Ein Kopplungscode gilt einmal, für 10 Minuten; schon eine falsche Eingabe verbraucht ihn, und Sie holen sich am PC einen neuen. Lassen Sie das Fenster am PC während des Koppelns offen.
- **Paste pairing text** (Kopplungstext einfügen): Der Text des QR-Codes kann auch auf anderem Weg aufs Handy gelangen und dort mit **Paste pairing text** eingefügt werden.

Ein PC kann mehrere Handys hinzufügen und ein Handy mehrere PCs (bis zu 8 Geräte pro Postfach, den PC mitgezählt).

## Senden

- Wählen Sie bei geöffnetem Dokument **Datei → Exportieren → An Handy senden** oder das Handy-Symbol in der Statusleiste (während des Sendens wird es zu einem Ring). Eine Karte oben rechts zeigt an, dass gesendet wird, und danach das Ergebnis.
- Wird dasselbe Dokument erneut gesendet, wird es auf dem Handy aktualisiert; die vorherige Fassung bleibt erhalten (**Previous version** (Vorherige Version) im Menü des Dokuments).
- **Bilder**: Bilder neben dem Dokument und an anderen Orten auf diesem PC werden mitgeschickt (höchstens 8 MB pro Bild, insgesamt etwa 9 MB; was darüber hinausgeht, bleibt weg, und das Ergebnis weist darauf hin). Bilder aus dem Web werden nicht mitgepackt, und das Handy lädt sie erst, wenn Sie im Menü des Lesers **Load web pictures** (Webbilder laden) wählen.
- **Ein neues, nicht gespeichertes Dokument** lässt sich ebenfalls senden; solange es geöffnet bleibt, aktualisiert erneutes Senden dasselbe Dokument.

## Empfangen und Lesen auf dem Handy

- **Empfangen**: Das Handy sucht nach neuen Dokumenten, wenn Sie die App öffnen oder zu ihr zurückkehren und wenn Sie die Liste herunterziehen.
- **Die Liste**: Neueste zuerst, Favoriten oben; durchsuchbar nach Titeln, PCs, Dateinamen und Text; zum Löschen nach links wischen (mit **Undo** (Rückgängig)); das Menü jedes Dokuments enthält **Favourite** (Favorit), **Previous version** (Vorherige Version), **Share Markdown** (Markdown teilen) und **Delete** (Löschen).
- **Lesen**: Die Leiste verschwindet, wenn Sie nach unten lesen, und kommt zurück, wenn Sie nach oben scrollen oder auf den Text tippen; sie enthält das Inhaltsverzeichnis und ein Menü. In den Leseeinstellungen legen Sie Schriftgröße, Zeilenabstand und Design fest (System, hell, dunkel, Sepia). Tippen Sie auf ein Bild, um es im Vollbild zu sehen, und zoomen Sie mit zwei Fingern; Weblinks öffnen sich im Browser des Handys. Ein Dokument öffnet sich dort, wo Sie aufgehört haben.

## Datenschutz und Sicherheit

- Dokumente werden auf dem PC mit einem zufällig erzeugten Schlüssel verschlüsselt (AES-256-GCM) und laufen über das Typeleaf-Relay, das nur den Geheimtext speichert und ihn nicht lesen kann; ein Konto ist nicht nötig.
- Das Relay löscht den Geheimtext, sobald alle Handys ihn abgeholt haben; nicht Abgeholtes wird je nach Kontingent nach 3 bis 15 Tagen gelöscht.
- Schlüssel, Tokens und Dokumente bleiben auf dem PC und dem Handy; die Daten auf dem Handy sind von Systemsicherungen ausgenommen. Die Funktion **App lock** (App-Sperre) der Handy-App verlangt beim Öffnen die Displaysperre des Handys und verbirgt den Inhalt in den zuletzt verwendeten Apps und auf Screenshots.

## Entfernen und erneut hinzufügen

- **Ein Handy am PC entfernen**: Wählen Sie in **Auf dem Handy lesen…** daneben **Entfernen**. Der PC wechselt den Schlüssel und sendet den neuen an die übrigen Handys; das entfernte Handy kann nichts mehr lesen, was danach gesendet wird. Seine Liste meldet, dass der PC es entfernt hat; scannen Sie einen neuen Code, um es wieder hinzuzufügen.
- **Einen PC auf dem Handy entfernen**: **Settings → PCs → Remove** (Einstellungen → PCs → Entfernen): Das Handy empfängt nichts mehr von diesem PC.

## Kontingente

- **Kostenlos**: Ein Postfach fasst bis zu 5 MB noch nicht Abgeholtes, aufbewahrt bis zu 3 Tage; ein Dokument (samt Bildern) darf verschlüsselt bis zu 2 MB groß sein; bis zu 20 Dokumente pro Tag. Auch Typedown-Nutzer können diese Stufe verwenden.
- **Pro**: 25 MB, 7 Tage aufbewahrt; ein Dokument bis zu 10 MB; bis zu 100 pro Tag.
- **Store Plus** (demnächst): 50 MB, 15 Tage aufbewahrt; ein Dokument bis zu 25 MB; bis zu 200 pro Tag.
- **Während der Testphase** (bis Ende 2026) gilt für alle mindestens das Pro-Kontingent.
- Senden und Empfangen brauchen eine Netzverbindung; das Lesen bereits empfangener Dokumente nicht.

## Fehlerbehebung

- **Der Code ist verbraucht oder abgelaufen**: Zeigen Sie am PC einen neuen QR-Code an oder holen Sie sich einen neuen Kopplungscode.
- **Das Handy meldet, dass ein PC es entfernt hat**: Zeigen Sie an diesem PC erneut einen QR-Code an und scannen Sie ihn.
- **Es kommt nichts an**: Ziehen Sie die Liste herunter, um erneut zu prüfen. Kommt immer noch nichts an, prüfen Sie, ob der PC das Senden bestätigt hat und ob dieses Handy am PC noch in **Auf dem Handy lesen…** aufgeführt ist.
- **Das Handy meldet, dass einige Dokumente ein App-Update brauchen**: Der PC hat ein neueres Format verwendet; aktualisieren Sie die Handy-App.
- **Der PC meldet nach dem Entfernen eines Handys, dass er einen Schlüsselwechsel abschließt**: Der neue Schlüssel konnte noch nicht gesendet werden; das Senden wartet, bis das geschehen ist, und es wird erneut versucht, sobald eine Verbindung besteht.
- **Der PC meldet, dass seine Kopplung verloren ist, und bietet einen Neuanfang an**: Der auf diesem PC gespeicherte Postfachschlüssel lässt sich nicht lesen; fügen Sie nach **Neu beginnen** Ihre Handys erneut hinzu.

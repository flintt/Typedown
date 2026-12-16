# Handleiding Naar telefoon sturen

Typedown kan het Markdown-document dat je bewerkt naar je telefoon sturen om het daar te lezen. De pc verzorgt de opmaak (formules, Mermaid en andere diagrammen, codemarkering) en de telefoon toont alleen het resultaat. Wat je daar leest, komt dus overeen met een export vanaf de pc, en na ontvangst werkt het ook offline. De telefoonapp is alleen om te lezen; bewerken kan er niet.

De telefoonapp is voorlopig alleen in het Engels en Chinees beschikbaar, daarom staan de knoppen ervan hier in het Engels.

## Voorbereiden

1. Installeer de app **Typeleaf Markdown** op de telefoon (Android 8.0 of nieuwer). Waar je hem krijgt (Google Play of direct de APK): https://typeleaf.uk/phone
2. Open Typedown op de pc en kies **Bestand → Exporteren → Lezen op telefoon…**. Is er nog geen telefoon toegevoegd, dan gaat het venster meteen naar **Telefoon toevoegen** en toont het een QR-code (een kleine eronder opent alleen de downloadpagina van de app; die is niet om te koppelen). Zijn er al telefoons toegevoegd, dan staan die eerst in een lijst; **Telefoon toevoegen** toont de QR-code.
3. Kies in de telefoonapp **Scan pairing code** (Koppelcode scannen) en scan de QR-code van de pc. Zodra de telefoon meldt dat de pc is toegevoegd en het venster op de pc laat zien dat er een telefoon is toegevoegd, ben je klaar.

De QR-code is de sleutel tot de inbox van deze pc: hij verdwijnt na ongeveer een minuut (**Nieuwe QR-code tonen** toont een andere) en werkt één keer, 10 minuten lang. Maak er geen schermafbeelding van en stuur hem naar niemand. De QR-code en de koppelcode worden niet tegelijk getoond; de link eronder wisselt tussen de twee. **Annuleren** gaat terug naar de lijst met telefoons.

### Als de telefoon de code niet kan scannen

- **Koppelcode**: kies in het venster **Lezen op telefoon…** op de pc **Kun je niet scannen? Gebruik een koppelcode**; in plaats van de QR-code verschijnen 8 letters, zoals `KQPM-TXRD` (**In plaats daarvan de QR-code gebruiken** gaat terug). Kies op de telefoon **Enter pairing code** (Koppelcode invoeren) en typ ze in (hoofd- of kleine letters maakt niet uit; het streepje mag je weglaten). Een koppelcode werkt één keer, 10 minuten lang; één verkeerde poging maakt hem ongeldig, en dan haal je op de pc een nieuwe. Houd het venster op de pc open tijdens het koppelen.
- **Paste pairing text** (Koppeltekst plakken): de tekst van de QR-code kan ook op een andere manier op de telefoon komen en daar worden geplakt met **Paste pairing text**.

Een pc kan meerdere telefoons toevoegen en een telefoon meerdere pc's (maximaal 8 apparaten per inbox, de pc meegerekend). Met het potlood naast een telefoon in de lijst geef je hem een naam (alleen op deze pc bewaard).

### Versturen via je eigen cloudopslag

In plaats van de standaardrelay kun je je eigen WebDAV-opslag (Nextcloud, een NAS, Jianguoyun …) of S3-compatibele opslag (Cloudflare R2, MinIO, Aliyun OSS, Tencent COS …) gebruiken:

1. Kies in **Instellingen → Cloudopslag** **Cloudopslag toevoegen…**, vul een naam, het adres, de gebruikersnaam en het wachtwoord in (bij S3: het eindpunt, de regio en de toegangssleutel), kies **Verbinding testen** en daarna **Opslaan**. Wachtwoorden en sleutels worden op deze pc bewaard, versleuteld voor je Windows-account; als je op die pagina een verbinding verwijdert, wordt er niets op de opslag gewist.
2. Kies in **Lezen op telefoon…** bovenaan **Wijzigen…**, kies die opslag onder **Waar documenten heen gaan**, geef de map voor de inbox van de telefoons op (bij S3 ook de bucket) – andere inloggegevens voor de telefoons worden aangeraden – en kies **Opslaan en gebruiken**. Is er nog geen opslag toegevoegd, dan opent **Cloudopslag toevoegen…** de instellingenpagina, en met **Terug naar Lezen op telefoon** ga je verder zodra die is toegevoegd.
3. Bij het toevoegen van een telefoon wordt eerst een wachtzin voor de QR-code gevraagd (minstens 6 tekens), daarna kies je **QR-code tonen**; na het scannen typ je dezelfde wachtzin op de telefoon. De code is erg dicht: kan de telefoon hem niet lezen, dan vult **Groter tonen** (of een klik op de code) het hele venster ermee; een klik ergens of Esc sluit hem.

Sommige diensten beperken het aantal verzoeken (gratis Jianguoyun-accounts ongeveer 600 per 30 minuten) en antwoorden daarboven een tijdje met 503. De pc kijkt elke 5 seconden of er een nieuwe telefoon is, alleen zolang er een QR-code of koppelcode wordt getoond; krijgt hij 503, dan stopt hij, zegt bovenaan het venster waarom, en een paar minuten later werkt het weer.

## Versturen

- Kies met het document open **Bestand → Exporteren → Naar telefoon sturen**, of het telefoonpictogram in de statusbalk (tijdens het versturen wordt het een ring). Een kaart rechtsboven meldt dat er wordt verstuurd en toont daarna het resultaat.
- Stuur je hetzelfde document opnieuw, dan wordt het op de telefoon bijgewerkt; de vorige versie blijft bewaard (**Previous version** (Vorige versie) in het menu van het document).
- **Afbeeldingen**: afbeeldingen naast het document en elders op deze pc gaan mee (elk maximaal 8 MB, samen ongeveer 9 MB; wat daarboven komt, blijft achter en het resultaat meldt dat). Webafbeeldingen worden niet meegestuurd, en de telefoon laadt ze pas als je in het menu van de lezer **Load web pictures** (Webafbeeldingen laden) kiest.
- **Een nieuw, niet-opgeslagen document** kun je ook versturen; stuur je het opnieuw terwijl het open blijft, dan wordt hetzelfde document bijgewerkt.

### Meerdere tegelijk

- **Naar het bewerkingsgebied slepen**: sleep een of meer Markdown- of tekstbestanden (of een map: de bestanden die er direct in staan) vanuit Verkenner of de zijbalk naar het bewerkingsgebied. Daarop verschijnen twee vlakken, **Openen** en onderaan een strook **Naar telefoon sturen**; het vlak onder de aanwijzer licht op. Zet je ze neer op **Naar telefoon sturen**, dan gaan de bestanden eerst naar een kaart, nooit meteen naar de telefoon; zet je ze neer op **Openen**, dan worden ze geopend zoals altijd.
- **Meerdere in de zijbalk**: Ctrl+klik selecteert bestanden een voor een, Shift+klik een reeks; klik met de rechtermuisknop op een ervan en kies **n documenten naar telefoon sturen…**.
- **De kaart**: elk document met zijn naam en grootte. Elk wordt eerst gecontroleerd (opgemaakt, afbeeldingen ingepakt), en versturen kan zodra ze allemaal klaar zijn; een document dat niet mee kan, is grijs met de reden (te groot, kan niet worden gelezen, boven de limiet per document of het aantal van vandaag). Via de relay staat er ook hoeveel ervan kunnen worden verstuurd. Een document met niet-opgeslagen wijzigingen gaat zoals het in de editor staat. Met twee telefoons of meer vink je aan naar welke het gaat. Kies **n versturen**.
- **Tijdens het versturen**: de documenten worden op de achtergrond een voor een opgemaakt en verstuurd, zonder van tabblad te wisselen, en je kunt gewoon verder bewerken. De statusbalk toont naast het telefoonpictogram ‘Bezig met verzenden: 2/5’, met een knop om te stoppen. Als het klaar is, somt een melding elk resultaat op; **Niet-verstuurde opnieuw proberen (n)** verstuurt de rest. Sluit je tijdens het versturen het laatste venster, dan wordt eerst gevraagd: doorgaan met versturen, of stoppen en sluiten.
- Maximaal 20 tegelijk: zet je er meer dan 20 neer, dan wordt er geen enkele verstuurd, dus zet ze in kleinere groepen neer. Bestanden die geen Markdown of tekst zijn, blijven achter.

## Ontvangen en lezen op de telefoon

- **Ontvangen**: de telefoon kijkt of er nieuwe documenten zijn als je de app opent of ernaar terugkeert, en als je de lijst omlaag trekt.
- **De lijst**: nieuwste eerst, favorieten bovenaan; zoek in titels, pc's, bestandsnamen en tekst; veeg naar links om te verwijderen (met **Undo** (Ongedaan maken)); het menu van elk document bevat **Favourite** (Favoriet), **Previous version** (Vorige versie), **Share Markdown** (Markdown delen) en **Delete** (Verwijderen).
- **Lezen**: de balk schuift weg als je omlaag leest en komt terug als je omhoog scrolt of op de tekst tikt; hij bevat de inhoudsopgave en een menu. In de leesinstellingen kies je tekstgrootte, regelafstand en thema (systeem, licht, donker, sepia). Tik op een afbeelding om die schermvullend te zien en knijp om te zoomen; weblinks openen in de browser van de telefoon. Een document opent waar je was gebleven.

## Privacy en beveiliging

- Documenten worden op de pc versleuteld met een willekeurig gemaakte sleutel (AES-256-GCM) en gaan via de Typeleaf-relay, die alleen versleutelde gegevens bewaart en die niet kan lezen; je hoeft geen account aan te maken.
- De relay verwijdert de versleutelde gegevens zodra alle gekoppelde telefoons de ontvangst hebben bevestigd. Bij gebruik van het gratis quotum worden niet-opgehaalde documenten maximaal 3 dagen bewaard.
- Sleutels, tokens en documenten blijven op de pc en de telefoon; de gegevens op de telefoon worden niet meegenomen in systeemback-ups. De optie **App lock** (App-vergrendeling) van de telefoonapp vraagt bij het openen om de schermvergrendeling van de telefoon en verbergt de inhoud in recente apps en op schermafbeeldingen.

## Verwijderen en opnieuw toevoegen

- **Een telefoon verwijderen op de pc**: kies **Verwijderen** ernaast in **Lezen op telefoon…**. De pc wisselt de sleutel en stuurt de nieuwe naar de andere telefoons; de verwijderde telefoon kan niets meer lezen wat daarna wordt verstuurd. Zijn lijst meldt dat de pc hem heeft verwijderd; scan een nieuwe code om hem opnieuw toe te voegen.
- **Een pc verwijderen op de telefoon**: **Settings → PCs → Remove** (Instellingen → Pc's → Verwijderen): de telefoon ontvangt niets meer van die pc.

## Limieten

- **Gratis**: een inbox bevat tot 5 MB nog niet opgehaalde gegevens, tot 3 dagen bewaard; een document (met afbeeldingen) mag versleuteld tot 2 MB zijn; tot 20 documenten per dag.
- Dit zijn de gratis limieten; een editie met grotere limieten beschrijft die in haar eigen handleiding.
- Versturen en ontvangen hebben een netwerk nodig; lezen wat al binnen is niet.

## Problemen oplossen

- **De code is al gebruikt of verlopen**: kies op de pc **Nieuwe QR-code tonen** of **Nieuwe code**.
- **De opslag weigert voorlopig verzoeken (503)**: waarschijnlijk te veel verzoeken voor de limiet van de dienst; probeer het over een paar minuten opnieuw.
- **De telefoon meldt dat een pc hem heeft verwijderd**: toon op die pc opnieuw een QR-code en scan die.
- **Er komt niets binnen**: trek de lijst omlaag om opnieuw te controleren; komt er nog steeds niets, controleer dan of de pc meldde dat het document is verstuurd en of deze telefoon nog in de lijst van **Lezen op telefoon…** op de pc staat.
- **De telefoon meldt dat sommige documenten een app-update nodig hebben**: de pc gebruikte een nieuwer formaat; werk de telefoonapp bij.
- **De pc meldt na het verwijderen van een telefoon dat hij een sleutelwissel afrondt**: de nieuwe sleutel kon nog niet worden verstuurd; versturen wacht tot dat gelukt is, en het wordt opnieuw geprobeerd zodra er verbinding is.
- **De pc meldt dat zijn koppeling verloren is en biedt aan opnieuw te beginnen**: de inboxsleutel die op deze pc is opgeslagen, kan niet worden gelezen; voeg na **Opnieuw beginnen** je telefoons opnieuw toe.

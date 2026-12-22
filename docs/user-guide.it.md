# Guida per l'utente di Typedown

Typedown è un editor Markdown WYSIWYG per Windows: mentre scrivi vedi la pagina già formattata, e ciò che viene salvato è un semplice file di testo `.md` che qualsiasi editor può aprire.

Questa guida riguarda la versione 1.4. I nomi dei menu e delle impostazioni sono indicati come compaiono nell'interfaccia italiana; puoi cambiare la lingua dell'interfaccia in **Impostazioni → Generale**.

- [1. Guida rapida](#1-guida-rapida)
- [2. Quattro modalità](#2-quattro-modalità)
- [3. Formattazione e scorciatoie](#3-formattazione-e-scorciatoie)
- [4. Immagini](#4-immagini)
- [5. Caricamento delle immagini](#5-caricamento-delle-immagini)
- [6. Temi](#6-temi)
- [7. Esportazione, stampa e condivisione](#7-esportazione-stampa-e-condivisione)
- [8. Cartelle remote (WebDAV / S3)](#8-cartelle-remote-webdav--s3)
- [9. Domande frequenti](#9-domande-frequenti)

---

## 1. Guida rapida

**Aprire un file**: File → Apri (Ctrl+O), oppure trascina un file `.md` nella finestra. Ogni documento ha la sua scheda; passi da una scheda all'altra con Ctrl+Tab / Ctrl+Shift+Tab e ne chiudi una con Ctrl+W. Anche la rotellina del mouse sopra la barra delle schede cambia scheda: dopo l'ultima ricomincia dalla prima; con **Impostazioni → Generale → La rotellina scorre le schede in modo circolare** disattivata si ferma a ciascuna estremità.

**Aprire una cartella**: File → Apri cartella. La barra laterale a sinistra (Ctrl+Shift+L la mostra o la nasconde; **Impostazioni → Aspetto → Barra laterale a destra** la sposta a destra) ha due pagine:

- **File**: i documenti della cartella. Un clic singolo mostra l'anteprima di un file (la scheda viene sostituita quando apri un altro file); un doppio clic lo apre davvero. La lente in cima alla barra laterale cerca in tutta la cartella (Ctrl+Shift+F): prima vengono elencati i nomi di file e cartelle, sotto Nomi dei file, poi, man mano che vengono trovati, i file il cui testo contiene le parole, sotto Contenuto. Un file che corrisponde sia per nome sia per testo compare una sola volta, sotto Nomi dei file, con l'indicazione "Corrisponde anche il contenuto". Nomi dei file ne mostra cinque finché non scegli Mostra tutti; l'intestazione di un gruppo lo comprime. Un clic su una cartella la mostra nell'albero File; un clic su un file lo apre e, se corrispondeva il testo, vi trova le parole. La ricerca guarda prima nella cartella del documento in primo piano, poi nella cartella mostrata dall'albero File; se il documento non è in quella cartella, i file accanto a esso sono elencati preceduti dal nome della loro cartella I due pulsanti a destra del nome della cartella, in cima al pannello laterale, creano un **Nuovo file** o una **Nuova cartella** in quella cartella; lo spazio libero sotto l’ultima riga dell’albero offre lo stesso con il clic destro.
- **Struttura**: i titoli del documento corrente; fai clic su una per saltarci. Mentre scrivi (anche in modalità sorgente) viene evidenziato il titolo in cui ti trovi

**Salvare**: Ctrl+S; Salva come è Ctrl+Shift+S. Al primo salvataggio di un nuovo documento, il nome di file proposto è il suo primo titolo di livello 1 (`# Titolo`). Le modifiche non salvate vengono salvate regolarmente in una copia di sicurezza e, se l'app si chiude inaspettatamente, vengono ripristinate alla successiva apertura. All'avvio successivo tornano automaticamente le schede che avevi aperto l'ultima volta. Chiudendo un documento con modifiche non salvate ti viene chiesto se salvarle; con **Impostazioni → Generale → Conserva le modifiche non salvate alla chiusura** attivata non viene chiesto nulla e i documenti non salvati tornano così com'erano, ancora contrassegnati come non salvati.

**Un file modificato da un altro programma**: viene ricaricato (**Ricarica automatica alle modifiche esterne**), dopo averlo chiesto (**Chiedi prima di ricaricare**). Se quest'ultima è disattivata, un documento senza modifiche tue non salvate viene caricato subito dal disco, senza finestre; con modifiche non salvate viene comunque chiesto prima, così non perdi nulla del tuo testo. Per caricare la versione su disco anche in quel caso, senza domande, attiva **Ricarica un file modificato su disco anche con modifiche non salvate** (disattivata per impostazione predefinita): le tue modifiche vengono conservate come copia, che Ctrl+Z riporta indietro. Quando la domanda compare e hai modifiche tue, nessuna delle due versioni va persa: **Mantieni la mia** è la scelta predefinita (Enter) e la versione su disco viene salvata come copia; con **Ricarica**, è la tua a essere salvata come copia e Ctrl+Z la riporta indietro. Le copie si trovano nella cartella Backup\Kept dei dati dell'app; la domanda mostra il percorso completo. Anche un salvataggio che trova il file modificato da un altro programma senza che la cosa sia stata notata (ad esempio perché **Ricarica automatica alle modifiche esterne** era disattivata in quel momento) chiede prima invece di sovrascriverlo, e il salvataggio automatico non scrive nulla finché la domanda è aperta. Un documento che riapri torna al punto in cui stavi modificando (**Ricorda la posizione del cursore**). Tutte e tre si trovano in **Impostazioni → Generale**.

**Codifiche dei file**: un file senza BOM viene letto nella codifica indicata dal suo contenuto: UTF-8, GBK / GB18030, Big5, Shift-JIS, EUC-KR, Windows-1251 / 1252, oppure UTF-16 senza marcatore. Un file che non può essere riletto esattamente non viene mai sovrascritto dal salvataggio automatico, e un salvataggio manuale chiede prima se salvarlo come UTF-8; la voce della codifica nella barra di stato lo riapre con un'altra codifica.

**Impostazioni**: Ctrl+, oppure l'ingranaggio nell'angolo in alto a destra della finestra.

**App predefinita**: il programma di installazione ti lascia scegliere se aprire i file `.md` con questa app per impostazione predefinita; in ogni caso l'app compare in "Apri con" e tra le App predefinite di Windows. La disinstallazione la rimuove da lì.

Il menu **Guida**: **Guida per l'utente** (questa guida), **Scorciatoie** (la pagina delle scorciatoie nelle impostazioni), il feedback (vedi la sezione 9) e **Informazioni**.

**Pagina Home**: una scheda vuota mostra la pagina Home: un nuovo documento, apri un file o una cartella, i tuoi preferiti e i file e le cartelle aperti di recente. Basta iniziare a digitare per scrivere nel documento vuoto. File → Home (Ctrl+Shift+H) o il ⌂ a sinistra della barra delle schede la riporta senza chiudere nulla. Si può disattivare in Impostazioni → Generale → Avvio.

**File recenti e preferiti**: File → Apri recenti elenca i file e, nel sottomenu Cartelle, le cartelle. Ogni voce mostra il nome e la cartella in cui si trova; passa il mouse sopra per il percorso completo. Un file o una cartella che non esiste più appare in grigio. Fai clic con il tasto destro su una voce (o premi Canc) per rimuoverla; **Cancella file recenti** e, nel sottomenu Cartelle, **Cancella cartelle recenti** svuotano i due elenchi uno alla volta. In **Impostazioni → Generale** puoi disattivare **Ricorda i file aperti di recente** o svuotare entrambi gli elenchi insieme con **Cancella file e cartelle recenti**. Fai clic con il tasto destro su un file o una cartella nella barra laterale, o su una scheda, per aggiungerlo ai preferiti, che compaiono sopra l'albero dei file; per la cartella mostrata dall'albero, fai clic con il tasto destro sullo spazio libero dell'albero o sul nome della cartella in cima alla barra laterale → **Aggiungi ai preferiti**. Un file o una cartella eliminati dall'albero (tasto destro → **Elimina**) finiscono nel Cestino e spariscono dall'albero, anche se il documento è aperto. Il nome della cartella in cima alla barra laterale apre un menu per salire di un livello, andare a una cartella superiore o a una cartella preferita o recente.

**Altre impostazioni utili**:

- **Impostazioni → Aspetto → Modalità compatta**: la barra dei menu e il titolo sulla stessa riga
- **Impostazioni → Aspetto → Animazioni della finestra** (disattivata per impostazione predefinita): se disattivata, le pagine, la barra laterale e i menu compaiono subito e le impostazioni si aprono e si chiudono più in fretta; se attivata, le pagine scorrono in entrata e i menu compaiono in dissolvenza
- **Impostazioni → Generale → Consenti l'automazione locale** (disattivata per impostazione predefinita): i programmi che esegui su questo computer possono leggere e modificare i documenti aperti; il titolo della finestra indica quando uno è connesso. **Evidenzia le modifiche fatte dai programmi** evidenzia per un momento il testo modificato da un programma del genere
- **Impostazioni → Generale → Libera memoria quando ridotto a icona** (disattivata per impostazione predefinita): l'editor di una finestra ridotta a icona restituisce la memoria che può (circa 1 GB con un documento lungo); la finestra potrebbe metterci un po' di più a ricomparire
- **Impostazioni → Generale → Editor Markdown predefinito**: **Apri App predefinite** apre App predefinite nelle Impostazioni di Windows, dove scegli questa app per i file `.md` (Windows non permette a un'app di impostarsi da sola come predefinita: la scegli lì una volta)

---

## 2. Quattro modalità

| Modalità | Come attivarla | A cosa serve |
|---|---|---|
| Modifica visuale | Predefinita | WYSIWYG: scrivi direttamente sulla pagina formattata |
| Modalità codice sorgente | Visualizza → Modalità codice sorgente, Ctrl+/ | Modificare il Markdown grezzo |
| Modalità lettura | Visualizza → Modalità lettura, Ctrl+Shift+R | Sola lettura, così nulla cambia per sbaglio; puoi comunque selezionare e copiare |
| Modalità concentrazione / macchina da scrivere | F8 / F9 | La modalità concentrazione attenua gli altri paragrafi; la modalità macchina da scrivere tiene la riga corrente al centro dello schermo |

Nei file di testo semplice (`.txt`, `.text`, `.log` e file di configurazione e di dati: `.ini`, `.cfg`, `.conf`, `.json`, `.toml`, `.yaml`, `.yml`, `.xml`, `.csv`, `.tsv`) il Markdown non viene interpretato: nella modifica visuale sono impaginati come prosa (senza numeri di riga), nella modalità codice sorgente come codice (con numeri di riga), senza evidenziare `#` o `*` in nessuna delle due, e passi dall'una all'altra come al solito; vengono salvati esattamente com'erano, a parte ciò che modifichi. Una parte racchiusa tra ` ```md ` o ` ```markdown ` viene mostrata come Markdown nella modifica visuale, e le sue righe ricompaiono quando il cursore vi entra; per un blocco di codice al suo interno, racchiudi la parte con una recinzione più lunga (` ````md `) o con tilde (`~~~md`).

**L'avviso alla prima modifica visuale**: alcune forme di scrittura vengono riscritte quando le modifichi nell'editor visuale (HTML grezzo, alcune forme di elenchi o tabelle). La prima volta che modifichi visualmente un documento del genere, una scheda in basso a destra indica cosa potrebbe essere riscritto; per lasciarlo com'è, modificalo in modalità sorgente. **Non mostrare più per questo documento** nella scheda lo disattiva per quel documento; disattivando **Avvisa quando la prima modifica in modalità visuale può riscrivere il contenuto** nelle impostazioni lo disattivi per tutti.

**Modificare più punti insieme (modalità sorgente)**: Ctrl+clic aggiunge un cursore dove clicchi; Alt+trascina in su o in giù mette un cursore su ogni riga attraversata; Ctrl+D seleziona la parola al cursore e ogni pressione successiva aggiunge la sua occorrenza seguente. Quello che poi digiti o cancelli avviene in tutti i punti; un solo Ctrl+Z annulla tutto ed Esc torna a un solo cursore. Ctrl+D funziona anche nella modifica visuale: seleziona la parola al cursore, ogni pressione successiva aggiunge la sua occorrenza seguente (anche in grassetto, negli elenchi e nelle tabelle), e Ctrl+Shift+D lascia l’ultima aggiunta e prende la successiva; quello che digiti poi sostituisce ciascuna mantenendone la formattazione (una parola in grassetto resta in grassetto), un solo Ctrl+Z lo annulla, ed Esc, un clic o lo spostamento del cursore lo concludono. Nella modifica visuale ogni punto riceve lo stesso testo: non sono cursori da modificare separatamente. Con «Solo nella selezione» attivo nella barra di ricerca, Ctrl+D cerca solo in quell’intervallo. In modalità sorgente anche Ctrl+Shift+D salta. Alt+↑/↓ sposta la riga del cursore (o le righe selezionate) di una in su o in giù, e Maiusc+Alt+↑/↓ le copia sopra o sotto. Nella modifica visuale, Alt+↑/↓ sposta il blocco del cursore (un paragrafo, un titolo, una tabella, un blocco di codice e così via; in un elenco, la voce con le sue sottovoci, dentro il suo elenco) oltre il blocco sopra o sotto, e Maiusc+Alt+↑/↓ lo copia sopra o sotto.

F11 attiva e disattiva lo schermo intero.

In **Impostazioni → Editor**, alcune impostazioni cambiano ciò che vedi:

- **Carattere**: **Scegli…** accanto elenca tutti i caratteri installati sul computer, ciascuno mostrato nel proprio stile, con una casella sopra per cercarli; il carattere scelto va per primo, e i caratteri di riserva scritti dopo (ad esempio un carattere cinese) restano
- **Mostra sempre i segni Markdown**: i segni Markdown (`**`, `#`, l'indirizzo di un link) si vedono in ogni paragrafo, non solo dove si trova il cursore
- **Mostra le righe vuote aggiuntive**: le righe vuote tra i paragrafi occupano spazio anche in modalità lettura e nelle esportazioni HTML e PDF, come durante la modifica; il file in sé non cambia
- **Unisci le righe di un paragrafo**: come appare un singolo a capo all'interno di un paragrafo (ad esempio uno fatto con Shift+Enter) in modalità lettura e in ogni esportazione (HTML, PDF, immagine, Copia come HTML). Disattivata (impostazione predefinita), resta un a capo, come lo vedi durante la modifica; attivata, appare come uno spazio, come prevede il Markdown, senza spazio tra caratteri cinesi o giapponesi. In entrambi i casi, per mantenere un a capo, termina la riga con due spazi o una barra rovesciata. Durante la modifica le righe appaiono sempre come sono nel file, e il file non cambia
- **\( \) e \[ \] come delimitatori di formule**: oltre a `$…$` e `$$…$$`, anche `\(…\)` di LaTeX (in linea) e `\[…\]` (un blocco: `\[` e `\]` su righe a sé, oppure un'intera riga `\[ … \]`) appaiono come formule e vengono esportati come formule; il salvataggio mantiene i delimitatori così come sono scritti. Disattivata per impostazione predefinita: in tal caso `\(` e `\[` sono parentesi con escape, come nel Markdown. Una formula senza alcun delimitatore (copiata da un OCR, ad esempio) non si distingue dal testo: aggiungi `$$` o `\[ \]` attorno
- **Apice e pedice** (disattivato per impostazione predefinita): attivo, `^testo^` appare in apice e `~testo~` in pedice (senza spazi all'interno: `x^2^`, `H~2~O`), anche nelle esportazioni e nelle copie; `~~testo~~` resta barrato e il file non cambia. Disattivato per impostazione predefinita perché un `~` o `^` isolato è comune nel testo normale (`1~6`)
- **Nuovo dagli appunti** (menu File, Alt+Shift+N): una nuova scheda con il testo degli appunti incollato, in primo piano - incollato come lo incolla Ctrl+V (la formattazione di una pagina web diventa Markdown); se negli appunti non c'è testo, lo segnala e non crea nessuna scheda. Impostazioni > Generale > "«Nuovo dagli appunti» anche negli altri programmi" (disattivata per impostazione predefinita): il tasto funziona allora in qualsiasi programma, e la finestra passa in primo piano; il tasto si cambia in Scorciatoie, e se è già occupato da un altro programma viene segnalato. L'app deve essere in esecuzione (senza finestre aperte, attiva Mantieni in esecuzione)
- **Controlla aggiornamenti** (Impostazioni > Informazioni): se è uscita una versione più recente, con la sua pagina di download; non viene scaricato né installato nulla. "Controlla automaticamente gli aggiornamenti (una volta al giorno)" è disattivata per impostazione predefinita; attivata, all'avvio si controlla una volta al giorno e una versione più recente viene segnalata in basso a destra nella finestra. Solo nelle build con un canale di rilascio; una copia installata da Microsoft Store viene aggiornata dallo Store e non mostra nulla di tutto ciò
- **Numeri di riga nei blocchi di codice**: numeri accanto alle righe di un blocco di codice. Con i numeri attivi, una riga lunga in un blocco di codice non va più a capo; scorre in orizzontale. I numeri non vengono scritti nel file, copiati o stampati
- **Scorri oltre la fine**: la pagina continua a scorrere finché l'ultima riga non è al centro della finestra, così non resta più in fondo mentre scrivi (la modalità macchina da scrivere lo fa già)
- **Seleziona tutto per gradi**: Ctrl+A seleziona prima il paragrafo in cui si trova il cursore, poi l'elenco, la citazione o l'altro blocco che lo contiene, un livello alla volta, e infine l'intero documento (in modalità sorgente: il paragrafo, poi il documento). Attivata per impostazione predefinita; disattivata, Ctrl+A seleziona tutto in una volta
- **Tasti Vim**: Vim nella modalità codice sorgente (`:w` salva, `:q` chiude la scheda); j/k, gg/G, ]] e / per spostarsi in modalità lettura. Non nella modifica visuale

In modalità lettura il menu del tasto destro contiene solo la copia e Seleziona tutto:

- **Copia**: mantiene la formattazione quando incolli in Word o in un'email
- **Copia come testo normale**: elimina i segni Markdown e copia il testo così come appare sulla pagina

Durante la modifica, il menu del tasto destro contiene anche **Copia come Markdown** (Ctrl+Shift+C), che copia il Markdown grezzo. Dalla tastiera, il tasto menu o Shift+F10 apre il menu del tasto destro nel punto del cursore.

**Copiare diagrammi, formule e tabelle**: passa il mouse su un diagramma, un blocco matematico o una tabella e in alto a destra compare un pulsante di copia. Un diagramma viene copiato come immagine: un'immagine in Word, e di nuovo il suo Markdown quando lo incolli qui. Una formula incollata in Word è un'equazione che puoi continuare a modificare; una tabella incollata in Word o in un altro editor di testo formattato è una tabella. Fai clic con il tasto destro su una tabella anche per **Copia tabella** (non nella modalità codice sorgente).

**Copiare una tabella come testo**: fai clic destro in una tabella e scegli **Copia tabella come** > **Testo normale**, **CSV** o **TSV**, nell'editor visuale, in modalità lettura e in modalità codice sorgente. Il testo normale allinea le colonne con spazi e mette una riga sotto l'intestazione, per e-mail, chat e commenti nel codice; CSV e TSV sono per fogli di calcolo e programmi (un foglio di calcolo incolla il TSV come celle). Link, codice e grassetto nelle celle danno il loro testo, `\|` diventa `|`, e un `<br>` è un a capo nel testo normale e nel CSV e uno spazio nel TSV. Seleziona prima alcune celle (trascinandoci sopra, o selezionando da una cella a un'altra) e la voce diventa **Copia celle selezionate come**, che copia solo quelle.

**La barra di stato** (in fondo alla finestra; Visualizza → Barra di stato la attiva e disattiva):

- **Pulsante della modalità**: la sua icona mostra la modalità corrente (visuale, codice sorgente, lettura); un clic elenca le modalità. L'occhio accanto passa alla modalità lettura con un clic, e l'etichetta "Modalità lettura" ti riporta alla modalità da cui venivi (la modalità codice sorgente, se eri lì)
- **Titolo corrente**: il titolo sotto cui si trova il cursore; un clic apre la struttura
- **Codifica e fine riga**: ad esempio "UTF-8 · LF". Un clic ti permette di cambiare i fine riga (LF / CRLF), convertire il file in UTF-8 o riaprire un file senza BOM con un'altra codifica, come GB18030 o Big5 (non mentre ci sono modifiche non salvate). Nascosta per impostazione predefinita: fai clic con il tasto destro sulla barra di stato per mostrarla
- **Stato del salvataggio**: Salvato / Non salvato / Salvataggio automatico in pausa. Passa il mouse sopra per vedere perché il salvataggio automatico è in pausa (ad esempio un file che non si poteva leggere senza perdite); un clic salva
- **Conteggio parole**: calcolato sul testo che vedi sulla pagina (senza segni Markdown né indirizzi dei link; ogni carattere han o kana conta come una parola); con una selezione mostra la parte selezionata. Un clic mostra i dettagli: caratteri con e senza spazi, caratteri CJK, paragrafi, intestazioni, immagini, link e un tempo di lettura stimato, e ti lascia scegliere se la barra di stato mostra caratteri o parole
- **Notifiche** (la campanella): gli avvisi comparsi in basso a destra durante questa sessione - un'esportazione scritta, una copia non riuscita, la riscrittura alla prima modifica, una nuova versione - dalla più recente, con i loro pulsanti (ad esempio Apri posizione file); un punto sulla campanella finché ce ne sono di non lette. Un avviso che hai disattivato ("Non mostrare più per questo documento") non compare più, ma resta elencato qui. Conservate fino alla chiusura dell'app.

Fai clic con il tasto destro sulla barra di stato per scegliere quali voci mostrare; in una finestra troppo stretta per tutte, quelle che non ci stanno finiscono nel menu "..." a destra.

---

## 3. Formattazione e scorciatoie

Nella modifica visuale, la sintassi Markdown che digiti diventa subito formattazione: `## ` a inizio riga crea un'intestazione di livello 2, `- ` inizia un elenco, `> ` una citazione, tre apici inversi un blocco di codice e `$$` un blocco matematico.

**Trascinare le voci di un elenco**: con il puntatore su una voce di elenco, a sinistra compare una maniglia (⋮⋮); tieni premuta la maniglia e trascina la voce in su o in giù nel suo elenco, insieme alle voci annidate; durante il trascinamento, spostati a destra per metterla sotto la voce precedente, a sinistra per farla risalire di un livello. Può anche andare in un altro elenco del documento (oltre paragrafi e intestazioni, o in un elenco dentro una citazione), dove prende il punto elenco o la numerazione di quell'elenco; rilasciata fuori dagli elenchi, tra due paragrafi, diventa un elenco a sé, di una sola voce. Rilasciata subito accanto a un elenco con lo stesso segno, si unisce a quell'elenco (una volta salvati, i due si leggerebbero comunque come uno solo). Vicino al bordo superiore o inferiore della finestra la pagina scorre, tanto più veloce quanto più sei vicino al bordo. Una linea mostra dove finirà e a quale livello (fuori dagli elenchi la linea parte dal margine sinistro del testo); Esc annulla il trascinamento, e un solo Ctrl+Z annulla uno spostamento, riportando entrambi gli elenchi com'erano.

**Tabelle**: seleziona più celle trascinando, poi Ctrl+C / Ctrl+X le copia o le taglia; incollando su celle selezionate (righe e colonne copiate da Excel, ad esempio) le riempie cella per cella. Ctrl+A in una cella seleziona prima il testo di quella cella.

**Grassetto, corsivo e gli altri formati** (il menu del tasto destro, il menu **Formato** e le scorciatoie allo stesso modo):

- Su una parola con più formati (`***grassetto corsivo***`, `<u>**grassetto**</u>`), ciascuno appare premuto, e quello che premi viene tolto, interno o esterno che sia, lasciando gli altri. Lo stesso vale se sono selezionati anche i segni nascosti (con Ctrl+A, ad esempio).
- Senza selezione, con il solo cursore, Grassetto (e anche Corsivo, Sottolineato, Barrato, Codice in linea e simili) non inserisce nulla nel documento: il pulsante appare premuto e ciò che digiti dopo ha quel formato, come in Word; premendolo di nuovo, o spostando il cursore, viene abbandonato. Un solo Ctrl+Z elimina ciò che hai digitato insieme al formato.
- Enter (o Shift+Enter) alla fine di un formato HTML come `<u>…</u>`, `<sub>` o `<sup>` lascia il tag di chiusura con il testo sulla sua riga; la nuova riga è normale.

| Azione | Scorciatoia |
|---|---|
| Titolo 1–6 / Paragrafo | Ctrl+1 … Ctrl+6 / Ctrl+0 |
| Aumenta / riduci il livello del titolo | Ctrl+= / Ctrl+- |
| Grassetto / corsivo / sottolineato | Ctrl+B / Ctrl+I / Ctrl+U |
| Barrato | Alt+Shift+5 |
| Codice in linea | Ctrl+Shift+` |
| Link / immagine | Ctrl+K / Ctrl+Shift+I |
| Cancella formattazione | Ctrl+\ |
| Elenco numerato / puntato / di attività | Ctrl+Shift+[ / Ctrl+Shift+] / Ctrl+Shift+X |
| Citazione / blocco di codice / blocco matematico / tabella | Ctrl+Shift+Q / Ctrl+Shift+K / Ctrl+Shift+M / Ctrl+Shift+T |
| Inserisci paragrafo prima / dopo | Ctrl+Shift+Enter / Ctrl+Enter |
| Tabella: aggiungi una riga sotto / a capo in una cella / esci dalla tabella | Enter / Shift+Enter o Alt+Enter / Ctrl+Enter |
| Trova / sostituisci / trova successivo | Ctrl+F / Ctrl+H / F3 |
| Sostituisci la corrispondenza corrente / sostituisci tutto | Ctrl+Shift+1 / Ctrl+Alt+Enter |
| Aggiungi/rimuovi segno / segno successivo / segno precedente | Ctrl+F2 / F2 / Shift+F2 |
| Incolla come testo normale | Ctrl+Shift+V |
| Aumenta / riduci / reimposta lo zoom | Ctrl+Shift+= / Ctrl+Shift+- / Ctrl+Shift+0 (anche Ctrl+rotellina cambia lo zoom) |
| Ultima scheda usata / scheda 1–9 | Alt+0 / Alt+1 … Alt+9 |
| Stampa | Alt+Shift+P |

Puoi cambiare ogni scorciatoia in **Impostazioni → Generale → Scorciatoie**. Per passare a una scheda in base alla sua posizione scegli solo i tasti modificatori; le cifre sono sempre 1–9.

L'ultimo gruppo della pagina delle scorciatoie è **Tasti di modifica (sconsigliato cambiarli)**: rientro / cella successiva della tabella (Tab), riduci rientro / cella precedente della tabella (Shift+Tab), a capo all'interno di un paragrafo (Shift+Enter), a capo in una cella di tabella (Alt+Enter), vai all'inizio / alla fine del documento (Ctrl+Home / Ctrl+End), chiudi la barra di ricerca, una finestra di dialogo o un pannello (Esc), anteprima dell'immagine selezionata (Spazio), apri un link (Ctrl+clic durante la modifica; scegli solo i tasti modificatori da tenere premuti mentre fai clic, e in modalità lettura basta un clic semplice) ed esci da una tabella (Ctrl+Enter; per impostazione predefinita è lo stesso tasto di **Inserisci paragrafo dopo**, e cambiarne uno lascia l'altro com'era). Puoi cambiare anche questi, persino in un singolo tasto senza modificatori; il selettore avverte allora "Questo tasto è usato spesso durante la modifica. Cambiarlo può entrare in conflitto con le tue abitudini o con altri programmi." e ti lascia comunque confermare; **Ripristina predefinito** nel selettore rimette il tasto originale (ogni scorciatoia ce l'ha). Una volta assegnati altri tasti ad annulla, ripeti, seleziona tutto e simili, i vecchi Ctrl+Z, Ctrl+Y e Ctrl+A non fanno più nulla.

**Cerca nel documento**: la barra di ricerca mostra su quale corrispondenza ti trovi e quante sono. Il suo pulsante "Mostra tutti i risultati" apre la pagina Cerca nel documento della barra laterale: il numero delle corrispondenze e il testo attorno a ciascuna (fino a 500; se sono di più, ti chiede di continuare a digitare). Fai clic su una, oppure sceglila con i tasti freccia e premi Enter, per andarci con la corrispondenza selezionata. Il pulsante di chiusura della pagina riporta la barra laterale alla pagina in cui era (o la richiude se era chiusa); chiudere la barra di ricerca chiude anche la pagina.

**Solo nella selezione**: con il pulsante «Solo nella selezione» attivo nella barra di ricerca, il conteggio, precedente/successivo, Sostituisci e Sostituisci tutto agiscono solo nel testo selezionato quando è stato attivato (mostrato con uno sfondo tenue; può estendersi su più paragrafi, voci di elenco e celle di tabella), e l’intervallo si allunga o si accorcia con il testo sostituito. Seleziona più righe o un passaggio più lungo e premi Ctrl+F o Ctrl+H: si attiva da solo (la parola nella casella di ricerca resta); senza selezione non si attiva, e si disattiva quando la barra di ricerca si chiude. Sostituisci tutto è una sola modifica in entrambe le modalità: un Ctrl+Z la annulla.

**Contrassegni**: i punti di un documento lungo a cui torni spesso si possono contrassegnare, e alcuni tasti ti portano dall'uno all'altro. Con il cursore in un paragrafo (anche un'intestazione, una voce di elenco o un blocco di codice), premi **Ctrl+F2**: nel margine accanto al blocco compare un piccolo nastro segnalibro; premi di nuovo per togliere il contrassegno. **F2** va al contrassegno successivo e **Shift+F2** al precedente, ricominciando dal primo dopo l'ultimo; il cursore va a quel blocco e la pagina scorre fin lì. I comandi si trovano in **Modifica → Contrassegni**, insieme a **Cancella i contrassegni di questo documento**. In modalità sorgente i contrassegni compaiono sui numeri di riga, e anche in modalità lettura F2 e Shift+F2 fanno saltare.

- I segni non vengono scritti nel file: il Markdown non cambia affatto. Sono conservati nei dati dell'app su questo computer, in base al percorso del file, quindi ci sono ancora quando riapri il documento. Rinominarlo o spostarlo nella barra laterale, oppure **Salva come**, li porta con sé.
- Mentre modifichi, un segno resta con il suo blocco (paragrafi aggiunti o rimossi sopra, il suo stesso testo modificato). Se il file è stato modificato altrove, i suoi segni vengono ritrovati in base al testo quando lo apri, e un segno il cui testo non c'è più viene eliminato.
- Anche un nuovo documento mai salvato può avere segni, che vengono conservati quando lo salvi; ma passare a un'altra scheda e tornare indietro prima di salvare li fa perdere.

Il menu **Paragrafo** permette anche di inserire grafici (Diagramma di flusso, Diagramma di sequenza, Mermaid, Diagramma PlantUML, Grafico Vega), note a piè di pagina, una linea orizzontale, il front matter YAML e altro ancora.

**Blocchi comprimibili (`<details>`)**: scritto come lo scrive GitHub - `<details>`, una riga `<summary>Titolo</summary>`, una riga vuota, il Markdown al suo interno, una riga vuota, `</details>` - appare come un blocco che si apre e si chiude, con elenchi, citazioni, codice, tabelle e immagini al suo interno mostrati e modificati come altrove.

- **Aprire e chiudere**: fai clic sul suo titolo o sul triangolo alla sua sinistra. Questo cambia come viene mostrato, non il file; uno scritto `<details open>` viene mostrato aperto.
- **Rinominarlo**: fai doppio clic sul titolo. Enter nel titolo non va a capo: apre il blocco e vi mette il cursore.
- **Crearne uno**: **Paragrafo > Blocco comprimibile** mette il paragrafo in cui si trova il cursore (o quelli selezionati) in un nuovo blocco, con il cursore nel suo titolo vuoto perché tu gli dia un nome; oppure digita `<details>` su una riga vuota e premi Enter. **Paragrafo > Blocco comprimibile** di nuovo al suo interno, o Backspace all'inizio del suo titolo, lo scompone, lasciando al loro posto i contenuti.
- **Il resto**: i tasti freccia si fermano solo sul titolo di un blocco chiuso; una ricerca, la struttura o un annullamento che arriva in un blocco chiuso lo apre; la struttura elenca anche i titoli dentro i blocchi. Un blocco copiato, o copiato da una pagina web (quella di GitHub), torna a essere un blocco quando lo incolli. Esportato in HTML, ciascuno resta come lo ha il file; in PDF, come immagine e in stampa, sono tutti aperti; in Word (Pro), il titolo è un paragrafo in grassetto seguito dal contenuto del blocco.
- Viene salvato così come è stato scritto: aperto e salvato di nuovo, il file resta invariato. Viene riconosciuta solo quella forma; un `<details>` con altri attributi (ad esempio una `class`) o senza una riga `</details>` a sé viene mostrato come blocco HTML, come prima. Per averli come prima, disattiva **Impostazioni > Editor > Blocchi `<details>` comprimibili**.

I diagrammi PlantUML non vengono disegnati se non attivi **Impostazioni → Editor → Disegna diagrammi PlantUML**, che invia il sorgente del diagramma a plantuml.com perché venga disegnato. Inserisci l'indirizzo di un tuo server in **Server PlantUML**, subito sotto, e il sorgente dei diagrammi resta con te.

I diagrammi Mermaid vengono disegnati da Pele: molto più veloce (circa un millisecondo ciascuno), più tipi di diagramma (agentflow e usecase, ad esempio), colorati secondo il tema. Scegli **Mermaid** in **Impostazioni → Editor → Disegna i diagrammi Mermaid con** per farli disegnare a Mermaid, impaginati come fa Mermaid stesso. Le esportazioni e il pulsante di copia usano quello scelto.

---

## 4. Immagini

### 4.1 Modi per inserire un'immagine

| Metodo | Come |
|---|---|
| Incollare uno screenshot | Un'immagine negli appunti (da uno strumento di cattura, dal comando "Copia immagine" di un browser e così via): premi Ctrl+V |
| Incollare un file immagine | Copia il file immagine in Esplora file, poi premi Ctrl+V |
| Trascinarla | Trascina i file immagine nella finestra; se ne trascini diversi insieme, ciascuno ha il suo paragrafo, in ordine, e un solo annullamento li toglie tutti |
| Menu | Formato → Immagine (Ctrl+Shift+I); nella finestra "Modifica immagine" digita un percorso o fai clic su "Sfoglia..." (puoi scegliere più file) |
| A mano | Digita `![说明文字](路径)` |

Formati immagine supportati: `.png .jpg .jpeg .gif .svg .webp .jfif`.

### 4.2 Cosa succede a un'immagine quando la inserisci

Apri **Impostazioni → Immagine → Azione di inserimento immagine**. Le immagini sono di tre tipi, e per ciascuno scegli un'azione diversa:

- **Immagine degli appunti**: screenshot e simili; non i file immagine copiati né le immagini web
- **Immagine locale**: file immagine sul tuo computer (incollati, trascinati o scelti in una finestra di dialogo)
- **Immagine web**: indirizzi di immagini che iniziano con `http(s)://`

| Azione | Immagine degli appunti | Immagine locale | Immagine web |
|---|---|---|---|
| **Nessuna azione** (predefinita) | Salvata come PNG nella "Cartella radice predefinita delle immagini"; il documento riceve un percorso assoluto (`file:///...`) | Il documento punta al file originale | Il documento punta all'indirizzo web |
| **Copia nella cartella** | Salvata come PNG nella cartella che scegli | Una copia va nella cartella che scegli | Scaricata nella cartella che scegli |
| **Carica immagine** | Caricata sul tuo servizio di hosting di immagini; il documento riceve l'indirizzo web | Caricata; il documento riceve l'indirizzo web | Scaricata, poi caricata; il documento riceve l'indirizzo web |

Quando scegli "Copia nella cartella", sotto compare una casella per la cartella; il valore predefinito è `./images`. Un percorso relativo è relativo alla **cartella in cui si trova il documento**. Puoi usare queste variabili:

| Variabile | Significato | Esempio (documento `D:\笔记\周报.md`, data 2026-10-07) |
|---|---|---|
| `${filename}` | Nome del file del documento senza estensione | `周报` |
| `${filedir}` | Cartella in cui si trova il documento | `D:\笔记` |
| `${year}` `${month}` `${day}` | Anno, mese e giorno di oggi | `2026` `10` `07` |

**Esempi:**

| Impostazione della cartella | Le immagini vanno in | Scritto nel documento come |
|---|---|---|
| `./images` | `D:\笔记\images\` | `![](./images/截图.png)` |
| `./${filename}.assets` | `D:\笔记\周报.assets\` | `![](./周报.assets/截图.png)` |
| `./images/${year}-${month}` | `D:\笔记\images\2026-10\` | `![](./images/2026-10/截图.png)` |
| `D:\图库\${year}` | `D:\图库\2026\` | Percorso assoluto |

`./${filename}.assets` segue la convenzione di Typora: una cartella di immagini per ogni documento. Quando sposti il documento, sposta anche la cartella.

**Altre impostazioni correlate** (stessa pagina):

- **Cartella radice predefinita delle immagini**: usata come base per i percorsi relativi finché il documento non è stato salvato; anche le immagini degli appunti finiscono qui quando la loro azione è "Nessuna azione". Il valore predefinito è `Immagini\Typedown`.
- **Preferisci il percorso relativo**: quando l'azione per le immagini locali è "Nessuna azione", i percorsi assoluti vengono riscritti come relativi al documento. Utile quando immagini e documenti stanno nella stessa cartella, che sposti tutta insieme o tieni in Git.
- **Aggiungi "./" prima di un percorso relativo**: mette `./` davanti ai percorsi relativi dell'impostazione precedente.

> Gli spazi in un percorso vengono scritti come `%20`; i caratteri non ASCII, come il cinese, restano così come sono, ad esempio `![](./images/我的%20截图.png)`.

### 4.3 Configurazioni consigliate

**Note tenute in locale o in una cartella sincronizzata (OneDrive, Nutstore e così via)**: le immagini viaggiano con il documento.

- Immagine degli appunti: Copia nella cartella, `./${filename}.assets`
- Immagine locale: Copia nella cartella, `./${filename}.assets`
- Immagine web: Nessuna azione

**Blog o pubblicazione online**: metti tutte le immagini su un servizio di hosting di immagini (vedi la sezione 5).

- Scegli "Carica immagine" per tutti e tre i tipi
- Oppure scrivi come nella configurazione precedente e, prima di pubblicare, usa **File → Carica immagini locali** per caricare tutto in una volta

### 4.4 Il menu del tasto destro di un'immagine

Fai clic con il tasto destro su un'immagine → **Immagine**:

| Voce di menu | Cosa fa |
|---|---|
| Salva immagine come... | Salva una copia; il documento resta com'è |
| Copia e aggiorna il riferimento... | La copia in un punto che scegli, **e il documento ora punta alla nuova posizione** |
| Sposta e aggiorna il riferimento... | Come sopra, ed elimina il file originale (solo immagini locali) |
| Carica immagine | Scegli una configurazione di caricamento; carica questa immagine e ne sostituisce l'indirizzo con quello web |
| Apri posizione immagine | Apre la cartella dell'immagine in Esplora file (solo immagini locali) |
| Elimina file immagine... | Elimina il file immagine e rimuove l'immagine dal documento (solo immagini locali) |

In modalità lettura sono disponibili solo **Salva immagine come** e **Apri posizione immagine**; le voci che modificano il documento o i file non lo sono.

Un clic su un'immagine mostra una barra degli strumenti mobile: Modifica, Inline / Allinea a sinistra / Centra / Allinea a destra, Zoom (25%–200%) ed Elimina. L'allineamento e lo zoom scrivono l'immagine come tag `<img>`. Con un'immagine selezionata puoi anche trascinare il quadratino nell'angolo in basso a destra per ridimensionarla liberamente (mantiene le proporzioni e viene scritta come lo stesso zoom).

---

## 5. Caricamento delle immagini

### 5.1 Configurazione in tre passaggi

1. **Impostazioni → Immagine → Configurazioni di caricamento immagini → Aggiungi**: dalle un nome e scegli un metodo di caricamento
2. Compila i parametri nella pagina della configurazione, poi fai clic su **Caricamento di prova → Seleziona file** e scegli un'immagine per provarla. Se riesce, viene mostrato l'indirizzo caricato. (Quando l'interruttore "Abilita" in cima alla pagina della configurazione è disattivato, la configurazione non compare nei menu di caricamento)
3. Tornato in **Impostazioni → Immagine**, scegli questa configurazione in **Carica con**

Da quel momento:

- Le immagini la cui azione di inserimento è "Carica immagine" vengono caricate quando le inserisci
- **File → Carica immagini locali** carica in una volta tutte le immagini locali del documento corrente
- Tasto destro su un'immagine → Immagine → Carica immagine carica solo quella

Oggi sono disponibili tre metodi di caricamento: **S3 / R2 / OSS / COS** (archiviazione a oggetti compatibile con S3), **WebDAV** (un NAS, Nextcloud e così via) e **PowerShell** (un tuo script, che può comunicare con qualsiasi servizio di hosting di immagini). S3 e WebDAV possono usare un account salvato in **Impostazioni → Archiviazione cloud**: lo stesso account serve sia per il caricamento delle immagini sia per Invia al telefono, e la sua password o le sue chiavi sono conservate cifrate su questo PC e leggibili solo dal tuo account Windows.

### 5.2 S3 / R2 / OSS / COS

Per l'archiviazione a oggetti con un'API S3: Cloudflare R2, Amazon S3, Alibaba Cloud OSS, Tencent Cloud COS, MinIO e così via.

**Archiviazione cloud** in cima alla pagina della configurazione sceglie l'account usato da questo caricamento:

- Una connessione S3 salvata in **Impostazioni → Archiviazione cloud**: Endpoint, Region, chiavi di accesso e impostazione degli indirizzi in stile percorso sono quelli della connessione; la pagina chiede solo **Bucket**, **Cartella nel bucket** e **URL pubblico**
- "Le impostazioni proprie di questo caricamento (sotto)": compila tutti i campi sottostanti, come prima
- **Aggiungi archiviazione cloud…** apre **Impostazioni → Archiviazione cloud**; dopo averne aggiunta una, fai clic su **Torna al caricamento immagini** in cima a quella pagina e la connessione aggiunta risulta selezionata

Al primo avvio di una versione con Archiviazione cloud, ogni configurazione di caricamento S3 compilata per intero diventa una connessione salvata (con il nome della configurazione e la chiave segreta conservata su questo PC, cifrata per il tuo account Windows) e da allora la usa; i suoi campi vengono conservati, così tornando a una versione precedente il caricamento funziona ancora. Se lo stesso account è già salvato, viene usato quello invece di crearne un secondo. Una configurazione il cui Endpoint è un semplice indirizzo `http://` su internet (non https, non sulla rete locale) non viene convertita e mantiene i propri campi.

| Campo | Descrizione |
|---|---|
| Endpoint | Indirizzo del servizio; se lo ometti viene aggiunto `https://` |
| Region | Regione; vuoto significa `us-east-1`; per R2 inserisci `auto` |
| Bucket | Nome del bucket |
| Access Key ID / Secret Access Key | Chiavi di accesso. La chiave segreta viene salvata cifrata con il tuo account Windows, mai in chiaro |
| Indirizzi in stile percorso | Da attivare per MinIO e alcuni provider |
| Cartella nel bucket | Ad esempio `images/${year}/${month}`; stesse variabili della sezione 4.2; vuoto mette i file nella radice del bucket |
| URL pubblico | Il dominio con cui le persone vedono le immagini, ad esempio `https://img.example.com`; vuoto usa l'indirizzo dell'Endpoint |

I file caricati vengono chiamati `原文件名-8位哈希.扩展名` (nome originale, un hash di 8 caratteri, l'estensione), ad esempio `截图-3fa2c91b.png`; uno screenshot incollato si chiama `image-哈希.png` (`image-` più l'hash). La stessa immagine riceve sempre lo stesso nome, quindi non viene mai caricata in più copie.

**Esempio: Cloudflare R2**

| Campo | Valore |
|---|---|
| Endpoint | `https://<账户ID>.r2.cloudflarestorage.com` |
| Region | `auto` |
| Bucket | `blog-images` |
| Access Key ID / Secret | Creale in R2 → Manage R2 API Tokens, con il permesso "Object Read & Write" |
| Cartella nel bucket | `images/${year}/${month}` |
| URL pubblico | Il dominio personalizzato associato al bucket, oppure `https://pub-xxxx.r2.dev` dopo aver attivato l'accesso pubblico |

Dopo aver inserito `截图.png`, il documento contiene:
`![截图](https://img.example.com/images/2026/10/截图-3fa2c91b.png)`

**Esempio: Tencent Cloud COS**

| Campo | Valore |
|---|---|
| Endpoint | `https://cos.ap-guangzhou.myqcloud.com` (usa la regione del bucket) |
| Region | `ap-guangzhou` |
| Bucket | Il nome completo del bucket, ad esempio `blog-1250000000` |
| URL pubblico | Il dominio CDN associato, oppure `https://blog-1250000000.cos.ap-guangzhou.myqcloud.com` |

**Esempio: MinIO (in self-hosting)**

| Campo | Valore |
|---|---|
| Endpoint | `http://192.168.1.10:9000` |
| Region | Lascia vuoto |
| Indirizzi in stile percorso | Attivato |
| URL pubblico | Lascia vuoto, oppure il dominio del tuo reverse proxy |

> Il bucket deve consentire la lettura pubblica, altrimenti gli altri non vedranno le immagini del tuo documento. Per il formato esatto di Endpoint e Region, segui la documentazione sulla compatibilità S3 del tuo provider.

### 5.3 WebDAV

Mette le immagini su una connessione WebDAV salvata in **Impostazioni → Archiviazione cloud** (un NAS Synology o di altro tipo, Nextcloud, Jianguoyun e così via).

| Campo | Descrizione |
|---|---|
| Archiviazione cloud | Una connessione WebDAV salvata; se non ne hai ancora, fai clic su **Aggiungi archiviazione cloud…**, aggiungine una, poi fai clic su **Torna al caricamento immagini** |
| Cartella per le immagini | La cartella sotto l'indirizzo della connessione, ad esempio `images/${year}/${month}`; stesse variabili della sezione 4.2; le cartelle mancanti vengono create |
| URL pubblico | **Obbligatorio.** Un indirizzo da cui questi file si possono leggere senza accedere, ad esempio `https://img.example.com/` |

**Perché l'URL pubblico è obbligatorio**: WebDAV chiede nome utente e password per leggere un file, ma l'editor, gli altri tuoi dispositivi e i tuoi lettori aprono le immagini senza la tua password WebDAV, quindi un'immagine collegata all'indirizzo WebDAV non si vedrebbe (e Typedown non scrive mai la password nel documento). Inserisci un indirizzo che serva gli stessi file senza accesso, come un sito Web Station sul NAS che punta alla stessa cartella o un reverse proxy che consente la lettura anonima (ogni file deve aprirsi all'indirizzo + cartella + nome del file; un link di condivisione con token, come quelli di Nextcloud, non va bene). Il link nel documento è **URL pubblico + cartella per le immagini + nome del file**; l'URL pubblico corrisponde all'indirizzo stesso della connessione (non alla cartella per le immagini).

**Esempio**: indirizzo della connessione `https://nas.example.com:5006/photo/`, cartella per le immagini `blog/${year}`, URL pubblico `https://img.example.com/` (un sito web la cui radice è la cartella condivisa photo del NAS). Dopo aver inserito `截图.png`, il file si trova in `https://nas.example.com:5006/photo/blog/2026/截图-3fa2c91b.png` e il documento contiene `![截图](https://img.example.com/blog/2026/截图-3fa2c91b.png)`.

I file vengono chiamati come su S3 (nome originale, un hash di 8 caratteri, l'estensione). Quando il server risponde 503 o 429 (troppe richieste, come il limite di Jianguoyun sugli account gratuiti), il messaggio lo indica insieme a quanto aspettare, e fino ad allora non gli viene inviata nessuna richiesta.

### 5.4 Script PowerShell

Lo script definisce una funzione `Upload-Image`. Typedown la chiama per ogni immagine che carica, passandole il percorso completo dell'immagine; **l'ultima riga prodotta dalla funzione** è l'indirizzo dell'immagine.

```powershell
# Upload file and return URL
function Upload-Image($FilePath)
{
    return $FilePath
}
```

Da sapere:

- Viene eseguito in Windows PowerShell 5.1 (`powershell.exe`), incluso in Windows, non in PowerShell 7
- Ogni immagine ha al massimo 60 secondi; il superamento del tempo conta come errore
- Come indirizzo viene presa solo l'ultima riga non vuota dell'output; tutto ciò che viene stampato prima viene ignorato
- Per segnalare un errore, fai sollevare un'eccezione allo script (`throw "..."`); il messaggio compare nella finestra di errore
- Usa **Importa da file / Salva su file** per gestire lo script

**Esempio 1: riga di comando di PicGo**

Installa prima [Node.js](https://nodejs.org/), poi esegui `npm install picgo -g` per installare la versione a riga di comando di PicGo (PicGo-Core) e configura il tuo servizio di hosting di immagini con `picgo set uploader`. L'**app desktop** di PicGo non include il comando `picgo`, quindi questo esempio non funziona con essa così com'è.

```powershell
function Upload-Image($FilePath)
{
    $out = picgo upload "$FilePath" 2>&1 | Out-String
    $url = ($out -split "`r?`n" | Where-Object { $_ -match '^https?://' } | Select-Object -Last 1)
    if (-not $url) { throw "PicGo 没有返回网址：$out" }
    $url.Trim()
}
```

**Esempio 2: l'API HTTP di un servizio di hosting di immagini in self-hosting** (qui un'API che restituisce il JSON `{"url": "..."}`)

`curl.exe` è incluso in Windows 10 (1803 e successivi) e in Windows 11; non c'è nulla da installare. Nota che devi scrivere `curl.exe`: in PowerShell, `curl` da solo è un comando diverso. Sostituisci `YOUR_TOKEN` con il token che ti ha dato il tuo servizio di hosting di immagini.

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

**Esempio 3: copiare in una cartella di un sito web o in una cartella sincronizzata**

Usa solo comandi PowerShell integrati; non c'è nulla da installare.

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

**Esempio 4: rclone (funziona con decine di servizi di cloud storage e archiviazione)**

Scarica prima rclone da [rclone.org](https://rclone.org/downloads/), mettilo nel PATH e usa `rclone config` per configurare un remote chiamato `myremote`.

```powershell
function Upload-Image($FilePath)
{
    $name = [IO.Path]::GetFileName($FilePath)
    rclone copyto "$FilePath" "myremote:images/$name" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "rclone 上传失败" }
    "https://img.example.com/images/$name"
}
```

### 5.5 File → Carica immagini locali

Carica tutte le **immagini locali** del documento corrente e ne sostituisce l'indirizzo nel documento con quello web:

- Copre `![](...)`, le immagini in stile riferimento e `<img src="...">`; gli indirizzi web, le immagini `data:` e tutto ciò che sta nei blocchi di codice restano invariati
- Un file che compare più volte nel documento viene caricato una sola volta
- La sostituzione avviene in un solo passaggio, quindi **un solo annullamento (Ctrl+Z) ripristina tutti i percorsi locali**
- Le immagini che non si riesce a caricare restano com'erano, e alla fine vengono elencati i motivi

**Cronologia caricamenti**: un'immagine già caricata con la stessa configurazione non viene caricata di nuovo; si usa il suo indirizzo precedente. Se elimini dei file dal tuo servizio di hosting di immagini, vai in **Impostazioni → Immagine → Cronologia caricamenti** e fai clic su "Cancella", così la prossima volta verranno caricati di nuovo.

Quando usi **Condividi su HedgeDoc** per un documento che contiene immagini locali, Typedown chiede prima se caricarle: chi legge la nota non può vedere i file sul tuo computer.

---

## 6. Temi

Cambia tema in **Visualizza → Tema**: Chiaro, Scuro, Nero (OLED), più diverse combinazioni di colori integrate (Sepia, Solarized Light, Solarized Dark, Nord, Dracula, Gruvbox Dark).

**Temi personalizzati**:

- **Visualizza → Tema → Tema personalizzato…** apre il designer dei temi; regola i colori ed esporta il CSS
- Metti il file CSS nella cartella dei temi (per le versioni con programma di installazione e portabile è `文档\Typedown\themes\`, cioè `Documenti\Typedown\themes\`; la versione dello Store la tiene nei suoi dati dell'app, in `LocalState\themes\`; **Impostazioni → Aspetto → Apri la cartella dei temi** la apre direttamente), poi fai clic su **Visualizza → Tema → Ricarica i temi** e il nuovo tema compare nel menu
- Il colore di evidenziazione impostato in un tema viene usato anche per i segni di selezione nella struttura e nell'albero dei file, e per interruttori, pulsanti e caselle di controllo nelle impostazioni e nelle finestre di dialogo; un tema che non lo imposta usa il colore di evidenziazione di Windows

---

## 7. Esportazione, stampa e condivisione

- **File → Esporta**: HTML, PDF (con segnalibri), testo normale. I formati e le opzioni di esportazione si impostano in **Impostazioni → Esporta**. Al termine di un'esportazione, la finestra indica dove è stato salvato il file, con **Apri** e **Apri posizione file**; **Impostazioni → Esporta → Dopo l'esportazione** può invece aprire il file o la sua cartella
- **File → Stampa**: Alt+Shift+P
- **File → Condividi su HedgeDoc…**: pubblica il documento su un server HedgeDoc e ti dà un link

### 7.1 Invia al telefono

Leggi sul telefono il documento che stai modificando: sul PC scegli **File → Esporta → Invia al telefono** (o l'icona del telefono nella barra di stato), e l'app Typeleaf Markdown sul telefono lo riceve. Formule e diagrammi vengono impaginati sul PC prima dell'invio, quindi il telefono li mostra anche offline.

- **Più documenti insieme**: trascina i documenti da Esplora file o dalla barra laterale sull'area di modifica e rilasciali sulla striscia **Invia al telefono** in fondo, oppure selezionane diversi nella barra laterale, fai clic con il tasto destro e scegli **Invia n documenti al telefono…**. Prima chiede conferma una scheda; poi vengono inviati uno alla volta in background.
- **Aggiungere un telefono**: **File → Esporta → Lettura sul telefono…** mostra un codice QR; scansionalo con l'app del telefono. Se il telefono non riesce a scansionarlo, scegli **Non riesci a scansionare? Usa un codice di abbinamento** e digita le 8 lettere sul telefono. Il codice QR si nasconde dopo circa un minuto e vale una sola volta, per 10 minuti.
- **Cifratura**: i documenti vengono cifrati sul PC e passano dal relay di Typeleaf, che conserva sempre e solo testo cifrato e lo elimina non appena tutti i telefoni lo hanno ricevuto, al massimo dopo 15 giorni.
- **Prima del primo invio**: il relay è gestito da Typeleaf (una versione di questa app pubblicata su Microsoft Store) ed è gratuito entro i suoi limiti, ma né la sua disponibilità né la sua affidabilità sono garantite; puoi anche inviare tramite la tua archiviazione WebDAV o S3 (senza i limiti del relay): in **Lettura sul telefono…**, alla voce «Dove vanno i documenti», fai clic su **Cambia…**. La prima volta l'app lo spiega e si connette solo dopo che hai scelto **Attiva**.
- **Più versioni sullo stesso PC** (Typedown e Typeleaf, oppure quella del programma di installazione e quella dello Store): ognuna ha la propria casella e i propri abbinamenti, separati dalle altre; lo stesso telefono può aggiungerle tutte e le elenca come PC diversi.
- **Disattivarlo**: disattivando **Impostazioni → Esporta → Invia al telefono** si nascondono tutte le voci (i menu, i menu della scheda e dei file, l'icona nella barra di stato); a quel punto non viene inviato nulla al relay.
- **Rimuovere un telefono**: scegli **Rimuovi** accanto al telefono in **Lettura sul telefono…**. La chiave allora cambia: un telefono rimosso non può leggere nulla di ciò che viene inviato in seguito.

Installare l'app del telefono, come funzionano invio e ricezione, limiti e risoluzione dei problemi: [Guida a Invia al telefono](user-guide.phone.it.md).

---

## 8. Cartelle remote (WebDAV / S3)

Sfoglia, apri e salva i file Markdown su un NAS, Jianguoyun, Nextcloud o un'archiviazione compatibile con S3 (R2, OSS, COS, MinIO e altri) direttamente dalla barra laterale.

### 8.1 Aggiungere una cartella remota

1. Fai clic sulla freccia accanto al nome della cartella in cima alla barra laterale e scegli **Aggiungi cartella remota…**.
2. Nessuna connessione salvata? La finestra di dialogo ha solo **Nuova connessione…**: inserisci l'indirizzo del server, il nome utente e la password, scegli **Prova connessione** e poi **Salva**; torni alla finestra di dialogo con quella connessione già scelta.
3. Scegli la connessione (e per S3 il bucket) e fai clic su una cartella per entrarci; **Aggiungi** usa la cartella mostrata sopra l'elenco. Controlla il nome che mostrerà la barra laterale e scegli **Aggiungi**. All'aggiunta viene verificato se il server può impedire che due dispositivi sovrascrivano l'uno le modifiche dell'altro.
4. La cartella si apre nella barra laterale.

Quando qualcosa non va, il messaggio contiene il pulsante che lo risolve: **Modifica connessione…** (una password sbagliata, un indirizzo sbagliato) o **Riprova** (il server non ha risposto). Una cartella che si può leggere ma non scrivere si può comunque aggiungere: il pulsante diventa **Aggiungi in sola lettura**. In **Impostazioni → Archiviazione cloud**, ogni connessione ha anche **Aggiungi una cartella alla barra laterale…**.

Da quel momento si trova in quel menu insieme alle cartelle recenti: un clic porta lì la barra laterale; con il tasto destro scegli **Rimuovi dall'elenco** (i file sul server non vengono toccati). Anche **Impostazioni → Archiviazione cloud** elenca le cartelle remote sotto ogni connessione.

### 8.2 Sfogliare

- Una cartella viene elencata quando la apri, un livello alla volta; "Caricamento…" compare solo se ci vuole più di un secondo, e chiudere la cartella interrompe l'operazione.
- Niente si aggiorna a tempo: il pulsante Aggiorna in cima alla barra laterale, o F5, elenca di nuovo i livelli aperti; quando la finestra torna in primo piano, i livelli non elencati da oltre 2 minuti vengono elencati di nuovo.
- Un livello con più di 1.000 elementi ne mostra prima 1.000; **Mostra altri …** in fondo mostra il resto.
- Quando il server non è raggiungibile, l'ultimo elenco resta e indica quando è stato creato; fai clic su quella riga per riprovare. Dopo un riavvio senza rete vedi ancora l'ultimo elenco e puoi aprire i file già scaricati.

### 8.3 Aprire e salvare

- Fai clic o doppio clic per aprire, come per i file locali. Il file viene scaricato in una copia di lavoro su questo PC; le immagini che il documento indica con un percorso relativo arrivano insieme.
- Un salvataggio va sempre prima su questo PC e viene caricato in background: **Ctrl+S** carica subito; con il salvataggio automatico attivo, il caricamento parte 3 secondi dopo che smetti di scrivere, e al massimo ogni 30 secondi per lo stesso documento. Mentre carica continui a scrivere; niente aspetta la rete.
- Un piccolo badge a forma di nuvola prima del nome di una scheda indica un documento remoto (ce l'ha anche il pulsante della cartella nella barra laterale); ↑ indica un caricamento in attesa o in corso, ! qualcosa che richiede il tuo intervento. La barra di stato dice "Salvato su X · ora", "Salvato su questo PC, in attesa di caricamento (motivo)" e così via; fai clic per riprovare.
- Quando il server non è raggiungibile il testo resta su questo PC e viene caricato più tardi da solo; all'uscita si attendono al massimo altri 5 secondi, e ciò che resta viene caricato all'avvio successivo.
- Quando qualcun altro (o un altro dispositivo) ha modificato il file sul server, ti viene chiesto: **Mantieni la mia** o **Ricarica**; la versione che non hai tenuto va nella cartella Kept e, dopo Ricarica, Ctrl+Z riporta indietro le tue modifiche. Se non hai cambiato nulla, una versione più recente sul server viene caricata da sola; con **Ricarica automatica alle modifiche esterne** disattivato nelle Impostazioni, un avviso segnala che ce n'è una e offre **Ricarica**.
- **File → Salva in remoto…** salva il documento corrente in una cartella remota (se non ce n'è ancora nessuna, propone prima **Aggiungi cartella remota…**).

### 8.4 File e ricerca

- Fai clic con il tasto destro su una cartella remota per Nuovo file, Nuova cartella, Rinomina ed Elimina (eliminato sul server, non nel Cestino; la copia su questo PC viene prima conservata in Kept). Un file ha anche **Scarica una copia…** e **Copia indirizzo remoto** (senza password).
- Trascinare un file remoto su un'altra cartella dello stesso percorso lo sposta; trascinare file da Esplora file su una cartella remota ne carica delle copie, chiedendo cosa fare con un nome già presente (Sostituisci, Mantieni entrambi o Salta).
- La ricerca della barra laterale funziona anche nelle cartelle remote: i nomi dei file vengono cercati anche nelle cartelle non ancora aperte (al massimo 200 cartelle, e puoi interromperla); il contenuto viene cercato solo nei file già scaricati, finché non scegli **Cerca nel contenuto dell'intera cartella remota…**, che scarica il resto per cercarvi e, quando sono molti, ti dice prima più o meno quanto è.
- **Apertura rapida** (Ctrl+P) in una cartella remota propone i suoi file dalle cartelle già aperte, senza interrogare di nuovo il server.

---

## 9. Domande frequenti

**Le immagini non si vedono**

- Immagini locali: verifica che il percorso sia corretto rispetto alla cartella del documento; finché il documento non è stato salvato, i percorsi relativi partono dalla "Cartella radice predefinita delle immagini"
- Immagini web: verifica che l'indirizzo si apra in un browser

**Il caricamento delle immagini non riesce**

- Prova prima **Caricamento di prova** nella pagina della configurazione e leggi il messaggio di errore
- Assicurati che l'interruttore "Abilita" della configurazione sia attivo e che la configurazione sia selezionata in **Impostazioni → Immagine → Carica con**
- S3: controlla Endpoint, Region, i permessi delle chiavi e l'impostazione di lettura pubblica del bucket; con una connessione salvata, usa **Modifica → Prova connessione** in **Impostazioni → Archiviazione cloud**
- WebDAV: se dice che la cartella non è stata trovata, verifica che l'indirizzo della connessione termini con il nome della cartella condivisa e `/` (ad esempio `https://nas:5006/share/`); se il server per ora rifiuta le richieste, riprova dopo il tempo indicato
- Se dice che l'archiviazione cloud usata da questo caricamento non è più salvata: la connessione è stata rimossa in **Impostazioni → Archiviazione cloud**; scegline un'altra nella configurazione di caricamento
- PowerShell: assicurati che l'ultimo output dello script sia l'indirizzo; puoi prima eseguire a mano `Upload-Image 'C:\某张图片.png'` in una finestra di PowerShell e guardare l'output

**I documenti lunghi si aprono lentamente o appaiono sbagliati**

- Un documento lungo viene disegnato progressivamente: si apre nel punto in cui l'avevi lasciato, e il resto viene disegnato in background. Se qualcosa appare sbagliato durante l'apertura, disattiva **Impostazioni → Editor → Disegna progressivamente i documenti lunghi** per disegnarlo tutto in una volta
- **Prevedi il layout dei documenti lunghi (sperimentale)** (stessa pagina): la barra di scorrimento e i salti dalla struttura sono più precisi nei documenti lunghi

**Segnalare un problema**

Usa le voci di feedback nel menu **Guida** (disponibili anche sotto il pulsante **Invia feedback** in **Impostazioni → Informazioni**). Indica il numero di versione e i passaggi per riprodurre il problema: la versione si trova nella pagina **Impostazioni → Informazioni**; fai clic su **Apri la cartella dei registri** in quella pagina e allega il file `debug.log` che contiene. Il log resta sul tuo computer e non viene mai caricato automaticamente.

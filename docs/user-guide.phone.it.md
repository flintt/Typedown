# Guida a Invia al telefono

Typedown può inviare al telefono il documento Markdown che stai modificando, per leggerlo lì. L’impaginazione la fa il PC (formule, Mermaid e altri diagrammi, evidenziazione del codice) e il telefono mostra solo il risultato: ciò che leggi corrisponde quindi a un’esportazione dal PC e, una volta ricevuto, funziona anche offline. L’app del telefono serve solo a leggere; non modifica.

Per ora l’app del telefono è disponibile solo in inglese e cinese, quindi qui i suoi pulsanti sono indicati in inglese.

## Preparazione

1. Installa l’app **Typeleaf Markdown** sul telefono (Android 8.0 o successivo). Dove trovarla (Google Play o direttamente l’APK): https://typeleaf.uk/phone
2. Sul PC apri Typedown e scegli **File → Esporta → Lettura sul telefono…**. Se non hai ancora aggiunto nessun telefono, la finestra passa subito ad **Aggiungi un telefono** e mostra un codice QR (quello piccolo sotto apre solo la pagina di download dell’app; non serve per l’abbinamento). Se hai già aggiunto dei telefoni, prima li elenca; **Aggiungi un telefono** mostra il codice QR.
3. Nell’app del telefono scegli **Scan pairing code** (Scansiona codice di abbinamento) e inquadra il codice QR del PC. Quando il telefono indica che il PC è stato aggiunto e la finestra sul PC mostra che è stato aggiunto un telefono, è tutto pronto.

Il codice QR è la chiave della casella di questo PC: si nasconde dopo circa un minuto (**Mostra un nuovo codice QR** ne mostra un altro) e vale una sola volta, per 10 minuti. Non fotografarlo e non mandarlo a nessuno. Il codice QR e il codice di abbinamento compaiono uno alla volta e il link sotto passa dall’uno all’altro; **Annulla** torna all’elenco dei telefoni.

### Se il telefono non riesce a scansionare il codice

- **Codice di abbinamento**: nella finestra **Lettura sul telefono…** del PC scegli **Non riesci a scansionare? Usa un codice di abbinamento**; al posto del codice QR compaiono 8 lettere, ad esempio `KQPM-TXRD` (**Usa invece il codice QR** torna indietro). Sul telefono scegli **Enter pairing code** (Inserisci codice di abbinamento) e digitale (maiuscole o minuscole indifferentemente; il trattino è facoltativo). Un codice di abbinamento vale una sola volta, per 10 minuti; basta un tentativo sbagliato per consumarlo, e ne ottieni uno nuovo sul PC. Tieni aperta la finestra del PC durante l’abbinamento.
- **Paste pairing text** (Incolla testo di abbinamento): il testo del codice QR può anche arrivare al telefono in un altro modo ed essere incollato con **Paste pairing text**.

Un PC può aggiungere più telefoni e un telefono più PC (fino a 8 dispositivi per casella, PC compreso). La matita accanto a un telefono nell’elenco gli dà un nome (salvato solo su questo PC).

### Inviare tramite la tua archiviazione cloud

Invece del relay predefinito puoi usare la tua archiviazione WebDAV (Nextcloud, un NAS, Jianguoyun…) o compatibile con S3 (Cloudflare R2, MinIO, Aliyun OSS, Tencent COS…):

1. In **Impostazioni → Archiviazione cloud** scegli **Aggiungi archiviazione cloud…**, inserisci un nome, l’indirizzo, il nome utente e la password (per S3: l’endpoint, la regione e la chiave di accesso), scegli **Prova connessione** e poi **Salva**. Password e chiavi sono conservate su questo PC, cifrate per il tuo account Windows; rimuovere una connessione da questa pagina non elimina nulla dall’archiviazione.
2. In **Lettura sul telefono…** scegli **Cambia…** in alto, seleziona quell’archiviazione in **Dove vanno i documenti**, indica la cartella della casella dei telefoni (per S3 anche il bucket) – è consigliabile dare ai telefoni credenziali diverse – e scegli **Salva e usa**. Se non hai ancora aggiunto un’archiviazione, **Aggiungi archiviazione cloud…** apre la pagina delle impostazioni e, una volta aggiunta, **Torna a Lettura sul telefono** ti fa proseguire.
3. Quando aggiungi un telefono ti viene chiesta prima una passphrase per il codice QR (almeno 6 caratteri), poi scegli **Mostra codice QR**; dopo la scansione digiti la stessa passphrase sul telefono. Il codice è fitto: se il telefono non riesce a leggerlo, **Mostra più grande** (o un clic sul codice) lo allarga a tutta la finestra; un clic in un punto qualsiasi o Esc lo chiude.

Alcuni servizi limitano le richieste (gli account gratuiti di Jianguoyun circa 600 ogni 30 minuti) e oltre quel limite rispondono 503 per un po’. Il PC cerca un nuovo telefono ogni 5 secondi, solo mentre è mostrato un codice QR o un codice di abbinamento; se riceve 503 si ferma, ne spiega il motivo in cima alla finestra e dopo qualche minuto funziona di nuovo.

## Invio

- Con il documento aperto, scegli **File → Esporta → Invia al telefono**, oppure l’icona del telefono nella barra di stato (durante l’invio diventa un anello). Una scheda in alto a destra indica che l’invio è in corso, poi mostra il risultato.
- Inviando di nuovo lo stesso documento lo aggiorni sul telefono, che conserva la versione precedente (**Previous version** (Versione precedente) nel menu del documento).
- **Immagini**: le immagini accanto al documento e altrove su questo PC vengono inviate insieme (al massimo 8 MB ciascuna, circa 9 MB in tutto; quelle oltre il limite restano escluse e il risultato lo segnala). Le immagini web non vengono incluse e il telefono non le carica finché non scegli **Load web pictures** (Carica immagini web) nel menu del lettore.
- **Un nuovo documento non salvato** si può inviare lo stesso; reinviandolo mentre resta aperto si aggiorna lo stesso documento.

### Più documenti insieme

- **Trascinare sull’area di modifica**: trascina uno o più file Markdown o di testo (o una cartella: i file che contiene direttamente) da Esplora file o dalla barra laterale sull’area di modifica. Vi compaiono due aree, **Apri** e una striscia **Invia al telefono** lungo il bordo inferiore; quella sotto il puntatore si illumina. Rilasciati su **Invia al telefono**, i file passano prima da una scheda, mai direttamente al telefono; rilasciati su **Apri**, si aprono come prima.
- **Più file nella barra laterale**: Ctrl+clic seleziona i file uno per uno, Shift+clic un intervallo consecutivo; fai clic con il tasto destro su uno di essi e scegli **Invia n documenti al telefono…**.
- **La scheda**: ogni documento con nome e dimensione. Ciascuno viene prima controllato (impaginato, immagini incluse), e Invia è pronto quando lo sono tutti; quello che non può partire è in grigio, con il motivo (troppo grande, illeggibile, oltre il limite di dimensione per documento o il numero di oggi). Tramite il relay indica anche quanti se ne possono inviare. Un documento con modifiche non salvate parte così com’è nell’editor. Con due o più telefoni, spunta quelli a cui inviare. Scegli **Invia (n)**.
- **Durante l’invio**: i documenti vengono impaginati e inviati in background, uno alla volta, senza passare da una scheda all’altra, e tu continui a modificare. La barra di stato mostra "Invio 2/5" accanto all’icona del telefono, con un pulsante per fermarlo. Alla fine, un avviso elenca ogni risultato; **Riprova i non inviati (n)** invia il resto. Chiudendo l’ultima finestra durante l’invio, prima viene chiesto se continuare a inviare oppure fermarsi e chiudere.
- Fino a 20 alla volta: se ne rilasci più di 20 non ne viene inviato nessuno, quindi rilasciali in gruppi più piccoli. I file che non sono Markdown o testo vengono esclusi.

## Ricevere e leggere sul telefono

- **Ricezione**: il telefono cerca nuovi documenti quando apri l’app o ci torni, e quando trascini l’elenco verso il basso.
- **L’elenco**: i più recenti per primi, i preferiti in alto; ricerca in titoli, PC, nomi di file e testo; scorri verso sinistra per eliminare (con **Undo** (Annulla)); il menu di ogni documento contiene **Favourite** (Preferito), **Previous version** (Versione precedente), **Share Markdown** (Condividi Markdown) e **Delete** (Elimina).
- **Lettura**: la barra scompare mentre leggi verso il basso e ricompare quando scorri verso l’alto o tocchi il testo; contiene l’indice e un menu. Le impostazioni di lettura regolano dimensione del testo, interlinea e tema (sistema, chiaro, scuro, seppia). Tocca un’immagine per vederla a schermo intero e pizzica per ingrandirla; i link web si aprono nel browser del telefono. Un documento si riapre dove l’avevi lasciato.

## Privacy e sicurezza

- I documenti vengono cifrati sul PC con una chiave generata a caso (AES-256-GCM) e passano dal relay di Typeleaf, che conserva solo il testo cifrato e non può leggerlo; non serve creare alcun account.
- Il relay elimina il contenuto cifrato quando tutti i telefoni abbinati ne confermano la ricezione. Con la quota gratuita, i documenti in attesa vengono conservati per un massimo di 3 giorni.
- Chiavi, token e documenti restano sul PC e sul telefono; i dati del telefono sono esclusi dai backup di sistema. L’opzione **App lock** (Blocco app) dell’app del telefono chiede il blocco schermo del telefono all’apertura e nasconde il contenuto nelle app recenti e negli screenshot.

## Rimuovere e aggiungere di nuovo

- **Rimuovere un telefono dal PC**: scegli **Rimuovi** accanto al telefono in **Lettura sul telefono…**. Il PC cambia chiave e invia quella nuova agli altri telefoni; il telefono rimosso non può leggere nulla di ciò che viene inviato in seguito. Il suo elenco indica che il PC lo ha rimosso; scansiona un nuovo codice per aggiungerlo di nuovo.
- **Rimuovere un PC dal telefono**: **Settings → PCs → Remove** (Impostazioni → PC → Rimuovi): il telefono smette di ricevere da quel PC.

## Limiti

- **Gratuito**: una casella contiene fino a 5 MB non ancora ritirati, conservati fino a 3 giorni; un documento (immagini comprese) può arrivare a 2 MB cifrato; fino a 20 documenti al giorno.
- Questi sono i limiti gratuiti; un'edizione che ne offre di maggiori li descrive nella propria guida.
- Inviare e ricevere richiedono la rete; leggere ciò che è già arrivato no.

## Risoluzione dei problemi

- **Il codice è già stato usato o è scaduto**: scegli **Mostra un nuovo codice QR** oppure **Ottieni un nuovo codice** sul PC.
- **L’archiviazione per ora rifiuta le richieste (503)**: molto probabilmente le richieste hanno superato il limite del servizio; riprova tra qualche minuto.
- **Il telefono dice che un PC lo ha rimosso**: mostra di nuovo un codice QR su quel PC e scansionalo.
- **Non arriva nulla**: trascina l’elenco verso il basso per controllare di nuovo; se ancora non arriva nulla, verifica che il PC abbia indicato l’invio e che questo telefono sia ancora nell’elenco di **Lettura sul telefono…** sul PC.
- **Il telefono dice che alcuni documenti richiedono un aggiornamento dell’app**: il PC ha usato un formato più recente; aggiorna l’app del telefono.
- **Il PC dice che sta completando un cambio di chiave dopo la rimozione di un telefono**: non è stato ancora possibile inviare la nuova chiave; gli invii restano in attesa finché non viene inviata, e si riprova appena si è online.
- **Il PC dice che il suo abbinamento è andato perso e propone di ricominciare**: la chiave della casella salvata su questo PC non è leggibile; dopo **Ricomincia**, aggiungi di nuovo i tuoi telefoni.

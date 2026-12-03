# Guida a Invia al telefono

Typedown può inviare al telefono il documento Markdown che stai modificando, per leggerlo lì. L’impaginazione la fa il PC (formule, Mermaid e altri diagrammi, evidenziazione del codice) e il telefono mostra solo il risultato: ciò che leggi corrisponde quindi a un’esportazione dal PC e, una volta ricevuto, funziona anche offline. L’app del telefono serve solo a leggere; non modifica.

Per ora l’app del telefono è disponibile solo in inglese e cinese, quindi qui i suoi pulsanti sono indicati in inglese.

## Preparazione

1. Installa l’app **Typeleaf Markdown** sul telefono (Android 8.0 o successivo). Dove trovarla (Google Play o direttamente l’APK): https://typeleaf.uk/phone
2. Sul PC apri Typedown e scegli **File → Esporta → Lettura sul telefono…**: una finestra mostra un codice QR.
3. Nell’app del telefono scegli **Scan pairing code** (Scansiona codice di abbinamento) e inquadra il codice QR del PC. Quando il telefono indica che il PC è stato aggiunto e la finestra sul PC mostra che è stato aggiunto un telefono, è tutto pronto.

Il codice QR è la chiave della casella di questo PC: si nasconde dopo circa un minuto (**Nuovo codice** lo mostra di nuovo) e vale una sola volta, per 10 minuti. Non fotografarlo e non mandarlo a nessuno.

### Se il telefono non riesce a scansionare il codice

- **Codice di abbinamento**: nella finestra **Lettura sul telefono…** del PC scegli **Non riesci a scansionare? Usa un codice di abbinamento**; la finestra mostra 8 lettere (ad esempio `KQPM-TXRD`). Sul telefono scegli **Enter pairing code** (Inserisci codice di abbinamento) e digitale (maiuscole o minuscole indifferentemente; il trattino è facoltativo). Un codice di abbinamento vale una sola volta, per 10 minuti; basta un tentativo sbagliato per consumarlo, e ne ottieni uno nuovo sul PC. Tieni aperta la finestra del PC durante l’abbinamento.
- **Paste pairing text** (Incolla testo di abbinamento): il testo del codice QR può anche arrivare al telefono in un altro modo ed essere incollato con **Paste pairing text**.

Un PC può aggiungere più telefoni e un telefono più PC (fino a 8 dispositivi per casella, PC compreso).

## Invio

- Con il documento aperto, scegli **File → Esporta → Invia al telefono**, oppure l’icona del telefono nella barra di stato (durante l’invio diventa un anello). Una scheda in alto a destra indica che l’invio è in corso, poi mostra il risultato.
- Inviando di nuovo lo stesso documento lo aggiorni sul telefono, che conserva la versione precedente (**Previous version** (Versione precedente) nel menu del documento).
- **Immagini**: le immagini accanto al documento e altrove su questo PC vengono inviate insieme (al massimo 8 MB ciascuna, circa 9 MB in tutto; quelle oltre il limite restano escluse e il risultato lo segnala). Le immagini web non vengono incluse e il telefono non le carica finché non scegli **Load web pictures** (Carica immagini web) nel menu del lettore.
- **Un nuovo documento non salvato** si può inviare lo stesso; reinviandolo mentre resta aperto si aggiorna lo stesso documento.

## Ricevere e leggere sul telefono

- **Ricezione**: il telefono cerca nuovi documenti quando apri l’app o ci torni, e quando trascini l’elenco verso il basso.
- **L’elenco**: i più recenti per primi, i preferiti in alto; ricerca in titoli, PC, nomi di file e testo; scorri verso sinistra per eliminare (con **Undo** (Annulla)); il menu di ogni documento contiene **Favourite** (Preferito), **Previous version** (Versione precedente), **Share Markdown** (Condividi Markdown) e **Delete** (Elimina).
- **Lettura**: la barra scompare mentre leggi verso il basso e ricompare quando scorri verso l’alto o tocchi il testo; contiene l’indice e un menu. Le impostazioni di lettura regolano dimensione del testo, interlinea e tema (sistema, chiaro, scuro, seppia). Tocca un’immagine per vederla a schermo intero e pizzica per ingrandirla; i link web si aprono nel browser del telefono. Un documento si riapre dove l’avevi lasciato.

## Privacy e sicurezza

- I documenti vengono cifrati sul PC con una chiave generata a caso (AES-256-GCM) e passano dal relay di Typeleaf, che conserva solo il testo cifrato e non può leggerlo; non serve creare alcun account.
- Il relay elimina il testo cifrato non appena tutti i telefoni lo hanno ricevuto; ciò che non viene ritirato viene eliminato dopo 3-15 giorni, secondo i limiti.
- Chiavi, token e documenti restano sul PC e sul telefono; i dati del telefono sono esclusi dai backup di sistema. L’opzione **App lock** (Blocco app) dell’app del telefono chiede il blocco schermo del telefono all’apertura e nasconde il contenuto nelle app recenti e negli screenshot.

## Rimuovere e aggiungere di nuovo

- **Rimuovere un telefono dal PC**: scegli **Rimuovi** accanto al telefono in **Lettura sul telefono…**. Il PC cambia chiave e invia quella nuova agli altri telefoni; il telefono rimosso non può leggere nulla di ciò che viene inviato in seguito. Il suo elenco indica che il PC lo ha rimosso; scansiona un nuovo codice per aggiungerlo di nuovo.
- **Rimuovere un PC dal telefono**: **Settings → PCs → Remove** (Impostazioni → PC → Rimuovi): il telefono smette di ricevere da quel PC.

## Limiti

- **Gratuito**: una casella contiene fino a 5 MB non ancora ritirati, conservati fino a 3 giorni; un documento (immagini comprese) può arrivare a 2 MB cifrato; fino a 20 documenti al giorno. Anche gli utenti di Typedown possono usare questo livello.
- **Pro**: 25 MB, conservati 7 giorni; un documento fino a 10 MB; fino a 100 al giorno.
- **Store Plus** (in arrivo): 50 MB, conservati 15 giorni; un documento fino a 25 MB; fino a 200 al giorno.
- **Durante il periodo di prova** (fino alla fine del 2026) tutti hanno almeno i limiti Pro.
- Inviare e ricevere richiedono la rete; leggere ciò che è già arrivato no.

## Risoluzione dei problemi

- **Il codice è già stato usato o è scaduto**: mostra un nuovo codice QR oppure ottieni un nuovo codice di abbinamento sul PC.
- **Il telefono dice che un PC lo ha rimosso**: mostra di nuovo un codice QR su quel PC e scansionalo.
- **Non arriva nulla**: trascina l’elenco verso il basso per controllare di nuovo; se ancora non arriva nulla, verifica che il PC abbia indicato l’invio e che questo telefono sia ancora nell’elenco di **Lettura sul telefono…** sul PC.
- **Il telefono dice che alcuni documenti richiedono un aggiornamento dell’app**: il PC ha usato un formato più recente; aggiorna l’app del telefono.
- **Il PC dice che sta completando un cambio di chiave dopo la rimozione di un telefono**: non è stato ancora possibile inviare la nuova chiave; gli invii restano in attesa finché non viene inviata, e si riprova appena si è online.
- **Il PC dice che il suo abbinamento è andato perso e propone di ricominciare**: la chiave della casella salvata su questo PC non è leggibile; dopo **Ricomincia**, aggiungi di nuovo i tuoi telefoni.

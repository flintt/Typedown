# Send to phone guide

Typedown can send the Markdown document you are editing to your phone for reading. The PC does the typesetting (formulas, Mermaid and other diagrams, code highlighting) and the phone only shows the result, so what you read there matches an export from the PC, and it works offline once received. The phone app reads only; it does not edit.

## Getting ready

1. Install the **Typeleaf Markdown** app on the phone (Android 8.0 or later). Where to get it (Google Play, or the APK directly): https://typeleaf.uk/phone
2. On the PC, open Typedown and choose **File → Export → Phone reading…**. With no phone added yet the window goes straight to **Add a phone** and shows a QR code (a small one below it only opens the app's download page; it is not for pairing). With phones added it lists them first; **Add a phone** shows the QR code.
3. In the phone app choose **Scan pairing code** and scan the PC's QR code. When the phone says it is added and the PC's window shows that a phone was added, you are set.

The QR code is the key to this PC's inbox: it hides after about a minute (**Show a new QR code** shows another) and works once, for 10 minutes. Do not take a screenshot of it or send it to anyone. The QR code and the pairing code are shown one at a time, the link below switches; **Cancel** goes back to the list of phones.

### If the phone cannot scan the code

- **Pairing code**: in the PC's **Phone reading…** window choose **Cannot scan? Use a pairing code**; 8 letters (such as `KQPM-TXRD`) take the QR code's place (**Use the QR code instead** goes back). On the phone choose **Enter pairing code** and type them (any case; the dash is optional). A pairing code works once, for 10 minutes; one wrong try spends it, and you get a new one on the PC. Keep the PC's window open while pairing.
- **Paste pairing text**: the QR code's text can also reach the phone some other way and be pasted with **Paste pairing text**.

A PC can add several phones and a phone can add several PCs (up to 8 devices per inbox, the PC included). The pencil beside a phone in the list gives it a name (kept on this PC only).

### Sending through your own cloud storage

Instead of Typeleaf's relay you can use your own WebDAV (Nextcloud, a NAS, Jianguoyun, ...) or S3-compatible storage (Cloudflare R2, MinIO, Aliyun OSS, Tencent COS, ...):

1. In **Settings → Cloud storage** choose **Add cloud storage…**, fill in a name, the address, the user name and password (S3: the endpoint, region and access key), **Test connection**, then **Save**. Passwords and keys are kept on this PC, encrypted for your Windows account; removing a connection there deletes nothing on the storage.
2. In **Phone reading…** choose **Change…** at the top, pick that storage under **Where documents go**, give the folder for the phones' inbox (S3: the bucket too) - other credentials for the phones are recommended - and **Save and use**. With no storage added yet, **Add cloud storage…** opens the settings page, and **Back to Phone reading** continues once it is added.
3. Adding a phone asks for a QR code passphrase first (6 characters or more), then **Show QR code**; the phone types the same passphrase after scanning. The code is dense: if the phone cannot read it, **Show larger** (or a click on the code) fills the window with it; a click anywhere or Esc closes it.

Some services limit requests (Jianguoyun's free accounts about 600 in 30 minutes) and answer 503 for a while beyond that. The PC looks for a new phone every 5 seconds, only while a QR code or pairing code is shown; told 503 it stops, says why at the top of the window, and a few minutes later it works again.

## Sending

- With the document open, choose **File → Export → Send to phone**, or the phone icon in the status bar (it turns into a ring while sending). A card at the top right says it is sending, then shows the result.
- Sending the same document again updates it on the phone, which keeps the version before it (**Previous version** in the document's menu).
- **Pictures**: pictures beside the document and elsewhere on this PC go with it (8 MB each at most, about 9 MB in all; any beyond that are left out and the result says so). Web pictures are not packed, and the phone does not load them until you choose **Load web pictures** in the reader's menu.
- **An unsaved new document** can be sent too; sending it again while it stays open updates the same one.

### Several at once

- **Drag onto the editing area**: drag one or more Markdown or text files (or a folder: the files directly in it) from File Explorer or the side bar onto the editing area. Two areas show on it, **Open** and a **Send to phone** strip along its bottom; the one under the pointer is lit. Dropped on **Send to phone**, the files go to a card first, never straight to the phone; dropped on **Open**, they open as before.
- **Several in the side bar**: Ctrl+click picks files one by one, Shift+click a run of them; right-click one of them and choose **Send n documents to phone…**.
- **The card**: each document with its name and size. Each is checked first (typeset, pictures packed), and Send is ready when all are; one that cannot go is greyed with the reason (too large, cannot be read, over the size limit per document or today's number). Through the relay it also says how many of them can be sent. A document with unsaved changes goes as it is in the editor. With two phones or more, tick the ones to send to. Choose **Send n**.
- **While sending**: the documents are typeset and sent in the background, one by one, without switching tabs, and you go on editing. The status bar says "Sending 2/5" beside the phone icon, with a button to stop. When done, a notice lists each result; **Try the n unsent again** sends the rest. Closing the last window while sending asks first: keep sending, or stop and close.
- Up to 20 at a time: more than 20 dropped sends none, so drop them in smaller groups. Files that are not Markdown or text are left out.

## Receiving and reading on the phone

- **Receiving**: the phone checks for new documents when you open the app or come back to it, and when you pull the list down.
- **The list**: newest first, favourites at the top; search titles, PCs, file names and text; swipe left to delete (with Undo); each document's menu has Favourite, Previous version, Share Markdown and Delete.
- **Reading**: the bar slides away as you read down and comes back when you scroll up or tap the text; it has the contents and a menu. Reading settings set the text size, line spacing and theme (system, light, dark, sepia). Tap a picture to see it full screen and pinch to zoom; web links open in the phone's browser. A document opens where you left it.

## Privacy and security

- Documents are encrypted on the PC with a randomly made key (AES-256-GCM) and pass through the Typeleaf relay, which only holds ciphertext and cannot read it; there is no account to make.
- The relay deletes the ciphertext once all paired phones confirm receipt. On the free allowance, uncollected documents are kept for up to 3 days.
- Keys, tokens and documents stay on the PC and the phone; the phone's data is left out of system backups. The phone app's **App lock** asks for the phone's screen lock when it opens and hides its content from recent apps and screenshots.

## Removing and adding again

- **Removing a phone on the PC**: choose **Remove** beside it in **Phone reading…**. The PC changes the key and sends the new one to the other phones; the removed phone cannot read anything sent afterwards. Its list says the PC has removed it; scan a new code to add it again.
- **Removing a PC on the phone**: **Settings → PCs → Remove**: the phone stops receiving from that PC.

## Allowances

- **Free**: an inbox holds up to 5 MB not yet collected, kept up to 3 days; a document (pictures included) can be up to 2 MB encrypted; up to 20 documents a day.
- These are the free allowances; an edition that offers larger ones describes them in its own guide.
- Sending and receiving need a network; reading what has arrived does not.

## Troubleshooting

- **The code is used or expired**: **Show a new QR code** or **Get a new code** on the PC.
- **The storage refuses requests for now (503)**: most likely too many requests for the service's limit; try again in a few minutes.
- **The phone says a PC has removed it**: show a QR code on that PC again and scan it.
- **Nothing arrives**: pull the list down to check again; if still nothing, check that the PC said the document was sent and that this phone is still listed in the PC's **Phone reading…** window.
- **The phone says some documents need an app update**: the PC used a newer format; update the phone app.
- **The PC says it is finishing a key change after removing a phone**: the new key could not be sent yet; sending waits until it is, and retries once online.
- **The PC says its pairing is lost and offers to start over**: the inbox key saved on this PC cannot be read; after **Start over**, add your phones again.

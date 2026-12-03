# Send to phone guide

Typedown can send the Markdown document you are editing to your phone for reading. The PC does the typesetting (formulas, Mermaid and other diagrams, code highlighting) and the phone only shows the result, so what you read there matches an export from the PC, and it works offline once received. The phone app reads only; it does not edit.

## Getting ready

1. Install the **Typeleaf Markdown** app on the phone (Android 8.0 or later). Where to get it (Google Play, or the APK directly): https://typeleaf.uk/phone
2. On the PC, open Typedown and choose **File → Export → Phone reading…**: a window shows a QR code.
3. In the phone app choose **Scan pairing code** and scan the PC's QR code. When the phone says it is added and the PC's window shows that a phone was added, you are set.

The QR code is the key to this PC's inbox: it hides after about a minute (**New code** shows it again) and works once, for 10 minutes. Do not take a screenshot of it or send it to anyone.

### If the phone cannot scan the code

- **Pairing code**: in the PC's **Phone reading…** window choose **Cannot scan? Use a pairing code**; the window shows 8 letters (such as `KQPM-TXRD`). On the phone choose **Enter pairing code** and type them (any case; the dash is optional). A pairing code works once, for 10 minutes; one wrong try spends it, and you get a new one on the PC. Keep the PC's window open while pairing.
- **Paste pairing text**: the QR code's text can also reach the phone some other way and be pasted with **Paste pairing text**.

A PC can add several phones and a phone can add several PCs (up to 8 devices per inbox, the PC included).

## Sending

- With the document open, choose **File → Export → Send to phone**, or the phone icon in the status bar (it turns into a ring while sending). A card at the top right says it is sending, then shows the result.
- Sending the same document again updates it on the phone, which keeps the version before it (**Previous version** in the document's menu).
- **Pictures**: pictures beside the document and elsewhere on this PC go with it (8 MB each at most, about 9 MB in all; any beyond that are left out and the result says so). Web pictures are not packed, and the phone does not load them until you choose **Load web pictures** in the reader's menu.
- **An unsaved new document** can be sent too; sending it again while it stays open updates the same one.

## Receiving and reading on the phone

- **Receiving**: the phone checks for new documents when you open the app or come back to it, and when you pull the list down.
- **The list**: newest first, favourites at the top; search titles, PCs, file names and text; swipe left to delete (with Undo); each document's menu has Favourite, Previous version, Share Markdown and Delete.
- **Reading**: the bar slides away as you read down and comes back when you scroll up or tap the text; it has the contents and a menu. Reading settings set the text size, line spacing and theme (system, light, dark, sepia). Tap a picture to see it full screen and pinch to zoom; web links open in the phone's browser. A document opens where you left it.

## Privacy and security

- Documents are encrypted on the PC with a randomly made key (AES-256-GCM) and pass through the Typeleaf relay, which only holds ciphertext and cannot read it; there is no account to make.
- The relay deletes the ciphertext as soon as every phone has it; anything not collected goes after 3 to 15 days, depending on the allowance.
- Keys, tokens and documents stay on the PC and the phone; the phone's data is left out of system backups. The phone app's **App lock** asks for the phone's screen lock when it opens and hides its content from recent apps and screenshots.

## Removing and adding again

- **Removing a phone on the PC**: choose **Remove** beside it in **Phone reading…**. The PC changes the key and sends the new one to the other phones; the removed phone cannot read anything sent afterwards. Its list says the PC has removed it; scan a new code to add it again.
- **Removing a PC on the phone**: **Settings → PCs → Remove**: the phone stops receiving from that PC.

## Allowances

- **Free**: an inbox holds up to 5 MB not yet collected, kept up to 3 days; a document (pictures included) can be up to 2 MB encrypted; up to 20 documents a day. Typedown users can use this tier too.
- **Pro**: 25 MB, kept 7 days; a document up to 10 MB; up to 100 a day.
- **Store Plus** (coming soon): 50 MB, kept 15 days; a document up to 25 MB; up to 200 a day.
- **During the test** (until the end of 2026) everyone has at least the Pro allowance.
- Sending and receiving need a network; reading what has arrived does not.

## Troubleshooting

- **The code is used or expired**: show a new QR code or get a new pairing code on the PC.
- **The phone says a PC has removed it**: show a QR code on that PC again and scan it.
- **Nothing arrives**: pull the list down to check again; if still nothing, check that the PC said the document was sent and that this phone is still listed in the PC's **Phone reading…** window.
- **The phone says some documents need an app update**: the PC used a newer format; update the phone app.
- **The PC says it is finishing a key change after removing a phone**: the new key could not be sent yet; sending waits until it is, and retries once online.
- **The PC says its pairing is lost and offers to start over**: the inbox key saved on this PC cannot be read; after **Start over**, add your phones again.

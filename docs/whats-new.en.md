# What's new in Typedown 1.4.7

The new features and improvements in this release. You can open this page again at any time from **Help → What's new** or **Settings → About**.

## Remote folders: edit documents on your NAS or cloud storage

Browse, open and save Markdown files on WebDAV (a NAS, Nextcloud and the like) or S3-compatible storage (R2, MinIO and others) right in the side bar, with nothing to sync first.

- Click the arrow next to the folder name at the top of the side bar and choose **Add remote folder…**; make a connection and pick a folder. Connections saved in **Settings → Cloud storage** can be used as they are. When something goes wrong, the message comes with a button to fix it: **Edit connection…** or **Retry**.
- Saving writes to this PC first and uploads in the background, so you never wait for the network; offline, your work stays here and is uploaded once you are back online.
- A small cloud on the tab and in the side bar marks a remote document; the status bar says whether and when it was uploaded.
- New file, rename, delete, move by dragging, search by name and content, and **Ctrl+P** quick open all work in remote folders; **File → Save as Remote…** puts the current document there.
- When someone else changed the same file, you are asked which copy to keep; the other one is not lost.

See the "Remote folders" section of **Help → User guide** for the details.

## Edit several places at once

- In the visual editor, press **Ctrl+D** with the caret in a word to select it, and again to add the next same word; **Ctrl+Shift+D** skips the latest one and takes the one after. What you type then replaces each of them, keeping their formatting (bold stays bold), and one Ctrl+Z undoes it all; Esc, a click or moving the caret ends it.
- **Ctrl+D** and **Ctrl+Shift+D** do the same in source mode.
- The find bar has **In selection only**: the count, next and previous, Replace and Replace All work only within the passage selected (across paragraphs, list items and table cells). It turns on by itself when several lines are selected as you press Ctrl+F or Ctrl+H.

## Move and copy lines and blocks

- In source mode, **Alt+↑/↓** moves the caret's line (or the lines selected) up or down, and **Shift+Alt+↑/↓** copies it.
- In the visual editor, the same keys move or copy the caret's whole block: a paragraph, heading, table, code block, quotation, or a list item with its sub-items.
- One Ctrl+Z undoes it.

## Copy a table as plain text, CSV or TSV

Right-click a table: **Copy Table As** offers **Plain Text**, **CSV** and **TSV**.

- **Plain Text** lines the columns up with spaces, so it stays tidy in an email, a chat or a code comment;
- **CSV** and **TSV** are for Excel and other spreadsheets and programs: pasted, each cell lands in a cell.

Drag over a few cells first and the menu becomes **Copy Selected Cells As**, copying only those. The selected cells now stay selected when you right-click.

## Faster

- Typing in a long paragraph: in one of some 3,000 letters, each key takes about 7 ms instead of about 70, and a held key types smoothly.
- Undo, joining paragraphs and find and replace in a long document redraw only what changed: the slowest undo in a document of 300,000 characters went from 8.6 s to 0.4 s, and Replace All of 50,000 matches in a 1 MB document from 50 s to 33 ms.
- Long documents whose own way of writing is kept: each change works on the blocks it touched only, now up to 300,000 characters instead of 150,000.
- Code highlighting, diagrams and the like load when they are needed; saving, side bar search, Ctrl+P and more no longer hold up the window, and typing in other programs is no longer slowed down while Typedown is busy.

## Safer

- Pictures a document takes from another computer (a network path such as `\\server\picture.png`) are no longer read by themselves, and a link to another computer asks before it opens. For a document on a mapped drive (such as `Z:\`) whose pictures are written as network paths, those pictures do not show.
- Only web and email links open straight away; any other link shows its whole address and asks first.
- Very long lines written in certain odd ways no longer freeze the editor; picture commands act on picture files only.
- Raw HTML and diagrams are sanitized once more, and exported HTML cannot run scripts; Vega-Lite charts use only the data inside them.
- An edit by an AI tool or automation that adds a picture from the internet the document did not have is refused unless you allow it (**Settings → General → Allow AI and automation to add pictures from the internet**).

## Other improvements

- **Settings → About** fits on one screen, with **Copy version** beside the version.
- Inline code, links, HTML formatting tags (such as `<u>`) and the like no longer show their source when you click in their middle, so the text no longer jumps; hovering over a link shows its address.
- Starting Typedown by double-clicking a document no longer loses the tabs you had open: the document shows first, and the other tabs come back behind it.
- With **Keep Unsaved Changes When Closing** on, the window closes during an update of Typedown and keeps the unsaved documents, instead of stopping at "Do you want to save changes?".
- Drag the small square at a selected picture's lower right corner to resize it freely.
- **Settings → Editor → Superscript and subscript** (off by default): `^text^` is superscript, `~text~` subscript.
- A new document's first save offers its first level-one heading as the file name.
- **New File** and **New Folder** buttons beside the folder's name at the top of the side bar; folders can be dragged into other folders.
- Steadier drag selection: pressing inside a selection and dragging again starts a new selection, and after a long drag the page stays where you let go.
- Marks: in a table, **Ctrl+F2** marks the caret's row; clicking the rendered view of an HTML block lets you mark it too.
- A document double-clicked in a program running as administrator opens in Typedown with normal rights, so drag and drop work.
- The installer and the portable copy can choose the icon of .md files in **Settings → General → Markdown file icon** (the portable copy once it is registered with **Register with Windows** on the same page); **Open Default apps** under **Default Markdown editor** takes you to Windows' Default apps.
- AI tools connected through MCP and `typedownctl` can send documents to your phone (`typedownctl phones`, `typedownctl send-to-phone`); their changes can be credited to a name with `--as "name"`.
- The first start after an update shows a card at the bottom right of the editor about what's new (this page); you can turn it off in **Settings → About**.

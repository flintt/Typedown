# What's new in Typedown 1.4.7

The new features and improvements in this release. You can open this page again at any time from **Help → What's new** or **Settings → About**.

## Remote folders: edit documents on your NAS or cloud storage

Browse, open and save Markdown files on WebDAV (a NAS, Nextcloud and the like) or S3-compatible storage (R2, MinIO and others) right in the side bar, with nothing to sync first.

- Click the arrow next to the folder name at the top of the side bar and choose **Add remote folder…**; make a connection and pick a folder. When something goes wrong, the message comes with a button to fix it: **Edit connection…** or **Retry**.
- Saving writes to this PC first and uploads in the background, so you never wait for the network; offline, your work stays here and is uploaded once you are back online.
- A small cloud on the tab and in the side bar marks a remote document; the status bar says whether and when it was uploaded.
- New file, rename, delete, move by dragging, search by name and content, and **Ctrl+P** quick open all work in remote folders.
- When someone else changed the same file, you are asked which copy to keep; the other one is not lost.

See the "Remote folders" section of **Help → User guide** for the details.

## Copy a table as plain text, CSV or TSV

Right-click a table: **Copy Table As** offers **Plain Text**, **CSV** and **TSV**.

- **Plain Text** lines the columns up with spaces, so it stays tidy in an email, a chat or a code comment;
- **CSV** and **TSV** are for Excel and other spreadsheets and programs: pasted, each cell lands in a cell.

Drag over a few cells first and the menu becomes **Copy Selected Cells As**, copying only those. The selected cells now stay selected when you right-click.

## Steadier drag selection

- Pressing inside a selection and dragging again starts a new selection, instead of the drag going nowhere as if the button had been let go.
- After a long drag that scrolls the page, the page stays where you let go instead of jumping back to the start.

## Better marks

- In a table, **Ctrl+F2** marks the row the caret is in, not the whole table.
- Clicking the rendered view of an HTML block lets you mark it too.
- An unsaved new document keeps its marks when you switch tabs; Ctrl+F2 works in reading mode with nothing selected.

## Let AI tools send documents to your phone

AI tools connected through MCP (and the `typedownctl` command line) can now list your paired phones and send a document to them when you ask, such as "send these meeting notes to my phone". On the command line: `typedownctl phones` and `typedownctl send-to-phone`.

Changes made through the command line and MCP can also be credited to a name with `--as "name"`, so you can tell several tools apart when they edit the same document.

## Other improvements

- Dragging a file onto another file in the side bar no longer opens that file.
- The files and folders in the side bar no longer keep showing an "F5" tooltip.
- The first start after an update shows a card at the bottom right of the editor about what's new (this page); you can turn it off in **Settings → About**.

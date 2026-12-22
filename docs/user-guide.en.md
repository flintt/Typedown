# Typedown User Guide

Typedown is a WYSIWYG Markdown editor for Windows: what you see while you write is the formatted page, and what gets saved is a plain `.md` text file that any editor can open.

This guide covers version 1.4. Menu and setting names are given as they appear in the English interface; you can change the interface language under **Settings → General**.

- [1. Quick start](#1-quick-start)
- [2. Four modes](#2-four-modes)
- [3. Formatting and shortcuts](#3-formatting-and-shortcuts)
- [4. Pictures](#4-pictures)
- [5. Picture upload](#5-picture-upload)
- [6. Themes](#6-themes)
- [7. Export, print and share](#7-export-print-and-share)
- [8. Remote folders (WebDAV / S3)](#8-remote-folders-webdav--s3)
- [9. FAQ](#9-faq)

---

## 1. Quick start

**Open a file**: File → Open (Ctrl+O), or drag a `.md` file into the window. Each document gets its own tab; switch tabs with Ctrl+Tab / Ctrl+Shift+Tab and close one with Ctrl+W. The mouse wheel over the tab bar switches tabs too: past the last tab it goes round to the first; with **Settings → General → Mouse wheel goes round the tabs** off it stops at either end.

**Open a folder**: File → Open Folder. The side bar on the left (Ctrl+Shift+L shows/hides it; **Settings → Appearance → Side Bar on the Right** moves it to the right) has two pages:

- **Files**: the documents in the folder. A single click previews a file (the tab is replaced when you open another file); a double click opens it for real. The magnifier at the top of the side bar searches the whole folder (Ctrl+Shift+F): the names of files and folders are listed first, under File names, then the files whose text contains the words, under Contents, as they are found. A file whose name and text both match is listed once, under File names, marked "Content matches too". File names shows five until you choose Show all; a group's heading folds it away. Clicking a folder shows it in the Files tree; clicking a file opens it, and finds the words in it when its text matched. The search looks in the folder of the document in front first, then in the folder the Files tree shows; when the document is not in that folder, the files beside it are listed with their folder's name in front The two buttons to the right of the folder's name at the top of the side bar make a **New file** or **New folder** in that folder; the space left under the tree's last row has the same on a right-click.
- **Outline**: the headings of the current document; click one to jump to it. While you write (in source mode too), the heading you are under is highlighted

**Save**: Ctrl+S; Save As is Ctrl+Shift+S. The first time a new document is saved, the file name offered is its first level-one heading (`# Title`). Unsaved changes are backed up regularly, and if the app closes unexpectedly they are restored the next time you open it. On the next start, the tabs you had open last time come back automatically. Closing a document with unsaved changes asks whether to save them; with **Settings → General → Keep Unsaved Changes When Closing** on it does not ask, and unsaved documents come back as they were, still marked unsaved.

**A file changed by another program**: it is reloaded (**Auto reload on external change**), after asking first (**Ask before reloading a file changed on disk**). Turned off, a document with no unsaved changes of yours is loaded from disk at once with no window; with unsaved changes it still asks first, so none of your text is lost. To load the disk's version even then, with no question, turn on **Reload a file changed on disk even with unsaved changes** (off by default): your changes are kept as a copy that Ctrl+Z brings back. When the question does come and you have changes of your own, neither version is lost: **Keep mine** is the default (Enter), and the version on disk is saved as a copy; with **Reload**, yours is saved as a copy and Ctrl+Z brings it back. The copies are in the Backup\Kept folder of the app's data; the question shows the full path. A save that finds the file changed by another program without it being noticed (with **Auto reload on external change** off at the time, say) asks first too instead of writing over it, and auto-save writes nothing while you are asked. A document you open again goes back to where you were editing (**Remember cursor position**). All three are under **Settings → General**.

**File encodings**: a file without a BOM is read in the encoding its content shows: UTF-8, GBK / GB18030, Big5, Shift-JIS, EUC-KR, Windows-1251 / 1252, or UTF-16 without a mark. A file that cannot be read back exactly is never overwritten by autosave, and a manual save asks first whether to save it as UTF-8; the status bar's encoding item reopens it in another encoding.

**Settings**: Ctrl+, or the gear in the top-right corner of the window.

**Default app**: the installer lets you choose whether to open `.md` files with this app by default; either way it is listed under "Open with" and in Windows' Default apps. Uninstalling removes it from there.

The **Help** menu: **User guide** (this guide), **Shortcuts** (the shortcuts page of the settings), feedback (see section 9) and **About**.

**Home page**: a blank tab shows the home page: a new document, open a file or a folder, your favourites, and the files and folders you opened recently. Just start typing to write in the blank document. File → Home (Ctrl+Shift+H) or the ⌂ at the left of the tab bar brings it back without closing anything. It can be turned off under Settings → General → Startup.

**Recent files and favourites**: File → Open Recent lists files and, in its Folders submenu, folders. Each entry shows the name and the folder it is in; hover over it for the full path. A file or folder that is no longer there is greyed. Right-click an entry (or press Delete) to remove it; **Clear Recent Files**, and **Clear recent folders** in the Folders submenu, empty the two lists one at a time. Under **Settings → General** you can turn off **Remember recently opened files**, or empty both lists at once with **Clear recent files and folders**. Right-click a file or folder in the side bar, or a tab, to add it to your favourites, which appear above the file tree; for the folder the tree shows, right-click the tree's free space or the folder name at the top of the side bar → **Add to favourites**. A file or folder deleted from the tree (right-click → **Delete**) goes to the Recycle Bin and leaves the tree, an open document too. The folder name at the top of the side bar opens a menu to go up a level, to a folder above, or to a favourite or recent folder.

**Other settings worth knowing**:

- **Settings → Appearance → Compact mode**: the menu bar and the title in the same row
- **Settings → Appearance → Window animations** (off by default): off, pages, the sidebar and menus appear at once, and the settings open and close faster; on, pages slide in and menus fade
- **Settings → General → Allow local automation** (off by default): programs you run on this computer can read and edit the open documents; the window title shows when one is connected. **Highlight changes made by programs** briefly highlights the text such a program changed
- **Settings → General → Release memory when minimized** (off by default): a minimized window's editor gives back the memory it can (about 1 GB with a long document); the window may take a little longer to come back
- **Settings → General → Default Markdown editor**: **Open Default apps** opens Default apps in Windows Settings, where you choose this app for `.md` files (Windows does not let an app make itself the default: you pick it there once)

---

## 2. Four modes

| Mode | How to turn it on | What it is for |
|---|---|---|
| Visual editing | Default | WYSIWYG: you write directly on the formatted page |
| Source Code Mode | View → Source Code Mode, Ctrl+/ | Edit the raw Markdown |
| Reading Mode | View → Reading Mode, Ctrl+Shift+R | Read-only, so nothing changes by accident; you can still select and copy |
| Focus / Typewriter Mode | F8 / F9 | Focus Mode dims the other paragraphs; Typewriter Mode keeps the current line in the middle of the screen |

Plain text files (`.txt`, `.text`, `.log`, and config and data files: `.ini`, `.cfg`, `.conf`, `.json`, `.toml`, `.yaml`, `.yml`, `.xml`, `.csv`, `.tsv`) have no Markdown in them parsed: in visual editing they are laid out as prose (no line numbers), in source code mode as code (line numbers), with no `#` or `*` highlighted in either, and you switch between the two as usual; they are saved exactly as they were apart from what you change. A part fenced as ` ```md ` or ` ```markdown ` is drawn as Markdown in visual editing, its lines shown again when the caret goes into it; for a code block inside it, fence the part with a longer fence (` ````md `) or tildes (`~~~md`).

**The notice at your first visual edit**: some ways of writing are rewritten when edited in the visual editor (raw HTML, some list or table forms). The first time you edit such a document visually, a card at the bottom right says what may be rewritten; to keep it as it is, edit in source mode. **Don't show again for this document** on the card stops it for that document; turning off **Notify when the first edit in visual mode may rewrite content** in the settings stops it for all.

**Editing several places at once (source mode)**: Ctrl+click adds a cursor where you click; Alt+drag up or down puts a cursor on each line dragged over; Ctrl+D selects the word at the cursor, and each press after that adds the next occurrence of it. What you then type or delete happens at every one of them, one Ctrl+Z undoes it all, and Esc goes back to one cursor. Ctrl+D works in visual editing too: it selects the word at the cursor, each press after that adds the next occurrence (in bold text, lists and tables too), and Ctrl+Shift+D lets go of the one added last and takes the next one instead; what you then type replaces every one of them, keeping their formatting (a bold word stays bold), one Ctrl+Z undoes it, and Esc, a click or moving the cursor ends it. In visual editing every place gets the same text: these are not cursors you can edit separately. With "In selection only" on in the find bar, Ctrl+D only looks inside that range. In source mode Ctrl+Shift+D skips as well. Alt+↑/↓ moves the line at the cursor (or the selected lines) up or down by one, and Shift+Alt+↑/↓ copies them above or below. In visual editing, Alt+↑/↓ moves the block the cursor is in (a paragraph, heading, table, code block and so on; in a list, the list item with its sub-items, within its list) past the block above or below it, and Shift+Alt+↑/↓ copies it above or below.

F11 toggles full screen.

Under **Settings → Editor**, a few settings change what you see:

- **Font**: **Choose…** beside it lists every font installed on the computer, each shown in its own face, with a box above to search them; the font you choose goes first, and the fallback fonts written after it (a Chinese font, for one) stay
- **Always Show Markdown Marks**: the Markdown marks (`**`, `#`, a link's address) show in every paragraph, not only where the caret is
- **Show extra blank lines**: empty lines between paragraphs take up space in Reading Mode and in HTML and PDF exports too, as they do while editing; the file itself is not changed
- **Join the lines of a paragraph**: how a single line break inside a paragraph (one made with Shift+Enter, say) shows in Reading Mode and in every export (HTML, PDF, image, Copy as HTML). Off (the default), it stays a line break, as you see it while editing; on, it shows as a space, as Markdown specifies, with no space between Chinese or Japanese characters. Either way, to keep a break, end the line with two spaces or a backslash. While editing, the lines always show as they are in the file, and the file is not changed
- **\( \) and \[ \] as formula delimiters**: besides `$…$` and `$$…$$`, LaTeX's `\(…\)` (inline) and `\[…\]` (a block: `\[` and `\]` on lines of their own, or a whole line `\[ … \]`) show as formulas too, and export as formulas; saving keeps the delimiters as written. Off by default: then `\(` and `\[` are escaped brackets, as Markdown has them. A formula with no delimiters at all (copied from OCR, say) cannot be told from text: add `$$` or `\[ \]` around it
- **Superscript and subscript** (off by default): on, `^text^` shows as superscript and `~text~` as subscript (no spaces inside: `x^2^`, `H~2~O`), in exports and copies too; `~~text~~` stays strikethrough, and the file is not changed. Off by default because a lone `~` or `^` is common in ordinary text (`1~6`)
- **New from Clipboard** (File menu, Alt+Shift+N): a new tab with the clipboard's text pasted in, shown - pasted as Ctrl+V pastes (a web page's formatting as Markdown); with no text on the clipboard it says so and makes no tab. Settings > General > "New from Clipboard in other programs too" (off by default): the key then works in any program, the window coming to the front; the key is changed in Shortcuts, and a key another program holds is reported. The app has to be running (with no window open, turn on Keep running)
- **Check for updates** (Settings > About): whether a newer version is out, with its download page; nothing is downloaded or installed. "Check for updates automatically (once a day)" is off by default; on, a start looks once a day and a newer version is said at the window's bottom right. Only in builds with a release feed; one installed from the Microsoft Store is updated by the Store and shows none of this
- **Line numbers in code blocks**: numbers beside a code block's lines. With them on, a long line in a code block no longer wraps; it scrolls sideways. The numbers are not written to the file, copied or printed
- **Scroll past the end**: the page scrolls on until the last line is in the middle of the window, so it no longer sits at the bottom while you write (typewriter mode already does this)
- **Select all in steps**: Ctrl+A selects the paragraph the caret is in first, then the list, quote or other block around it, one level at a time, and finally the whole document (in source mode: the paragraph, then the document). On by default; turned off, Ctrl+A selects everything at once
- **Vim keys**: Vim in Source Code Mode (`:w` saves, `:q` closes the tab); j/k, gg/G, ]] and / to move around in Reading Mode. Not in visual editing

In Reading Mode the right-click menu only has copying and Select All:

- **Copy**: keeps the formatting when you paste into Word or an email
- **Copy as Plain Text**: drops the Markdown markup and copies the text as it looks on the page

While editing, the right-click menu also has **Copy as Markdown** (Ctrl+Shift+C), which copies the raw Markdown. From the keyboard, the menu key or Shift+F10 opens the right-click menu at the caret.

**Copying diagrams, formulas and tables**: hover over a diagram, a math block or a table and a copy button appears at its top right. A diagram is copied as a picture: a picture in Word, and its Markdown again when pasted back here. A formula pasted into Word is an equation you can go on editing; a table pasted into Word or another rich text editor is a table. Right-click a table for **Copy Table** too (not in Source Code Mode).

**Copying a table as text**: right-click a table and choose **Copy Table As** > **Plain Text**, **CSV** or **TSV** - in the visual editor, Reading Mode and Source Code Mode. Plain text lines the columns up with spaces under a rule below the header, for mail, chat and code comments; CSV and TSV are for spreadsheets and programs (a spreadsheet pastes TSV as cells). Links, code and bold in the cells give their text, `\|` becomes `|`, and a `<br>` is a line break in plain text and CSV and a space in TSV. Select some cells first (drag across them, or select from one cell to another) and the menu becomes **Copy Selected Cells As**, which copies only those.

**The status bar** (at the bottom of the window; View → Status Bar turns it on and off):

- **Mode button**: its icon shows the current mode (visual, source code, reading); a click lists the modes. The eye next to it goes into Reading Mode in one click, and the "Reading Mode" label takes you back to the mode you came from (Source Code Mode if that is where you were)
- **Current heading**: the heading the caret is under; a click opens the outline
- **Encoding and line endings**: for example "UTF-8 · LF". A click lets you change the line endings (LF / CRLF), convert the file to UTF-8, or reopen a file without a BOM in another encoding such as GB18030 or Big5 (not while there are unsaved changes). Hidden by default: right-click the status bar to show it
- **Save status**: Saved / Not saved / Auto-save paused. Hover over it to see why auto-save paused (for example, a file that could not be read without loss); a click saves
- **Word count**: counted on the text you see on the page (no Markdown markup or link addresses; each Han character or kana counts as a word); with a selection it shows the selected part. A click shows the details: characters with and without spaces, CJK characters, paragraphs, headings, images, links and an estimated reading time, and lets you choose whether the status bar shows characters or words
- **Notices** (the bell): the notices that showed at the bottom right during this run - an export written, a copy not made, the first edit's rewrite, a newer release - newest first, with their buttons (Open file location, say); a dot on the bell while some are unread. A notice you turned off ("Don't show again for this document") no longer shows, but is still listed here. Kept until the app is closed.

Right-click the status bar to choose which items it shows; in a window too narrow for all of them, the ones that do not fit go into the "..." menu at the right.

---

## 3. Formatting and shortcuts

In visual editing, typing Markdown syntax turns into formatting right away: `## ` at the start of a line makes a level-2 heading, `- ` starts a list, `> ` a quote, three backticks a code block and `$$` a math block.

**Dragging list items**: with the pointer over a list item, a handle (⋮⋮) shows left of it; hold the handle and drag the item up or down its list, with the items nested in it; while dragging, move right to put it under the item above, left to take it out a level. It can go into another list in the document too (past paragraphs and headings, or into a list in a quotation), where it takes that list's bullet or numbering; dropped outside the lists, between two paragraphs, it becomes a list of its own, one item long. Dropped right next to a list with the same marker it joins that list (saved, the two would read as one anyway). Near the window's top or bottom edge the page scrolls, faster the closer you are to the edge. A line shows where it will land and at what level (outside the lists the line starts at the text's left edge); Esc drops the drag, and one Ctrl+Z undoes a move, both lists as they were.

**Tables**: select several cells by dragging, then Ctrl+C / Ctrl+X copies or cuts them; pasting onto selected cells (rows and columns copied from Excel, say) fills them cell by cell. Ctrl+A in a cell selects that cell's text first.

**Bold, italic and the other formats** (the right-click menu, the **Format** menu and the shortcuts alike):

- On a word with several formats (`***bold italic***`, `<u>**bold**</u>`), each shows pressed, and the one you press comes off, inner or outer, leaving the others. The same with the hidden marks selected too (Ctrl+A, say).
- With nothing selected, only the caret, Bold (Italic, Underline, Strikethrough, Inline code and the like too) puts nothing into the document: the button shows pressed and what you type next has the format, as in Word; pressed again, or the caret moved, it is given up. One Ctrl+Z takes out the typing with its format.
- Enter (or Shift+Enter) at the end of an HTML format such as `<u>…</u>`, `<sub>` or `<sup>` keeps the closing tag with the text on its line; the new line is plain.

| Action | Shortcut |
|---|---|
| Heading 1–6 / Paragraph | Ctrl+1 … Ctrl+6 / Ctrl+0 |
| Increase / decrease heading level | Ctrl+= / Ctrl+- |
| Bold / italic / underline | Ctrl+B / Ctrl+I / Ctrl+U |
| Strikethrough | Alt+Shift+5 |
| Inline code | Ctrl+Shift+` |
| Link / image | Ctrl+K / Ctrl+Shift+I |
| Clear format | Ctrl+\ |
| Numbered list / bullets / task list | Ctrl+Shift+[ / Ctrl+Shift+] / Ctrl+Shift+X |
| Quote / code block / math block / table | Ctrl+Shift+Q / Ctrl+Shift+K / Ctrl+Shift+M / Ctrl+Shift+T |
| Insert paragraph before / after | Ctrl+Shift+Enter / Ctrl+Enter |
| Table: add a row below / line break in a cell / leave the table | Enter / Shift+Enter or Alt+Enter / Ctrl+Enter |
| Find / replace / find next | Ctrl+F / Ctrl+H / F3 |
| Replace current match / replace all | Ctrl+Shift+1 / Ctrl+Alt+Enter |
| Toggle mark / next mark / previous mark | Ctrl+F2 / F2 / Shift+F2 |
| Paste as plain text | Ctrl+Shift+V |
| Zoom in / zoom out / reset zoom | Ctrl+Shift+= / Ctrl+Shift+- / Ctrl+Shift+0 (Ctrl+wheel zooms too) |
| Last used tab / tab 1–9 | Alt+0 / Alt+1 … Alt+9 |
| Print | Alt+Shift+P |

You can change every shortcut under **Settings → General → Shortcuts**. For switching to a tab by its position you choose only the modifier keys; the digits are always 1–9.

The last group on the shortcuts page is **Editing Keys (Not Recommended to Change)**: indent / next table cell (Tab), outdent / previous table cell (Shift+Tab), line break within a paragraph (Shift+Enter), line break in a table cell (Alt+Enter), go to the document start / end (Ctrl+Home / Ctrl+End), close the find bar, a dialog or a panel (Esc), preview the selected image (Space), open a link (Ctrl+click while editing; you choose only the modifier keys held while clicking, and in reading mode a plain click opens it), and leave a table (Ctrl+Enter; the same key as **Insert paragraph after** by default, and changing one leaves the other as it was). You can change these too, even to a single key without modifiers; the picker then warns "This key is commonly used while editing. Changing it may conflict with your habits or with other programs." and still lets you confirm; **Restore Default** in the picker puts the key back (every shortcut has it). Once undo, redo, select all and the like are given other keys, the old Ctrl+Z, Ctrl+Y and Ctrl+A do nothing.

**Search in document**: the find bar shows which match you are on and how many there are. Its "Show all results" button opens the side bar's Search in document page: the number of matches and the text around each one (up to 500; with more, it asks you to keep typing). Click one, or pick it with the arrow keys and press Enter, to go there with the match selected. The page's close button takes the side bar back to the page it was on (or closes it again if it was closed); closing the find bar closes the page too.

**In selection only**: with the find bar's "In selection only" button on, the count, previous/next, Replace and Replace all only work inside the text that was selected when it came on (shown with a faint background; it can run over several paragraphs, list items and table cells), and the range grows or shrinks with the text replaced. Select several lines or a longer passage and press Ctrl+F or Ctrl+H, and it comes on by itself (the word in the find box stays); with nothing selected it does not come on, and it goes off when the find bar closes. Replace all is one change in both modes: one Ctrl+Z undoes it.

**Marks**: places you go back to in a long document can be marked, and keys take you from one to the next. With the caret in a paragraph (a heading, a list item or a code block too), press **Ctrl+F2**: a small bookmark ribbon appears in the margin beside the block; press it again to take the mark off. **F2** goes to the next mark and **Shift+F2** to the previous one, round from the last to the first; the caret goes to that block and the page scrolls there. The commands are in **Edit → Marks**, with **Clear Marks in This Document**. In source mode the marks show on the line numbers, and in reading mode F2 and Shift+F2 jump too.

- Marks are not written into the file: the Markdown does not change at all. They are kept in the app's data on this computer by the file's path, so they are still there when you open the document again. Renaming or moving it in the side bar, or **Save As**, takes them along.
- While you edit, a mark stays with its block (paragraphs added or removed above it, its own text changed). If the file was changed elsewhere, its marks are found again by their text when it is opened, and a mark whose text is no longer there is dropped.
- A new document that was never saved can have marks too, kept when you save it; but switching to another tab and back before saving loses them.

The **Paragraph** menu also lets you insert charts (Flow Chart, Sequence Diagram, Mermaid, PlantUML Diagram, Vega Chart), footnotes, a horizontal line, YAML front matter and more.

**Foldable blocks (`<details>`)**: written as GitHub writes them - `<details>`, a line `<summary>Title</summary>`, a blank line, the Markdown in it, a blank line, `</details>` - one shows as a block that opens and closes, the lists, quotations, code, tables and pictures in it shown and edited as anywhere else.

- **Open and close**: click its title or the triangle left of it. That changes how it is shown, not the file; one written `<details open>` is shown open.
- **Rename it**: double-click the title. Enter in the title makes no line break: it opens the block and puts the caret in it.
- **Make one**: **Paragraph > Details block** puts the paragraph the caret is in (or the ones selected) in a new block, the caret in its empty title for you to name it; or type `<details>` on an empty line and press Enter. **Paragraph > Details block** again inside one, or Backspace at the start of its title, takes it apart, what was in it left in place.
- **The rest**: the arrow keys stop on a closed block's title only; a search, the outline or an undo that lands in a closed block opens it; the outline lists the headings in blocks too. A block copied, or one copied from a web page (GitHub's), is a block again when pasted. Exported to HTML, each keeps how the file has it; to PDF, as a picture and printed, all are open.
- It is saved as it was written: opened and saved again, the file is unchanged. Only that form is taken; a `<details>` with other attributes (a `class`, say) or without a `</details>` line of its own is shown as an HTML block, as before. To have them as before, turn off **Settings > Editor > Foldable `<details>` blocks**.

PlantUML diagrams are not drawn unless you turn on **Settings → Editor → Draw PlantUML diagrams**, which sends the diagram's source to plantuml.com to be drawn. Put the address of a server of your own in **PlantUML server** below it, and the diagrams' source stays with you.

Mermaid diagrams are drawn by Pele: much faster (about a millisecond each), more kinds of diagram (agentflow and usecase, for example), coloured by the theme. Choose **Mermaid** in **Settings → Editor → Draw Mermaid diagrams with** to have Mermaid draw them, laid out as Mermaid itself does. The exports and the copy button use the one chosen.

---

## 4. Pictures

### 4.1 Ways to insert a picture

| Method | How |
|---|---|
| Paste a screenshot | A picture on the clipboard (from a screenshot tool, a browser's "Copy image" and so on): press Ctrl+V |
| Paste a picture file | Copy the picture file in File Explorer, then press Ctrl+V |
| Drag it in | Drag picture files into the window; drag several at once and each gets its own paragraph in order, and one undo takes them all back out |
| Menu | Format → Image (Ctrl+Shift+I); in the "Edit Image" dialog, type a path or click "Browse..." (you can pick several files) |
| By hand | Type `![说明文字](路径)` |

Supported picture formats: `.png .jpg .jpeg .gif .svg .webp .jfif`.

### 4.2 What happens to a picture when you insert it

Open **Settings → Image → Insert image action**. Pictures fall into three kinds, and you pick a separate action for each:

- **Clipboard Image**: screenshots and the like; not copied picture files and not web pictures
- **Local Image**: picture files on your computer (pasted, dragged in or chosen in a dialog)
- **Web Image**: picture addresses starting with `http(s)://`

| Action | Clipboard Image | Local Image | Web Image |
|---|---|---|---|
| **No action** (default) | Saved as PNG in the "Default image root directory"; the document gets an absolute path (`file:///...`) | The document points at the original file | The document points at the web address |
| **Copy to path** | Saved as PNG in the folder you choose | A copy goes into the folder you choose | Downloaded into the folder you choose |
| **Upload image** | Uploaded to your image host; the document gets the web address | Uploaded; the document gets the web address | Downloaded, then uploaded; the document gets the web address |

When you choose "Copy to path", a folder box appears below it; the default is `./images`. A relative path is relative to **the folder the document is in**. You can use these variables:

| Variable | Meaning | Example (document `D:\笔记\周报.md`, date 2026-10-07) |
|---|---|---|
| `${filename}` | Document file name without the extension | `周报` |
| `${filedir}` | Folder the document is in | `D:\笔记` |
| `${year}` `${month}` `${day}` | Today's year, month and day | `2026` `10` `07` |

**Examples:**

| Folder setting | Pictures go to | Written in the document as |
|---|---|---|
| `./images` | `D:\笔记\images\` | `![](./images/截图.png)` |
| `./${filename}.assets` | `D:\笔记\周报.assets\` | `![](./周报.assets/截图.png)` |
| `./images/${year}-${month}` | `D:\笔记\images\2026-10\` | `![](./images/2026-10/截图.png)` |
| `D:\图库\${year}` | `D:\图库\2026\` | Absolute path |

`./${filename}.assets` follows Typora's convention: one picture folder per document. When you move the document, move the folder with it.

**Other related settings** (same page):

- **Default image root directory**: used as the base for relative paths while the document has not been saved yet; clipboard pictures also go here when their action is "No action". The default is `Pictures\Typedown`.
- **Prioritize using relative path**: when the action for local pictures is "No action", absolute paths are rewritten relative to the document. Useful when pictures and documents live in the same folder that you move around as a whole or keep in Git.
- **Add "./" before a relative path**: puts `./` in front of the relative paths from the previous setting.

> Spaces in a path are written as `%20`; non-ASCII characters such as Chinese are kept as they are, for example `![](./images/我的%20截图.png)`.

### 4.3 Recommended setups

**Notes kept locally or in a synced folder (OneDrive, Nutstore and so on)**: pictures travel with the document.

- Clipboard Image: Copy to path, `./${filename}.assets`
- Local Image: Copy to path, `./${filename}.assets`
- Web Image: No action

**Blogging or publishing online**: put every picture on an image host (see section 5).

- Choose "Upload image" for all three kinds
- Or write as in the setup above, and before publishing use **File → Upload local images** to upload everything in one go

### 4.4 The picture's right-click menu

Right-click a picture → **Image**:

| Menu item | What it does |
|---|---|
| Save Image As... | Saves a copy; the document stays as it is |
| Copy and Update Reference... | Copies it to a place you choose, **and the document now points at the new location** |
| Move and Update Reference... | Same as above, and deletes the original file (local pictures only) |
| Upload Image | Pick an upload configuration; uploads this picture and replaces its address with the web address |
| Open Image Location | Opens the picture's folder in File Explorer (local pictures only) |
| Delete Image File... | Deletes the picture file and removes the picture from the document (local pictures only) |

In reading mode only **Save Image As** and **Open Image Location** are available; the items that change the document or files are not.

Clicking a picture shows a floating toolbar: Edit, Inline / Align Left / Center / Align Right, Zoom (25%–200%) and Delete. Alignment and zoom write the picture as an `<img>` tag. With a picture selected, you can also drag the small square at its lower right corner to resize it freely (it keeps its proportions and is written as the same zoom).

---

## 5. Picture upload

### 5.1 Set up in three steps

1. **Settings → Image → Image upload configurations → Add**: give it a name and choose an upload method
2. Fill in the parameters on the configuration page, then click **Test upload → Picker File** and pick a picture to try it. On success the uploaded address is shown. (When the "Enable" switch at the top of the configuration page is off, the configuration does not appear in the upload menus)
3. Back on **Settings → Image**, choose this configuration under **Upload with**

From then on:

- Pictures whose insert action is "Upload image" are uploaded when you insert them
- **File → Upload local images** uploads every local picture in the current document at once
- Right-click a picture → Image → Upload Image uploads just that one

Three upload methods are available today: **S3 / R2 / OSS / COS** (S3-compatible object storage), **WebDAV** (a NAS, Nextcloud and so on) and **PowerShell** (your own script, which can talk to any image host). S3 and WebDAV can use an account saved in **Settings → Cloud storage**: the same account serves picture upload and Send to phone, and its password or keys are kept encrypted on this PC, readable only by your Windows account.

### 5.2 S3 / R2 / OSS / COS

For object storage with an S3 API: Cloudflare R2, Amazon S3, Alibaba Cloud OSS, Tencent Cloud COS, MinIO and so on.

**Cloud storage** at the top of the configuration page chooses the account this upload uses:

- An S3 connection saved in **Settings → Cloud storage**: the Endpoint, Region, access keys and path-style setting are the connection's; the page asks only for **Bucket**, **Folder in bucket** and **Public URL**
- "This upload's own settings (below)": fill in every field below, as before
- **Add cloud storage…** opens **Settings → Cloud storage**; once you have added one, click **Back to image upload** at the top of that page and the connection you added is chosen

The first time a version with Cloud storage starts, each S3 upload configuration that is filled in completely becomes a saved connection (named as the configuration, its secret key kept on this PC, encrypted for your Windows account) and uses it from then on; its own fields are kept, so going back to an older version still uploads. When the same account is already saved, that one is used rather than a second one. A configuration whose Endpoint is a plain `http://` address on the internet (not https, not the local network) is not converted and keeps its own fields.

| Field | Description |
|---|---|
| Endpoint | Service address; `https://` is added if you leave it out |
| Region | Region; empty means `us-east-1`; for R2 enter `auto` |
| Bucket | Bucket name |
| Access Key ID / Secret Access Key | Access keys. The secret is stored encrypted with your Windows account, never in plain text |
| Path-style addresses | Turn on for MinIO and some providers |
| Folder in bucket | For example `images/${year}/${month}`; same variables as in 4.2; empty puts files at the bucket root |
| Public URL | The domain people use to see the pictures, for example `https://img.example.com`; empty uses the Endpoint address |

Uploaded files are named `原文件名-8位哈希.扩展名` (original name, an 8-character hash, the extension), for example `截图-3fa2c91b.png`; a pasted screenshot is named `image-哈希.png` (`image-` plus the hash). The same picture always gets the same name, so it is never uploaded as several copies.

**Example: Cloudflare R2**

| Field | Value |
|---|---|
| Endpoint | `https://<账户ID>.r2.cloudflarestorage.com` |
| Region | `auto` |
| Bucket | `blog-images` |
| Access Key ID / Secret | Create them in R2 → Manage R2 API Tokens, with "Object Read & Write" permission |
| Folder in bucket | `images/${year}/${month}` |
| Public URL | The custom domain bound to the bucket, or `https://pub-xxxx.r2.dev` after enabling public access |

After you insert `截图.png`, the document contains:
`![截图](https://img.example.com/images/2026/10/截图-3fa2c91b.png)`

**Example: Tencent Cloud COS**

| Field | Value |
|---|---|
| Endpoint | `https://cos.ap-guangzhou.myqcloud.com` (use the bucket's region) |
| Region | `ap-guangzhou` |
| Bucket | The full bucket name, for example `blog-1250000000` |
| Public URL | The bound CDN domain, or `https://blog-1250000000.cos.ap-guangzhou.myqcloud.com` |

**Example: MinIO (self-hosted)**

| Field | Value |
|---|---|
| Endpoint | `http://192.168.1.10:9000` |
| Region | Leave empty |
| Path-style addresses | On |
| Public URL | Leave empty, or your reverse proxy's domain |

> The bucket must allow public read access, or other people will not see the pictures in your document. For the exact Endpoint and Region format, follow your provider's S3-compatibility documentation.

### 5.3 WebDAV

Puts pictures onto a WebDAV connection saved in **Settings → Cloud storage** (a Synology or other NAS, Nextcloud, Jianguoyun and so on).

| Field | Description |
|---|---|
| Cloud storage | A saved WebDAV connection; with none yet, click **Add cloud storage…**, add one, then click **Back to image upload** |
| Folder for images | The folder under the connection's address, for example `images/${year}/${month}`; same variables as in 4.2; missing folders are created |
| Public URL | **Required.** An address where these files can be read without signing in, for example `https://img.example.com/` |

**Why the public URL is required**: WebDAV asks for a user name and password to read a file, but the editor, your other devices and your readers open pictures without your WebDAV password, so a picture linked to the WebDAV address would not show (and Typedown never writes the password into the document). Enter an address that serves the same files without signing in, such as a Web Station site on the NAS pointing at the same folder, or a reverse proxy that allows anonymous reading (each file must open at address + folder + file name; a share link with a token, as Nextcloud makes, will not do). The link in the document is **public URL + folder for images + file name**; the public URL stands for the connection's address itself (not the folder for images).

**Example**: connection address `https://nas.example.com:5006/photo/`, folder for images `blog/${year}`, public URL `https://img.example.com/` (a website whose root is the NAS's photo shared folder). After you insert `截图.png`, the file is at `https://nas.example.com:5006/photo/blog/2026/截图-3fa2c91b.png` and the document has `![截图](https://img.example.com/blog/2026/截图-3fa2c91b.png)`.

Files are named as on S3 (original name, an 8-character hash, the extension). When the server answers 503 or 429 (too many requests, such as Jianguoyun's limit on free accounts), the message says so and how long to wait, and no request goes to it until then.

### 5.4 PowerShell script

The script defines an `Upload-Image` function. Typedown calls it for each picture it uploads, passing the picture's full path; **the last line the function outputs** is the picture's address.

```powershell
# Upload file and return URL
function Upload-Image($FilePath)
{
    return $FilePath
}
```

Things to know:

- It runs in Windows PowerShell 5.1 (`powershell.exe`), which comes with Windows, not PowerShell 7
- Each picture gets at most 60 seconds; a timeout counts as a failure
- Only the last non-empty line of output is taken as the address; anything printed before it is ignored
- To report an error, let the script throw (`throw "..."`); the message appears in the error dialog
- Use **Import From File / Save to File** to manage the script

**Example 1: PicGo command line**

First install [Node.js](https://nodejs.org/), then run `npm install picgo -g` to install the PicGo command-line version (PicGo-Core), and configure your image host with `picgo set uploader`. The PicGo **desktop app** does not include the `picgo` command, so this example does not work with it as is.

```powershell
function Upload-Image($FilePath)
{
    $out = picgo upload "$FilePath" 2>&1 | Out-String
    $url = ($out -split "`r?`n" | Where-Object { $_ -match '^https?://' } | Select-Object -Last 1)
    if (-not $url) { throw "PicGo 没有返回网址：$out" }
    $url.Trim()
}
```

**Example 2: the HTTP API of a self-hosted image host** (here an API that returns JSON `{"url": "..."}`)

`curl.exe` comes with Windows 10 (1803 and later) and Windows 11; nothing to install. Note that you must write `curl.exe`: in PowerShell, plain `curl` is a different command. Replace `YOUR_TOKEN` with the token your image host gave you.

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

**Example 3: copy to a website folder or a synced folder**

Uses only built-in PowerShell commands; nothing to install.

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

**Example 4: rclone (works with dozens of cloud drives and storage services)**

First download rclone from [rclone.org](https://rclone.org/downloads/), put it on your PATH, and use `rclone config` to set up a remote named `myremote`.

```powershell
function Upload-Image($FilePath)
{
    $name = [IO.Path]::GetFileName($FilePath)
    rclone copyto "$FilePath" "myremote:images/$name" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "rclone 上传失败" }
    "https://img.example.com/images/$name"
}
```

### 5.5 File → Upload local images

Uploads every **local picture** in the current document and replaces its address in the document with the web address:

- Covers `![](...)`, reference-style images and `<img src="...">`; web addresses, `data:` images and anything inside code blocks are left alone
- A file that appears several times in the document is uploaded only once
- The replacement happens in one step, so **a single undo (Ctrl+Z) puts all the local paths back**
- Pictures that fail to upload stay as they were, and the reasons are listed at the end

**Upload history**: a picture already uploaded with the same configuration is not uploaded again; its earlier address is used. If you delete files on your image host, go to **Settings → Image → Upload history** and click "Clear" so they are uploaded again next time.

When you **Share to HedgeDoc** a document that has local pictures, Typedown first asks whether to upload them: readers of the note cannot see files on your computer.

---

## 6. Themes

Switch themes under **View → Theme**: Light, Dark, Black (OLED), plus several built-in color schemes (Sepia, Solarized Light, Solarized Dark, Nord, Dracula, Gruvbox Dark).

**Custom themes**:

- **View → Theme → Custom theme…** opens the theme designer; adjust the colors and export the CSS
- Put the CSS file in the themes folder (for the installer and portable versions this is `文档\Typedown\themes\`, i.e. `Documents\Typedown\themes\`; the Store version keeps it in its app data under `LocalState\themes\`; **Settings → Appearance → Open the themes folder** opens it directly), then click **View → Theme → Reload themes** and the new theme appears in the menu
- The accent color set in a theme is also used for the selection marks in the outline and the file tree, and for the switches, buttons and check boxes in the settings and dialogs; a theme without one uses the Windows accent color

---

## 7. Export, print and share

- **File → Export**: HTML, PDF (with bookmarks), plain text. Export formats and options are set under **Settings → Export**. When an export is done, the window says where it was saved, with **Open** and **Open File Location**; **Settings → Export → After export** can open the file or its folder instead
- **File → Print**: Alt+Shift+P
- **File → Share to HedgeDoc…**: publishes the document to a HedgeDoc server and gives you a link

### 7.1 Send to phone

Read the document you are editing on your phone: on the PC choose **File → Export → Send to phone** (or the phone icon in the status bar), and the Typeleaf Markdown app on the phone receives it. Formulas and diagrams are typeset on the PC before they go, so the phone shows them offline.

- **Several at once**: drag documents from File Explorer or the side bar onto the editing area and drop them on the **Send to phone** strip at its bottom, or pick several in the side bar and right-click **Send n documents to phone…**. A card asks first; then they are sent one by one in the background.
- **Adding a phone**: **File → Export → Phone reading…** shows a QR code; scan it with the phone app. If the phone cannot scan it, choose **Cannot scan? Use a pairing code** and type the 8 letters on the phone. The QR code hides after about a minute and works once, for 10 minutes.
- **Encryption**: documents are encrypted on the PC and pass through the Typeleaf relay, which deletes the ciphertext once every paired phone confirms receipt. On the free allowance, an uncollected document is kept for up to 3 days.
- **Before the first send**: the relay is run by Typeleaf (a version of this app published in the Microsoft Store) and is free within its limits, but neither its availability nor its reliability is guaranteed. The first time, the app says so and connects only once you choose **Turn on**. You can also send through your own WebDAV or S3 storage instead (no relay limits): in **Phone reading…**, under "Where documents go", click **Change…**.
- **Several versions on one PC** (Typedown and Typeleaf, or the installer's and the Store's): each has its own inbox and pairings, apart from the others; the same phone can add each, and lists them as different PCs.
- **Turning it off**: **Settings → Export → Send to phone** off hides every entry (the menus, the tab and file menus, the status bar icon); nothing is sent to the relay then.
- **Removing a phone**: choose **Remove** beside it in **Phone reading…**. The key then changes: a removed phone cannot read anything sent afterwards.

Installing the phone app, how sending and receiving work, limits and troubleshooting: [Send to phone guide](user-guide.phone.en.md).

---

## 8. Remote folders (WebDAV / S3)

Browse, open and save the Markdown files on a NAS, Jianguoyun, Nextcloud or S3-compatible storage (R2, OSS, COS, MinIO and others) right in the side bar.

### 8.1 Adding a remote folder

1. Click the arrow beside the folder name at the top of the side bar and choose **Add remote folder…**.
2. No connection saved yet? The dialog has only **New connection…**: enter the server's address, user name and password, **Test connection**, then **Save**; you come back to the dialog with it chosen.
3. Choose the connection (and for S3 the bucket) and click a folder to go into it; **Add** uses the folder shown above the list. Check the name the side bar will show and choose **Add**. Adding it checks whether the server can stop two devices from overwriting each other's changes.
4. The folder opens in the side bar.

When something is in the way, the message has the button that deals with it: **Edit connection…** (a wrong password, a wrong address) or **Try again** (the server did not answer). A folder that can be read but not written can still be added: the button becomes **Add read-only**. In **Settings → Cloud storage**, each connection also has **Add a folder to the side bar…**.

From then on it is in that menu with the recent folders: one click puts the side bar on it; right-click it to **Remove from list** (the files on the server are not touched). **Settings → Cloud storage** also lists the remote folders under each connection.

### 8.2 Browsing

- A folder is listed when you open it, one level at a time; "Loading…" shows only when that takes more than a second, and closing the folder stops it.
- Nothing refreshes on a timer: the refresh button at the top of the side bar, or F5, lists the open levels again; when the window comes back to the front, levels not listed for over 2 minutes are listed again.
- A level of more than 1,000 items shows 1,000 first; **Show … more** at the end shows the rest.
- When the server cannot be reached, the last list stays and says when it was made; click that line to try again. After a restart without a network you still see the last list and can open the files you downloaded.

### 8.3 Opening and saving

- Click or double-click to open, as with local files. The file is downloaded into a working copy on this PC; pictures the document names by a relative path come with it.
- A save always goes to this PC first and is uploaded in the background: **Ctrl+S** uploads at once; with auto-save on, the upload follows 3 seconds after you stop typing, and at most every 30 seconds for the same document. You keep editing while it uploads; nothing waits for the network.
- A small cloud badge before a tab's name marks a remote document (the side bar's folder button has it too); ↑ marks an upload waiting or going, ! something that needs you. The status bar says "Saved to X · time", "Saved on this PC, waiting to upload (why)" and so on; click it to try again.
- When the server cannot be reached the text stays on this PC and is uploaded later by itself; quitting waits at most 5 seconds more, and whatever is left goes up at the next start.
- When someone else (or another device) changed the file on the server, you are asked: **Keep mine** or **Reload**; the version you did not keep goes to the Kept folder, and after Reload, Ctrl+Z brings your changes back. When you changed nothing, a newer version on the server is loaded by itself; with **Auto reload on external change** off in Settings, a notice says there is one and has **Reload**.
- **File → Save as Remote…** saves the current document into a remote folder (with none yet, it offers **Add remote folder…** first).

### 8.4 Files and search

- Right-click a remote folder for New file, New folder, Rename and Delete (deleted on the server, not to the Recycle Bin; the copy on this PC is kept in Kept first). A file also has **Download a copy…** and **Copy remote address** (no password in it).
- Dragging a remote file onto another folder of the same location moves it; dragging files from Explorer onto a remote folder uploads copies, asking about a name that is there (Replace, Keep both or Skip).
- The side bar's search works in remote folders too: file names are looked for in the folders not opened yet (at most 200 folders, and you can stop it); content is searched only in the files downloaded already, until you choose **Search the whole remote folder's content…**, which downloads the rest to search them and tells you first roughly how much that is when there are many.
- **Quick Open** (Ctrl+P) on a remote folder offers its files from the folders already opened, without asking the server again.

---

## 9. FAQ

**Pictures do not show**

- Local pictures: check that the path is correct relative to the document's folder; while the document has not been saved, relative paths are based on the "Default image root directory"
- Web pictures: check that the address opens in a browser

**Picture upload fails**

- First try **Test upload** on the configuration page and read the error message
- Make sure the configuration's "Enable" switch is on and that it is selected under **Settings → Image → Upload with**
- S3: check the Endpoint, Region, key permissions and the bucket's public read setting; with a saved connection, use **Edit → Test connection** in **Settings → Cloud storage**
- WebDAV: when it says the folder was not found, check that the connection's address ends with the shared folder's name and `/` (for example `https://nas:5006/share/`); when the server is refusing requests for now, try again after the time it gives
- When it says the cloud storage this upload uses is no longer saved: the connection was removed in **Settings → Cloud storage**; choose another in the upload configuration
- PowerShell: make sure the script's last output is the address; you can run `Upload-Image 'C:\某张图片.png'` by hand in a PowerShell window first and look at the output

**Long documents open slowly or look wrong**

- A long document is drawn progressively: it opens at the place you left it, and the rest is drawn in the background. If something looks wrong while it opens, turn off **Settings → Editor → Draw long documents progressively** to draw it all at once
- **Predict the layout of long documents (experimental)** (same page): the scroll bar and jumps from the outline are more accurate in long documents

**Reporting a problem**

Use the feedback items in the **Help** menu (also under the **Send Feedback** button in **Settings → About**). Include the version number and the steps to reproduce: the version is on the **Settings → About** page; click **Open Log Folder** on that page and attach the `debug.log` from it. The log stays on your computer and is never uploaded automatically.

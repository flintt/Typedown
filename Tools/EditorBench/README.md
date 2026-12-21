# Editor benchmark

Drives the built editor bundle (`Dev/Typedown/Resources/Statics`) in headless Chrome with the WebView2 host
stubbed out, loads a large document, types into it and reports per-keystroke cost plus a CPU profile.

```bash
cd Tools/EditorBench
npm init -y && npm i puppeteer-core source-map          # once
# build the editor first (GENERATE_SOURCEMAP=true gives readable profiles)
node bench.js ../../Dev/Typedown/Resources/Statics big.md label
node prof-summary.js profile-label.cpuprofile ../../Dev/Typedown/Resources/Statics/static/js/main.*.js.map
```

`bench.js` expects Chrome at `/opt/google/chrome/chrome`; edit `executablePath` otherwise. The harness itself
costs ~20 ms per keystroke (CDP round trips), so compare runs against each other, not against zero.

Reference (80k-char document, 1287 blocks, 4-core Linux box): before the 2026-09-18 fixes 83–107 ms per
keystroke, after 45–53 ms.

`modeswitch-check.js` reproduces upstream #20/#61 (blank lines appended on every source-mode switch): the
markdown printed after "back to muya" must be identical to the value shown before the switch.

Setup once with `npm ci` in this directory (Chrome at `/opt/google/chrome/chrome`, or set `CHROME`).
`npm run check:source` runs the source-text mapping checks that gate automation writes (stage 0a of
`docs/testing.md`).

Other checks (all take `STATICS=<dir>` or default to the built editor):

- `source-stability-check.js` — source-text mapping stability over a wide fixture set (GFM tables, raw HTML,
  footnotes, maths, Mermaid, fence info strings, emoji and ZWJ sequences, combining characters, task lists, front
  matter, links/images/reference definitions, a 50k slice of `doc300k.md`, and every tenth CommonMark example;
  `--full` runs all 652 examples and the whole 300k document). Each document goes reading → visual → source
  twice and must come back byte for byte with no edit reported. It proves the mapping back to the original
  source holds, not that the first real visual edit serializes faithfully. CR never reaches the editor (the host
  normalizes line endings), so there is no CRLF fixture: CodeMirror would rewrite one and report an edit.
- `first-edit-check.js` — the same fixtures, each with a paragraph `EDITHERE` appended, loaded, switched to
  visual mode and edited for real (click, then type `X`). The flushed text must be Muya's export with only that
  keystroke added, and must match what `window.__typedownPendingNormalization()` (`services/normalization.ts`)
  predicted before the edit. Each fixture's verdict (`none` / `unknown` / `unsafe`) is kept in
  `first-edit-known.json`; a worse verdict fails, `--update` rewrites the baseline. `unsafe` entries are text a
  single keystroke would lose (today: an HTML entity in an HTML block, blank lines inserted into a multi-line HTML
  attribute; fence info strings and tabs are kept since the lexer fix). `harness.js` holds the fixtures and the stub-host page both use.
- `protected-payload-check.js` — the preserve documents of `docs/automation-fixtures/protected-payload.json` (links,
  images, reference definitions, autolinks, fence info strings and bodies, footnotes, task states, raw HTML
  attributes, front matter, maths, diagram blocks) each get one real keystroke in visual mode. Any `mustKeep` string
  missing from what Muya writes back must have been predicted `unsafe` before the edit; losses are found by substring
  search, not by the classifier, so a blind spot in the classifier cannot hide itself. Each document is also written
  through `ApplyDocumentEdit` and must get the verdict predicted on load.
- `origin-check.js` — every `MarkdownChange` carries `origin`: `user` after a real key, pointer, paste or drop
  event or a host editing command, `editor` for a change nothing the reader did caused (`services/changeOrigin.ts`).
  Loads, mode switches and late renders report nothing; an action counts for one report; a load forgets it.
- `apply-edit-check.js` — the page's half of an automation write (`ApplyDocumentEdit` → `DocumentEditApplied`): a
  stale `baseContentHash`, including typing the host has not heard of yet, is refused; otherwise the exact text is
  applied in visual, source and reading mode with no `MarkdownChange`, and the reply carries the SHA-256 of the
  source and the normalization verdict (`notEvaluated` in source mode, which has no Muya).

- `reading-source-check.js` — preserves exact source through reading/source/visual mode switches and
  save flushes, checks a list followed immediately by a heading and fenced code, checks a GFM table
  interrupting a paragraph, verifies a source-mode edit survives a full mode round trip, and verifies pending
  visual edits survive a mode switch. `handshake-check.js` also checks original source in `FileLoaded`.
- `security-check.js` — sends raw HTML, SVG, event-handler, `javascript:` URL and embedded-content payloads
  through the complete Markdown render path, then exercises KaTeX, Mermaid, Vega-Lite, flowchart.js and the
  sequence renderer with hostile labels; none may execute or leave active attributes/elements in the editor.
- `spec-check.js` — every CommonMark 0.31.2 example (652) imported, exported, imported and exported again. The
  second export must equal the first (importing what we just wrote must not keep changing the document), and the
  first must equal `spec-known.json`, the recorded behaviour of this editor. Muya is not a CommonMark renderer,
  so the baseline records what we do, not what the spec says; its point is that no editor change can quietly
  alter the document model of 652 documents. `--update` re-records, `--section <name>` or example numbers narrow
  the run. One example still does not survive a second import; it is marked in the baseline and is left
  alone on purpose, because it loses no text and settles after one more round:

  - **7 (Tabs)** `-\t\tfoo` — tabs indenting content into a code block inside a list item. Everyday tab use is
    fine (tab-indented nested lists, `-` followed by a tab, a tab-indented second paragraph all round-trip with
    the tabs turned into spaces, once). Fixing this one means expanding tabs by column width in the parser,
    which touches every indentation decision there is.

  (117, an indented code block padded with blank lines, used to drop a leading blank line; it has been stable
  since blank lines are counted exactly, see `blanklines-check.js`.)

  Example 96 (`---`, `Foo`, `---`, `Bar` ...) is read as front matter holding `Foo`: a document that opens with
  `---`, lines and a closing `---` is a front matter header, as Hugo and Jekyll read it, also with no
  blank line after it.
- `blanklines-check.js` — N blank lines in a file are N blank lines after the first visual edit. Extra blank
  lines show as empty paragraphs, fewer of them than there are lines (an empty paragraph is written back as two),
  and an even run used to lose a line: 2 came back as 1, 4 as 3. The lexer now records each exact count on the
  block after the run (or the last block, for a run at the end) and the export writes it back while the empty
  paragraphs there are still the ones read (`Muya/lib/utils/blankLines.js`). The check imports and exports every
  pair of block kinds (paragraph, heading, three kinds of list, quote, code, table, maths, HTML, rule) with 1-6
  blank lines between them, the same runs at the start and the end of a document, inside a quotation and inside a
  list item; types one key in visual mode on a sample of them; and pins what an edit of the blank lines saves
  (Enter adds an empty paragraph, two lines; Backspace in one removes it, and the run is then written the ordinary
  way). It failed on 679 of 1053 documents before the change.
- `blanklines-show-check.js` — the "show extra blank lines" setting (Settings > Editor, `showBlankLines`, off by
  default). An empty paragraph has a line's height while editing; reading mode and the HTML/PDF export collapsed it
  (`<p></p>`). With the setting on it keeps that height in reading mode and is exported as `<p><br></p>`; off, both are
  as before; the text handed back is the same either way. Before the setting the "on" half failed.
- `bracket-math-check.js` — the "\( \) and \[ \] as formula delimiters" setting (Settings > Editor, `bracketMath`, off
  by default). With it, `\(…\)` is an inline formula and `\[…\]` (its own lines, or a whole line) a formula block, in
  the editor and in the HTML the exports render, and the text handed back keeps its delimiters; an escaped backslash
  before `(` stays text. Off, they are escaped brackets and only `$`/`$$` are formulas. Turning it on or off with the
  document shown takes it in again, its text unchanged.
- `supsub-check.js` — the "Superscript and subscript" setting (Settings > Editor, `superSubScript`, off by default;
  todo F07). With it, `^text^` is raised and `~text~` lowered in the visual editor, in the HTML the exports render and
  in a copy's HTML (the copy's Markdown keeps the marks as written); `~~text~~` is strikethrough and a lone `~` (`1~6`)
  stays text either way; source mode shows the text as it is. Turning it on or off with the document shown draws it
  again, its text unchanged. Before the change a copy's HTML had them as text.
- `new-from-clipboard-check.js` — File > New from Clipboard's paste (`Paste` with `intoNew`) fills the new document in
  reading mode as in editing (text as it is, a web page's HTML as Markdown); reading mode takes no other paste. Before,
  the new tab stayed empty in reading mode.
- `softbreaks-join-check.js` — the "join the lines of a paragraph" setting (Settings > Editor, `joinSoftBreaks`, off by
  default; markdown-linewrap's samples). With it, reading mode and the exports (RenderXhtml for Word and the phone,
  exportHtml for HTML, PDF and pictures) show a single line ending inside a paragraph or quotation as a space, and as
  nothing between two Chinese or Japanese characters (Korean keeps its space); lines ended with two spaces or a
  backslash, and list items, stay lines. Off, the lines are as in the file in reading mode, and each is a `<br>` in the
  exports; while editing they show as in the file either way, code blocks are untouched, and the text handed back is
  the file's. `spec-conformance-check.js` turns the setting on (CommonMark's output).
- `style-check.js` — lays out `style-fixture.md` (headings, lists, tables, code, quote, maths, footnote, raw
  html) and measures every element: position, size, font, weight, colour, background. A block passes if it is
  within 2px of where it was and within 1px of its size; fonts and colours must match exactly. `--update`
  records, `--theme dark` keeps its own baseline, and `--against <dir>` compares two editor builds directly
  instead of against a baseline — that is how the Windows and Uno bundles are checked against each other:

      node style-check.js --against ../../../Typedown-Uno/Typedown.Uno/Assets/Editor

  The maths in the fixture is measured twice over: KaTeX writes a visible `.katex-html` tree and a hidden
  `.katex-mathml` one for screen readers. Since a whole-document load builds the page from an HTML string
  (see the [September 2026 measurements](../../docs/archive/editor-performance.md)), the hidden tree is parsed as real MathML instead of as elements that
  merely happen to be called `math` — one element fewer, different metrics, and nothing visible changes. That
  is what the baseline was re-recorded for.
- `outline-follow-check.js` — reading mode has no caret, so the outline follows the page. Two things have
  to hold and it checks both: the heading reported moves with the page and comes back, and reporting it
  does not move the page. Its fake host is hostile on purpose — it scrolls to whatever `cur` a state report
  carries, which is what the first attempt fed it, so a heading routed back through that report starts the
  loop and the check sees the page moving on its own.
- `code-font-check.js` — code follows the font size setting and the tab size setting: in a code block, in
  inline code and in source mode, measured before and after a settings change. Source mode kept its own
  font size once created (CodeMirror 5) and never heard of the tab size; the Prism themes drew tabs two
  columns wide whatever the setting said. Two Store reviews.
- `theme-contrast-check.js` — inline code, table borders and dividers have to be visible against the page in
  each bundled theme: colours are composited the way the browser paints them and compared as contrast
  ratios. Light inline code was white at 70% on a near-white page (ratio 1.05), dark table borders 1.25;
  two Store reviews. Inline code now has its own variable, `--inlineCodeBgColor`, falling back to the
  code-block colour for themes without it. The style baselines were re-recorded for this: the fixture's
  `==highlight==` renders as `<mark>` now and the inline-code fill changed, nothing else moved.
- `anchor-link-check.js` — a link to a place in the same document: Ctrl+click while editing, plain click in
  reading mode, and the heading the fragment names lands at the top. Fragments are slugs of the heading text
  the way the export names them, may be percent-encoded, and duplicates number the same way. Two things
  used to defeat it: headings carry block keys as ids, not slugs, so `querySelector('#fragment')` found
  nothing; and the caret-follow rule scrolled back up on the Ctrl key-up, which Muya reports as a selection
  change. Five Store reviews.
- `inline-mark-check.js` — `==text==` is highlight: it renders as `<mark>`, survives a round trip through the
  editor unchanged, exports as `<mark>`, is stripped from the outline's heading text, and HTML with `<mark>`
  imports as `==text==`. Three Store reviews asked for it; the markers used to be plain text.
- `void-html-check.js` — a void HTML element (`<br>`, `<hr>`, `<img>`, `<wbr>` …) has no close tag, so a stray
  `</br>` in `<br></br>` is literal text, not the element's close. Pairing them dropped a character as it was
  typed and destroyed the editor on the next render (a reading-mode round trip). Each case must load back
  unchanged and survive a reading-mode toggle with the editor intact.
- `caret-check.js` — edit mode has to have a caret after every load: the editor focused, a selection inside
  it, and a typed key landing in the text. Checked for the first load and for a load arriving as a tab
  switch. The page side passes; a caret that is missing on Windows is the host holding XAML focus elsewhere.
- `export-tilde-check.js` — a single `~` is text, not strikethrough: a range like `1~6` or `2~5` (common in
  Chinese) survives export intact, and only `~~text~~` strikes through. The export lexer accepted one tilde,
  so an exported PDF struck through the middle of a number range. Checks the editor render and the export.
- `mhchem-check.js` — chemistry with mhchem's `\ce`, inline and as a display block, renders in the editor and in
  the exports (RenderXhtml). The extension was imported as its UMD file, which registers `\ce` on the CommonJS
  copy of KaTeX while the editor and the export render with the ES module copy, so every `\ce` was invalid.
- `math-color-check.js` — colours written as MathJax and LaTeX's xcolor take them (`\color{rgb(0,0,0)}`,
  `\textcolor[RGB]{0,0,255}{x}`, `\colorbox{rgba(...)}`) render in the editor and in the exports; KaTeX reads only
  names and #hex and refused the whole formula. The document keeps what was typed.
- `reference-image-check.js` — a reference-style picture (`![alt][ref]`) loads when the document opens: its source
  text is not left marked failed once the picture is drawn, and a reference to a missing file is still marked
  failed.
- `link-image-check.js` — a picture inside a link (`[![alt](src)](url)`) is drawn inside the link, in its own box.
- `remote-image-check.js` — pictures on the web (stubbed, no network) are drawn whatever their address looks like:
  a badge sent as `image/svg+xml;charset=utf-8`, a server that refuses HEAD, a BMP, a picture sent as
  `application/octet-stream`, http, a redirect; a page or a missing file is still marked failed (todo #18).
  Its icons were `<a>` elements inside the link's `<a>`, so a small document built from the HTML closed the link
  early and left the box empty (a big document is drawn in pieces and was spared).
- `diagram-picture-check.js` — diagrams rendered as pictures (RenderXhtml with diagramsAsPictures): a 9000×9000
  diagram still becomes a picture (drawn at twice its size it passed the canvas limits and came out empty), and each
  picture's text is the diagram's kind and the start of its source.
- `diagram-copy-check.js` — a diagram's copy button (Mermaid, flowchart, sequence, Vega-Lite, failed ones), in the dark
  theme, visual and reading mode: shown on hover, not while the source is edited; a click sends `CopyBlock` with
  the fenced Markdown and a PNG twice the export picture's width, opaque and light; a failed diagram sends its code
  only; text, change reports, caret and selection unchanged. `DUMP=<dir>` writes the PNGs there.
- `copy-blocks-check.js` — the copy buttons of a display formula and of a table, and the menu's Copy table (`CopyTable`),
  in the dark theme, visual and reading mode: a button on each display formula and table, none on an inline formula, a
  table's just above its top right corner, none while the block is edited; a formula sends `CopyBlock` with its `$$`
  Markdown and a PNG twice its size at 16px, opaque, black on white (one KaTeX cannot read: its text only); a table its
  Markdown as written (compact stays compact) and HTML with the header row in `<th>`, 3×3, each column's `align`, bold,
  italic, code, link, strike-through, a formula in a cell as its TeX; the right-click in a cell reports `isTable`; text,
  change reports, caret and selection unchanged. `DUMP=<dir>` writes the formula PNGs there.
- `table-backspace-check.js` — Backspace in a table cell stays in that cell: one too many after emptying a cell went on
  into the cell before (or out of the table into the heading above), deleted its text, and the typing landed there. An
  empty table still becomes a paragraph with Backspace in its first cell.
- `table-cell-check.js` — a table cell emptied by selecting its text and deleting it, or typed over, takes what is
  typed next; Shift+Enter and Alt+Enter put a line break (`<br/>`) in the cell, which shows as a second line and is
  written back as it was loaded. Two Store reviews (the emptied cell, and "Alt+Enter as in Excel" for a second line).
- `xhtml-toc-check.js` — the document rendered as XHTML for another format (RenderXhtml) keeps its `[TOC]` line's place
  as an empty `div.table-of-contents`, for the host to fill with that format's own table of contents.
- `xhtml-math-check.js` — RenderXhtml with mathAsTex writes each formula as its TeX (`span.math-tex`,
  `span.math-tex-display`) instead of KaTeX's drawing, whose MathML (with the TeX) the sanitizer drops.
- `xhtml-footnote-check.js` — RenderXhtml turns numbered, named and multi-paragraph footnotes into references and
  note content for a host writing another format, even though the host does not send a footnote setting.
- `export-anchors-check.js` — the HTML that becomes the PDF links its contents to the headings the parser rendered
  (not to a scan of the source lines, which found headings inside code fences and missed setext ones), and a dense
  table gets column widths by its content.
- `wordcount-mode-check.js` — the word count is the same in the visual editor and in source mode (source mode counted
  every character and split words at spaces only, so a mode switch moved the count with nothing written).
- `wordcount-plain-switch-check.js` — a long plain text left quickly for a Markdown file: every count reported under a
  load is of that load's text (the user, 2026-11-15: a .txt's 520,000 characters went into the writing statistics as
  written into a Markdown file, nothing typed).
- `export-pdf-check.js` — the exported HTML carries what the PDF is made from: images by absolute path (so
  they survive being opened from a temp file) and KaTeX fonts by real address (so a formula keeps its font).
  A PDF is then produced from that HTML with a document outline, and the outline is checked to have an entry
  per heading. Three Store reviews: PDF loses images, PDF has no bookmarks, the formula font changes.
- `print-check.js` — printing prints the editor page itself, in its own theme. Under print media none of the
  editing chrome is visible (block icons, tool bars, drag handles, syntax markers), every block is laid out
  even past the off-screen rule (which would print blanks), the page is white on a dark theme, and a long
  code line wraps instead of printing a scrollbar and losing its end (a Store review from 2022). Printing
  used to render an export with the GitHub stylesheet, which is why "the print did not look like the
  document".
- `outline-jump-check.js [--file doc.md]` — clicks every heading in the outline. Each has to land at the top
  of the window (16px below the edge, or as far as the page goes at the end of the document) and end up
  marked in the outline. The heading used to land 320px down, the caret's offset, so the section before it
  showed at the top and the follower marked that one: 3 of 40 at the top, 1 of 40 marked, before the fix.
- `open-position-check.js --file doc.md [--scroll N] [--line L] [--readonly 0|1] [--click "5.4.1"]` — opens a
  real document the way the host does, with a remembered caret and scroll offset, and records every move
  of the page and every outline report for the first seconds, then reads it with the wheel. The page has
  to settle where the host asked, the outline may not be left pointing at a place the page merely passed
  through, and no state report may arrive without a current heading. Written for a report that lost its
  outline highlight; what it found instead was the page leaving the remembered offset for the remembered
  caret a quarter of a second after landing — the load's own selection change, arriving through two timers,
  treated as a caret movement. It failed on that bundle (settled at 97, not 6000) before the fix went in.
- `idle-quiet-check.js` — an editor left alone must send nothing and re-render nothing. A stream of reports
  with nobody typing shows up as an outline that flickers and collapses, a selection that cannot be dragged
  because it dies on every render, and eventually a crash.
- `tab-stress-check.js` — twelve switches in a row, the way a tab bar is actually used: one editor element
  and one editable root throughout, and nothing sent once the switching stops.
- `tab-state-check.js` — what the host is told after a switch. The outline, the word count and the caret
  all reach the host through StateChange, and restoring a document already built produces no change of its
  own, so the report has to be asked for — at the wrong moment it goes to an editor that is no longer
  listening and the outline goes on describing the previous document, which is what shipped.
- `scroll-yield-check.js` — the hold that keeps a long document at its offset has to let go the moment the
  reader moves the page, by wheel, key, pointer or touch. Each gesture gets a page of its own: sharing one
  meant only the first met a live hold, and the check passed against a build with the guard removed.
- `tab-switch-check.js` — switching tabs between a long document and an ordinary one, both directions.
  `--big`, `--small`, `--rounds`. It reports **blocked time**, not only when the content appears: what a
  reader feels is how long the window stops answering, and work that lands after the content does still
  counts — measuring up to first paint once had me reporting a win that could not be felt. It switches with
  the text the editor reports back, not the file as written, because that is what the host stores and hands
  over, and anything else is a load of a different document.
- `paragraph-command-check.js` — paragraph commands (the Paragraph menu, its shortcuts, the block menu) change what
  is selected and nothing around it. A heading made in a paragraph of several lines (single line breaks) takes only
  the line the caret is on and leaves the lines around it as paragraphs; it used to join the whole paragraph into
  the heading. A selection made with Shift+Down ends at the start of the next block, and one started at the very end
  of a block begins in the block before: neither block has anything selected and neither is changed (quoting two
  paragraphs quoted the third, and a heading command on such a selection did nothing). A list in a selection made
  into a list gives its items to the new list instead of becoming one item holding the whole list ("1. - a", with
  the paragraph after it as item 2), and lists of the kind chosen, all of the selection, stop being lists. Two
  Store reviews (the second: "changing the list format easily turns the text after it into a quote"). After every
  command the page's top-level blocks must be the document's, each once and in order, and a letter typed at the end
  of the last block on the page must land at the end of the document: a render that replaced the page only up to a
  stale key drew the block after the selection twice while the Markdown was right. Enter over a keyboard selection
  shares that render and is checked the same way.
- `codeblock-save-check.js` — code typed into a code block is in the text a save writes while the caret is still in
  the block, in a short document and in one long enough for the text report to be throttled (FlushContent brings it
  up to date). A Store review on 1.2.18 lost the code block when Save came straight after it. Fails against a bundle
  whose flush does nothing.
- `legacy-issues.js` — the issues reported against the original Typedown, in one run: raw html renders with its
  inline CSS, a code block is in the saved markdown the moment it is typed, a table cell whose text is selected
  and deleted still takes input, PageUp/PageDown keep moving.
- `roundtrip-check.js '"md..."' ...` — import each markdown string into Muya and print blocks + exported markdown.
- `handshake-check.js` — LoadFile → FileLoaded handshake: FileLoaded carries the original source text and the
  load id, a superseded load leaks nothing, an edit afterwards reports MarkdownChange (exit code 1 on failure).
- `scroll-flash-check.js` — a tab switch hands the document over with the offset it was left at; this samples
  where the page actually is over the frames that follow. Laying out a long document goes on well past the
  first paint and the browser can drop the position with nobody scrolling, which showed as the top of the
  document appearing for a moment. `--trace` records every scroll call with its stack and watches the editor
  root for replacement — useful when hunting, misleading when timing, so it is off by default.
- `scroll-restore-check.js` — a load that carries `scrollTop` (remembered offset, read-only mode) lands at that offset instead of at the caret; a load without it starts at the top.
- `export-check.js '"md..."'` — run the HTML export pipeline and print the body (upstream #48 emphasis case by default).
- `scrollup-check.js` — Up arrow must scroll the caret back into view (upstream #51).
- `lt01-check.js [--only open,end,search] [--prof name] [--trace name]` — LT01 (Tools/AutomationE2E LongTimes.cs) in the
  page alone, on a document made by `gen-lt01.js` in the shape of the 1.5 MB one LT01 was reported with (2,900 top-level
  blocks, dense in raw HTML: tables, styled divs, `<details>`, runs of span-styled lines; no real text): its text on
  screen, drawn whole, the longest frame gap meanwhile, Ctrl+End right after opening, and a search for a word near the
  end right after opening (the host's find bar: `SearchOpenChange`, a `Search` per letter, `Find` next). LT01's limits.
  The local machine is not the W10 PC: compare runs with each other.
- `html-source-check.js` — the source of a raw HTML block is highlighted only while the caret is in it (hidden otherwise,
  the preview standing for it); out of it, it is its plain text, and a search match in it is still marked. Highlighting
  every hidden source was 60% of drawing LT01's document (20 MB of HTML for the page, 430,000 elements).
- `room-style-check.js` — the room a long document drawn a part at a time keeps for its rest is written into rules for
  the root's ::before and ::after (parser/render/roomStyle.js), never on the root: a change of the root's own style
  restyled every block under it, 35-60 ms a write on 2,900 blocks (LT01: slices of 80-250 ms instead of 40).
- `notice-host-check.js` — the notice that the first visual edit may rewrite part of a document is the host's card
  (FirstEditNotice, like the export's), nothing in the page: the page tells the host once per load, after the document is
  on the screen, with the text it has for it; it says it is gone in reading mode; a document with nothing to lose gets none;
  the document never moves for it.
- `search-race-check.js` — Enter in the find bar (`Find`) right behind the last letters (`Search`), all in one task after
  a shorter prefix was searched on its own: the step works on the matches of the text in the bar. The prefix's search was
  done again after the last one (its React effect, flushed late), and the step went to one of its matches (w10, LT01).
- `find-list-check.js [--only previews,cap,activate,modes,edit,long]` — the find bar's results list ("Search in document"
  in the side pane), the page's half (services/findResults.ts, services/findPreview.ts): the previews of matches in a
  heading, a paragraph (bold, a link's text, a link's address), a list, a table and a code block - plain text, the match
  marked, 40 characters of context each side; the exact count and the 500-entry cap; an entry chosen (`FindActivate`)
  selects exactly its match and makes it the bar's current one (`FindState`) in visual, source and reading mode, also
  from a list sent before the search narrowed; typing a match in while the list is open sends it again with the caret
  where it was; a new document sends its own. On `gen-lt01.js`'s document right after opening: the list within 1 s, the
  last entry (block 2918 of 2928, not drawn yet) in the window and selected within 1 s, no frame gap over 200 ms. This
  machine's own drawing of that document comes near 200 ms when it is busy (lt01-check's open shows the same, and the
  same steps with the list closed do too): compare with lt01-check run alongside.
- `review-check.js` — review mode on the page (services/reviewSession.ts, docs/todo.md "审阅模式"): a document loaded
  with its baseline; typing marked as the reader's revision (green, underlined) and reported (`ReviewState`); a
  program's write (`ApplyDocumentEdit` with its `source`) marked with the program's name; a deleted paragraph a strip;
  accept all of one source into the baseline; the buttons beside the revision `next` went to; Alt+Backspace rejects
  (the text the baseline again, told as the reader's edit); the marks in source mode; hidden and off (`ReviewSet`); the
  revisions the host kept matched again on a load. Nothing of the marks in the text.
- `review-matrix.js [--only <doc,...>] [--modes visual,source] [--edits ins,del,...] [--quick] [--json <file>]` — review mode
  across 31 small documents (lists of every kind, emphasis with _ and __, setext headings, ~~~ and indented code,
  tables, lazy quotes, HTML, footnotes, math, YAML, hard breaks, escapes, trailing spaces, blank lines, tabs, reference
  links, Chinese and English mixed, CRLF, a BOM, no final newline, repeated lines) × edits (a letter typed, deleted, a
  word replaced, an input method's character, Enter, Backspace joining blocks, a paste of two lines, Ctrl+B, the host's
  undo, a program's write) × places (a block's start, middle, end, inside bold or a link, the first and last block) × the
  two editors, and the ways through (a mode switch, a save, review off and on, a reject then another edit, a long
  document with forty revisions far away). Each cell: nothing revised by a load; the revisions are the edit and mark no
  more than it and a little; in the visual editor each mark where its text is (a deletion never inside a hidden mark);
  reject all gives the baseline back, accept all makes it the text; nothing of the marks in the text. Prints a table
  (with the ways the diff took: lines paired, taken whole, groups unpaired, comparisons given up) and the page's errors.
- `stacked-format-check.js` — a word with several formats at once (`***x***`, `**_x_**`, `_**x**_`, `<u>**x**</u>`,
  `**<u>x</u>**`, `~~**x**~~`, `***<u>x</u>***`, `~~***x***~~` ...) and a format pressed there (`Format`, as the context
  menu, the Format menu and the shortcuts send it): that format comes off, the inner one as well as the outer, with the
  caret in the word (it stays after the same letter) or the word selected (it stays selected, and a second press puts the
  format back); the others stay; the host has the text; Clear format takes them all off. Only the outermost came off
  before (the user, 2026-11-14), and `_**x**_` was not drawn as formatted. With the marks selected too (Ctrl+A in the
  paragraph by a real key, or a selection past the word's ends), every format the selected letters all have shows
  pressed, none with plain text or a space selected too; each pressed after Ctrl+A comes off (the others stay, the word
  stays selected) and comes back on a second press, a missing one goes on once (no `****`). Only the outermost showed
  before (the user, 2026-11-15).
- `caret-format-check.js` — a format pressed with the caret alone in plain text (Bold, Italic, Strikethrough, Underline,
  Inline code, by `Format`) waits for the text typed, as in Word: shown pressed after the press, the text unchanged
  and no change told to the host; pressed again at the same caret, the text as it was (no `********`) and the caret
  where it was; pressed and then a real click on another line, or an arrow, without typing, nothing left in the page's
  or the host's text (no empty `****`) and what is typed then plain; typing after the press types formatted text (the
  caret staying in the format), reported as letters typed; Bold then Italic both, Italic pressed twice taken back;
  Chinese committed by an IME (CDP composition) after Bold, bold. Empty marks stayed and a second press doubled them
  before (the user, 2026-11-15).

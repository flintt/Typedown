# 测试

Typedown 的测试分几层，越往下越接近真实使用，也越慢、越依赖环境。改动落在哪一层，就至少跑那一层；发布前按 [Windows 真机验证](windows-verification.md) 走一遍。

| 层 | 在哪里 | 测什么 | 运行环境 | CI |
| --- | --- | --- | --- | --- |
| 可靠性单元测试 | `Tests/Typedown.ReliabilityTests` | 设置文件、SQLite 迁移、原子写入与备份、安装清单和架构 | Windows（.NET 10） | Build 工作流的 reliability 作业 |
| 自动化单元测试 | `Dev/Typedown.Automation.Tests` | 自动化协议、方法表、文档编辑与冲突、CLI、MCP、示例客户端、屏障、应用与测试宿主分离、S3 签名、上传记录 | Windows 或 Linux（.NET 10） | Build 工作流的 unit 作业（Linux） |
| 手机协议测试 | `Tests/Typedown.MobileProtocolTests` | 收发协议的测试向量、中转响应和配对 | .NET 10 | 本地运行 |
| 编辑器单元测试 | `Dev/Typedown.Editor/src/**/*.test.*` | 编辑器前端的纯逻辑 | Node 20（jest） | 每次构建 |
| 编辑器集成检查 | `Tools/EditorBench/*-check.js` | 构建好的编辑器在无头 Chrome 里加载、切换模式、编辑后源码是否被改写 | Node + Chrome | 下面列出的几项 |
| Windows 端到端测试 | `Tools/AutomationE2E` | 真实窗口、真实按键、WebView2、多窗口、保存、主题、图片上传等，通过自动化接口和 UI Automation 驱动 | Windows 桌面会话 | 否，本地跑 |
| 发布候选检查 | `Tools/AutomationE2E/windows-rc-check.ps1` | 已安装的程序：直接客户端、`typedownctl`、`typedownctl mcp`、安装目录里的示例 | 装好待发布版本的 Windows | 否 |
| 人工验证 | [windows-verification.md](windows-verification.md) | 自动测试覆盖不到的：安装升级、文件锁、输入法、真实文件 | Windows | 否 |

Uno 版（Typedown-Uno 仓库）有自己的检查脚本，见那边的 `docs/testing.md`；两边共用的自动化等价场景在 `Tools/AutomationE2E/equivalence`。

## 单元测试

```bash
dotnet test Tests/Typedown.ReliabilityTests/Typedown.ReliabilityTests.csproj -c Release
dotnet test Dev/Typedown.Automation.Tests/Typedown.Automation.Tests.csproj -c Release
dotnet test Tests/Typedown.MobileProtocolTests/Typedown.MobileProtocolTests.csproj -c Release
```

```bash
cd Dev/Typedown.Editor
yarn install --frozen-lockfile
CI=true yarn test --watchAll=false --runInBand
```

## 编辑器集成检查

先构建编辑器（在 `Dev/Typedown.Editor` 里运行 `yarn build`，会自动复制 Mermaid 资源），产物在 `Dev/Typedown/Resources/Statics`。然后：

```bash
cd Tools/EditorBench
npm ci
export CHROME=/opt/google/chrome/chrome      # 或者 Chrome 的其他位置
NODE_PATH=../../Dev/Typedown.Editor/node_modules node handshake-check.js
npm run check:source                          # 自动化写入依赖的源码映射检查
```

每个检查脚本开头的注释说明它防的是哪一个问题；`STATICS=<目录>` 可以换一份编辑器构建。性能基准和其余检查见 [Tools/EditorBench/README.md](../Tools/EditorBench/README.md)。

CI 的“Test editor integration”一步运行这些：

<!-- BEGIN generated: editor-checks -->
- `keep-source-typing-check.js`: Typing in a document not written as Muya writes it (the audit's P2, 2026-12-23).
- `handshake-check.js`: Verifies the LoadFile -> FileLoaded handshake: FileLoaded must report the original source and the load's id, nothing for a superseded load may leak through, and no MarkdownChange precedes FileLoaded.
- `reading-source-check.js`: Regression (source-text mapping stability): viewing a document must never rewrite its source.
- `mermaid-lazy-check.js`: mermaid.min.js (3.5 MB) loads only when a document draws a diagram (public/lazy-mermaid.js): a document without one never requests it, a document with one requests it exactly once and the diagram is drawn.
- `mermaid-edit-check.js`: Rapid Mermaid edits used to start overlapping renders against one shared queue.
- `mermaid-typed-check.js`: A diagram written by hand in visual mode: typing ```mermaid and Enter must give the diagram block with its preview (not a plain code block that only became a diagram after a tab or mode switch reloaded the document), and the caret must be able to leave it - by clicking the paragraph below, which the floating preview used to cover, by clicking above, or with the arrow keys - after which the new diagram is shown.
- `security-check.js`: Raw HTML and rich renderers belong to Markdown, but they must never become script in the trusted editor page.
- `document-reach-check.js`: What a document opened in the editor can reach beyond itself (audit 2026-12-23 L20, L21): - a Vega-Lite chart's "data": {"url": ...} was fetched as the document opened (a server on this computer asked by a file the reader only opened); the chart's own data (values, a data: URL) is still drawn, a spec's usermeta.embedOptions do not turn the actions menu on; - raw HTML's id and name became properties of window (<a id="__typedownProgressiveNoPause"> set a test switch the page reads) and its class names were the editor's own (<span class="ag-code-copy">); a link to a raw HTML anchor (#target, <a name="legacy">) still lands on it.
- `xss-open-check.js`: Opening a document must never run what it holds: every payload of xss-corpus.js is loaded into the editor - editing, reading, through source mode and back, and with each diagram renderer - and nothing may run, nor may the page hold an event handler, a script, a frame or a javascript: address afterwards; a click on a link asks the host to open nothing that runs.
- `xss-paste-check.js`: A paste must never run what is on the clipboard, and a copy must never run what is in the document.
- `xss-export-check.js`: What the page hands the host for an export must not carry what the document held: every payload of xss-corpus.js is exported as HTML (Export: the file the host writes for HTML, and prints from for PDF) and rendered for the other formats (RenderXhtml), and the result, opened as a page of its own with scripts allowed, may run nothing and hold no handler, script, frame or javascript: address.
- `csp-check.js`: The editor's page has a Content-Security-Policy (public/index.html): script runs only from the page's own files.
- `reading-copy-check.js`: Copying in reading mode, and copy as plain text.
- `paste-web-check.js`: HTML pasted from web pages and online editors, as Windows hands it to the page (Paste: text and HTML; HTML may carry the clipboard's CF_HTML header with the page's SourceURL), through the real paste path: tidied, sanitized, turned into Markdown in the editor's own style.
- `source-replace-check.js`: Source mode's Replace on the text as it is, and its undo history per document (the audit's E01, E02): - Replace All twice: "cat cat END" with cat -> X is "X X END", and the second time changes nothing (it cut the text at the first search's positions, "X X"); - a word typed before the matches after the search, then Replace: the match is replaced, not the text where it was; - Replace (the current one) twice: each time the next match; - document A loaded, then B: B's undo history is empty (Vim's u turned B into A); - a regular expression's groups in a replace, and one that backtracks for minutes not holding the page (P07), in both editors.
- `code-entities-check.js`: HTML entities in code are code: a fenced or indented block showing how to write &amp; or &ouml; keeps them as written, in the visual editor and in what a save writes, as CommonMark has it.
- `memory-lifecycle-check.js`: Memory the editor keeps after it is done with something (the audit's 9 and 28; the store's two Memory failures on 1.3.9.0, 2026-11-10): - visual and source mode switched back and forth on a long document with no footnotes: one footnote tool and one of each floating tool on the page, and the JS heap after a GC not growing round after round (each switch left a footnote tool and about 4.7 MB behind, fixed in 34a8341e); - 25 documents with 20 formulas each, then one with none: no formula kept (500 were, 10.9 MB of a 22.6 MB heap); - 20 long documents: the tokens kept within their bound (the audit's P4).
- `plain-typography-check.js`: A plain text file laid out as prose is in the body text's font and the preset's paragraph rules, as the visual editor's paragraphs are (the user's list, 2026-11-11, 6): it was drawn in the source theme's code font whatever was set, and a preset's first-line indent, justification and letter spacing did nothing there.
- `inline-marks-edge-check.js`: Bold, italic, strikethrough and highlight show their markers only with the caret at one of them (the user's list, 2026-11-11, 9): a click in the middle of a bold word showed the ** on either side and the text moved under the pointer.
- `context-objects-check.js`: The context menu's items for the object right-clicked (the 2026-11-11 menu report): the page tells the host, as the right button goes down, whether it is on a table, a link (its address), a code block, a display formula or a diagram (ContextMenuTarget), and does the item's action on that element (ContextMenuAction): copy the code, copy the formula or diagram, remove a link keeping its text.
- `image-placeholder-check.js`: A picture dropped or pasted goes in as a placeholder ("loading-…") while the host makes it ready, then takes what the host made of it (ContentState.settleImagePlaceholder, shared by the drop and the paste - the modularity audit's M08): - made ready: the host's address, the file's name as its text; - failed: its own address kept, the name as its text - "loading-…" was left in the document for good; - the placeholder deleted meanwhile: nothing put back.
- `export-mermaid-error-check.js`: A document with a Mermaid diagram whose text Mermaid cannot read, rendered as the exports render it (RenderXhtml, the path of the PDF, HTML and other exports).
- `renderer-failure-check.js`: What the page does when a part of it fails: a renderer that cannot be loaded (Mermaid's script refused), and an error nothing catches.
- `spec-check.js`: Drives every CommonMark 0.31.2 example through the editor and locks what comes back out.
- `link-image-check.js`: A picture inside a link (`[![alt](src)](url)`) is drawn inside the link, in its own box.
- `remote-image-check.js`: Pictures on the web (todo #18, "network images do not show").
- `diagram-picture-check.js`: Diagrams rendered as pictures (RenderXhtml with diagramsAsPictures, what a host turning the document into another format asks for): a big diagram still becomes a picture - drawn at twice its size it went past the browser's canvas limits and came out empty ("data:,") - and each picture's text says what it was: the diagram's kind and the start of its source, not just "diagram".
- `table-backspace-check.js`: Backspace in a table cell stays in that cell: one Backspace too many after emptying a cell went to the end of the cell before, the next deleted that cell's text and what was typed next landed there - a reader saw "a cell emptied takes no typing" and lost its neighbour's text.
- `xhtml-toc-check.js`: The document rendered as XHTML for another format (RenderXhtml) keeps the place of its [TOC] line: an empty div.table-of-contents where the table of contents goes, which a host fills with that format's own (Word's).
- `xhtml-math-check.js`: The document rendered as XHTML for another format (RenderXhtml) with mathAsTex: each formula is its TeX, inline in a span.math-tex and on its own line in a span.math-tex-display, for a host writing formulas its own way (Word's equations).
- `bracket-math-check.js`: The "\( \) and \[ \] as formula delimiters" setting (Settings > Editor, `bracketMath`): with it, LaTeX's \( ...
- `new-from-clipboard-check.js`: File > New from Clipboard pastes into the new document it made, in reading mode too (`Paste` with `intoNew`), which takes no other paste: the new tab stayed empty there (the user, 2026-11-14).
- `xhtml-footnote-check.js`: The document rendered as XHTML for another format (RenderXhtml) carries its footnotes as section.footnotes and a.footnote-ref, as the HTML export does: the host sends no footnote option, and the export uses the editor's own default (footnotes on) - [^1] stayed literal Markdown there.
- `export-tables-check.js`: Tables through every way out of the editor (a reader's report, 2026-12-08: "many tables are not tables after the export" - the Word export with review mode's revisions kept; and what they copied showed two more defects).
- `export-anchors-check.js`: The HTML that becomes the PDF must link its contents to the headings the parser actually rendered.
- `wordcount-mode-check.js`: The word count is the same in the visual editor and in source mode: source mode counted every character and split words at spaces only, so a mode switch moved the count with nothing written, and what follows the count's changes as edits took the jump for writing.
- `wordcount-plain-switch-check.js`: A long plain text left quickly for a Markdown file: every count the page reports under a load is of that load's text (the user, 2026-11-15: the writing timeline had a 14,740-character Markdown file written by some 527,000 characters in one minute, nothing typed - a 628,000-character .txt had just been shown and left for it).
- `details-check.js`: <details> blocks (Settings > Editor > Details blocks, on unless turned off; Typedown issue #1): a <details> with its summary and the Markdown in it is one block - its summary a line of its own, the blocks in it shown while it is open - opened and closed by its toggle or a click on its summary, the document not changed by that; written back exactly as it was read, in every form taken; the exports render it as a <details> with the Markdown in it rendered.
- `details-edit-check.js`: Editing <details> blocks (detailsCtrl; Typedown issue #1, its author's proposal): a double click on the summary edits it (a single click opens or closes the block, step 1), Enter in the summary goes into the block, opened; the arrows pass over a closed block's content; Backspace at the summary's start takes the block apart; Paragraph > Details block wraps the paragraph and takes the block apart again; "<details>" typed and Enter makes one; closed with the caret in it, the caret goes to the summary.
- `details-more-check.js`: <details> blocks with the rest of the editor (detailsCtrl, step 3): a search's match in a closed block opens it; the outline lists the headings in blocks and a jump to one opens its block; a block copied as Markdown is written as the editor writes it, and a page's <details> (GitHub's HTML) pasted becomes a block; an export for a PDF opens every block.
- `details-paste-check.js`: A <details> block's summary is one line of text: nothing typed, pasted or sent in from the host turns the block into something else.
- `tab-keys-check.js`: Tab and Shift+Tab in the visual editor: what they do reaches the host (the text it gets back, FlushContent) - the editor handled the key and told nothing, so the host kept the text from before and a save at once lost the indent.
- `arrow-edge-check.js`: Up on the first line of a document goes to the start of that line, as in any text box - the visual editor took the key and did nothing, so the caret stayed where it was.
- `nested-list-enter-check.js`: Enter on the last, empty item of a nested list makes an item of the list around it - one level out, as in a word processor - and Enter on that one leaves the list.
- `hr-delete-check.js`: Backspace at the start of the block after a thematic break, and Delete at the end of the one before it, take the break away and leave the caret where it was; the next one joins the two blocks as usual.
- `auto-pair-check.js`: An opening `*`, `_`, `~` or `$` typed in a paragraph gets its closing one put in after the caret; when the next key is a space, or a digit after `$`, it was no opening mark and the closing one is taken out again.
- `code-font-fallback-check.js`: Chinese in code (a code block, inline code, a math source) is drawn in the text's font - the one chosen in the settings, or the system's sans-serif - not the browser's monospace fallback (SimSun, a serif one, on Chinese Windows); the Latin letters stay in the monospaced font.
- `line-numbers-check.js`: Settings > Editor > Line numbers in code blocks: a number beside each line of a fenced or indented code block - level with its line, as many as its lines after Enter and Backspace there - and none for a diagram's or maths' source; the lines do not wrap (a long one scrolls across); the numbers are not text (not in the file, not in a copied selection); off, there are none.
- `enter-closing-marks-check.js`: Enter with the caret just before a format's closing marks splits the line after them: the marks stay with their text.
- `triple-click-format-check.js`: A triple click selects a block up to the start of the next one (the browser takes its line break too); Bold or Strikethrough then (the context menu, a shortcut: the host's Format) formats that block only.
- `stacked-format-check.js`: A word carrying several formats at once - bold and italic, bold and underlined, struck through and bold - and a format button pressed there (the context menu's, the Format menu's or its shortcut: all are the host's Format): the format pressed comes off, whichever of them it is, with the caret in the word or the word selected; pressed again on the selection it comes back.
- `caret-format-check.js`: A format pressed with the caret alone in plain text (nothing selected) - Bold, Italic, Strikethrough, Underline, Inline code, by the context menu, the Format menu or a shortcut (all are the host's Format).
- `stacked-flanking-check.js`: Stacked formats right next to letters (todo 20, 2026-11-11: "Some***ab*** x", "***ab***text" and "~~**ab**~~text" were shown as their marks): CommonMark decides whether a run of * or _ can open or close by the characters on either side of the whole run (left- and right-flanking, 6.2), not by the characters next to the part of the run one format takes.
- `duplicate-check.js`: Paragraph > Duplicate puts a copy of the block with the caret after it, and the host has it.
- `scroll-past-end-check.js`: Settings > Editor > Scroll past the end: scrolled all the way down, the last line comes up to about the middle of the window, in editing and reading; off (the default), it stays at the window's bottom as before.
- `theme-text-colour-check.js`: A custom theme's text colour on the page: paragraphs, lists, tables in --editorColor, the theme's own, as the theme designer shows it.
- `select-all-steps-check.js`: Settings > Editor > Select all in steps (a reader's request, 2026-11-02): Ctrl+A (the host's SelectAll) selects the caret's paragraph, then each block around it that holds more, then the document; in source mode the paragraph, then the document.
- `plain-text-check.js`: A plain text file (.txt, .text, .log; Settings.PlainTextShown): nothing in it parsed as Markdown (a reader's request, 2026-11-02).
- `list-drag-check.js`: A list item dragged by the handle shown beside it (a reader's request, 2026-11-02; the handle alone, not the marker): up and down its list, deeper under the item above (dragged right) and out again (left), with the items nested in it; an ordered list renumbered; Escape drops a drag; a drag from the marker moves nothing.
- `list-copy-check.js`: An ordered list copied stays ordered (a reader's report, 2026-11-02: the outer list of a copy came out as bullets).
- `plain-switch-check.js`: Switching between a long Markdown tab and a plain text tab (a reader's report, 2026-11-02: switching to and from a long .txt was slow - back to the Markdown file took 3-4 s, against half a second between two Markdown files).
- `source-viewport-check.js`: The source editor scrolls itself and draws the lines on screen, not the whole text (a reader: a long .txt was slow - the page scrolled and the editor's viewport was every line, a 40,000-line file took 20 s to open).
- `progressive-apply-check.js`: An automation write (ApplyDocumentEdit) while a long document is still being drawn a part at a time: it is applied exactly, the host gets that text, and once drawn the page shows the changes at both ends - with the changes highlighted and scrolled to as well.
- `prototype-names-check.js`: No method of the editor's ContentState is defined twice.
- `heading-list-keys-check.js`: Keys in headings and lists that the key matrix (key-matrix-check.js) found wrong, 2026-11-01: - Enter in the middle of a heading: the new heading had the caret before its "#" marks (the next letter made it the paragraph "X## rest"), and with the caret after a format's opening marks Enter threw.
- `keep-source-on-save-check.js`: A document past KEEP_SOURCE_UP_TO (300,000 characters; 150,000 before the local way), edited in one place: while typing the host gets the editor's own export (the whole document in the editor's way of writing it - keeping the reader's source can need the whole document read back, a fifth of a second and more past this length, too much for every change); asked with keepSource (a save the reader made, a close) it gets the reader's own text with only the edit in it.
- `fence-line-check.js`: "~~" typed at a line's start for a strikethrough was auto-paired into the line "~~~~" - a code fence once the file was read again (opened, source mode and back, an automation write): the rest of the document became a code block, and the closing "```" the editor then wrote stayed at the document's end (a reader's report, 2026-11-01).
- `key-matrix-check.js`: The editing keys and the host's editing commands, each in each kind of block at its start, middle and end, an X typed after to show where the caret went.
- `review-check.js`: Review mode on the page (services/reviewSession.ts, docs/todo.md "审阅模式"): a document loaded with its baseline, what is typed marked as the reader's revision, what a program writes marked with its name, a paragraph deleted shown as a strip, accept (into the baseline) and reject (the text put back) from the host's commands and the keys, the marks in source mode too, hidden and gone when the host says so - and nothing of it in the text.
- `review-layout-check.js`: How review mode draws its revisions in the visual editor, checked by the page's own geometry and styles (not by pictures): the two sets of samples the user went through (2026-11-07) - twenty list edits and twenty edits of other blocks, each loaded with one baseline.
- `review-reading-check.js`: Review mode in reading mode (docs/todo.md 2026-11-20 用户清单 17): the revisions are marked and can be gone through, but nothing there accepts or rejects one - no buttons beside it (hover, caret or the host's next), not Alt+Enter or Alt+Backspace, not the host's commands, not the right-click menu (the page reports no revision under the pointer).
- `review-views-check.js`: Review mode's views, as Word's (the user, 2026-12-08: "审阅在不显示时候不能接受或拒绝；支持显示修订前和修订后，像word那样"): markup (the revisions marked: the only view where they are accepted or rejected), final (the text as it is, nothing marked) and original (the text before the revisions over the editor, read-only).
- `review-typing-perf-check.js`: Typing with review mode on and many revisions (the user, 2026-11-24: typing lagged with the revision marks shown; the performance review's P14 measured 344 ms a key at 300 revisions, 75 with review off): a document of 300 paragraphs, each one word off its baseline, a few code fences among them; twenty letters typed in the middle with review on and with it off, each key timed from its press to two frames drawn.
- `review-throttle-check.js`: The text's report to the host is throttled while typing in a long document (Muya's dispatchChangeContentChangeThrottled: at most one every 250 ms).
- `outline-move-check.js`: A section moved by dragging its heading in the outline (docs/todo.md 2026-11-20 用户清单 28, as Obsidian does): the host sends MoveSection { from, to, where } with the headings' slugs; the heading moves with everything under it up to the next heading of its level or higher, its sub-sections included - before or after the target as its sibling, or into it as its last sub-section - every heading in it raised or lowered by the same steps.
- `outline-click-jump-check.js`: A heading chosen in the outline, then clicked in the document, then Ctrl+A: the page stays where the outline put it (the user, 2026-11-24: the outline's "上架检查清单", then the same heading clicked in the document, the page jumped - 4509 and back to 8177 in hp88's log, where the caret had been - and Ctrl+A jumped too).
- `hide-done-check.js`: Reading mode hides what is done (docs/todo.md 2026-11-20 用户清单 18, the reading-mode half): with the setting on, a list item or paragraph struck through whole and a ticked task are folded away, each run of them one line "N hidden · Show" that opens it; an ordered list keeps its numbers (the hidden items still count); a paragraph with a few words struck stays.
- `hide-done-typing-perf-check.js`: Typing with Hide Done Items on (the user, 2026-11-24, trial 1.4.3.19 on hp88: "lag to much, a least 1~2 sec", review's marks off - a document of 26k characters, 37 runs folded, typed into a long numbered list): each key took every fold off the whole document and put them back, and the place of the caret's line then read - the page styled and laid out whole, 111 ms a key against 40 with it off there.
- `autolink-delete-check.js`: A line that is only an address the editor links by itself (a URL or an e-mail), its text selected whole and deleted, then a click elsewhere (the user's report 41, 2026-11-24): the address came back.
- `picture-convert-check.js`: A WebP or AVIF picture drawn as PNG by the page for the Word export (ConvertPicture -> PictureConverted; the audit of 2026-11-24, F1: both were left out of every DOCX).
- `height-predictor-release-check.js`: The experimental height prediction's page watchers released with its editor (the audit of 2026-11-24, P05): with it on, five switches between the visual editor and source mode added a font listener each and removed none, and its MutationObservers stayed connected, each holding an editor gone.
- `structure-c01-check.js`: Markdown structure the visual editor keeps as CommonMark reads it (the audit's C01, rechecked 2026-11-24): - a "===" or "---" line after a quote's lazy continuation is part of the quote's paragraph or a break after the quote, never a setext heading in it (CommonMark 0.31 example 93: "> foo\nbar\n===" is one paragraph in a quote); - an empty fenced code block stays empty when written out (it gained an empty line).
- `inline-math-align-check.js`: Inline formulas sit on the line's baseline (the user, 2026-11-26): span.ag-math was an inline-block aligned to the line's top, and its KaTeX to the middle, so a tall formula hung down - "对称轴 $y=x$ 与 $y=\dfrac{4}{3}$" had its two equals signs about 8 CSS px apart, a matrix's, a display sum's and an overbrace's 11, 15 and 19 px below the text.
- `hide-done-edit-check.js`: Hide Done Items in the visual editor too (docs/todo.md 2026-11-20 用户清单 18, as the user settled it): the done items fold as in reading mode, the run with the caret in it shown (an item just ticked does not vanish under it); Up and Down go past a fold; Enter at the end of the item before a fold adds the new item before it; Backspace at the start of the item after a fold does not join it to a hidden item, the caret goes to the end of the item before the fold; a selection across a fold deleted takes the hidden items with it.
- `hide-done-undo-check.js`: Undo and redo in a long document keep the caret's line where it was on the screen, Hide Done Items on as off (the user, 2026-11-30, trial 1.4.3.28 on hp: a document of 31,000 characters, 201 blocks, 44 runs of done items folded - each Ctrl+Z and Ctrl+Y made the text jump, to the same place every time).
- `hide-done-select-perf-check.js`: Ctrl+A in a long document answers about as soon as a click, Hide Done Items off or on, and with it on a key, a click and an undo cost what they cost with it off (the user, 2026-12-01, trial 1.4.3.28 on hp88: "performance got worse; Ctrl+A select-all is slow to respond too", and "with Hide done items off it seems slightly better, but still noticeably slow" - a document of 31,000 characters, 201 blocks, 42 runs of done items folded; the selection's count came 126-315 ms after Ctrl+A with Hide Done Items off, 160-804 ms with it on).
- `undo-steady-check.js`: An undo or a redo in a long document moves nothing on the screen but the text it changes, in no frame (the user's 45, 2026-12-01, trial 1.4.4.1 on hp88, "Ctrl+Y / Ctrl+Z make the page jump; after the fix it still jumps slightly": a document of 31,000 characters, 201 blocks, Hide Done Items on).
- `undo-render-check.js`: An undo or a redo in a long document costs no reload, and the first key after it no drawing of the whole document (the 2026-11-17 review's P11: an undo was a SetMarkdown loading the whole text anew, a long one drawn a part at a time, and the next key drew the rest of it at once - 1104 ms on 300,000 characters).
- `move-lines-check.js`: Source mode: Alt+Up/Down moves lines, Shift+Alt+Up/Down copies them (F12, a store review: "no shortcut to move or copy a line"), with one cursor, a selection over lines and several cursors; the host's undo asked for, not CodeMirror's.
- `triple-click-marks-check.js`: A triple click selects the line with its line break, up to the start of the next line - kept so, as the user wants it (it deletes the whole line) - but the next line's marks are not shown: none of its text is taken in (docs/todo.md 2026-11-21 用户清单 31).
- `heading-click-check.js`: A click into a heading changes nothing of the text, however the headings are laid out: centred, letter-spaced, in another font (a typography preset's, "my manuscript" - the store pictures, 2026-11-07: "## 午后" became "##  午后", the document unsaved, after a click into the heading with that preset on).
- `fold-check.js`: A long code block or table folds to its first lines by its button (services/blockFold), and stays folded when the document is opened again; a short one has no button; the document's text is not changed, and another document has its own folds.
- `block-buttons-check.js`: A table's and a long code block's buttons (the user, 2026-11-13): the fold button beside the copy button, for a table both above its top right corner; a table's copy button shown while the caret is in the table, as its fold button is; a folded wide table keeps its right border (it was cut off), its buttons and its tool bar.
- `image-zoom-check.js`: A picture's zoom is of the screen's pixels (services/imageZoom): at 150% display scaling a picture at zoom:100% is drawn with one picture pixel to one screen pixel, two thirds of its size in CSS pixels.
- `image-resize-check.js`: A selected picture resized by dragging the handle at its lower right corner (B22, eventHandler/imageResize): - a picture not selected has no handle showing; clicked, it does, at the picture's lower right corner; - dragged 60 px left: drawn 60 px narrower while dragging, its height in proportion; - let go: the document says `style="zoom:N%;"` (the toolbar's form), N the new width over its own width, of the screen's pixels (pixel ratio 1.5 here); the picture drawn at that width, in proportion; - a style it had keeps its other entries; - dragged far right: no wider than the paragraph; far left: no narrower than 24 px; - reading mode: no handle.
- `table-widths-check.js`: Table column widths (Settings > Editor > Table column widths, services/tableWidths): kept as the delimiter row's dashes.
- `data-uri-html-check.js`: A picture kept in the document as an HTML <img src="data:...;base64,..."> (another editor writes them so) at the start of a document is a raw HTML block, whose source shows while the caret is in it.
- `paste-lines-check.js`: Two or three lines of plain text pasted (the host's Paste, as Ctrl+V sends it) at the start, the middle and the end of a heading, and in a paragraph, a list item and a quotation: the lines go in once, at the caret, nothing else changes.
- `selection-message-check.js`: What the page tells the host when the caret moves (SelectionChange; the performance review's P1).
- `find-code-check.js`: Find in a big code block (the performance review's P27) and Replace one (P4), in the visual editor.
- `merge-render-check.js`: Delete at the end of a block and Backspace at the start of one, where the two blocks are joined (the performance review's P4): only the blocks around the join are drawn again, not the whole document (100k characters of paragraphs on the Linux test machine: 90-100 ms a key to the frame after before, 31-38 after).
- `image-retry-check.js`: A picture that failed to load when first drawn - its file not there yet - is tried again when a document is loaded or the window gets the focus, in the same page (todo: "图片第一次显示时文件还不在…"; IM01 after JT03).
- `image-requests-check.js`: Each local picture asked of the host once (the audit's P16, 2026-12-23): the page loaded a picture to test it, then put a second <img> on the page with a ?msec= key - another address, so the host (Cache-Control: no-store) read the file again and the picture was decoded twice.
- `keep-source-local-check.js`: Keeping the reader's own text worked out for the part a change touched (services/keptSource.ts, the user's 2026-12-23 request "为啥不在较小的区域进行读取比较"): before, every change merged and read back the whole document - at 140,000 characters some 37 ms, at 300,000 some 78 (headless Chrome), the cost of the document's length and not of the change.
- `review-matrix.js`: Review mode across documents, edits, places and modes (docs/todo.md "审阅模式"; the user, 2026-11-06: "经常出现修订了 一个小地方，出现大量删除和新加的内容").
- `blank-jump-check.js`: The reader scrolls up into the part not drawn yet while a long document is still drawn (back at its end, as a tab switched back to): the rest is drawn at once (completeRender), and the window must then show what the reader scrolled to - not jump 100,000 px on (hp, 1.4.0: a 1.5 MB document back at its end, the wheel turned up 18,000 px, the page went from 371k to 272k 5 ms after the drawing ended, and was put back there on every later switch).
- `jt04-drift-check.js`: A long document switched back to near its end, nobody at it while the rest is drawn above (a part at a time): the block at the top of the window stays where it is, frame after frame, for 15 s (Automation JT04: 2 px at most).
<!-- END generated: editor-checks -->

## Windows 端到端测试

端到端测试启动一个**自动化测试宿主**，用一个驱动程序通过本机自动化接口和 UI Automation 操作它，逐个用例检查结果。

### 测试宿主

测试宿主是带测试接口的应用构建：

```powershell
powershell -ExecutionPolicy Bypass -File Tools\Installer\build-local.ps1 -AutomationTestHost
```

它输出到 `Dev\Typedown\bin\AutomationTestHost`，旁边有 `automation-test-host.marker`。和日常使用的程序相比：

- 多了下面列出的 `test.*` 方法和写入路径上的屏障（`Dev/Typedown.Automation.TestHost`，由 `AUTOMATION_TEST_HOST` 条件编译接入）。正式构建不引用这个程序集，方法表也拒绝 `test.` 开头的名字；`Tools/Installer/assert-application-build.ps1` 拒绝打包任何含有它的输出，`BuildSeparationTests` 在源码层面检查两者分开。
- 用 `--automation-test-root <目录>` 启动，所有数据（设置、会话、备份、单实例和管道名）都在这个目录里，不会碰到本机正在用的 Typedown。
- 永远不打安装包。

### 运行

驱动程序是 `Tools/AutomationE2E/Driver`（`dotnet build -c Release`）。端到端测试要在**已登录的桌面会话**里运行（编辑器要真的画出来、能拿到焦点）：

```powershell
# 在桌面会话里
powershell -ExecutionPolicy Bypass -File Tools\AutomationE2E\run-windows-e2e.ps1 `
  -TestHost Dev\Typedown\bin\AutomationTestHost\x64\Release\net10.0-windows10.0.26100.0\win-x64 -Driver Tools\AutomationE2E\Driver\bin\Release\net8.0-windows `
  -Artifacts <结果目录> [-Only S0,IU01]

# 从 SSH：通过“仅用户登录时运行”的计划任务在桌面会话里跑同一个脚本，等它结束并打印 result.json
powershell -ExecutionPolicy Bypass -File Tools\AutomationE2E\start-interactive.ps1 -TestHost ... -Driver ... -Artifacts ... [-Only ...]
```

- `-Only` 按用例编号挑选，逗号分隔；不写就按下表顺序全跑。`Q01` 会让测试宿主退出，所以排在最后。
- 每次运行有自己的 runId 和数据目录 `%LOCALAPPDATA%\Typedown-AutomationTests\<runId>`；结果在 `<结果目录>\<runId>\result.json` 和 `driver.log`。全部通过时数据目录删除，失败时保留，连同 `debug.log` 一起看。
- 退出码：0 全部通过，1 有用例失败，3 环境问题（没有桌面会话、屏幕锁定、测试宿主没开始监听）。
- 运行期间别动这台机器的键盘鼠标：用例会发真实按键、点击和拖放。
- `IU02` 需要一个 S3 服务：设了 `E2E_S3_ENDPOINT`（和 `E2E_S3_ACCESS_KEY`、`E2E_S3_SECRET_KEY`）就用它，否则用 `rclone serve s3` 在本机临时起一个（`E2E_RCLONE` 指向 `rclone.exe`）；都没有就失败并说明原因。
- `IU07`–`IU10` 用测试机上的测试服务器（`Tools/MobileProtocol/storage-test`：MinIO `:8781` 桶 `tl-inbox`、WsgiDAV `:8780/dav/`，`TL_STORAGE_HOST` 可改地址）；没启动就在测试机上运行 `~/tl-webdav-test/start.sh`。上传的对象带签名读回核对（服务器不公开），用完删除；用到的连接在用例结束时移除。

[Windows 运行脚本](../Tools/AutomationE2E/run-windows-e2e.ps1)会把本次用例的结果和日志写入指定的产物目录。

### 用例

<!-- BEGIN generated: e2e-cases -->
| Case | What it checks |
| --- | --- |
| S0 | open, write, read back exactly, save bytes, stale write refused |
| S1 | a real keystroke is an edit of the reader: revision advances, the text is in |
| R01 | a write held after its flush while the reader switches tabs never writes the other document |
| R02 | undo and redo stay in their own document |
| R03 | a keystroke while a saving write is held: the saved file is the written revision, the keystroke is kept |
| B01 | settings: one window's change reaches the other window; window modes stay with their window |
| S2 | settings.set reaches every window and the settings file; a stale revision is refused |
| S3 | the newer settings: language, tab size, compact mode and word count reach the window and go back |
| V01 | window.setView: source mode with the outline in a restored 1100x720 window, then reading; a mode switch waits for a held write |
| N01 | back from the settings page (the editor page loads again), a file opened at once is read and written without a timeout |
| K01 | a font size changed through the API while the reader types: the keys still reach the page |
| B02 | an open settings page shows a font size changed from elsewhere |
| F01 | a written document with protected payloads keeps every one of them through a real first keystroke |
| F02 | the first-edit warning for unsafe HTML stays briefly, then closes by itself |
| F03 | the first-edit warning: not for a list Muya numbers on; "Don't show again for this document" mutes that document only, by its path, through a rename and a save as; Settings > Editor turns it off for every document |
| M01 | a written text survives visual, reading and source mode switches byte for byte, then saves exactly |
| P01 | awaitPresentation: a revealed write in a background tab of a minimized window reports it drawn; it needs reveal |
| W01 | the editor page reloads after it applied a write and before the commit: nothing is committed, host and page agree |
| W02 | a mode switch while a write is held after the page applied it: the write commits and every mode shows it |
| W03 | the tab switched away and back while a write is held: refused and restored; switched away only: committed into the tab |
| W04 | a document written its own way (a ragged table, runs of blank lines, * items, spaces at line ends, == marks, a diagram): a line struck through with replaceText and five lines changed with replace, no policy, both written; the file the text asked for, byte for byte |
| MC01 | typedownctl mcp as its own process: read, replace text with reveal, a stale revision is a conflict that says to read again |
| EX01 | the PowerShell and Python client examples edit through the real pipe |
| EQ01 | the equivalence scenario (compared with the Uno edition's answers offline) |
| R04 | untitled and background documents come back from their backups after a kill, each its own |
| C01 | document.close: a saved document closes, an unsaved one (a fresh keystroke too) is refused, the last one leaves an empty document |
| Q02 | a window closed at once after it opened (its web view still being created): the process lives on |
| WC01 | windows opened and closed again and again, each closed as its page scrolls and a script call is on its way: the process lives on |
| D01 | the window's UI thread runs every callback posted to it, from many threads at once |
| K02 | Ctrl+, twice opens and closes the settings: the caret and the keyboard are where they were |
| CM01 | in compact mode the settings have no title bar: they start at the window's top, their top strip drags the window, their back button goes back to the editor page as it was |
| SH01 | Ctrl+, held down opens the settings once - no going in and out until the app hangs and falls over - and types no comma |
| NT01 | Ctrl+, into the settings and out again, measured: when each page is seen and the host's steps (made, laid out, drawn), with the page animation on and off; notes only, no limit yet |
| JU01 | a long document comes back where it was without the page moving - switched back to in its tab, and opened in a window of its own as the start-up restores it |
| K04 | a window just opened takes the keys at once: a letter typed without a click reaches the document |
| K05 | a new tab (the + button, Ctrl+N) and a tab clicked in the strip take the keys at once, without a click in the text |
| TW01 | the mouse wheel over the tab strip stops at the first and last tab with the option off, and goes round with it on |
| TL01 | keys typed at once after Ctrl+N, a tab clicked, Ctrl+Tab, the + button, Ctrl+Shift+H and a long document's tab clicked go into the tab shown, in order, Enter and Chinese text too; the document left is unchanged |
| K06 | after closing a tab, a menu command, a mode switch, an outline jump, closing the find bar or a dialog, and Ctrl+Tab, the keys go to the document without a click |
| K03 | the same with an untitled document (no per-file caret memory) |
| FS01 | in full screen the main page starts at the top edge of the screen |
| FS03 | in full screen the pointer at the top edge reveals the menu bar every time, and it hides when the pointer leaves |
| MB01 | a menu open while the title bar is clicked or dragged closes: the File menu and the editor's context menu |
| WV01 | the editor comes back after its web view's browser process ends: the document on the page again, taking edits |
| WS01 | local images work with browser isolation and cannot be fetched as text or executed |
| WS02 | what the page's isolation changes: local audio, video, a local page in a frame, a picture over 32 MB, local files in the person's CSS (noted, not checked) |
| SF01 | a window opening under the dark theme shows no light frame in its first two seconds on screen |
| SF03 | a window opening under the light theme shows no dark frame on its way: sampled from the screen for two seconds, none over a quarter dark |
| SF04 | a cold start restoring three tabs under the light Apricot theme shows no dark frame, Windows' apps dark and light: sampled from the process's start for five seconds |
| SF05 | a cold start restoring three tabs under the Sepia theme shows no white frame, Windows' apps dark and light: sampled from the process's start for five seconds |
| SF06 | a cold start restoring three tabs under the built-in Dark theme shows no light frame, "Opening..." on a dark page, Windows' apps dark and light: sampled from the process's start for five seconds |
| LU01 | Alt+0 after Ctrl+N goes back to the document the new one was made from, not the tab before the last switch |
| PE01 | Scroll past the end in the app: a long document scrolled to the bottom brings its last line to the middle; off, it stays at the bottom |
| EN01 | files in GB18030, Big5, Shift-JIS, EUC-JP, EUC-KR, Windows-1252/1251 and unmarked UTF-16 open as written, the status bar names the encoding, and a save keeps it |
| PT01 | a .txt is shown as it is: as prose in visual mode and as code in source mode, no Markdown parsed or highlighted in either, a save changes the key typed alone; a .json and an .ini plain too, the .ini's BOM and CRLF kept |
| LR01 | a list item dragged by its handle with the mouse: to the top, then right under the item above (saved with both moves, one undo takes the last back); into another list two paragraphs below, out of the lists between two paragraphs, and to the window's bottom edge, which scrolls to a list off the screen - each checked in the Markdown and put back whole by one undo |
| TR01 | closing the tab shown goes back to the tab used before it, not to its neighbour |
| SF02 | a long document under a dark custom theme (Dracula): leaving the settings and a window opening with it show the theme's colour, never light or the app's dark colour |
| WV02 | without the WebView2 runtime the install window comes up with the download; a setup that installs it goes on to the main window |
| WV03 | a setup that did not install the WebView2 runtime leaves the install window saying so, with the download; Cancel ends the start |
| LG01 | after the language is changed through the API, no Chinese or Japanese is left on the main window, the home page or the settings page |
| LG02 | the Chinese View menu after a language switch (zh -> en with menus opened -> zh; zh -> en -> zh; started in en -> zh) looks as in a test host started in Chinese, the real mouse opening it |
| DL01 | the debug log holds no document text: a document with marker words opened, switched away from and back, outlined, read, typed into, searched, pasted into and exported, and none of its words in debug.log |
| HM01 | Help > User guide opens the user guide in the interface's language, Help > About the About page |
| FS02 | out of full screen the window is dragged by its title bar again at once (with the title row, and in compact mode by the menu row) |
| PU01 | PlantUML is not drawn by default (nothing goes to plantuml.com, the block says so); turned on it is, by the server set if one is, off again it is not |
| RV01 | reveal: "change" scrolls a change off screen into view, the caret where it was; "document" leaves the page |
| IU01 | File > Upload local images (PowerShell): each file uploaded once, every use replaced in one undo step, web, missing and code left alone |
| IU11 | File > Upload local images sends only pictures: a key file the document names, as it is or renamed .png, stays where it is and is named in the result; a picture outside the document's folder is listed before the upload |
| IU03 | a window that has not used the upload service yet finds the configuration at once (it said none until the database was read) |
| IU02 | File > Upload local images to an S3 bucket (rclone serve s3): signed PUT, the object reads back, a wrong secret changes nothing, the secret is not stored in plain text |
| IU04 | pictures saved and uploaded under the right names: a pasted screenshot goes up as image.png, a second different picture of the same name is copied as "name (2)" and the document says so, a new upload configuration starts enabled |
| IU05 | pictures embedded in the document (base64): a pasted screenshot as a PNG or, chosen, a JPEG; an inserted picture file with its own bytes; its right-click menu saves it into the image folder and embeds it again |
| IU06 | a picture kept in the document is not shown as its base64 in the visual editor: switched from source mode with the caret below it, and the caret moved up onto it |
| IU07 | image upload to S3 through a connection saved in Settings > Cloud storage (MinIO on the test machine): a pasted screenshot and an inserted file are in the bucket as image/png with their bytes, the links are the public URL and the key, the secret is not in the upload's configuration |
| IU08 | image upload to WebDAV through a saved connection (WsgiDAV on the test machine): refused and said without a public URL and with a wrong password; then the picture is in the folder (made, ${year} expanded) with its bytes and the link is the public URL, the folder and the name |
| IU09 | an older S3 upload configuration moved to a saved connection: endpoint, keys and addressing in a connection with the secret in the locker, the old fields kept, an incomplete one left, no second connection when moved again, the upload goes through it |
| IU10 | the upload settings' cloud storage picker: Add cloud storage… goes to Settings > Cloud storage and back with the connection added chosen; folder and public URL saved; S3 on a connection hides the endpoint and keys, its own fields bring them back |
| PR34 | Settings > Cloud storage, Test connection against a server that takes the connection and never answers TLS: Stop shown, the window answers meanwhile, "no answer from host:port" within the limit; Stop ends a second test at once |
| PR35 | with a connection whose folder is missing and one whose server never answers saved, the window answers within 2 s throughout: saving them, Create folder, the File menu, File > Export, the phone icon and Settings again and again; the UI watchdog logs no block |
| PR36 | the UI watchdog: the window thread kept busy 3.5 s is logged as blocked, naming the last line before it, and as answering again |
| PR41 | Settings > Cloud storage with the credential locker hanging, the real mouse: Test then Cancel says not saved and keeps nothing; Save closes the dialog, the page confirms and lists it, the files hold it (the password sealed), the log has Save's steps; a save slower than its limit says so and the dialog stays, then Save works |
| PR42 | the credential locker hanging: a connection whose password is only there is listed as needing it, Edit and Save keep it; Send to phone through it (Save and use, a stand-in phone by QR code, a document sent and received); a new relay inbox; the window answers throughout |
| PR43 | Send to phone with no phone added: the status bar's icon (real mouse) opens Phone reading's dialog within 2 s, saying the document goes once one is added, Add phone usable within 2 s more, nothing sent; with the credential locker hanging the dialog says why within 6.5 s and Start over then shows a QR code; the same from File > Export > Phone reading… (loading said first); healthy, Add phone usable within 2 s |
| PR44 | the 1.4.5.9 check's findings: with the state file gone and the keys kept, the status bar's icon sends to the inbox's phone (no "no phone added yet"); the dialog's list and "Loading…" never at once, and closing it logs no aborted reads; with the cloud storage it sent through removed, the dialog names the storage removed and Change… chooses another |
| PR45 | the relay's limits on the PC: the Phone reading dialog says the relay's allowance (per document, days kept); a document over the limit has its pictures packed smaller and is sent - the stand-in phone downloads and opens it, within the limit, its pictures as JPEGs, its text and formula as they were; one that cannot fit is not sent and the message says its size and the limit; with the interface in German, Chinese and Japanese the allowance's end and the phone's last look are written in that language's way (01.06.2030, 2030/6/1, 2030/06/01), not the Windows region's |
| PR46 | phones' names from their device records (staging relay): a phone without one shows as Phone XXXX, by its name once it uploads one (fetched when its SHA-256 changes, not again otherwise), one that joins with its record by its name at once; Remove says the name |
| PR47 | Send to chosen phones… (staging relay): two phones listed by name, one ticked off - the notice says to whom, the relay lists it to the chosen phone only; Send to phone after it reaches both and replaces the one-phone version |
| PR48 | a chosen phone removed behind this PC's back (staging relay, 409 unknown_recipients): the phones listed again, it dropped, the rest sent to and the notice says so; the only one chosen gone: nothing sent, the message names it |
| PR49 | own storage (WsgiDAV, stand-in phone): the smaller QR code TLP2:L: when switched on (remembered, enlarges) read by the stand-in, the JSON form when off; a phone whose record lacks "to": no choice and the dialog names it; once it says "to", sent to one phone: its marker has "to", only that phone takes it |
| PR50 | own storage (WsgiDAV, stand-in phone): a document acknowledged and nothing more sent - opening Phone reading (File > Export, real clicks) cleans up its content, marker and ack on the server |
| PR51 | own storage: a phone that finished pairing after Phone reading stopped watching - Send to phone from the status bar looks once, finds it and sends (no "No phone added yet"), the stand-in phone receives it |
| PR54 | a phone removed in Phone reading's dialog and paired again at once by the QR code the same dialog shows (staging relay and own storage WsgiDAV, the stand-in with the same device id): the dialog says it is added by its name, the notice too, it is listed within seconds; it stays (reopened; own storage: its record is not removed again) and a document sent reaches it |
| MC02 | Send to phone through MCP and typedownctl (staging relay, two stand-in phones): the phones listed by name; a document sent by id to all, a file by path to one phone by name - the relay lists each to the phones it is for, the window names the client; switch off, not agreed, an unknown phone and a path that is not a document are refused and nothing is uploaded |
| PR55 | Start over on the relay (staging): the inbox left behind has its phones removed - the old phone is answered 401 there, the new inbox is a fresh one on the same relay, the log says so |
| PR57 | relay registration codes and other PCs (staging relay, audit M1): the dialog closed, the code it showed is refused; a new code shown, the one before is refused; a device that joined as a PC is listed as an unknown computer, a notice says so, Remove (real click) takes it off and the relay cuts it off (401); a pairing code whose slot someone wrote first (audit L1) is replaced at once and said, a phone pairs with the new one, the fourth in a dialog is said as a failure |
| RT01 | Add remote folder with the real mouse (root menu, dialog: connection, two folders entered, the name proposed, Add): rooted there, its level listed as the local tree lists (no hidden names, no pictures), a folder opened lists its level only (one request), kept and offered in the root menu and Settings |
| RT02 | a remote tree is not polled; the refresh button lists the root again (added and removed files shown), F5 lists the open folders too and not the closed ones, Jianguoyun's limits never met |
| RT03 | large remote folders: 1,205 WebDAV documents shown 1,000 and Show more; Loading only after a second, a folder closed while listed is called off; S3 pages of 1,000, a marker's empty folder and a prefix's folder |
| RT04 | remote failures said where they are: a level that cannot be listed (retry), a server that does not answer (the last list and since when), busy, a refused password (requests stop, the editor, listed again); the window answers, no watchdog record |
| RT05 | a remote document opened from the side bar, edited and saved with Ctrl+S twice (the second while the first goes up): the remote badge and ↑ in the tab, uploading then Saved to … in the status bar, the server has exactly the editor's text; its picture beside it; known by its remote path (tab tip, recent files) |
| RT06 | changed on the server meanwhile: Ctrl+S asks (the conflict dialog); Keep mine puts mine on the server and keeps theirs as a copy; Reload puts theirs in the editor, keeps mine as a copy, Ctrl+Z brings it back |
| RT07 | changed on the server, nothing changed here: shown again, the editor has the newer text by itself and nothing is written to the server |
| RT08 | auto-save of a remote document: uploaded 3 s after the typing, the next one no sooner than 30 s after it, Ctrl+S at once |
| RT09 | the server does not answer: Ctrl+S saves here at once, the window answers, the status bar says it waits and the tab shows !; the server back, a click on the status bar sends it |
| RT10 | saved here without a server and the app ended: started again without the server the edited text is back from the working copy; the server back, the upload left over goes up by itself |
| RT11 | an S3 document (MinIO, reliable): opened from the side bar, saved twice, the bucket has the editor's text; another client's change is a conflict, Keep mine; a prefix-only folder's document saves too |
| RT12 | S3 without ETags (proxy): compare before writing; a change by another client still a conflict (Reload); a full bucket said and waits, retried by the reader |
| RT13 | a remote folder's menu: New file twice (Untitled.md, then Untitled (2).md, the first not replaced) and New folder, on the server and in the tree |
| RT14 | rename in the remote tree: the server has the new name and the same content; onto a name that is there it is refused and nothing changes; an open document's tab follows and its next save goes to the new name |
| RT15 | delete in the remote tree: asked first (Cancel deletes nothing), then gone from the server and the tree, an open document's cached copy kept; a folder deleted with what is in it |
| RT16 | drags: a remote file onto a folder of its location moves there; a file of this PC onto a remote folder uploads a copy, and again asks (Keep both) |
| RT17 | File > Save as Remote: a local document saved into a remote folder through the dialog; the tab is that remote document from then on |
| RT18 | offline after a restart: the side bar on its remote folder again, the last list shown and said as of when; a cached document opens; the server back, the note lists again |
| RT19 | a remote document's tab closed while its upload goes on and the server refuses it: the notifications say so with Open, which brings it back with its text |
| RT20 | quitting with an upload going on: the window goes at once, the process waits at most 5 s, the server has the text |
| RT21 | search on a remote folder: a name four levels down in folders never opened and a folder by its name found, each folder listed once (no Depth: infinity); a result opens the remote document |
| RT22 | remote content search: the downloaded copies only at first (said so, nothing downloaded); the whole folder when asked (the rest downloaded and found); again, nothing downloaded twice |
| RT23 | remote search stopped: Stop ends the walk and nothing is asked after it; a busy server (503) stops it and it is said; the window answers |
| RT24 | the pointer resting on a remote folder or file shows no F5 tooltip (the user's list, 71); F5 still lists the root again |
| RT25 | how remote folders and documents are marked: the accent badge on the root button and a remote tab (its title without ☁) beside a local one, the root menu, in the light and the dark theme, pictured (the user's list, 73) |
| RT26 | adding network storage as a new user (the user's list, 72): no connection - only New connection…; the editor tested and saved comes back with it chosen; a folder clicked into, Add, the side bar on it; a refused password offers Edit connection…; a server that cannot be written to turns Add into Add read-only; every step pictured |
| RT27 | a remote file dragged and let go over another remote file or a folder opens nothing (the user's list, 74); the server as it was, the move made; a click afterwards opens; the rows on screen say what the tree has; a remote folder dragged onto another moves into it |
| RT28 | a remote folder dragged from one folder to another and back three times (the user's 88): on the server and in the tree it is where it was let go each time, with its file; the folder let go on is not left lit; let go on its own folder nothing is sent; the log says where a MOVE went |
| RT29 | New folder and New file at a remote root (the user, a reader's PC: Jianguoyun said made for a folder there, a new file unseen among 60): "New Folder (2)" made beside the one there, and each new row is in view with its name being typed |
| IN01 | several image files dropped at once: each in a paragraph of its own, in the drop's order, one undo step |
| VI01 | Vim keys in source mode: real keys edit (dd, A, Esc), Ctrl+V reaches Vim as block visual, u undoes, :w saves |
| VI02 | Vim keys in reading mode: G, gg, ]] and Ctrl+D move the page |
| TC01 | a tab closed with its x button: the outline shows the headings of the tab shown next |
| TC02 | a tab closed while its neighbour is not the tab used last: the outline is the shown tab's, with long documents |
| TC03 | a long document's tab closed and another file opened right after: the file opened is the one shown |
| TM01 | a tab's menu: Close Tabs to the Right on the second of four leaves the first two, the second shown; Close Others on the first leaves it alone, shown; a file's tab offers Copy as Path, Open File Location and Show in Side Bar |
| TM02 | a tab's Show in Side Bar with the tree scrolled to its top: the last of eighty files, then the last of sixty two folders down, each brought into view and selected in the tree, the folders down to it opened, the root where it was |
| XM01 | the editor's context menu after a real right-click on a paragraph, a link (its address copied), a code block, a display formula and a table cell, in source mode and in reading mode, and on an Open Recent entry: the items each place has and the ones it must not |
| XM02 | File > Open Recent, an entry's menu, Remove from list with a real right-click and click, twice in a row: each time the entry right-clicked is gone and the others stay; Delete takes out the entry highlighted with the mouse or the keys |
| XM03 | Open Recent's entry menu has the menus' background in the app's light, dark and black themes, the system's, and dark with a custom theme |
| SA02 | Save As onto a file open in another tab is refused with a dialog: that file keeps its text, the document saved keeps its path, the file is open once |
| SA03 | a document not saved yet is offered under its first level-one heading in the save picker; with none, untitled |
| MU01 | several cursors in source mode: Ctrl+click adds one, Alt+drag a column, Ctrl+D the next same word; typing goes into each; Esc leaves one; one undo takes the edit back; Alt+Up/Down moves the line, Shift+Alt+Down copies it |
| MV01 | Ctrl+D in the visual editor with real keys: the word at the caret selected, twice more the next same word added (the bold one too), Ctrl+Shift+D lets the last go and takes the next; a word typed goes into each, the bold one still bold; Esc; one Ctrl+Z takes it back from all |
| MV02 | Alt+Up/Down in the visual editor with real keys: the paragraph moved above the list, the caret kept (Z typed there), one Ctrl+Z each for the Z and the move; a list item moved with its nested item, not out of its list; Shift+Alt+Down copies a paragraph, one Ctrl+Z takes it back |
| FI01 | the find bar's In selection only with real keys, in the visual editor and in source mode: Ctrl+H on a selection of several blocks opens the bar with it on; the bar counts the matches inside only; Replace all (Ctrl+Alt+Enter) replaces inside only and one Ctrl+Z takes it back; the bar opened on no selection has it off and counts every match |
| TD01 | a tab dragged past the last with a real mouse and let go looks as the other tab not shown does, and as it did before the drag; the tab shown dragged to the start still looks as the tab shown, the others as they did; dragged again at once it moves; a new tab after goes beside the others with the + after it |
| TD02 | a tab dragged out of the strip and let go over the document, the status bar or the title bar opens no dialog and keeps the tabs |
| TD03 | tabs put in close together (eight files opened one after another, as a session is put back) have their looks set fewer times than tabs put in, not twice for each; no tab's states logged while they are as set |
| OQ01 | files asked to be opened at the same moment all open, each in a tab of its own with its own text - not every one but the last dropped |
| DB01 | a <details> block (Typedown issue #1): the issue's example one block, closed, its summary shown; opened by a real click on its toggle and closed by one on its summary, the document left saved; saved, the file as it was; the setting on in Settings > Editor |
| DB02 | a <details> block made and edited as a person does: Paragraph > Details block wraps the paragraph, the caret in its empty summary, the item checked; Enter into the block; a real double click edits the summary; saved as typed |
| FE01 | a file's Open File Location and Copy as Path the same from its tab, its folder tree row, its Open Recent entry and its home page entry, clicked with a real mouse; a recent file that is gone shows its folder |
| MM01 | a long document with formulas and footnotes switched between visual and source mode 70 times, then two documents swapped 40 times: once the web view has given back its caches (garbage collected, a critical memory pressure, the memory target low), the private memory of the host and its WebView2 grows by less than 80 MB from the 30th switch to the 70th, and from the 10th swap to the 40th |
| MM02 | Release memory when minimized: off, a minimized window keeps the normal memory target; on, its web view gets the low one while minimized and the normal one once restored, its document still shown |
| BM01 | \( \) and \[ \] as formula delimiters: off, only $ and $$ are formulas; turned on with the document shown, \( \) and \[ \] are drawn as formulas, the host's text is the file's; one typed with real keys is a formula and is saved as typed, the \[ \] block as written |
| SX01 | Settings > Editor > Superscript and subscript: off (the default), ^2^ and ~2~ are text; turned on with the switch, raised and lowered in the editor and an HTML export, ~~text~~ still strikethrough; turned off with the document shown, text again at once; the host's text is the file's |
| DE01 | Settings > General > Default Markdown editor: the button opens Windows' Default apps settings (SystemSettings started); closed again at the end |
| NC01 | File > New from Clipboard: Alt+Shift+N pressed with real keys makes a new tab, shown, with the clipboard's text, in reading mode too; with no text on the clipboard it says so and makes none |
| NC02 | New from Clipboard from another program: off (the default) the key pressed with the window minimized does nothing to it; on, the window comes back in front with the clipboard's text in a new tab |
| UP01 | Settings > About > Check for updates against a given feed: a newer release said with its page, an older one up to date, a site's feed (version, url, pages by language) read and its page opened, this build's three numbers up to date, a feed without a version a failure; the daily check's box turns it on, a newer release then leaves a card that Later takes away, and off none |
| SE01 | the startup action chosen on the settings page is in the settings file, and so are the two home page switches below it |
| MF01 | Settings > General > Markdown file icon, under a registry root of the case's own: installed, the app's icon, a .png made into an icon file of six sizes in the data folder and the Markdown icon each written as the user's DefaultIcon (the last by taking the override away); a text file picked is refused with a dialog; the custom file deleted, the start's check goes back to the Markdown icon; portable, Register writes the file type (the shipped icon, this exe's open command, Open with of the nine Markdown extensions) and Remove from Windows takes all of it away; the Store's package does not offer it |
| RC01 | two folders opened, A then B: File > Open recent > Folders lists B then A by name and folder, and choosing A makes it the folder pane's root |
| RC02 | a recent file deleted stays in the list greyed out and its menu's Remove from list removes it; Clear recent files leaves the recent folders |
| RC03 | with "Remember recently opened files" off a file opened is not listed; Clear recent on the settings page empties files and folders |
| FN01 | the folder pane's up arrow, the folder above chosen in its root menu and "Set as root" on a folder each move the tree; the open documents stay as they were |
| FT02 | a folder in the file tree is shown as a folder that expands after the root changed: up from a folder of files to a folder of folders, and back and forth |
| FT03 | the same after a big folder was expanded and the root changed, a folder moved in, one renamed from a temporary name and one whose attributes changed |
| FT04 | a file opened in Repo/docs (the tree following it there) and the root set at once two levels up: Repo expanded shows docs as a folder |
| FT05 | a file of the tree dragged onto a folder of the tree with the real mouse moves into it, and the drag opens nothing |
| FT06 | the pointer resting on a folder or a file of a local tree shows no F5 tooltip (the user's list, 71) |
| FT07 | a file of the tree dragged with the real mouse and let go over another file, below the rows or over a folder opens nothing (the user's list, 74); a folder's click opens and closes it; a folder dragged onto a folder moves into it, not into itself or one inside it; a click still opens in the current tab, a double click in a new one |
| FT08 | a file of the tree dragged onto a folder holding one of its name (B11, a store review): Windows' question comes in front, the window answers while it is open; closed, nothing moved or replaced and the window usable |
| FT09 | a folder of the tree dragged with the real mouse onto another folder and back (the user's 88): it moves there with its file each time, and the folder let go on is not left lit |
| FT20 | the buttons beside the folder's name make a file and a folder in the folder shown (87); scrolled to the end, free space under the last row gives the folder's menu |
| FQ01 | the side pane's folder search typed with real keys: file and folder names in the first group, contents below, each counted; five names and a show-all row; a file matching both listed once with its marker; big, hidden, dot-folder and node_modules entries left out; each group folds and opens; a folder result opens it in the tree with the root kept, a content result opens the file |
| FQ02 | a folder opened in the side pane and a document opened from beside it: the search finds names in the folder and the file next to the document, led by its folder's name |
| FR01 | the find bar's results list ("Search in document"): with the Outline in the side pane, Ctrl+F and a word typed with real keys, the bar says 1 of 6; "Show all results" lists the count and six entries, each its place and the line around its match; entry 3 clicked with the mouse selects exactly the third match in the editor and the bar says 3 of 6; closing the list shows the Outline again; with the side pane closed the list opens it and closing the list closes it again; closing the find bar closes the list too |
| FN02 | with a folder opened, the button beside the root's name moves the tree to the folder of a document outside it |
| FN03 | an open document deleted from the folder pane's menu: its file to the Recycle Bin, its row out of the tree; a file not open the same; the folder's other file left |
| FW01 | an open document renamed outside the app is followed by its window, also after the app renamed it once |
| FV02 | a favourite file double-clicked opens in a tab of its own, the document shown before kept; its menu offers Open and Open in new window |
| FV01 | a file favoured from its tab's menu and a folder from the tree's menu are in favorites.json and the folder pane's group, still after a restart (and on the home page); renamed in the tree, the favourite follows |
| HP01 | a start with the settings as they come shows the home page; a recent file clicked there opens in its tab and the home page goes |
| HP02 | Ctrl+N and the + button show no home page and the next letter goes into the new document; with "New tabs show the home page" on, Ctrl+N shows it |
| HP03 | the last tab closed leaves the window with the home page (closed again, the window goes); a session whose files are gone shows it; with the switch off a blank document |
| SR02 | a window with an unsaved document behind the one shown, closed with automatic saving on: the session names the tab the reader was on as the active one, not the last one saved |
| SR03 | Keep unsaved changes when closing on, two untitled documents unsaved among the tabs: closed and started again, the start shows the tab closed on (a file, then the second untitled one, its text with it), the tabs in their order |
| SR04 | started with a file (a double-click in Explorer) when the start brings the session back: the tabs open before are back, the opened one rightmost and shown first; started with a file the session has, not twice; the start a new file, the opened one alone |
| SR05 | the session written while the window is open (audit 2026-12-23 P13): two files opened and the save timer's tick, the process killed, the start brings both back; a third opened and Windows signing out at once (WM_QUERYENDSESSION, WM_ENDSESSION), killed, the start brings the three back |
| SR01 | a cold start bringing the last session back: the active document on screen within seconds of the window, the other tabs not waited for |
| JT01 | switching between long documents the text in the window stays still - no block moving by half a pixel or more from frame to frame, while drawn or after |
| JT02 | back to a long document from a short one - read a quarter, 60% and 95% of the way down, and left while still drawn - the screen goes from the cover to it without the short one again, and its text stays still frame by frame; predicting the layout off and on, in visual and in reading mode |
| JT03 | back to a long document read far down: while the blocks above are drawn back and the reader turns the wheel, the frames come at most 50 ms apart in the middle and a notch reaches the next frame within 100 ms |
| JT04 | back to a long document left at its very end, after 3 s, 60 s, or 90 s with the window minimized, nothing touched: the block in the window stays there for 15 s; or the wheel turned up: the page goes up a few blocks a notch, no further; predicting the layout on and off, at the reader's window and settings |
| WD01 | the window comes back where it was after the process ends, closed or killed, and another window opens set off from it |
| LT01 | a long document opened: its text on screen within 1.5 s, drawn whole within 10 s, the page never more than 200 ms without a frame meanwhile, and Ctrl+End or a search right after opening shows the end within 1 s |
| HJ03 | the outline's jump to a heading far down lands and stays there - while a long document is still drawn and once it is |
| HP04 | with files open, File > Home, the home button and Ctrl+Shift+H show the home page in one blank tab, the documents left alone; an automation write into it hides it with the text written |
| HP05 | the home page hidden by typing, and by its New document button, leaves the keys in the editor |
| HP06 | the home page's recent files show their time whole at every window width |
| WP02 | pasted web pictures: one behind hotlink protection is fetched with the page as referrer, a page that is not a picture is kept on the web and said, and an untitled document saved into a folder takes its pictures along |
| EX02 | an export says where it was written, with buttons to open it, and goes when closed; with no action after export, nothing shows |
| TB01 | the table toolbar's Resize table opens with the table's own size; Cancel leaves the table as it was; OK resizes it |
| TB02 | a 400-row table: typing after a real click goes into the cell, 20 arrow keys cost the host under 40 ms of CPU each, Shift+Left x5 is counted in the status bar and replaced by typing, the Paragraph menu's Table checked (the review's P1) |
| TH01 | a custom theme colours the page in visual, reading and source mode, and a change shows at once in each |
| RD01 | reading mode: the context menu offers copying and selecting only, Copy works on a selection, copy as plain text leaves the Markdown out, Ctrl+Z changes nothing |
| RD02 | reading mode: Focus mode and Typewriter mode in the View menu are disabled and drawn fainter than the entries that work, in Dark and Light, whether the menu was opened before or not |
| DG02 | every diagram of the showcase document, written into a window just opened, is drawn once |
| PL01 | Settings > Editor > Draw Mermaid diagrams with: Pele chosen draws a flowchart and an agentflow (which Mermaid cannot), Mermaid chosen again draws the flowchart with Mermaid |
| PL02 | Settings > Editor > Draw Mermaid diagrams with, chosen in its list on the page: Pele and then Mermaid again, the app lives on and the setting follows |
| SV01 | every switch and list of the settings pages is inside a narrow window, in English, German, French, Japanese, Chinese (Simplified and Traditional), Russian, Polish and Turkish |
| SC01 | every list of the settings pages, each of its choices made in it as a person makes it: the app lives on and the list shows the choice |
| SN01 | moving about the settings never leaves them by itself: Help > Shortcuts, General in the pane, its Shortcuts row shows the shortcuts; Ctrl+, leaves them from any section |
| SL01 | a click low on a settings section stays where it is: scrolled to the bottom of Editor and of General with the wheel, a setting's title and a switch clicked, the page does not scroll back up and the focus is not taken to the first setting |
| DG03 | a diagram's copy button, with the real mouse in the dark theme: shown on hover; a click puts a picture (mostly white, light theme) and the fenced Markdown on the clipboard, and leaves the document as it was |
| CB01 | a display formula's copy button, with the real mouse in the dark theme: shown on hover, none on an inline formula; a click puts a picture (black on white), RTF with it and the formula's $$ Markdown and its MathML as Word writes it on the clipboard, no HTML; the document as it was; Word pastes an equation it can edit; pasted back it is the formula |
| CT01 | Copy Table As > Plain Text / CSV / TSV with the real mouse, in the visual editor, reading mode and source mode: the clipboard holds the table as text only (links and code as their text, an escaped pipe a pipe, a <br> a line break or a space, CSV quoted with CRLF); a selection from one cell to another copies those cells ("Copy Selected Cells As"); not on a paragraph; the document unchanged |
| CT02 | cells selected by a real drag, then a real right-click on one of them (the user's 69 follow-up): still highlighted while the menu is open and after, Copy Selected Cells As copies those four cells, again the same; right-clicked outside them, the whole table |
| CB02 | a table's copy button and the menu's Copy table, with the real mouse: the button above the table's top right corner; the clipboard holds the table as HTML (header row, alignment, formatting) and its Markdown as written; the document as it was; Word pastes one 3x3 table; pasted back it is the table's Markdown |
| CB03 | Ctrl+C while another program holds the clipboard open (OpenClipboard fails, 0x800401D0): held longer than a moment, no error dialog is shown; let go, the copy lands in the background and nothing is asked |
| CB04 | the clipboard held past the whole retry of five seconds: the copy is given up on and said in the window's card, no dialog; let go afterwards, nothing lands and the document is as it was |
| IM01 | the showcase's checkerboard, after View > Source mode and back, is drawn and not failed when clicked |
| IM03 | a picture resized by dragging the handle at its lower right corner with the real mouse (B22): the handle shows on the clicked picture, the document says style="zoom:N%;" with N the width drawn over its own, in proportion; one Ctrl+Z gives the document back |
| MS01 | a caret clicked into the middle of a long document, after View > Source mode and back, is on the same line and at the same height in the window |
| CP01 | Copy pasted into Word: pictures at absolute file:/// addresses, a name and an alt text with brackets, an SVG sized in pt, a JPEG |
| TH03 | the side pane marks what is chosen (the bar under Files/Outline, the outline's and the folder tree's row pill) in a custom theme's accent, and in the system accent again without one |
| ES01 | an editor shortcut only the app carries out (Ctrl+1, Heading 1) works while one types in the editor |
| ES02 | Ctrl+B on a selection makes it bold, and it stays bold a while later |
| TI01 | the window carries the app's icon (Alt+Tab, taskbar, system menu) |
| TE01 | the restored window resizes from its top edge and top corners |
| MN01 | a minimized window's document is written and saved through the automation API |
| LK01 | a link to another Markdown file opens it as a tab of the same window when files open in tabs |
| LK02 | a link to a local file - relative and percent-encoded, a drive's path, file:///, a reference link - goes to Windows as its absolute path: Ctrl+click in the visual editor (a plain click places the caret), a click in reading mode |
| LK03 | a link to a missing file says so; a link to a program or a script asks first (Cancel runs nothing, Open hands it over); a link to a folder opens it |
| LK04 | a web link opens at once; a link of another kind (tel:) shows its whole address and asks first (Cancel hands nothing over, Open hands it over); a link the page asks for with no click or key before it is asked about too |
| LK05 | a link to another computer is not looked for before the question: it asks (Cancel the default), Cancel hands nothing over, Open hands the path over (audit review 2026-12-23, 2.1) |
| FL01 | the settings' font family box suggests the installed fonts |
| FL02 | the font picker beside Settings > Editor > Font: every installed font listed without typing, narrowed by its box; the one clicked goes first in the setting, the fallbacks after it kept |
| FO01 | after another window and back, and after the context menu closed with Esc, the next letter goes into the document |
| TH04 | Windows switched between light and dark while the app follows the system: caption buttons readable, editor follows |
| FT01 | the file tree sorts names as 1.3.7 did |
| MN02 | a window minimized a while and restored: a document opened at once is shown within 5 s and takes keys |
| TH05 | the editor follows Dark, Black, Mica off and on, then Light (it stayed dark under a light window) |
| TH06 | a custom theme switched back to Light or Dark: the editor page, the line beside the side pane, the side pane and the status bar are drawn as before, and the editor is dark under Dark |
| TH07 | the settings' and the dialogs' controls (a switch, the accent button, a check box) take a custom theme's accent, with readable text on it, and the system accent again without one |
| SB01 | the status bar switches modes: its reading button and badge go into reading mode and back to the mode it was entered from (source too), and its mode menu ticks the mode and greys focus and typewriter mode where they do nothing |
| SB02 | a click on the status bar's count shows the document's numbers on its visible text (words, CJK characters, headings, links, pictures, reading time), and the count it shows can be chosen there |
| CW01 | windows opened and closed at once, twenty times, the closes before and between the work queued for them: the app keeps running; the work that threw is named |
| DK01 | the dark theme's surfaces are dark: the editor with a code block scrolling sideways, the side pane's outline and files, the editor's menu, the settings page, each a picture with few light pixels |
| KR01 | a window closed lets go of its document's folder: renamed and deleted from outside after the close |
| PD01 | File > Export > PDF in the app writes a PDF with the document's headings as its bookmarks and its picture in it |
| SA01 | a save whose page does not hand over its text in time writes nothing: Ctrl+S says it failed, auto-save says why in the status bar, the file as it was; answered again, it saves |
| AS01 | a file with a crash backup opened while auto-save is on, the restore question left up past two turns of the save timer: the file on disk and its backup stay its own (the document shown before is not written into it), Delete shows the file, Restore the backup, which auto-save then writes into its own file |
| TS01 | ISO timestamps (2026-12-07T10:30:00Z, without a zone, with +08:00) pasted twice and typed after, copied, cut and pasted back with real keys, saved, and written alone by a client: the clipboard, the host's text, the file and the client's read hold them as written |
| XP01 | the page cannot name a file for the host to write: an export answer with a path, with no ticket, a made-up one or one answered already writes nothing and shows nothing; a print nobody asked for is refused; exports the host asks for are written; a permission the page's script asks for (location) is denied without a prompt and a download it starts is cancelled (audit 2026-12-23 L12) |
| XS01 | script in a document's raw HTML (ruby, img, svg, details, iframe, a javascript: link) does not run when it is opened, read or switched through source mode, nor in pasted web content (a link whose text is its address, markup with handlers); the page's policy stops a handler put straight into it; ruby, kbd and sub still draw |
| IR01 | an inline SVG's gradient and clip path and a <label for> in a document's raw HTML work in the editor (editing and reading: the gradient's colour on screen, the clip by hit testing, the label's control) and in the HTML export, which keeps the ids as written; the export's policy also forbids <base>, form submission and plugins (audit review 2026-12-23 4.2, 4.3) |
| SB03 | the status bar shows whether the document is saved, and when auto-save holds a file back (one it could not read without loss) it says so and why |
| SB04 | a selection shows its count of the whole in the status bar, and the whole count again once it is gone |
| SB05 | the status bar shows the file's encoding and line ending: CRLF chosen there is what a save writes, and a GBK file is read again as GB18030 from its menu |
| SB06 | the status bar names the heading the caret is under, and a click on it opens the outline |
| SB07 | a narrow window puts the status bar items with no room into a "..." menu (the heading first, the count stays), and a right-click chooses which items show |
| SB08 | a save by hand of a file whose encoding could not be read exactly asks first: Cancel (the default) leaves its bytes, Save as UTF-8 writes the text as shown; the API's save refuses with the reason, and the status bar marks the file |
| SB10 | a tab switched away and back keeps a line ending change not saved yet and the encoding chosen with Reopen with encoding; the save writes them (audit 2026-12-23 M9) |
| SB11 | a save waiting on the disk while an untitled tab comes in writes nothing, not the file in that tab's line endings; back on its tab the save writes the file's own LF (audit review 2026-12-23, 5.1) |
| SB09 | the status bar's save state says when the file was last saved (its date on disk, the time in the tip; the time now after a save from the bar) and has the zoom: + and - a step, a click on the percent back to 100%; both chosen by a right-click |
| AC01 | an edition hears of what happens around the writing: a document shown, the mode changed, an undo, the window left and come back to, a save under a new name and a rename, the page scrolled (not at every scroll event) |
| KY01 | Ctrl+Z and Ctrl+Y are the host's undo and redo however close Ctrl and the letter come, in the visual editor and in source mode |
| UN01 | a paragraph typed, selected and Enter pressed over it: one Ctrl+Z gives the paragraph back whole, a second takes the typing away, Ctrl+Y goes forward through both, in the visual editor and in source mode |
| UN03 | Hide Done Items on, a long document of struck notes: Ctrl+Z and Ctrl+Y with real keys move nothing on the screen when the note undone is there, and take the page to it in one step when it is not |
| PR28 | Send to phone: a tab's menu offers it; the Phone reading dialog links the phone app's page (typeleaf.uk/phone, with its QR code) while no phone is added and not once one is; closed by its guide link no watcher is left; a send from another tab's menu or from the folder tree leaves the reader on their document |
| PR29 | Send to phone asks before the relay is used (Not now: nothing opens, nothing watches; Turn on: the dialog), and Settings > Export > Send to phone off takes away its entries (the tab menu's, the status bar icon) until it is on again |
| PR40 | File > Export > Send to phone clicked while Windows' credential locker does not answer: the window keeps answering Windows throughout and the send ends in a message (1.4.5 hung until Windows closed it) |
| PR30 | Send to phone through own WebDAV (the test machine, a stand-in phone on the reference implementation): set up in the dialog (a wrong password told by Test connection, other credentials for the phones), the locked QR code read by the phone, listed by name; a document on the server, read and checked by the reference, acknowledged and deleted at the next send; a newer version replaces one unread; a phone by the 8-letter code added and removed |
| PR31 | Send to phone through own S3 (MinIO on the test machine, path style): a phone by the 8-letter code, a document read by the reference and deleted after its ack; Start over (asked twice) empties the prefix and the old phone is told |
| PR33 | Own storage asked gently (the test machine's WebDAV through a proxy that counts and can refuse): a phone looked for every 5 s while the QR code is up; told 503 with Retry-After the dialog says so, takes the code down, and nothing is asked again before that time, even when the QR code is asked for again |
| PR32 | The Phone reading dialog's states in screenshots, English and Chinese, at 1280x800 and 960x640: the relay (first use, QR code, pairing code, phones, removed) and own storage (storage dialog, test failed and ok, passphrase, QR code, pairing code, phones, start over asked) |
| UN02 | undo steps by the kind of edit, within the pause: a long paragraph typed fast is several steps; after typing, one Ctrl+Z takes back alone Ctrl+B, a paste, a letter after Home, Backspaces, an automation write |
| KB01 | shortcuts given other keys: Last used tab and Zoom in answer theirs and Alt+0 nothing; indent's picker warns, takes F4 alone, the page indents on it; Restore default gives Tab back |
| KB02 | a shortcut changed in Settings applies to a window open already: File > New's new key opens a tab there and the old one nothing; put back, the old key again |
| ML01 | the File menu clicked with the app in front and with Notepad in front: how long until the menu is on screen (the user, 2026-12-04: a beat late when not in front) - a measurement |
| ED01 | in the visual editor Ctrl+Shift+Right selects by words and Ctrl+Shift+Down to the end of the paragraph, Ctrl+Left/Right move without selecting, Ctrl+F opens the find bar, and the wheel scrolls the page |
| ED02 | Shift+Enter and Alt+Enter in a table cell put a line break in that cell |
| ED03 | a real click at the end of the text shown of ~~<u>x</u>~~, **<u>x</u>** and <u>**x**</u>, a real Enter: the line stays whole (its closing tag and marks with it) and the new line is empty, a letter typed goes there; Ctrl+Z gives the one line back |
| OL04 | measured: switching to a document of 3000 headings, the host's time to build the outline's tree, hand it to the pane and have it laid out |
| OL05 | Ctrl+Tab to a document of 3000 headings with the outline shown, letters typed straight after: every one reaches that document |
| OL06 | a plain text document has no outline: from a .md to a .txt (a # line, a ```md block's heading in it) the outline empties, back to the .md it is its headings again; written into, the pane closed and opened, a .md with none |
| NF01 | the notices: an export's card as it was (text, Open, Open file location, close), its line kept after the card is closed; the first edit's notice turned off makes a quiet line and no card; the status bar's bell has a dot while some are unread, lists them newest first with their buttons, reads them when opened, Clear all empties it |
| EL01 | running as administrator (a start simulated as such): the window's notice says dragging does not work and what to do, its text by the reason (started so / the whole PC elevated), closable, kept in the notices list; the hand-over's facts and its steps to Explorer's ShellExecute probed on the real desktop (ShellExecute itself not called); Settings > General says automation and MCP are not available beside the switch, only when started as administrator (audit L11) |
| WE01 | What's new after an update: the version last seen put back and the host restarted, a card names this release; See what's new opens the release's document in reading mode (typing changes nothing, another tab is in the reader's mode); the next start shows nothing; No thanks closes it and keeps the version; turned off in Settings > About (real click) an update shows nothing; About and Help > What's new open the document |
| SK01 | the scratchpad: off, its key does nothing; on, View > Scratchpad shows a window of its own over the others; typed text kept when hidden and shown again (its key in it and in the main window, Esc); Put in Scratchpad adds the selection at the end; its pin lets it go behind; the text, the pin and its place kept over a restart |
| SK02 | the scratchpad pinned over another program: its x clicked there leaves that program in front (the app is not brought forward); reached from the app, its x gives the app the keyboard back |
| SK03 | Put in Scratchpad leaves the done items of a real selection out (ticked tasks, items and paragraphs struck whole, a done item's items with it), the scratchpad's real text checked; Ctrl+C keeps them; done items only: nothing put in; within one done item's text: put in |
| MK01 | marks (the user's 54): Ctrl+F2 marks three blocks, a ribbon beside each; F2 and Shift+F2 put the caret on the next and previous, round the document, in view; the file untouched; a paragraph typed above moves them; kept over closing and reopening; changed outside, found by their text and the deleted one dropped; source and reading mode jump; Edit > Marks > Clear takes them all |
| MK03 | Ctrl+F2 marks the caret's block in a long document with Hide Done Items on and an unclosed fence in a quotation in a list (the user, 2026-12-04): a clicked paragraph far down and a list item after the fence each get their own mark, the ribbon beside them; back from another tab, Ctrl+F2 toggles the caret's block |
| MK04 | marks on a table's rows and an HTML block (the user's 68): Ctrl+F2 in a row marks that row, not the table's top, two rows each their own, again in a row takes its mark off; after a click on an HTML block's rendering Ctrl+F2 marks and unmarks the HTML block, not the paragraph the caret was in; reopened, the row's mark on its row; source mode marks the caret's row line |
| MK05 | marks' follow-ups (todo 54): an untitled document's marks kept over a switch to another tab and back; reading mode with nothing selected, Ctrl+F2 marks the block at the window's top and again takes it off; a ribbon clicked with the real mouse takes its mark off; the text unchanged |
| SEL01 | a drag to select with the left button held (the user's 70): pressed in the first paragraph, moved slowly down over paragraphs, a list, a table and code, held still now and then, right after a letter typed - with the file tree, with the outline, in source mode: the selection starts in P1, ends under the pointer and grows at every step, and the page never hears the button go up before the release |
| SEL03 | a drag to select that makes the page scroll (the user's 70, "拖动到滚动时候就会丢"): a long document, pressed in Q3, held at the editor's bottom edge and then below it, back into the text - with the outline, without a side pane, in source mode: while held the page keeps scrolling and the selection keeps growing from Q3, it is still there back in the text, and the page hears no button-up before the release |
| SEL04 | SEL03 in a very long document (3600 paragraphs, 360 headings in the outline, past the long-document size), as the user had it with the outline open: the drag held at the bottom edge and below keeps scrolling and selecting, the wheel with the button held too, nothing lost |
| SEL05 | a press inside the selection there is and a drag from it (the user's 70): a new selection from the press, not a drag of the selected text that the editor drops nowhere (nothing selected, nothing moved, as if the button had been let go); the document unchanged |
| SEL06 | a long drag that scrolled the page, let go at the editor's bottom edge (the user's 70b): the page stays where the drag ended, not back at the selection's start; the selection kept, its end in view |
| MK02 | the marks' keys are in Settings > Shortcuts; Next mark given Alt+Shift+F2 answers it and F2 then does nothing |
| HD01 | View > Hide Done Items in the real menu: in reading mode items struck through whole and ticked tasks fold, each run one line a real click opens; an ordered list keeps its numbers; a paragraph with a few words struck stays; the text unchanged; off, nothing hidden |
| HD02 | the line of a folded run of done items follows the interface language: changed in Settings > General by its list (real clicks), back to the document the line is in the new language in reading mode and in the visual editor |
| OL08 | a drag in the outline with File > Open Folder's shortcut stored as no key: no picker opens, no key of no key is taken as a shortcut (the user's 32) |
| OL09 | a heading chosen in the outline, then clicked in the document, then Ctrl+A (a real mouse and keys): the page stays where the outline put it at every frame; a section dropped where a heading in it would go past level 6: refused, a card names the heading, its level and the one it would be |
| OL07 | a heading dragged in the outline moves its section: A dropped below B goes after B's section with its sub-section, one Ctrl+Z puts it back, B dropped onto A becomes A's last sub-section a level down; in reading mode a drag moves nothing |
| PY01 | the Chinese IME (Microsoft Pinyin) typing through the keyboard into the visual editor: pinyin committed once, full-width brackets one each with none put in by the editor, the host's text the editor's |
| BL01 | blank lines survive a visual edit and a save: 1 at the start, 2, 4, 2, 3, 5 and 2 between blocks, 1 at the end |
| KS01 | a document past 150,000 characters, one key typed and saved with Ctrl+S: the file is the reader's text with that key in it and nothing else |
| BL02 | Settings > Editor > "Show extra blank lines": on, empty lines keep their height in reading mode and an HTML export; off (the default), both collapse them as before |
| MN03 | minimized, written to, restored without activation: the editor's web view gets its size back |
| MN04 | F11 in and out of full screen, then minimized and brought back as a person does: the window works |
| MN05 | F11 in and out of full screen, minimized, then a file opened from Explorer: the window comes back working |
| DP01 | the window is per-monitor DPI aware (not stretched, so not blurred, on a scaled screen) |
| DR01 | files dragged from Explorer onto the editor: a Markdown file opens, a picture goes into the document |
| DS01 | one file dragged from Explorer: Open and Send to phone areas show during the drag; on the main area it opens, on the strip a card comes first, Send sends it without opening it |
| DS02 | three files (.md, .markdown, .txt) dragged to the strip and sent one by one while words typed in the document shown all arrive and the tab stays; the same file again is the next version |
| DS03 | what a drop comes to: other files left out and counted, a picture alone gets no strip, a folder gives its own documents, 25 documents are not taken, 500 files do not stall the card |
| DS04 | a file's row dragged from the side bar to the strip is sent and not moved; three rows chosen with Ctrl and one dragged offers all three |
| DS05 | several rows chosen with Ctrl and Shift, their menu's Send n documents to phone; with two phones one unticked on the card gets nothing, and the next card remembers |
| DS06 | no phone: the card says so and opens Phone reading, then comes back; Cancel sends nothing and uses no version; with Send to phone off there is no strip and no menu entry |
| DS07 | unsaved words of the document shown and of a background tab are what the phone gets; a document with diagrams, a formula and a picture rendered off screen is the same as sent from the editor |
| DS08 | the relay's allowance against the whole batch on the card: over the size per document, fitting with its picture made smaller, over today's uploads, over the space left, nothing left today |
| DS09 | own storage: three files dragged to the strip reach both stand-in phones, no allowance line; one phone chosen; the storage not reached part way, then tried again |
| DS10 | part way: cancelled from the status bar, the relay not reached, the day's uploads used up, a short wait asked for - each document's result said, the unsent tried again |
| DS11 | a file deleted and one locked between the card and the send fail alone; a 9 MB text file is not rendered; a second drop while the queue runs joins it |
| DS12 | closing while the queue runs: another window open asks nothing; the last window asks, Keep sending stays, Stop sending and close ends cleanly |
| DS13 | a drag from the side bar is steady: nothing over the side bar, the areas over the editing area only, gone back over the side bar, lit strip, Esc, out and back, a move in the tree - each change at the area's edge only |
| DS14 | files from Explorer: nothing over the side bar (a drop there opens, as before), the areas over the editing area; the side bar on the right and hidden; the words read in four themes |
| DS15 | a drag held still over the editing area keeps its areas (Open 6 s, the strip 4 s), then drops on the strip - from Explorer and from the side bar, the side bar at the left and the right |
| DS16 | the editor's web view made again after the window was up: a drag from Explorer held still over the editing area keeps its areas, the strip gives the card, Open opens |
| DM01 | the window's top edge is drawn in the app's theme, and a dialog's smoke covers it too: the top row matches the row under it, light and dark |
| TH02 | View > Theme > Reload themes finds a new theme file and a renamed one; the window draws in the custom theme's base whatever the built-in setting says |
| WP01 | a web page pasted: headings with #, code fenced with its language and without line numbers, Google Docs bold and italic, late-loaded and relative pictures by their real addresses; with Insert web image copying, its pictures are copied beside the document and their addresses replaced |
| ER01 | a page message handler that throws stays subscribed and the message still reaches the other handlers; an exception out of an event handler XAML calls is logged and the app goes on |
| DG01 | a dialog wears the custom theme (its surface and text colours), and the system's colours again without it |
| PM01 | the Paragraph menu's checks follow the caret: Table stays unchecked after its dialog is cancelled, Quote and Table are checked with the caret in a quote and a table |
| OL02 | two long documents scrolled to their middle, switched between: the outline does not mark another heading of the document being left |
| OL03 | the outline marks the heading being read as soon as the page is shown again (back from the settings), without a scroll |
| BK01 | the settings left by the title bar's back button three times, sections picked in between: the back button is there each time, goes back to the editor page, nothing thrown |
| OL01 | tabs switched back and forth, quickly and slowly: every heading with headings under it stays expanded in the outline |
| LD01 | a load the editor gives back rewritten is loaded once more and keeps the file's text; one rewritten again is taken after that one retry, not retried without end |
| NV01 | the editor page is never taken to another address: a script sending it to a web site is refused, and the document is still there |
| VM01 | Vim's search in source mode on a long document: / and the letters typed after it go into the search box, nothing into the document, and Enter goes to the match |
| TX01 | Settings > Appearance: the theme chosen in its own drop-down, from Dark and from Dracula to Light, leaves the drop-down drawn |
| PP01 | the print preview under a dark custom theme (Dracula): the page and its margins white, the theme's colour back after |
| CV01 | a very long document left (a tab switched to, the tab closed) is covered at once and uncovered when the next is on the page; a close cancelled at the save question covers nothing |
| XF01 | a file changed outside: unchanged here, it is offered again and reloaded; with changes here, Keep keeps them; without asking, reloaded at once; with changes here and the asking off, still asked (the asking's old meaning), and with "reload even with unsaved changes" on, reloaded at once and kept as a copy, one undo back; a tab in the background asks when shown; deleted, the document turns unsaved |
| XF03 | a file put back to what this window wrote before its last save (a sync folder): asked even with the asking off, the default keeps the reader's text and writes it again, the older version taken is undone by Ctrl+Z |
| XF02 | a file changed outside while changed here: neither version is lost - a real Enter keeps the reader's (nothing typed into the document), the disk's kept as a copy; Reload keeps the reader's as a copy and one undo away; a change inside the second after a save is offered once it is over; one not seen at all is not written over by the API's save (changed_on_disk; the reader asked even with reloading off) or by hand (asked, Cancel the default); auto-save writes nothing while asked |
| DESK01 | a file on the desktop saved with Ctrl+S and the app closed: its icon is where it was (Auto arrange off), after the desktop is read again too, and nothing else is left in the folder |
| DESK02 | a save cut off between the replace's two renames (no file under the name, the content before it aside as "~RF", the new content in the save's hidden temp): opened from Open Recent, the new content is shown and back on disk under its name, a notice says so, nothing else is left |
| SS01 | the settings in a narrow window: the items end left of the scroll bar, not under it |
| LS01 | the interface language changed in the settings' General section, which was reached from Help > About: the settings are built again on General, not on About |
| KU01 | Keep unsaved changes when closing: every window closes without asking, the app exits, and started again it has the titled and the untitled document back as they were, unsaved, without a recovery question |
| KU02 | Keep unsaved changes when closing: the web view's browser process ended first (as an update of the app does) and the window closed while the new page loads, before it can answer - the window still closes without a question and the untitled document in a tab not shown comes back with its text |
| KU03 | Keep unsaved changes when closing: the web view's browser process ended first and the window closed at once - it closes without a question and the untitled document in a tab not shown comes back with its text |
| KU04 | Keep unsaved changes when closing: a page that does not hand its text over - the window still closes without a question, and the titled document's edit and the untitled document come back with the text the app had |
| KU05 | Keep unsaved changes when closing off: the web view's browser process ended and the window closed while the new page loads - the unsaved untitled document is asked about as ever, and cancelled the window stays with both documents and their text |
| PS01 | the side pane on the right (Settings > View): right of the document, which is not mirrored; its splitter dragged left widens it; off, it is on the left again |
| PS03 | the side pane's keys: in the document Ctrl+Shift+B opens it at its files, Ctrl+Shift+O goes to its outline, again closes it, a block folded away opened out by its key |
| XM04 | the outline's and a link's menus by real right-clicks: Copy link to heading copies a Markdown link to the Beta heading, Collapse all and Expand all fold and open the outline, hovering the link shows its address in the tooltip, Edit link chooses the address and typing replaces it |
| XM09 | context menus by real right-clicks where XM01 and TM01 do not reach: a heading, a list item, a picture, a plain text file, a folder in the tree, a recent folder on the home page, and the menu key and Shift+F10 in a paragraph |
| XM07 | the editor's context menu in German, French, Russian, Portuguese, Polish, Turkish, Finnish, Greek and Hungarian against English: its width, its longest entry and a screenshot each; no wider than half the screen |
| XM06 | a greyed menu item says why: a tab of a document not saved yet, Add to favourites with the list full (how many it holds), Reopen with encoding with changes not saved |
| XM05 | the context menu's format buttons show the format right-clicked: Bold pressed in bold text, Italic in italic, none in plain text; Bold pressed there takes the bold off and shows off after |
| XM10 | a word with several formats (***x***, <u>**x**</u>, ~~**x**~~) right-clicked: the menu shows each pressed; the inner one pressed comes off and leaves the others, and the one left comes off by the next menu or its shortcut |
| XM11 | Ctrl+A in a paragraph of a word with several formats (the marks selected too), then right-clicked: the menu shows every format pressed, not only the outermost; the inner one pressed comes off and a second press puts it back, one it lacks goes on once; with plain text selected too, none is pressed |
| XM12 | a format pressed with the caret alone in plain text waits for the text typed, as in Word: Ctrl+B twice leaves the text as it was, the Shift+F10 menu showing Bold pressed in between; Bold from a real right-click's menu then a click on another line leaves no empty marks; Italic from the Shift+F10 menu twice the same; Ctrl+B then "abc" is **abc**, Ctrl+B and Ctrl+I both, Ctrl+B twice plain; one Ctrl+Z takes the letters out with their marks |
| DC01 | File > Check Document lists a picture and a linked file not there, a link to a heading the document lacks and a formula that cannot be drawn, nothing for what is fine; a row clicked finds its place; mended, nothing listed |
| NP01 | File > Check Document names a picture on another computer without looking for it and leaves a link there alone; a PDF export's page loads no //host picture (audit review 2026-12-23, 2.1) |
| QO01 | File > Quick Open by Ctrl+P in the editor: letters of a name in order find files in the side pane folder's subfolders (not a hidden folder's), Down then Enter opens the second, Esc opens nothing |
| QO02 | Quick Open with favourite files: "plan" lists a favourite deeper down ahead of plan.md itself; nothing typed lists the favourites ahead of the file opened lately; Enter opens the favourite |
| PS02 | with View > Show files and outline together on, the side pane shows the files above and the outline below: the bar between them dragged moves the line, a title clicked folds its block and opens it, both kept with the pane closed and opened; a plain text without headings folds the outline by itself |
| HU01 | a launch with a file while the running instance's window thread is held 13 s, then three at once: no second instance, each launch ends by itself, the files open in the running one (audit 2026-12-23 P6) |
| HU02 | the app's keyboard hook while its window thread is held 3 s: a letter typed is not held back by it, and Ctrl+Shift+O after works without the window activated again (audit 2026-12-23 P7) |
| HU03 | 1500 files made in the folder the tree shows, then deleted: the rows follow, nothing looked for on disk on the window's thread (audit 2026-12-23 P8) |
| HU04 | the side pane's Files and Outline switched three times: the folder is not listed again, a file made meanwhile is in the tree (audit 2026-12-23 P19) |
| HU05 | 40 letters typed: the status bar laid out less than once a key (audit 2026-12-23 P24) |
| HU06 | a custom theme chosen and a window opened and closed read no theme file again; a theme file added is listed at once (audit 2026-12-23 P24) |
| HU07 | six web pictures from a server that never answers and a picture on disk: the one on disk drawn within 8 s (audit 2026-12-23 P24) |
| HU08 | Quick Open with a favourite on a computer that does not answer comes at once; a name typed fast among 20,000 files does not hold the window's thread; the folder search looks at no folder on it (audit 2026-12-23 P20, P24) |
| HU09 | three windows opened and closed start no watchdog thread of their own (audit 2026-12-23 P14) |
| HU10 | the folder search leaves an online-only file unread and does not walk a junction to the folder above (audit 2026-12-23 P10) |
| HU12 | Ctrl+A in the folder search's box while the window's thread is held: the key the app registers and then does not take reaches the box (audit 2026-12-23 P7) |
| HU13 | keys typed into the document while the window's thread is held reach it in order, a shortcut among them: Delete, Left, X and Q, Ctrl+A, Z (review of 2026-12-23, 5.2) |
| HU14 | the window's thread held, keys typed in Notepad, this app's shortcuts among them: all reach Notepad in order, none is run in the app's document (review of 2026-12-23, 5.2) |
| PF01 | measured: a 300 KB document opened, typed into and saved; the memory with two windows |
| PF03 | profiled: where the host's CPU goes while it opens 300 KB documents |
| HJ01 | measured: the scroll bar while a long document is drawn - predicted heights (pretext) against the old estimate, with Windows' fonts |
| HJ02 | measured: where a heading far down lands when the outline jumps to it while a long document is drawn, and once drawn - predicted heights against the old estimate |
| PF02 | measured: a cold start with a document on the command line, then the window closed |
| Q01 | two windows closed one after the other: the process exits (it stayed, headless) |
<!-- END generated: e2e-cases -->

### 测试接口（`test.*`）

只有测试宿主有这些方法。端到端测试用它们做两类事：一是**观察**用户看不到、正式接口也不暴露的状态（编辑器页面里实际的文字和样式、窗口布局、菜单内容）；二是**制造**真实使用中难以稳定复现的时机（让写入停在某一步，再去切换标签、打字或重新加载页面）。

调用方式和正式方法一样（同一条管道、同一套 JSON-RPC），参数里带 `?` 的可以不写。

<!-- BEGIN generated: test-methods -->
| Method | Parameters | What it is for | Where |
| --- | --- | --- | --- |
| `test.barrier.arm` | `point`, `documentId?` | Arms a one-shot barrier at a point of the write path (optionally for one document); returns its barrierId. | EditBarriers.cs |
| `test.barrier.waitHit` | `barrierId`, `timeoutMs?` | Waits until an edit is held at the barrier (hit) or the timeout passes; the held operation's id. | EditBarriers.cs |
| `test.barrier.release` | `barrierId` | Lets the held edit go on. | EditBarriers.cs |
| `test.links.opened` | - | What the app would have opened as links since the test host started (a browser, a file's own program). | TestHostHooks.cs |
| `test.editor.pageText` | `documentId` | What the page itself holds right now - lets a test wait for real input to arrive instead of sleeping. | TestHostHooks.cs |
| `test.dispatcher.stress` | `windowId`, `threads?`, `posts?` | The window's UI thread runs every callback posted to it, from any number of threads at once. Its dispatcher numbered posts with a plain increment: two threads could take the same number, and one callback was dropped - an await continuation that never ran (E2E C01 hung a minute with the UI thread idle). | TestHostHooks.cs |
| `test.backup.run` | - | Backups: one pass now in every window, and what the backup folder holds afterwards. | TestHostHooks.cs |
| `test.editor.style` | `windowId` | How a window's editor page is drawn: its font size, line height and text direction, as the page reports them. | TestHostHooks.cs |
| `test.editor.focus` | `windowId` | Keyboard focus into the window's editor page, the way the app itself gives it (the editor control's focus is handed on to the web view) - independent of what a click would land on. | TestHostHooks.cs |
| `test.save.holdDiskCompare` | `ms?` | A slow disk: every save waits ms (0: none) after reading the file to compare, before it writes (SB11). | TestHostHooks.cs |
| `test.editor.dropFlush` | `drop?` | The editor page's answers to a flush dropped (drop: true) or taken again (false): a page that does not hand over its text in time, which a save must not take for saved (R03, SV10). | TestHostHooks.cs |
| `test.editor.flushWait` | `ms?` | A flush's answer waited for at least ms (0: as the app waits): a new page let go is surely there before a flush it could not answer gives up (KU02, a window closed while its page loads again). | TestHostHooks.cs |
| `test.editor.holdPage` | `hold?` | The next new editor page held (hold: true) or let go (false): its ask for its settings waits, the page not there meanwhile, and a flush posted to it is lost, as one to a page whose script has not started (KU02, KU05). | TestHostHooks.cs |
| `test.editor.page` | `windowId` | The window's editor page as the host sees it: no page to answer (its process gone, a new one not asking for its settings yet), a new page's ask held (test.editor.holdPage), the flushes lost to it, the load given and the one the page confirmed. | TestHostHooks.cs |
| `test.webview.state` | `windowId` | The web view as the app sees it: whether WinUI counts it visible, suspended, its size, the window's state. | TestHostHooks.cs |
| `test.tabs.layout` | `windowId` | The tab strip's tabs as laid out: each tab's place, size, margin and selection, and its template's named parts (visibility, opacity, size, place in the tab) - why a tab shown reached over its neighbour on one PC and not another (TD01: 0 px on hp, 4 px on w10 and for a new tab on hp). | TestHostHooks.cs |
| `test.editor.eval` | `windowId`, `script` | Runs a script in the window's editor page and returns its JSON result: for diagnosing what the page holds (caret, Muya's state) when a check fails in the real window and not in the page harness. | TestHostHooks.cs |
| `test.webview.cdp` | `windowId`, `method`, `params?` | A DevTools protocol call on the window's editor page (Memory.getDOMCounters, HeapProfiler.collectGarbage, Memory.simulatePressureNotification, Runtime.getHeapUsage): for MM01 to tell what a growth is made of. | TestHostHooks.cs |
| `test.globalShortcut` | - | The key the global shortcut has now (Services.GlobalShortcut), or null: off, no key, or another program has it. | TestHostHooks.cs |
| `test.updates.feed` | `json?` | The release feed's JSON instead of the edition's feed (null: the edition's again), for Check for updates. | TestHostHooks.cs |
| `test.updates.autoCheck` | `windowId` | The daily check made now in a window (as at a start a day after the last), and the card it left, if any. | TestHostHooks.cs |
| `test.webview.memoryTarget` | `windowId`, `level` | The web view's memory target (WebView2's MemoryUsageTargetLevel): low asks it to give back what it can. | TestHostHooks.cs |
| `test.editor.xhtml` | `windowId` | The XHTML the editor renders for another format (RenderXhtml with diagrams as pictures and maths as TeX), for a test to check what such an export receives. | TestHostHooks.cs |
| `test.editor.screenPoint` | `x?`, `y?`, `windowId` | Where a point of the editor page (CSS pixels, as getBoundingClientRect gives them) is on the screen, in physical pixels: the page's coordinates are the editor control's (the floating tools are placed by the same mapping), scaled by the window's rasterization scale from its client area. The web view draws into the window without a window or an automation element of its own, so a test that clicks the page has nothing else to measure. | TestHostHooks.cs |
| `test.edition.set` | `name`, `value?`, `windowId` | A state an edition takes from outside (Edition.TestSet), set for a test; an error when the edition has no such name (Typedown has none). | TestHostHooks.cs |
| `test.edition.get` | `name`, `windowId` | A state of the edition's (Edition.TestGet), as a string; an error when the edition has no such name. | TestHostHooks.cs |
| `test.editor.reload` | `windowId` | Reloads the window's editor page, as the application does after a page error or a crashed web process. | TestHostHooks.cs |
| `test.window.handle` | `windowId` | The window's native handle (HWND), for UI Automation and window messages from the driver. | TestHostHooks.cs |
| `test.scratchpad.state` | `windowId` | The scratchpad (the user's 33): shown, its window's handle, over the others, its text - read on the UI thread of the window named. | TestHostHooks.cs |
| `test.scratchpad.set` | `windowId`, `text?` | Its text set (a case starting from nothing), written to disk at once. | TestHostHooks.cs |
| `test.window.menuTitles` | `windowId` | The titles of the window's menu bar, as drawn: the menu follows the interface language. | TestHostHooks.cs |
| `test.window.texts` | `windowId` | Every text the window's own controls show (not the editor page's): what a reader sees of the interface, to find words left in another language. Collapsed parts are left out. | TestHostHooks.cs |
| `test.window.statusTexts` | `windowId` | The texts the status bar shows (its save state among them), in the order of the visual tree. | TestHostHooks.cs |
| `test.window.layout` | `windowId` | Where the main page starts in its window, and whether the window is in full screen: in full screen nothing may sit above it (a 4 px row of window background did, along the top of the screen). | TestHostHooks.cs |
| `test.window.keep` | `windowId` | Holds a window in memory from now on, as anything still referring to it does after it closes: MainWindow.AllWindows lists a window until it has closed; the XAML Islands list kept it until finalized, closed or not. | TestHostHooks.cs |
| `test.window.navigate` | `route`, `windowId` | Moves a window to a page, as its menu would: route "Settings/Editor" opens that settings page, "Main" goes back. | TestHostHooks.cs |
| `test.settings.layout` | `windowId` | The settings rows of a window's page as laid out: each row's title and where its control (the switch, list or box at its side) is within it. UI Automation cannot tell a control clipped out of its row - it reports it with no place, as one scrolled off the screen (SV01: "Join the lines of a paragraph in reading mode" had pushed its switch out of the row, and nothing said so). | TestHostHooks.cs |
| `test.settings.focus` | `windowId` | The settings page as a hand sees it (SL01): where its scroller is, what has the keyboard focus (and the setting row it is in), and each row wholly in view with the screen points of its title and of its control, to click. | TestHostHooks.cs |
| `test.window.open` | `path?` | Opens another window, as File > New window does, and returns its windowId once it is registered. | TestHostHooks.cs |
| `test.settings.set` | `name`, `windowId`, `value` | Sets a property of a window's settings view model by name, as its settings page would: also the settings the automation API does not expose. | TestHostHooks.cs |
| `test.fileIcon.setup` | `classesRoot?`, `mode?`, `pick?`, `check?`, `windowId` | The Markdown file icon (Settings > General, FileTypeIcon): the classes root it writes under instead of the user's ("Software\<root>\Classes" under HKCU; "" back to none, when nothing is written at all), the mode it takes the copy for ("installed", "portable", "store"; "" found as usual), the file Custom... is given in place of the picker's ("" the picker), and with check true the start's check run now (a custom file gone). | TestHostHooks.cs |
| `test.settings.get` | `name`, `windowId` | Reads a property of a window's settings view model by name. | TestHostHooks.cs |
| `test.images.configure` | `method?`, `config?`, `windowId` | Image upload without its dialogs: an enabled configuration (PowerShell or S3), chosen as Settings > Image > Upload with; returns what was stored, so a test can see that the secret is not there in plain text. | TestHostHooks.cs |
| `test.ui.block` | `ms?`, `windowId` | The window's thread kept busy for a while, as a hang would (the UI watchdog's test, PR36): returns when done. | TestHostHooks.cs |
| `test.work.counts` | - | The work counted so far (Core.Utilities.WorkCount), read off the window's thread: it answers while that thread is held (test.ui.block). The cases measure by the difference before and after what they do. | TestHostHooks.cs |
| `test.images.state` | `move?`, `remove?`, `secretIs?`, `windowId` | The image upload configurations as stored, and the saved connections (Settings > Cloud storage) without their secrets - whether each has one in the locker, and when asked, whether it is the one given; "move" first moves the S3 uploads' own fields over to saved connections as the first start does; "remove" forgets the connections named (a case's own, at its end). | TestHostHooks.cs |
| `test.images.insert` | `paths?`, `windowId` | What a drop, paste or pick of image files does: each through the local image setting, inserted together. | TestHostHooks.cs |
| `test.images.paste` | `path`, `windowId` | A picture file pasted as a bitmap (a screenshot on the clipboard): the clipboard image action's result, the address the editor would insert - without the clipboard itself, which other programs on the machine share. | TestHostHooks.cs |
| `test.theme.apply` | `customTheme?`, `builtIn?`, `windowId` | A theme picked as the View menu picks it (a custom theme brings its base light/dark along), and what the window then draws with. | TestHostHooks.cs |
| `test.theme.menu` | `reload?`, `windowId` | View > Theme: the entries it shows, after clicking its "Reload themes" item when asked (through the item's automation peer, as an assistive tool would). | TestHostHooks.cs |
| `test.editor.rewriteLoads` | `count?`, `windowId` | The next loads of the window's editor come back rewritten, as a load that did not keep the text did once. | TestHostHooks.cs |
| `test.dialog.press` | `button?`, `windowId` | Presses a button of the dialog open in the window (primary, secondary or close), as a click would; the button's text back, with the dialog's title and its message when they are text. A test finding it through UI Automation found the window's own close button first. | TestHostHooks.cs |
| `test.images.webAction` | `action?`, `path?`, `windowId` | Settings > Image > Insert web image: kept on the web ("none"), copied to a folder ("copy", relative to the document) or uploaded ("upload"). | TestHostHooks.cs |
| `test.paste.html` | `html`, `text?`, `windowId` | Text and HTML pasted into the window's active document as from the clipboard (the paste after the clipboard is read: the page converts the HTML, then web pictures go as the setting above says); answers once done. | TestHostHooks.cs |
| `test.events.throwingHandler` | `windowId` | The window's editor messages with a handler that throws on the first one: how many each of two handlers got of two messages (a handler that threw was detached for good, and the message went no further). | TestHostHooks.cs |
| `test.app.throwUnhandled` | `windowId` | An exception out of an event handler XAML calls (a timer's, as a click handler's would be): the process stays (it ended the app), and the exception is in the log. | TestHostHooks.cs |
| `test.window.popups` | `windowId` | The popups open in a window (menus, flyouts, a number box's buttons...), by the type of what they show. | TestHostHooks.cs |
| `test.window.popupLanguages` | `windowId` | The language tag of each open popup, of what it shows and of the texts in it (FrameworkElement.Language, as inherited): WinUI picks the Chinese fallback font by it, and a menu made under another language kept that one's after switching back (LG02). | TestHostHooks.cs |
| `test.app.caseLabel` | `label?` | The running E2E case and its purpose, shown in every window's title after the test host's marker (label empty: none). Not tied to a window: a case sets it before it has one. | TestHostHooks.cs |
| `test.app.titleMarker` | `show?`, `windowId` | The test host's title markers ("AUTOMATION TEST HOST ·" and the connected client's note) on (show: true) or off in every window, for screenshots that are to look like the app. | TestHostHooks.cs |
| `test.file.saveAs` | `path`, `windowId` | The window's active document saved as the path, as File > Save as with that file picked (an untitled one's first save too); the path back, or null when it was not saved. | TestHostHooks.cs |
| `test.file.rename` | `path`, `windowId` | The window's active document's file renamed to the path, as Rename in the folder pane does for the open document; answers whether it was renamed. | TestHostHooks.cs |
| `test.export.run` | `type?`, `path`, `windowId` | The window's document exported to a file, as File > Export > <type> with that file picked in the save dialog (html or pdf: the first export configuration of that type); answers once the export is asked for, not done. | TestHostHooks.cs |
| `test.export.notice` | `windowId` | The notice an export leaves (Settings > Export > After export): the file it names, or null when none shows. | TestHostHooks.cs |
| `test.notices.state` | `windowId` | The notices (Services/Notices.cs): the window's cards by key, and the list the status bar's bell opens - newest first, each line's text, document and whether it came without a card - with how many are unread. | TestHostHooks.cs |
| `test.elevated.notice` | `windowId`, `kind` | A start as administrator (Utilities/ElevatedLaunch): "full" (started so), "uac-off", "not-restarted", "builtin" - the notice the first window shows then, shown in this window now; "false" back to the real token. Its text. | TestHostHooks.cs |
| `test.elevated.probe` | `windowId`, `path` | The hand-over's facts read for a file (its type's program, this app's id, the shell's elevation, the token) and every step of asking Explorer to open it but the last (ShellExecute): what a real elevated start would do. | TestHostHooks.cs |
| `test.notices.clear` | `windowId` | The notices list emptied (a case starting from nothing). | TestHostHooks.cs |
| `test.editor.firstEditNotice` | `windowId` | The card that the first visual edit may rewrite part of the document shown (FirstEditNotice): its text and the load it is for, or null text when none shows. | TestHostHooks.cs |
| `test.export.menu` | `windowId` | The entries of a window's File > Export submenu, as shown. | TestHostHooks.cs |
| `test.dialogs.dismiss` | - | Every dialog left open in any window, closed as its close button would: the driver asks before each case, so one case's prompt (an unsaved document's "save?") does not hold the next cases' dialogs back. | TestHostHooks.cs |
| `test.document.discard` | `documentId` | A document closed with its changes let go and nothing asked: a case's clean-up. document.close refuses one with unsaved changes (edited, or untitled with text) and has no "discard": a case's own stayed open for the cases after it (DS02 met MK05's untitled one). Shown, the page's latest text taken in and counted as saved, it closes as the tab's close button closes a saved one; a page that does not answer brings the question after all, answered Don't save. The window's only document makes way for a new empty one first (the window stays, as with document.close); one that is empty and untitled already is left as it is (closed: false). | TestHostHooks.cs |
| `test.dialog.colours` | `windowId` | The open dialog's colours and the custom theme's, to tell whether the dialog wears the theme. | TestHostHooks.cs |
| `test.outline.jump` | `slug`, `windowId` | The jump a click on an outline heading makes (EditorViewModel.JumpBySlug), to the heading block `slug` (HJ03). | TestHostHooks.cs |
| `test.outline.state` | `windowId` | The outline's expansion as the tree holds it (its nodes) and as the model holds it, row by row: the two disagreeing after a tab switch is how a heading's children came to be hidden with nobody collapsing it. | TestHostHooks.cs |
| `test.theme.chrome` | `windowId` | The colours a custom theme changes around the editor, as they are now: the line between the side pane and the editor, the side pane, the menu bar and the status bar. A theme switched off has to put back what the built-in theme draws (TH06). | TestHostHooks.cs |
| `test.pane.accent` | `windowId` | The colours the side pane marks what is chosen with: every selection indicator drawn in it (the bar under Files/Outline, the pill of each outline and folder-tree row), by where it is, with its fill. | TestHostHooks.cs |
| `test.activity.recent` | `clear?` | The last events EditionHooks.Activity raised, oldest first (kind, mode, document, path, the old path of a rename); with clear, forgets them after answering (AC01). | TestHostHooks.cs |
| `test.element.dump` | `name`, `windowId` | How an element of the window is drawn, by its x:Name: it and every element under it, with what decides whether it shows (its opacity and its composition visual's, visibility, size, theme, colours). For a control seen gone from the page while still there (TX01). | TestHostHooks.cs |
| `test.theme.controls` | `windowId` | The accent the standard controls draw with, as they draw it: a switch turned on, an accent button (the dialogs' default button has its style) and a ticked check box are put up in a popup over the window, their colours read from what WinUI drew, and taken down again. The settings and the dialogs stayed the system blue under every theme (TH07). | TestHostHooks.cs |
| `test.images.uploadAll` | `windowId` | File > Upload local images on the window's active document, without its dialogs; returns the result, and as Outside the picture files its first dialog would list (outside the document's folder). | TestHostHooks.cs |
| `test.recent.menu` | `windowId` | The entries of a window's File > Open recent menu as it builds them: kind (file, folder), text, path and whether the entry is greyed out (its file or folder is not there, looked at afresh). | TestHostHooks.cs |
| `test.recent.clear` | `what?`, `windowId` | The recent lists emptied as their menu entries and the settings button do: what = files, folders or all. | TestHostHooks.cs |
| `test.folder.state` | `windowId` | The folder pane: the root its tree shows (null when the pane is not loaded), the window's work folder and whether it was chosen (Open folder, a recent folder, the pane's navigation) rather than following the document. | TestHostHooks.cs |
| `test.remote.connection` | `kind?`, `url`, `user?`, `secret?`, `region?`, `pathStyle?`, `name?` | A saved connection for the RT cases' set-up (what they test is done with the mouse): its id. | TestHostHooks.cs |
| `test.remote.add` | `connection`, `bucket?`, `folder?`, `probe?`, `name?` | A remote folder on a saved connection, the version probe run when asked (RT cases' set-up). | TestHostHooks.cs |
| `test.remote.root` | `windowId`, `path?` | The side bar rooted at a remote path ("" back to the local folder). | TestHostHooks.cs |
| `test.remote.doc` | `windowId` | A window's remote document as it is (RT05+): the file the editor has, the path the side bar and the recent files know it by, the status bar's remote words and state, the active tab's title, tip and mark, its upload's state; and the uploads waiting in the whole app. | TestHostHooks.cs |
| `test.remote.open` | `windowId`, `path` | A remote path opened as the side bar opens one ({windowId, path}): its working copy, downloaded or not. | TestHostHooks.cs |
| `test.remote.showMore` | `windowId`, `folder?` | A remote folder's "Show 1,000 more" acted on ({folder}: its path under the location; "" the root). | TestHostHooks.cs |
| `test.remote.reset` | `connections?` | Every remote folder taken off the list, the servers' back-offs and budgets forgotten (a case's clean-up); {connections: true}: every saved storage connection removed too (a new user's start, RT26). | TestHostHooks.cs |
| `test.remote.tree` | `windowId` | The remote tree as it is (RT cases): every row shown under the root, depth first - its name, app path, kind, whether it is open, a notice (and its icon) or a warning; the location's session: the requests it sent, the problem stopping them, whether its server was unreachable; and the add dialog's last word and folder. | TestHostHooks.cs |
| `test.folder.menu` | `windowId` | The folder pane's root menu (its name's dropdown) as it would open now: each entry's automation id, text and path. | TestHostHooks.cs |
| `test.favorites.state` | `windowId` | The favourites: what favorites.json holds (path, folder) and what the window's folder pane shows in its group (path, whether dimmed as missing; null when the pane is not shown). | TestHostHooks.cs |
| `test.favorites.clear` | - | Every favourite taken out (a case starting from none). | TestHostHooks.cs |
| `test.favorites.add` | `paths?` | Favourites added as they are, without a menu (a case filling the list to its limit): how many were and are. | TestHostHooks.cs |
| `test.home.state` | `windowId` | The window's home page: whether it is asked for and shown (the view model and the page on screen), the active tab's document and whether it is blank, the page's lists (favourites, recent files and folders: path, dimmed, the last change shown) and the ids of an edition's sections shown on it (a collapsed one is not). | TestHostHooks.cs |
| `test.settings.flush` | `windowId` | The settings written to Settings.json now (a case that restarts the host after test.settings.set). | TestHostHooks.cs |
| `test.layout.contentTop` | `windowId` | Where the content starts below the window's top row, in the window's coordinates: the main page's menu bar row's bottom, or the top of the page the frame shows (the settings, under their caption). E2E CM01. | TestHostHooks.cs |
| `test.window.navigationTimes` | `windowId` | The last trip between the main page and the settings, step by step (RootControl.NavigationTimes). E2E ST01. | TestHostHooks.cs |
| `test.editor.opening` | `windowId` | How many times the window said "Opening…" over its editor, and how many long loads it had (JU01: a switch between long documents does not say it). | TestHostHooks.cs |
| `test.folder.open` | `path`, `windowId` | A folder opened as the folder pane's root, as File > Open folder with that folder picked. | TestHostHooks.cs |
<!-- END generated: test-methods -->

屏障的位置（`test.barrier.arm` 的 `point`）：`beforeFlushReply`、`afterEditorMutationBeforeReport`、`beforeSaveCommit`，定义在 `Dev/Typedown.Automation/DocumentEdit.cs`。一个屏障只拦一次；没人放行的屏障 60 秒后自己放行，所以失败的用例不会把测试宿主卡住。

## 保持本文与代码一致

上面的用例表、测试接口表和 CI 检查列表由 `Tools/Docs/testing-index.py` 从代码生成：

```bash
python3 Tools/Docs/testing-index.py           # 文档落后于代码时失败，并给出差异
python3 Tools/Docs/testing-index.py --write   # 更新文档
```

CI 的“Check brand names”一步也运行它。新加用例时，`Case("编号 说明", 方法)` 里的说明就是表里的说明；新加 `test.*` 方法时，紧挨着它上面写一段注释说明用途，没有注释检查会失败。

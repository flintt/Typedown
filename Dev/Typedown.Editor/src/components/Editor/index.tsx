import { setScrollLoadId } from 'services/scrollbar'
import { setFoldDocument } from 'services/blockFold'
import CodeMirror from "components/CodeMirror";
import MuyaEditor from "components/Muya";
import React, { useCallback, useEffect, useRef, useState } from "react";
import { remote } from "services/remote";
import transport from "services/transport";
import './index.scss'
import ExportHtml, { readOnlyPage } from "services/exportHtml";
import { errorText } from "services/errorText";
import { htmlToMarkdown } from "services/importHtml";
import { DEFAULT_TURNDOWN_CONFIG } from "components/Muya/lib/config";
import { noteUserIntent, onUserIntent, resetUserIntent, takeChangeOrigin, takeEditReport } from "services/changeOrigin";
import { InputHold } from "services/inputHold";
import { afterPaint, hideLoadPreview, PREVIEW_FROM_CHARS, ScrollAnchor, showLoadPreview } from "services/loadPreview";
import { sha256Hex } from "services/sha256";
import { visualCaretTop } from "services/caretTop";
import { classifierVersion } from "services/normalization";
import { applyHostBackground } from "services/theme";
import { absoluteImageUrls, svgImagesAsPng } from "services/localPaths";
import { diagramsToPictures } from "services/diagramPicture";
import { markStartup, sendStartupMarks } from "services/startupMarks";
import { markedForExport, markRendered } from "services/reviewExport";
import { connectMarksHost, loadMarks, marksCommand, StoredMark, syncMarks } from "services/marks";
import { installDragWatch } from "services/dragWatch";
import { installSelectionPress } from "services/selectionPress";
import { command as reviewCommand, revisionsForExport, connectReviewHost, installReviewActions, noteChangeMoved, noteChangeSource, presentNow as presentReviewOriginal, refresh as refreshReview, registerOriginalPresenter, reportNow as reportReview, ReviewPayload, reviewLabels, setReview } from "services/reviewSession";
import { showOriginal } from "services/reviewOriginal";

/** The style element with this id, appended to the head on first use. */
const styleElement = (id: string) => {
    let style = document.getElementById(id) as HTMLStyleElement | null
    if (!style) {
        style = document.createElement('style')
        style.id = id
        // A custom theme's colours are the screen's: printed, the light theme's (services/theme.ts).
        if (id === 'typedown-theme-css') style.media = 'screen'
        document.head.appendChild(style)
    }
    return style
}

/**
 * A custom theme's CSS as it goes on the page: its text colour first. The themes set --editorColor and no colour of
 * their own, and the text took the base sheet's (white on the dark base, black on the light) - Indigo's text white in
 * the app and its own #dde3ef in the theme designer. First, so the theme's own rules and the user's CSS still win.
 */
const themeSheet = (css: string) => css ? `body { color: var(--editorColor); }\n${css}` : ''

// The static first screen (services/loadPreview) only where the editor draws a document all at once: drawn a part at a
// time (Muya's progressive drawing, on unless a test turns it off), the editor's own first screen comes nearly as soon,
// and a preview of a different make in front of it moved as the editor took over.
const previewWhileBuilding = () => !!(window as any).__typedownProgressiveOff

/** The caret's height in the window in the editor shown (source mode's or the visual one); null with no caret in it. */
const caretWindowTop = (source: boolean): number | null => {
    if (source) {
        const cm = (document.querySelector('.CodeMirror') as any)?.CodeMirror
        return cm ? cm.cursorCoords(null, 'window').top : null
    }
    return visualCaretTop()
}

/** Scrolls the editor shown so that its caret is at that height in the window (as far as the document lets it). */
const scrollCaretTo = (source: boolean, top: number) => {
    const now = caretWindowTop(source)
    if (now === null || Math.abs(now - top) < 1) return
    if (source) {
        const cm = (document.querySelector('.CodeMirror') as any)?.CodeMirror
        cm?.scrollTo(null, cm.getScrollInfo().top + now - top)
    } else {
        window.scrollBy(0, now - top)
    }
}

const Editor: React.FC = () => {
    // The document text and cursor live in refs, not React state: a state update per keystroke would commit
    // a React render while the contenteditable has focus, and React then walks the whole editor DOM to
    // snapshot/restore the selection (O(document size) on every key press). Only host-driven content
    // replacements (LoadFile/SetMarkdown/ImportFile) bump `contentVersion` to push new text into the editor.
    const markdownRef = useRef<string>();
    // Reporting the text is throttled while typing; this runs it now (see Muya's flushContentChange).
    const flushRef = useRef<((opts?: { ifPending?: boolean, keepSource?: boolean, modeSwitch?: boolean, whole?: boolean }) => void) | null>(null);
    // A report of the editor's text was dropped (a load or text from the host's history on its way, see
    // onMarkdownChange) with a text the host does not hold: the host may lack what is on screen, and the editor has no
    // report still due for it - a flush that runs only a report due (ifPending) sent nothing, the reply carried the text
    // the page last recorded, and a save wrote the text before (the review of 2026-12-24). Until a report has gone
    // through, a flush reports the whole text (whole).
    const unreportedRef = useRef(false);
    // Finishes a load whose caret is placed in the next frame (Muya, finishLoadNow) at once.
    const finishLoadRef = useRef<(() => void) | null>(null);
    const cursorRef = useRef<any>();
    const [contentVersion, setContentVersion] = useState(0);
    // The mode the editor shown was made for, and the content version it came with: a switch between a plain text file
    // and a Markdown one waits for the new file's text (see below the listeners).
    const shownModeRef = useRef<{ plainTextShown?: boolean, sourceCode?: boolean, plainTextProse?: boolean, version: number } | null>(null)
    const modeHeldOverRef = useRef(false)
    const [options, setOptions] = useState<any>();
    const optionsRef = useRef<any>();
    const [searchOpen, setSearchOpen] = useState(0);
    const [searchArg, setSearchArg] = useState<{ value: string, opt: any }>();
    const muyaScrollTopRef = useRef(0);
    // A switch between the visual editor and source mode: where the caret was in the window, to be put at the same
    // height in the editor coming (each put back its own last scroll position, and the caret went out of sight - a
    // reader, 2026-11-05).
    // Only within one document (its loadId): a tab switch between a .md and a .txt in the visual editor changes source mode
    // too, and the .md coming back was scrolled to the .txt's caret height, its text jumping (the user, 2026-11-05).
    const caretTopRef = useRef<{ top: number, source: boolean, loadId?: number } | null>(null);
    // The block that was at the top of the window when the document was left (services/loadPreview): the editor puts it
    // back there, where the preview showed it.
    const scrollAnchorRef = useRef<ScrollAnchor | null>(null);
    const codeMirrorScrollRef = useRef(0);

    // Every host-driven load carries a `loadId`; it is echoed on everything the editor reports so the host can drop
    // messages that still belong to the previous document (a tab switch races with in-flight change events).
    const loadIdRef = useRef<number>()

    // The FileLoaded handshake reports the loaded source, preserving its spelling even though Muya normalizes
    // its internal model. The host's "saved" hash must come from the first change report *after* the editor
    // applied the new text — not from a fixed delay, which a large document or a slow first render overruns and
    // then leaves the file looking modified without an edit. The timers are only fallbacks.
    const fileLoadPending = useRef<{ armed: boolean, timer?: number }>()
    // The text the host last put in the editor (a load, or text from its history) - what FileLoaded compares with.
    const givenTextRef = useRef<string>()
    // The text the page held when the host last put one in: a report of it during the load is the editor going (see
    // onMarkdownChange).
    const leftTextRef = useRef<string>()

    // What is typed while a tab's document is on its way (services/inputHold.ts), and the hold the document shown was for.
    const holdRef = useRef<InputHold>()
    const appliedHoldRef = useRef<number>()

    const flushFileLoaded = useCallback(() => {
        const pending = fileLoadPending.current
        if (!pending) return
        clearTimeout(pending.timer)
        fileLoadPending.current = undefined
        // The host only needs the text back when the editor changed it. Comparing here costs about nothing; sending a
        // long document back (its JSON, and the host parsing and comparing it) cost 20-40 ms on a 300 KB text. `same`
        // says the page holds exactly the text that came with this load id, which the host still has.
        const text = markdownRef.current
        const given = givenTextRef.current
        // The editor shows the document now: its preview (services/loadPreview) goes.
        hideLoadPreview()
        markStartup('document drawn')
        transport.postMessage('FileLoaded', typeof given === 'string' && text === given
            ? { same: true, loadId: loadIdRef.current }
            : { text, loadId: loadIdRef.current })
        sendStartupMarks()
        // The host has the document as loaded; what was typed for it goes in now, as the reader's edit.
        holdRef.current?.loaded(appliedHoldRef.current)
    }, [])

    // The reader about to edit while a load is still being reported (its caret placed in the next frame, its first
    // report not in yet): the load is finished and reported first, with the text as loaded. Otherwise the edit was the
    // first report after the load, taken for the load's own text: the host saw the editor "rewrite" the document and
    // loaded it again over what was just pasted or typed (E2E WP01, FO01 in a full run).
    useEffect(() => onUserIntent(() => {
        if (!fileLoadPending.current) return
        finishLoadRef.current?.()
        if (fileLoadPending.current?.armed) flushRef.current?.()
    }), []);

    const OnFileLoaded = useCallback(() => {
        // Another document: what was not reported of the one before cannot be now (the host flushes before a switch).
        unreportedRef.current = false
        clearTimeout(fileLoadPending.current?.timer)
        fileLoadPending.current = { armed: false, timer: window.setTimeout(flushFileLoaded, 3000) }
    }, [flushFileLoaded])

    // Set when the next content from the host is an automation edit of the text shown: the editor then applies only
    // the changed part and keeps the reader's cursor and scroll position. Loads replace the whole text.
    const localChangeRef = useRef(false)
    // The automation edit being applied asked to be scrolled into view (reveal: "change"); read once by the editor.
    const scrollToChangeRef = useRef(false)

    // An automation edit the page has been asked to apply (ApplyDocumentEdit), until it has replied.
    const pendingEditRef = useRef<{ operationId: string } | null>(null)

    // Reports what the page now holds for the edit in flight: the exact source and what the first visual edit would
    // do to it (services/normalization). Without Muya (source mode) nothing is known about the latter.
    const describeNormalization = useCallback(() => {
        const source = markdownRef.current ?? ''
        const sourceHash = sha256Hex(source)
        const pending = (window as any).__typedownPendingNormalization?.()
        // Source mode writes the text as it is: nothing to rewrite (a visual edit later keeps the blocks it does not
        // touch as written, keptSource).
        const sourceShown = !pending && (optionsRef.current?.sourceCode || optionsRef.current?.plainTextShown)
        const normalization = pending
            ? { pendingNormalization: pending.pendingNormalization, sourceHash, normalizedHash: sha256Hex(pending.normalized), reasons: pending.reasons, classifierVersion: pending.classifierVersion, ...(pending.changes?.length ? { changes: pending.changes } : {}) }
            : sourceShown
                ? { pendingNormalization: 'none', sourceHash, normalizedHash: sourceHash, reasons: [], classifierVersion }
                : { pendingNormalization: 'unknown', sourceHash, normalizedHash: null, reasons: ['notEvaluated'], classifierVersion }
        return { sourceHash, normalization }
    }, [])

    const replyEditApplied = useCallback(() => {
        const edit = pendingEditRef.current
        if (!edit) return false
        pendingEditRef.current = null
        // Review mode: the text the edit put in is the program's revision (the source came with the edit).
        refreshReview()
        noteChangeSource(null)
        transport.postMessage('DocumentEditApplied', { operationId: edit.operationId, loadId: loadIdRef.current, outcome: 'applied', ...describeNormalization() })
        return true
    }, [describeNormalization])

    // Host -> editor: the document rendered as the exports render it (diagrams drawn, math typeset), serialized as XHTML
    // so that it parses as XML, for a host turning it into another format. With diagramsAsPictures each diagram is a
    // PNG on white (the export's light theme), for a format that cannot show SVG. A [TOC] line is an empty
    // div.table-of-contents, for the host to fill with that format's own table of contents (it was left out). With
    // mathAsTex each formula is its TeX (span.math-tex, span.math-tex-display) rather than KaTeX's drawing.
    // With a source: that text is rendered instead - a document that is not the one shown (several sent to the phone,
    // when the page kept off screen for it cannot do it) - and the one shown is not touched: nothing flushed, no revisions.
    useEffect(() => transport.addListener<{ token: number, diagramsAsPictures?: boolean, mathAsTex?: boolean, revisions?: boolean, source?: string }>('RenderXhtml', async ({ token, diagramsAsPictures, mathAsTex, revisions, source: given }) => {
        const other = typeof given === 'string'
        if (!other) flushRef.current?.()
        try {
            // Review mode's revisions, when the host keeps them (Word): marked in the text, turned into <ins> and <del>.
            const marked = revisions && !other ? revisionsForExport() : null
            const source = other ? given! : (markdownRef.current ?? '')
            // The text with the revisions marked in it, checked to read as the document does (markedForExport): a
            // revision whose marks would undo a table or a block is left out, the text there as it is now.
            const checked = marked ? markedForExport(source, marked, markdown => readOnlyPage(markdown, optionsRef.current)) : null
            if (checked?.left) console.log(`word export: ${checked.left} of ${marked!.length} revisions left out - with their marks the page did not read as the document`)
            const withMarks = checked?.text
            const html = await new ExportHtml(withMarks ?? source, { ...optionsRef.current, diagramsAsPictures, mathAsTex }).renderHtml('<div class="table-of-contents"></div>')
            const body = new DOMParser().parseFromString(`<!DOCTYPE html><html><body>${html}</body></html>`, 'text/html').body
            if (diagramsAsPictures) {
                // Local SVGs already visible in the editor are drawn into PNGs for a format that takes no SVG,
                // as they are when copied to the clipboard. Resolve relative paths first.
                body.innerHTML = svgImagesAsPng(absoluteImageUrls(body.innerHTML))
                await diagramsToPictures(body)
            }
            if (marked) markRendered(body, marked)
            transport.postMessage('RenderedXhtml', { token, xhtml: new XMLSerializer().serializeToString(body) })
        } catch (e) {
            transport.postMessage('RenderedXhtml', { token, error: errorText(e) })
        }
    }), []);

    // Host -> editor: a picture of a kind the host's format does not take (WebP, AVIF for Word) drawn as a PNG of its
    // own size, its first frame. Its bytes come as a data: address, not its own: a picture from another site would
    // taint the canvas. Both kinds were left out of every Word document (the audit of 2026-11-24, F1).
    useEffect(() => transport.addListener<{ token: number, data: string }>('ConvertPicture', async ({ token, data }) => {
        try {
            const picture = new Image()
            picture.src = data
            await picture.decode()
            const canvas = document.createElement('canvas')
            canvas.width = picture.naturalWidth
            canvas.height = picture.naturalHeight
            canvas.getContext('2d')!.drawImage(picture, 0, 0)
            const png = canvas.toDataURL('image/png')
            transport.postMessage('PictureConverted', { token, png: png.slice(png.indexOf(',') + 1) })
        } catch (e) {
            transport.postMessage('PictureConverted', { token, error: errorText(e) })
        }
    }), []);

    // Host -> editor: how the editor is drawn right now (the settings it applied), for checking that a setting reached
    // the page and not only the host.
    // The document has one history, the host's. An undo or redo the browser would make itself (a Ctrl+Z the host's
    // shortcut did not take, Ctrl+Shift+Z) is not made: the host is asked for its own instead. The browser's undo put
    // the text back apart from the host's history, which a redo then brought back again.
    useEffect(() => {
        const onBeforeInput = (e: InputEvent) => {
            // In the document only: a box of the page's own (a link's address, a picture's title) keeps its undo.
            const inDocument = (e.target as Element | null)?.closest?.('#ag-editor-id')
            if (inDocument && (e.inputType === 'historyUndo' || e.inputType === 'historyRedo')) {
                e.preventDefault()
                transport.postMessage('HistoryRequested', { redo: e.inputType === 'historyRedo' })
            }
        }
        document.addEventListener('beforeinput', onBeforeInput, true)
        return () => document.removeEventListener('beforeinput', onBeforeInput, true)
    }, [])

    useEffect(() => transport.addListener<{ token: number }>('QueryEditorStyle', ({ token }) => {
        const element = document.querySelector('#ag-editor-id') || document.querySelector('.CodeMirror')
        const style = element ? getComputedStyle(element) : null
        // Muya sets the text direction on each block (a dir attribute), not on the editor: read the first block's.
        const block = document.querySelector('#ag-editor-id > *') || element
        const direction = block ? getComputedStyle(block).direction : null
        // The first paragraph's own layout (indent, alignment, spacing): what styles for paragraphs do.
        const paragraph = document.querySelector('#ag-editor-id > p .ag-paragraph-content') as HTMLElement | null
        const p = paragraph ? getComputedStyle(paragraph) : null
        const pBlock = paragraph?.parentElement ? getComputedStyle(paragraph.parentElement) : null
        transport.postMessage('EditorStyle', {
            token, fontSize: style?.fontSize ?? null, lineHeight: style?.lineHeight ?? null, direction,
            fontFamily: style?.fontFamily ?? null,
            paragraph: p ? { textIndent: p.textIndent, textAlign: p.textAlign, marginTop: pBlock?.marginTop ?? null } : null,
        })
    }), []);

    // Host -> editor: answer once the page has drawn twice more (automation awaitPresentation). Two frames, because
    // the first callback runs before the frame that shows the latest change is painted.
    useEffect(() => transport.addListener<{ token: number }>('AwaitPresentation', ({ token }) => {
        // The viewport comes along: a host whose web view is a separate native window (Uno on X11) compares it with
        // the size it laid the view out at, to know the page has caught up with a resize.
        requestAnimationFrame(() => requestAnimationFrame(() => transport.postMessage('PresentationFrames', { token, width: window.innerWidth, height: window.innerHeight })))
    }), []);

    // Host -> editor: what the first visual edit would do to the text shown now (document.get's normalization).
    useEffect(() => transport.addListener<{ token: number }>('QueryNormalization', ({ token }) => {
        flushRef.current?.()
        transport.postMessage('NormalizationReport', { token, loadId: loadIdRef.current, ...describeNormalization() })
    }), [describeNormalization]);

    // Called by the child editor right after it applied host content; the next change report completes the handshake.
    // Text from the host's history (SetMarkdown) until the editor holds it: its load id takes effect then.
    const pendingSetRef = useRef<{ loadId?: number } | null>(null)

    const onContentApplied = useCallback(() => {
        // The editor a mode switch brought has its text and caret: the caret to where it was in the window, once that
        // editor's own scroll has been put back (two frames), and again a moment on - source mode measures the lines it
        // draws only once they are scrolled to.
        const align = caretTopRef.current
        if (align && align.loadId !== loadIdRef.current) caretTopRef.current = null
        else if (align && !!optionsRef.current?.sourceCode === align.source) {
            caretTopRef.current = null
            const run = () => { if (!!optionsRef.current?.sourceCode === align.source) scrollCaretTo(align.source, align.top) }
            requestAnimationFrame(() => requestAnimationFrame(run))
            setTimeout(run, 150)
        }
        // Review mode: the text the host put in (a load, an undo, an edit) against the baseline.
        refreshReview()
        // The marks follow an undo or an automation edit (a load brought its own, loadMarks).
        syncMarks(markdownRef.current)
        const set = pendingSetRef.current
        if (set) {
            pendingSetRef.current = null
            if (typeof set.loadId === 'number') {
                loadIdRef.current = set.loadId
                setScrollLoadId(set.loadId)
            }
            // A report dropped while it came in (typed meanwhile): what the editor holds now goes to the host once this
            // task is done, compared with the text given - nothing is sent when it is that text.
            if (unreportedRef.current) setTimeout(() => {
                if (unreportedRef.current && !pendingSetRef.current && !fileLoadPending.current && !pendingEditRef.current) flushRef.current?.({ whole: true })
            }, 0)
        }
        if (replyEditApplied()) return
        const pending = fileLoadPending.current
        if (!pending || pending.armed) return
        clearTimeout(pending.timer)
        pending.armed = true
        pending.timer = window.setTimeout(flushFileLoaded, 500)
    }, [flushFileLoaded, replyEditApplied])

    // Editor -> host: called by the child editor on every change; no React re-render involved.
    const onMarkdownChange = useCallback((markdown: string) => {
        if (markdown == undefined) return
        const pending = fileLoadPending.current
        if (pending) {
            // Before the new text is applied any report still describes the previous document: drop it.
            // Each drop with a text the host does not hold is remembered (unreportedRef): the next flush reports whole.
            if (!pending.armed) {
                if (markdown !== markdownRef.current) unreportedRef.current = true
                return
            }
            // So does one after it, with the very text the page held before the load (and not the text given): the
            // editor going reporting late. It went to the host as the new load's text - a long plain text's whole
            // 488,879 characters under the Markdown file's load number (the audit's E08; the host's retry put it right).
            if (markdown !== givenTextRef.current && markdown === leftTextRef.current) {
                unreportedRef.current = true
                return
            }
            unreportedRef.current = false
            markdownRef.current = markdown
            resetUserIntent()
            flushFileLoaded()
            refreshReview()
            syncMarks(markdown)
            return
        }
        // Host history text on its way into the editor: until it is there, a report (a late one about the text
        // the editor held before) describes content the host has already replaced. Drop it, as for a load.
        // Not the page's record of the text either (the text given, which the editor is about to hold). One that is not
        // the text given is remembered: typed meanwhile, it goes once the text is in (onContentApplied) or at the next
        // flush.
        if (pendingSetRef.current) {
            if (markdown !== markdownRef.current) unreportedRef.current = true
            return
        }
        // While an automation edit is being applied the host holds the text it sent; the editor's reports of
        // applying it are not edits and must not advance the host's history or revision.
        if (pendingEditRef.current) {
            markdownRef.current = markdown
            refreshReview()
            syncMarks(markdown)
            return
        }
        // The editor's text, as the host has it or sent below: nothing left unreported.
        unreportedRef.current = false
        if (markdownRef.current != markdown) {
            markdownRef.current = markdown
            // The kind of edit for the host's undo steps, taken before the origin (it reads the same armed action).
            const edit = takeEditReport();
            transport.postMessage('MarkdownChange', { text: markdown, loadId: loadIdRef.current, origin: takeChangeOrigin(), edit });
            noteChangeMoved(edit.moved)
            refreshReview()
            syncMarks(markdown)
        }
    }, [flushFileLoaded])

    // The outline, the word count and the caret line, tagged with the load they describe. Without the tag
    // the host cannot tell a report about the document just left from one about the document now shown, and
    // a quick switch left it holding the previous document's outline — headings that are not in the
    // document on screen, which it then tried to scroll to.
    // The outline goes only when it is not the one this load last sent: a document with three thousand headings
    // made every report (a keystroke, a caret move) some 176 KB, which the host read in full and turned into its
    // outline again each time, a few tens of milliseconds a report, for an outline nobody had changed. A report
    // without it says `tocUnchanged`, and the host keeps the outline it holds. The first report of each load always
    // carries it - the host keeps one outline per load and drops reports of any other load - and an outline counts
    // as sent only once it has been.
    const sentTocRef = useRef<{ loadId?: number, toc: string } | null>(null)
    // `forLoad`: the load the count is of, when the editor says (source and plain text mode): a report of another load
    // than the one shown now is dropped, not sent under this one's id - the host took the jump for writing.
    const onStateChange = useCallback((state: any, forLoad?: number) => {
        if (fileLoadPending.current && !fileLoadPending.current.armed) return
        if (typeof forLoad === 'number' && typeof loadIdRef.current === 'number' && forLoad !== loadIdRef.current) return
        const loadId = loadIdRef.current
        const toc = JSON.stringify(state?.toc ?? null)
        const sent = sentTocRef.current
        if (sent && sent.loadId === loadId && sent.toc === toc) {
            const rest = { ...state }
            delete rest.toc
            transport.postMessage('StateChange', { state: rest, tocUnchanged: true, loadId, muya: true })
            return
        }
        transport.postMessage('StateChange', { state, loadId, muya: true })
        sentTocRef.current = { loadId, toc }
    }, [])

    // Which heading the reader has scrolled to, in reading mode. Deliberately not part of the state report:
    // the host decides where to scroll from `cur` in that report, so a heading sent that way comes back as a
    // scroll, which moves the page, which reports another heading.
    const onOutlineCurrent = useCallback((slug: string, where?: unknown) => {
        transport.postMessage('OutlineCurrent', { slug, where, loadId: loadIdRef.current })
    }, [])

    const onCursorChange = useCallback((cursor: any) => {
        if (fileLoadPending.current && !fileLoadPending.current.armed) return
        cursorRef.current = cursor
        transport.postMessage('CursorChange', { cursor, loadId: loadIdRef.current })
    }, [])

    // Host -> editor: replace the content without echoing it back as a MarkdownChange.
    // A remembered scroll offset (reading mode has no caret to remember) takes precedence over scrolling to the caret.
    const scrollFromHostRef = useRef(false)
    // The text an undo or a redo put back: its caret brought into view by the least scroll, if it is out of view (SetMarkdown).
    const revealCaretRef = useRef(false)
    // Where in the window the caret was when an undo or a redo came, with it in view (the visual editor): its line is put
    // back at that height, not at the old scroll offset - a long document is drawn anew a part at a time, the part above
    // the caret only guessed at first, and the offset put the caret's line elsewhere until the rest came (SetMarkdown).
    const undoCaretTopRef = useRef<number | null>(null)
    // The text came from the host's history (SetMarkdown): the visual editor puts it into the document shown as an edit,
    // not as a new document drawn anew.
    const fromHistoryRef = useRef(false)

    const setContentFromHost = useCallback((markdown: string, cursor?: any, scrollTop?: number | null, local = false, scrollAnchor: ScrollAnchor | null = null) => {
        localChangeRef.current = local
        fromHistoryRef.current = false
        scrollAnchorRef.current = scrollAnchor
        if (!local) leftTextRef.current = markdownRef.current
        markdownRef.current = markdown
        // An automation edit is not a load: it has no FileLoaded, and a load is refused while one is applied.
        if (!local) givenTextRef.current = markdown
        cursorRef.current = cursor
        scrollFromHostRef.current = typeof scrollTop === 'number'
        muyaScrollTopRef.current = typeof scrollTop === 'number' ? scrollTop : 0
        codeMirrorScrollRef.current = typeof scrollTop === 'number' ? scrollTop : 0
        setContentVersion(v => v + 1)
    }, [])

    useEffect(() => {
        markStartup('settings asked')
        remote.getSettings().then(({ markdown, basePath, cursor, scrollTop, scrollAnchor, loadId, review, marks, documentPath, ...opt }: any) => {
            markStartup('settings received')
            const apply = () => {
                setReview(review, true)
                window.basePath = basePath
                loadIdRef.current = loadId
                setScrollLoadId(loadId)
                setOptions(opt)
                OnFileLoaded();
                loadMarks(marks, markdown ?? '', documentPath, loadId)
                setContentFromHost(markdown, cursor ?? undefined, scrollTop, false, scrollAnchor ?? null)
            }
            // A long document (the start-up restoring a tab) is shown first as its first screen, in the theme's colours
            // and the editor's measures - set here, as the effects below set them only once the options are in - and
            // built once that has been painted (services/loadPreview).
            if (previewWhileBuilding() && !opt.sourceCode && typeof markdown === 'string' && markdown.length >= PREVIEW_FROM_CHARS) {
                styleElement('typedown-theme-css').textContent = themeSheet(opt.themeCss || '')
                if (opt.themeCss) document.body.style.backgroundColor = 'var(--editorBgColor)'
                if (opt.editorAreaWidth) document.body.style.setProperty('--editorAreaWidth', opt.editorAreaWidth)
                if (opt.fontFamily) document.body.style.setProperty('--editorFontFamily', opt.fontFamily)
                if (showLoadPreview(markdown, cursor, opt, scrollAnchor)) {
                    // Once painted, before the build (queued first): two frames on would be after the build.
                    afterPaint(() => transport.postMessage('LoadPreviewShown', { loadId }))
                    afterPaint(apply)
                    return
                }
            }
            apply()
        })
    }, [OnFileLoaded, setContentFromHost]);

    useEffect(() => {
        optionsRef.current = options
    }, [options])

    // The body text's font, here as well as in the visual editor (which sets it too, in its own order of effects): a plain
    // text file laid out as prose reads it, and the visual editor, kept while one is shown, is given no options then - a
    // preset chosen on a plain text tab kept the old font until a Markdown tab was shown (the user, 2026-11-12, 20).
    useEffect(() => {
        if (!options) return
        if (options.fontFamily) document.body.style.setProperty('--editorFontFamily', options.fontFamily)
        else document.body.style.removeProperty('--editorFontFamily')
    }, [options, options?.fontFamily])

    // The host asks for this before it saves: whatever it holds must be what is on screen.
    // A custom theme, an edition's own styles and the user's own CSS are three style elements, in that order: a theme
    // sets the palette, and whatever the user writes in the settings still has the last word. Here, not in one editor, so they follow
    // a change in every mode (source mode kept the old theme until the mode was switched).
    useEffect(() => {
        const css = options?.themeCss || ''
        styleElement('typedown-theme-css').textContent = themeSheet(css)
        // The host paints the body to match the window chrome; a theme that sets its own page colour should win.
        // Clearing it lets the next ThemeChanged from the host paint it again when the theme is switched off.
        if (css) document.body.style.backgroundColor = 'var(--editorBgColor)'
        else applyHostBackground()
    }, [options?.themeCss])

    useEffect(() => {
        styleElement('typedown-edition-css').textContent = options?.editionCss || ''
    }, [options?.editionCss])

    useEffect(() => {
        styleElement('typedown-custom-css').textContent = options?.customCss || ''
    }, [options?.customCss])

    // Before a tab change the host flushes; text typed for the document shown a moment ago goes in first, so the tab
    // being left keeps it.
    useEffect(() => transport.addListener<{ token?: number, keepSource?: boolean }>('FlushContent', async ({ token, keepSource }) => {
        await holdRef.current?.settled()
        // Once the load is reported, only a report still due: the last one is the text on screen otherwise, and a long
        // document is not written out again (closing its tab waited seconds for it). Before that, the full report.
        // keepSource (a save the reader asked for, a close): a long document edited is reported once more with their
        // own text kept where they did not edit (Muya's keptSource does that while typing only up to 150,000 chars).
        // A report dropped since the last one went through (unreportedRef): the whole text, the editor's own, reported
        // first, and that is the text in the reply - with nothing due, the reply was the text the page last recorded.
        flushRef.current?.(fileLoadPending.current ? undefined : { ifPending: true, keepSource: !!keepSource, whole: unreportedRef.current })
        // The revisions first (a save, a switch away): the host keeps them with the text it is given now.
        reportReview()
        // With the load the text belongs to: a reply about a document no longer shown is told apart (R03).
        transport.postMessage('ContentFlushed', { token: token ?? 0, text: markdownRef.current, loadId: loadIdRef.current })
    }), []);

    useEffect(() => transport.addListener<IExportArgs & { openDetails?: boolean }>('Export', async ({ type, context, basePath, title, options, openDetails }) => {
        flushRef.current?.()
        // The theme and the user's own CSS style the editor, so the exported file should carry them too —
        // otherwise a document looks different the moment it leaves the app.
        const styling = [optionsRef.current?.themeCss, optionsRef.current?.editionCss, optionsRef.current?.customCss].filter(Boolean).join('\n')
        // Build the export TOC from the headings the Markdown parser actually rendered. Scanning source
        // lines mistakes code fences for headings and gives different IDs to formatted headings.
        const generateOption: any = { printOptimization: false, title, toc: '<div class="export-toc-placeholder"></div>', ...options }
        if (styling) generateOption.extraCss = [generateOption.extraCss, styling].filter(Boolean).join('\n')
        const baseUrl = basePath ? `file:///${basePath.replaceAll('\\', '/')}/` : undefined
        if (type == 'print') {
            // Print this page — the document as the reader sees it, in the editor's theme — rather than an
            // export rendered with another stylesheet. The print rules in index.css take the editing chrome
            // out and lay every block out; the editor loses focus first so no block is the active one.
            try {
                (document.activeElement as HTMLElement | null)?.blur?.()
                // The margins around the printed page white (the host's web view colour, the theme's otherwise), and
                // the theme's again once the print preview is closed.
                await remote.printing({ printing: true }).catch(() => false)
                window.addEventListener('afterprint', () => { remote.printing({ printing: false }).catch(() => false) }, { once: true })
                await new Promise(r => requestAnimationFrame(() => r(null)))
                window.print()
                return
            } catch (e) {
                console.log('window.print failed, printing the export instead', e)
            }
        }
        // A failure is told to the host, which says it: the reader had picked a file and nothing came.
        let html: string
        try {
            html = await new ExportHtml(markdownRef.current, { ...optionsRef.current, baseUrl }).generate(generateOption)
        } catch (e) {
            console.log('export failed', e)
            const error = errorText(e)
            if (type == 'print') remote.printHTML({ error, context })
            else remote.exportCallback({ error, context })
            return
        }
        // A PDF or a picture (openDetails, from the host): every <details> block open - a page folds nothing.
        if (openDetails) html = html.replace(/<details(?![^>]*\sopen\b)(?=[\s>])/g, '<details open')
        if (type == 'print') {
            remote.printHTML({ html, context })
        } else {
            remote.exportCallback({ html, context })
        }
    }), []);

    useEffect(() => transport.addListener<{ type: string, text: string }>('ImportFile', ({ text }) => {
        // Imported content is a genuine edit: show it and report it to the host. (A conversion that throws reaches the
        // host's log as a page error.)
        const markdown = htmlToMarkdown(text, [], DEFAULT_TURNDOWN_CONFIG)
        onMarkdownChange(markdown)
        setContentVersion(v => v + 1)
    }), [options, onMarkdownChange]);

    // Loads arrive one message each and are applied one per frame, the newest only. A key held down on
    // the tab shortcut sent five hundred of them in a few seconds; every one was rendered in turn, the host
    // dropped their reports as stale, and the reader waited a minute for the last to come round. Only the
    // load the host still wants can matter, and the host's stale-report rule already says which that is.
    // Review mode's state the host sent for a load not in yet (ReviewSet).
    const deferredReviewRef = useRef<{ loadId: number, review: ReviewPayload | null } | null>(null)
    const pendingLoadRef = useRef<{ text: string, basePath: string, path?: string | null, cursor?: any, scrollTop?: number | null, scrollAnchor?: ScrollAnchor | null, loadId?: number, hold?: number, review?: ReviewPayload | null, marks?: StoredMark[] | null } | null>(null)

    if (!holdRef.current) holdRef.current = new InputHold({
        // Keys that are not text are not kept: reading mode, and Vim's commands in source mode.
        canHold: () => { const o = optionsRef.current; return !!o && !o.readOnly && !(o.sourceCode && o.vimMode) },
        insert: text => new Promise<void>(done => { noteUserIntent(); transport.emitLocal('InsertTyped', { text, done }) }),
        focusEditor: () => transport.emitLocal('TakeKeyboard', {}),
        idle: () => pendingLoadRef.current == null && !fileLoadPending.current,
    })
    useEffect(() => transport.addListener<{ hold: number }>('HoldInput', ({ hold }) => holdRef.current?.hold(hold)), []);
    useEffect(() => transport.addListener<{ text: string }>('TypedElsewhere', ({ text }) => holdRef.current?.typedElsewhere(text)), []);
    useEffect(() => transport.addListener<{ hold: number }>('ReleaseInput', ({ hold }) =>
        holdRef.current?.release(hold, pendingLoadRef.current != null || !!fileLoadPending.current)), []);
    // A load older than the one the page holds is stale: the page asked for its document (getSettings) while the
    // host was posting one - a window recovering untitled backups at startup did both within a millisecond - and
    // the host's answer, the newer load, came first. Taking the older one after it left the page reporting a load
    // the host had dropped, and nothing the page said was heard again (R04).
    const isStaleLoad = (loadId?: number) => typeof loadId === 'number' && typeof loadIdRef.current === 'number' && loadId < loadIdRef.current
    useEffect(() => transport.addListener<{ text: string, basePath: string, path?: string | null, cursor?: any, scrollTop?: number | null, scrollAnchor?: ScrollAnchor | null, loadId?: number, hold?: number, review?: ReviewPayload | null, marks?: StoredMark[] | null }>('LoadFile', (load) => {
        if (isStaleLoad(load.loadId)) return
        // The blocks folded in this document (services/blockFold), before it is drawn.
        setFoldDocument(load.path)
        // A load replaces whatever an automation edit was applying (the host restoring it, or a tab switch): that
        // edit's outcome is unknown to the host, which then restores from its own copy.
        const edit = pendingEditRef.current
        if (edit) {
            pendingEditRef.current = null
            transport.postMessage('DocumentEditApplied', { operationId: edit.operationId, loadId: loadIdRef.current, outcome: 'failed', reason: 'superseded' })
        }
        const scheduled = pendingLoadRef.current != null
        pendingLoadRef.current = load
        // A long document is shown first as its first screen, and built once that has been painted (services/
        // loadPreview); one kept from before (Muya's keptDocuments) comes back at once and needs none. The newest load
        // is the one previewed.
        const previewed = previewWhileBuilding() && !optionsRef.current?.sourceCode && typeof load.text === 'string' && load.text.length >= PREVIEW_FROM_CHARS
            && !(window as any).__typedownKeptDocuments?.has?.(load.text) && showLoadPreview(load.text, load.cursor, undefined, load.scrollAnchor)
        if (previewed) afterPaint(() => transport.postMessage('LoadPreviewShown', { loadId: load.loadId }))
        else hideLoadPreview()
        if (scheduled) return
        const run = (go: () => void) => previewed ? afterPaint(go) : requestAnimationFrame(go)
        run(() => {
            const pending = pendingLoadRef.current
            pendingLoadRef.current = null
            if (!pending || isStaleLoad(pending.loadId)) return
            const { text, basePath, path, cursor, scrollTop, scrollAnchor, loadId, hold, review, marks } = pending
            // Review mode's state for the document coming (none: not in review), before its text is in; the host's newer
            // word for this load, if it came first (ReviewSet below).
            reportReview()
            const deferred = deferredReviewRef.current
            deferredReviewRef.current = null
            setReview(deferred && deferred.loadId === loadId ? { ...(review ?? {}), ...deferred.review } as ReviewPayload : review, true)
            window.basePath = basePath
            loadIdRef.current = loadId
            appliedHoldRef.current = hold
            setScrollLoadId(loadId)
            OnFileLoaded();
            loadMarks(marks, text ?? '', path, loadId)
            setContentFromHost(text, cursor ?? undefined, scrollTop, false, scrollAnchor ?? null)
        })
    }), [OnFileLoaded, setContentFromHost]);

    // Host -> editor: an automation edit (docs/automation-api-spec.md, section 2.2, steps 6-7). In this one event the
    // page takes in its own throttled typing, compares the live text with the base the host checked, and either
    // refuses (the reader typed meanwhile) or starts applying; the reply follows once the editor holds the text.
    useEffect(() => transport.addListener<{ operationId: string, baseContentHash: string, text: string, scrollToChange?: boolean, source?: { name?: string, session?: string } | null }>('ApplyDocumentEdit', ({ operationId, baseContentHash, text, scrollToChange, source }) => {
        const refuse = (outcome: string, reason: string) => transport.postMessage('DocumentEditApplied', { operationId, loadId: loadIdRef.current, outcome, reason })
        if (fileLoadPending.current || pendingEditRef.current) return refuse('failed', 'busy')
        flushRef.current?.()
        if (sha256Hex(markdownRef.current ?? '') !== baseContentHash) return refuse('conflict', 'baseContentHashMismatch')
        pendingEditRef.current = { operationId }
        // Who wrote it, for review mode: the automation client's program and session ('' would be the reader), and the
        // edit itself, which the client asks about (document.reviewStatus).
        noteChangeSource(source?.name ? { name: source.name, session: source.session, op: operationId } : null)
        resetUserIntent()
        const y = optionsRef.current?.sourceCode ? codeMirrorScrollRef.current : window.scrollY
        scrollToChangeRef.current = !!scrollToChange
        setContentFromHost(text, undefined, y, true)
    }), [setContentFromHost]);

    // Host -> editor: text from the host's own undo history. Reports about the text held before are dropped until the
    // new text is in the editor, which then reports under the given loadId: the host can tell the two apart.
    useEffect(() => transport.addListener<{ text: string, cursor: string, basePath: string, loadId?: number }>('SetMarkdown', ({ text, cursor, basePath, loadId }) => {
        // Only a message that names the folder changes it (Redo sent none, and every relative picture stopped loading).
        if (basePath) window.basePath = basePath
        pendingSetRef.current = { loadId }
        // An undo or a redo stays where the reader is: put back where it was, then the caret brought into view by the least
        // scroll, and only if it is not in view already. With no offset the page went to the top and the caret was put
        // a third of the way down (or, in the source editor, left at the top) - the caret out of sight (a reader).
        const codeMirror = optionsRef.current?.sourceCode || optionsRef.current?.plainTextShown
        revealCaretRef.current = true
        const top = codeMirror ? null : visualCaretTop()
        undoCaretTopRef.current = top !== null && top >= 0 && top < window.innerHeight ? top : null
        setContentFromHost(text, cursor, codeMirror ? codeMirrorScrollRef.current : window.scrollY)
        fromHistoryRef.current = !codeMirror
        scrollFromHostRef.current = false
    }), [setContentFromHost]);

    useEffect(() => transport.addListener<Record<string, unknown>>('SettingsChanged', (newOptions) => {
        const was = optionsRef.current
        if ('sourceCode' in newOptions && !!newOptions.sourceCode !== !!was?.sourceCode && !was?.plainTextShown) {
            const top = caretWindowTop(!!was?.sourceCode)
            caretTopRef.current = top === null ? null : { top, source: !!newOptions.sourceCode, loadId: loadIdRef.current }
        }
        // Finish any throttled edit before changing mode or unmounting its editor.
        if ('sourceCode' in newOptions || 'readOnly' in newOptions) flushRef.current?.({ modeSwitch: !!newOptions.sourceCode && !was?.sourceCode })
        for (const name in newOptions) {
            const value = newOptions[name];
            if (name.startsWith('search'))
                setSearchArg(old => old ? { ...old, opt: { ...old.opt, [name]: value } } : old)
        }
        setOptions((oldOptions: any) => ({ ...oldOptions, ...newOptions }))
    }), []);

    // Review mode (services/reviewSession.ts): the host's state for the document shown changed (turned on or off, the
    // revisions shown or hidden, a source filtered), or its status bar asks for something.
    useEffect(() => transport.addListener<{ review: ReviewPayload | null, loadId?: number }>('ReviewSet', ({ review, loadId }) => {
        // For a load still on its way (the host turned review on just after opening the document): it goes in with
        // that load, not into the document still shown. One for an older load is about another document.
        if (typeof loadId === 'number' && typeof loadIdRef.current === 'number' && loadId > loadIdRef.current) {
            deferredReviewRef.current = { loadId, review }
            return
        }
        if (typeof loadId === 'number' && loadId !== loadIdRef.current) return
        setReview(review, false)
    }), []);
    // Marks (services/marks.ts, the user's 54, 2026-12-03): toggle, next, previous, clear, from the host's keys and menus.
    useEffect(() => transport.addListener<{ command: string }>('MarksCommand', ({ command }) => marksCommand(command)), []);
    useEffect(() => connectMarksHost({
        text: () => markdownRef.current ?? '',
        flush: () => { flushRef.current?.({ ifPending: true, whole: unreportedRef.current }) },
        loadId: () => loadIdRef.current,
        caretLine: () => { const c = cursorRef.current; const line = c?.focus?.line ?? c?.anchor?.line; return typeof line === 'number' ? line : null },
    }), []);
    useEffect(() => transport.addListener<{ command: string, source?: string | null }>('ReviewCommand', ({ command, source }) => reviewCommand(command, source)), []);
    useEffect(() => installDragWatch(), []);
    useEffect(() => installSelectionPress(), []);
    useEffect(() => {
        installReviewActions()
        connectReviewHost({
            text: () => markdownRef.current ?? '',
            loadId: () => loadIdRef.current,
            // A rejected revision: the text put back in place as an edit of the text shown, and told to the host as the
            // reader's edit (an undo step), since the editor does not report text the host gave it.
            // The caret where the revision was: the one held was in the text before, and a line past the end of the text
            // now made Muya put an empty paragraph there for it - a line break more at the next edit (Ctrl+B after a
            // rejected Enter, review-matrix.js).
            replaceText: (text: string, at: number) => {
                const y = optionsRef.current?.sourceCode || optionsRef.current?.plainTextShown ? codeMirrorScrollRef.current : window.scrollY
                const before = text.slice(0, Math.max(0, Math.min(at, text.length)))
                const line = before.split('\n').length - 1, ch = before.length - before.lastIndexOf('\n') - 1
                const caret = { anchor: { line, ch }, focus: { line, ch } }
                cursorRef.current = caret
                setContentFromHost(text, caret, y, true)
                transport.postMessage('MarkdownChange', { text, loadId: loadIdRef.current, origin: 'user', edit: { kind: 'other', moved: false, inserted: '' } })
            },
        })
    }, [setContentFromHost]);

    // Review mode's original view (services/reviewOriginal.ts): the baseline over the editor, and the editor held
    // read-only under it - what is pending of the typing sent first. Drawn again when the editor's mode changes (source
    // mode shows the original's Markdown).
    const [originalHeld, setOriginalHeld] = useState(false)
    useEffect(() => registerOriginalPresenter(baseline => {
        const held = baseline !== null
        if (held) flushRef.current?.({ ifPending: true, whole: unreportedRef.current })
        setOriginalHeld(held)
        const o = optionsRef.current
        void showOriginal(baseline, {
            source: !!(o?.sourceCode || o?.plainTextShown),
            banner: reviewLabels().original || 'Original: the text before the revisions (read-only)',
            options: o ?? undefined,
        })
    }), []);
    useEffect(() => { presentReviewOriginal(true) }, [options?.sourceCode, options?.plainTextShown]);

    useEffect(() => transport.addListener<{ open: number }>('SearchOpenChange', ({ open }) => {
        setSearchOpen(open)
    }), []);

    // A switch between a plain text file and a Markdown one: the host sets the mode (PlainTextShown, and SourceCode and
    // PlainTextProse with it, one message each) as the tab's path changes, and sends the new file's text after it. The
    // editor shown keeps the mode it had until that text has come, then the two change together. Before, the source
    // editor showed the Markdown file's source for a few frames before the .txt came (a reader, 2026-11-04), and the
    // other way the page was blank until the Markdown file came - the visual editor is not made with the plain text, it
    // parsed and drew the whole text file first, seconds on a long one (a reader, 2026-11-02). The mode comes on its own
    // if nothing does within half a second (Save as turned a .md into a .txt, or a .txt into a .md).
    let shownOptions = options
    if (options) {
        const shown = shownModeRef.current
        if (shown && !!shown.plainTextShown !== !!options.plainTextShown && contentVersion === shown.version && !modeHeldOverRef.current)
            shownOptions = { ...options, plainTextShown: shown.plainTextShown, sourceCode: shown.sourceCode, plainTextProse: shown.plainTextProse }
        else {
            shownModeRef.current = { plainTextShown: options.plainTextShown, sourceCode: options.sourceCode, plainTextProse: options.plainTextProse, version: contentVersion }
            modeHeldOverRef.current = false
        }
    }
    const modeHeld = shownOptions !== options
    const [, setModeHeldOver] = useState(0)
    useEffect(() => {
        if (!modeHeld) return
        const timer = setTimeout(() => { modeHeldOverRef.current = true; setModeHeldOver(t => t + 1) }, 500)
        return () => clearTimeout(timer)
    }, [modeHeld])

    // The original view shown: the editor read-only under it (as reading mode: no caret, no edits from the keys, the
    // menus or the host's commands).
    const heldOptions = React.useMemo(() => shownOptions && originalHeld && !shownOptions.readOnly ? { ...shownOptions, readOnly: true } : shownOptions, [shownOptions, originalHeld])
    shownOptions = heldOptions

    if (!shownOptions) {
        return <></>
    }

    // A plain text file is never in the visual editor, which would parse it as Markdown and write it back so.
    if (shownOptions.sourceCode || shownOptions.plainTextShown) {
        return (
            <CodeMirror
                options={shownOptions}
                cursor={cursorRef.current}
                markdown={markdownRef.current ?? ''}
                contentVersion={contentVersion}
                loadId={loadIdRef.current}
                searchOpen={searchOpen}
                searchArg={searchArg}
                scrollTopRef={codeMirrorScrollRef}
                scrollFromHostRef={scrollFromHostRef}
                revealCaretRef={revealCaretRef}
                localChangeRef={localChangeRef}
                scrollToChangeRef={scrollToChangeRef}
                onMarkdownChange={onMarkdownChange}
                onContentApplied={onContentApplied}
                onStateChange={onStateChange}
                onCursorChange={onCursorChange}
                onSearchArgChange={setSearchArg}
            />
        )
    } else {
        return (
            <MuyaEditor
                options={shownOptions}
                cursor={cursorRef.current}
                markdown={markdownRef.current ?? ''}
                contentVersion={contentVersion}
                searchOpen={searchOpen}
                searchArg={searchArg}
                scrollTopRef={muyaScrollTopRef}
                scrollFromHostRef={scrollFromHostRef}
                revealCaretRef={revealCaretRef}
                undoCaretTopRef={undoCaretTopRef}
                fromHistoryRef={fromHistoryRef}
                scrollAnchorRef={scrollAnchorRef}
                localChangeRef={localChangeRef}
                scrollToChangeRef={scrollToChangeRef}
                flushRef={flushRef}
                finishLoadRef={finishLoadRef}
                onMarkdownChange={onMarkdownChange}
                onContentApplied={onContentApplied}
                onStateChange={onStateChange}
                onOutlineCurrent={onOutlineCurrent}
                onCursorChange={onCursorChange}
                onSearchArgChange={setSearchArg}
            />
        )
    }
}

export default Editor;

import React, { useCallback, useEffect, useRef, useState } from "react";
import { TABLE_FORMATS, putTableText, visualTableTarget, visualTableText } from 'services/tableCopy';
import type { TableFormat } from 'services/tableText';
import { keyBinding, matchesKey } from "./lib/utils/keyBinding";
import { anchorKey, PREVIEW_FROM_CHARS, ScrollAnchor, scrollForAnchor, startsAlike } from "services/loadPreview";

/**
 * The block of a new document's model the scroll anchor names (services/loadPreview): the top-level block's index, to
 * draw first, and the key of the block whose text it is, to put back at the anchor's height. Looked for from where
 * the page was through the document; null if not there.
 */
function findAnchorBlock(blocks: any[], anchor: ScrollAnchor): { index: number, leafKey: string } | null {
    // By its place among the top-level blocks, when the text there still starts as it did (the document unchanged).
    if (typeof anchor.block === 'number' && anchor.block >= 0 && anchor.block < blocks.length) {
        const block = blocks[anchor.block]
        let text = ''
        const collect = (b: any) => {
            if (text.length >= 160) return
            // Raw HTML is compared as the text it shows (a reader's document pasted from the web: most of it HTML).
            // Joined as the page joins them (a code block: its language, then its code, nothing between).
            if (typeof b?.text === 'string') text += b.text.replace(/<[^>]*>/g, ' ').replace(/&nbsp;|&#160;/g, ' ').replace(/&[a-z]+;/g, '')
            for (const child of b?.children ?? []) collect(child)
        }
        collect(block)
        if (!anchor.text || startsAlike(anchor.text, text)) return { index: anchor.block, leafKey: block.key }
    }
    const key = anchorKey(anchor.text ?? '').slice(0, 40)
    if (key.length < 4) return null
    const leafIn = (block: any): string | null => {
        if (typeof block?.text === 'string' && block.text.length) {
            const text = anchorKey(block.text)
            const n = Math.min(key.length, text.length)
            // The whole of one in the other's start, and not a few letters only (a code block's language, "bash", started
            // the anchor of every code block after it).
            if (n >= Math.min(key.length, 12) && key.slice(0, n) === text.slice(0, n)) return block.key
        }
        for (const child of block?.children ?? []) {
            const found = leafIn(child)
            if (found) return found
        }
        return null
    }
    const from = Math.max(0, Math.min(blocks.length - 1, Math.round((anchor.at ?? 0) * blocks.length)))
    for (let d = 0; d < blocks.length; d++) {
        for (const index of d === 0 ? [from] : [from + d, from - d]) {
            if (index < 0 || index >= blocks.length) continue
            const leafKey = leafIn(blocks[index])
            if (leafKey) return { index, leafKey }
        }
    }
    return null
}
import transport, { beforeHostMessage } from "services/transport";
import { editLink, followLink, removeLink } from "services/linkActions";
import { STANDARD_Y, leastToShow, toStandard, toStandardIfOut } from "services/reveal";
import { SearchSession } from "services/searchSession";
import { commandChangedNothing } from "services/changeOrigin";
import { currentLoadId } from "services/scrollbar";
import Muya from 'components/Muya/lib'
import Slugger from 'components/Muya/lib/parser/marked/slugger'
import { getHeadingPlainText } from 'components/Muya/lib/utils'
import { MIN_TABLE, columnShares, shares, tableWidth } from 'services/tableWidths'
import TablePicker from 'components/Muya/lib/ui/tablePicker'
import CodePicker from 'components/Muya/lib/ui/codePicker'
import EmojiPicker from 'components/Muya/lib/ui/emojiPicker'
import ImageSelector from 'components/Muya/lib/ui/imageSelector'
import ImageToolbar from 'components/Muya/lib/ui/imageToolbar'
import LinkTools from 'components/Muya/lib/ui/linkTools'
import TableBarTools from 'components/Muya/lib/ui/tableTools'
import FootnoteTool from 'components/Muya/lib/ui/footnoteTool'
import FrontMenu from 'components/Muya/lib/ui/frontMenu'
import FormatPicker from 'components/Muya/lib/ui/formatPicker'
import { createApplicationMenuState } from "services/menuState";
import { classifierVersion, classifyNormalization, extractProtectedPayload } from "services/normalization";
import { cursorIn } from "services/sourceMerge";
import { cursorInKept, forgetLocalState, keepSourceTesting, keptSource as keepSourceOf, keptSourceLocal, sourceKept, withSourceEnd } from "services/keptSource";
import { highlightExternalChange, scrollTargetForChange } from "services/externalChange";
import { setVimState } from "services/vim";
import { createReadingKeys } from "services/vimReading";
import { KeptDocuments, blockCaretKey, caretKey, isForward, markedAt, sameLines } from "services/keptDocuments";
import { CURSOR_ANCHOR_DNA, CURSOR_FOCUS_DNA } from 'components/Muya/lib/config'
import 'components/Muya/themes/default.css'
import { noteScroll, recentScrolls } from 'services/scrollWriters'
import { FIND_EDIT_REFRESH_MS, findResultsOpen, noteFindChange, setFindProvider } from 'services/findResults'
import { previewOf } from 'services/findPreview'
import { applyHideDone, isDoneBlock, setHideDone, setHideDoneLoad } from 'services/hideDone'
import { visualCaretTop } from 'services/caretTop'
import { firstLine } from 'services/firstLine'
import { markStartup } from 'services/startupMarks'
import { actOnRevision, actOnRevisions, registerReviewView, reviewActive, reviewAtTarget, reviewHoldsText, reviewLabels, reviewReadingChanged, revisionsSelected } from 'services/reviewSession'
import { ghostsOf, leafMarks, leafPointOf, LeafMap, mapLeaves, markdownOffsetOf } from 'services/reviewMap'
import { ghostLayer, tagLayer } from 'services/reviewGhosts'
import { leadLength, lineOf, lineOffset, registerMarksView, removeMarkAt } from 'services/marks'
import { marksLayer } from 'services/marksLayer'
import { wordingOf } from 'services/review'
import { trySearch } from 'services/common'
import { setHighlight, Span } from 'services/pageHighlights'
import { installMultiSelect, MultiSelect } from './multiSelect'

interface IMuyaEditor {
    markdown: string
    cursor: any
    /** Incremented by the container whenever the host replaces the content; forces the effect below to re-check. */
    contentVersion?: number
    options: any
    searchOpen: number
    searchArg: { value: string, opt: any } | undefined
    scrollTopRef: React.MutableRefObject<number>
    /** True when scrollTopRef holds a remembered offset from the host for this load: restore it instead of chasing the caret. */
    scrollFromHostRef?: React.MutableRefObject<boolean>
    /** Set for the text an undo or a redo put back: its caret into view by the least scroll, only if out of view. */
    revealCaretRef?: React.MutableRefObject<boolean>
    // An undo or a redo: where in the window the caret was (Editor's SetMarkdown), its line put back there.
    undoCaretTopRef?: React.MutableRefObject<number | null>
    // An undo or a redo (Editor's SetMarkdown): put into the document shown as an edit where it can be (setMarkdownInPlace).
    fromHistoryRef?: React.MutableRefObject<boolean>
    /** The block that was at the top of the window when the document was left: put back there rather than by offset. */
    scrollAnchorRef?: React.MutableRefObject<ScrollAnchor | null>
    /** True when the new markdown is an edit of the text shown (automation): only the changed blocks are replaced. */
    localChangeRef?: React.MutableRefObject<boolean>
    scrollToChangeRef?: React.MutableRefObject<boolean>
    onMarkdownChange: (markdown: string) => void
    /** The shell puts a function here that reports the current text at once, for saves and exports. */
    flushRef?: React.MutableRefObject<((opts?: { ifPending?: boolean, keepSource?: boolean, modeSwitch?: boolean, whole?: boolean }) => void) | null>
    /** Set to what finishes a load whose caret is still to come, now (Muya.finishLoadNow). */
    finishLoadRef?: React.MutableRefObject<(() => void) | null>
    /** Fired once host content has been pushed into the editor (see the FileLoaded handshake in Editor). */
    onContentApplied?: () => void
    onCursorChange: (cursor: any) => void
    /** Reports the outline, word count and caret line. The shell tags it with the load it belongs to. */
    onStateChange: (state: { wordCount: any, toc: any[], cur: any }) => void
    /** Reading mode only: the heading the page has been scrolled to. Highlight only — never a scroll. */
    /** Where the page was when it named the heading: its position among the headings, or that it was jumped to. */
    onOutlineCurrent: (slug: string, where: { y: number, index?: number, of?: number, top?: number, jump?: boolean }) => void
    onSearchArgChange: (arg: { value: string, opt: any } | undefined) => void
}

Muya.use(TablePicker)
Muya.use(CodePicker)
Muya.use(EmojiPicker)
Muya.use(ImageSelector)
Muya.use(ImageToolbar)
Muya.use(FrontMenu)
// The selection format bar: the plugin was never registered, so the host's handler for it never fired.
Muya.use(FormatPicker)
/** Selects the document's text (reading mode's select-all). */
function selectDocument(container: HTMLElement | undefined) {
    const selection = window.getSelection()
    if (!container || !selection) return
    const range = document.createRange()
    range.selectNodeContents(container)
    selection.removeAllRanges()
    selection.addRange(range)
}

/** The editor's lines on the screen, top first, by id, with their heights in the window. */
function linesOnScreen(): { id: string, top: number }[] {
    const root = document.getElementById('ag-editor-id')
    if (!root) return []
    const lines: { id: string, top: number }[] = []
    // From the first line reaching into the window (found by halving: firstLine says why), not from the document's top.
    const all = root.querySelectorAll('.ag-paragraph-content[id]')
    const first = firstLine(all, box => box.bottom > 0)
    for (let i = Math.max(0, first); first >= 0 && i < all.length; i++) {
        const line = all[i]
        const box = line.getBoundingClientRect()
        if (box.top > window.innerHeight) break
        if (box.height > 0 && box.bottom > 0) lines.push({ id: line.id, top: box.top })
        if (lines.length >= 40) break
    }
    return lines
}

Muya.use(LinkTools, { jumpClick: (linkInfo: { href: string }) => { transport.postMessage('OpenURI', { uri: linkInfo.href }) } })
Muya.use(TableBarTools)
Muya.use(FootnoteTool)

// Keeping documents a tab switch left (see the content effect). Only long ones: a short document is built again in a
// few milliseconds and keeping it would be risk for nothing. Two at most and 600,000 characters in all, because a kept
// document holds all its elements: measured (Tools/EditorBench/switch-ab.js, Edge), Tools/EditorBench/doc300k.md
// (300,000 characters, 180,000 nodes) held about 80 MB of the page's memory and 9 MB of its script heap, a plainer
// 325,000-character document (54,000 nodes) about 20 MB. Two is what switching back and forth between two or three
// long tabs needs; a third pushes the oldest out.
const KEEP_FROM_CHARS = 50000
const KEEP_DOCUMENTS = 2
const KEEP_CHARS = 600000
const DIAGRAM_TYPES = new Set(['mermaid', 'flowchart', 'sequence', 'plantuml', 'vega-lite'])
const hasDiagram = (blocks: any[]): boolean => blocks.some(b => DIAGRAM_TYPES.has(b.functionType) || (b.children?.length && hasDiagram(b.children)))
// Keys that move the caret or the page and change nothing in the document.
const MOVING_KEYS = new Set(['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Home', 'End', 'PageUp', 'PageDown', 'Shift', 'Control', 'Alt', 'Meta', 'CapsLock', 'Escape'])

// The reader's own text kept where they did not edit (services/sourceMerge): one edit made the whole of Muya's export
// the document, and a version history or a diff showed nearly every line changed. Used only when Muya reads the result
// back as exactly what it would have written (normalizeMarkdown), else its export as before. Worked out for the part of
// the document a change touched where it can (services/keptSource, the user's 2026-12-23 request): 1-3 ms a change at
// 140,000 or 300,000 characters (headless Chrome), where the whole way - merging and reading back the whole document -
// took 37 and 78 ms. The whole way is still taken for the first change after a load (there is nothing to start from)
// and for a change the local way refuses (a table's, an HTML block's, ...): at 300,000 characters 70 ms, 145 with the
// load's own alignment; at 600,000 some 240 ms, two seconds the first time. Up to this length, then, the source is kept
// at every change, the whole way put off while typing (MERGE_DEFER_COST); past it the export is given while typing
// (it was 150,000 before the local way).
const KEEP_SOURCE_UP_TO = 300000
// Past that length, kept only when the host asks for it - a save the reader made, a close (FlushContent's keepSource):
// once, then, not at every change.
let keepSourceAnyLength = false
// Keeping the source the whole way is put off while the reader types (the audit's P2, 2026-12-23): each report merged and
// read the whole document back on the key's own time - at 140,000 characters 40 ms more a report, a key now and then
// waiting 170 ms (headless Chrome). A change the local way works out goes at once; one it cannot waits for typing to
// pause MERGE_QUIET (at most MERGE_MAX from the first report it holds) and goes then, with the merge
// (keep-source-typing-check), once the whole way took MERGE_DEFER_COST or more for the document - or, the first time,
// where the document is past MERGE_DEFER_LENGTH (at 100,000 characters the first whole way takes some 60 ms). The host
// still only ever hears the document as it will be written. Whatever needs the host's text now runs it first: a flush
// (a save, a tab change, a mode switch, an export, every FlushContent), Ctrl or the Command key going down (the host's
// own shortcuts - an undo works on the text it holds), a Ctrl+D caret. A text the host puts in (an undo, a load, an
// automation edit) drops it: the host's text replaces the one it was about.
const MERGE_DEFER_COST = 20
const MERGE_DEFER_LENGTH = 100000
const MERGE_QUIET = 300
const MERGE_MAX = 1000
;(window as any).__typedownSourceKept = sourceKept

const normalizeWith = (muya: any) => (text: string, blockStarts?: any[]) => muya.normalizeMarkdown(text, blockStarts)
const keepsSource = (muya: any, imported: { source: string, normalized: string }) =>
    !((imported.source.length > KEEP_SOURCE_UP_TO && !keepSourceAnyLength) || !muya?.normalizeMarkdown)

// `local`: from the last change's where it can (a one-off text, an automation edit's verdict, has none to start from).
function keptSource(muya: any, imported: { source: string, normalized: string }, markdown: string, local = true): string {
    if (imported.source === imported.normalized) return withSourceEnd(normalizeWith(muya), imported.source, markdown, markdown)
    if (!keepsSource(muya, imported)) return markdown
    return keepSourceOf(normalizeWith(muya), imported, markdown, local)
}

// For page checks (keep-source-local-check): a text worked out the local way where it can (`local`) or the whole way only,
// and the caret, for a load of their own.
Object.assign(window, { __typedownKeepSourceLab: {
    run: (imported: { source: string, normalized: string }, markdown: string, local: boolean) =>
        keepSourceOf(normalizeWith((window as any).__typedownMuya), imported, markdown, local),
    cursor: (imported: { source: string, normalized: string }, markdown: string, text: string, cursor: any) => cursorInKept(imported, markdown, text, cursor),
    cursorWhole: (markdown: string, text: string, cursor: any) => cursorIn(markdown, text, cursor),
    forget: forgetLocalState,
    testing: keepSourceTesting,
} })

/**
 * What writing an automation edit back from the visual editor would change: the text before the edit merged with Muya's
 * export of the text asked for (keptSource - the blocks not edited as the document writes them, the edited ones as Muya
 * does), against the text asked for. The same: nothing ("none"). Else the lines that differ, classified, each with what
 * was asked and what would be written (`changes`, for the error's data).
 */
// classifyNormalization, and where only the writing differs (spaces at a line's end, a marker of the same kind, a
// table's padding, a number, blank lines - review.ts wordingOf, which keeps what the marks say): known formatting,
// written as asked, not refused. The load's prediction and an edit's verdict both: one judged it unknown and the
// other known formatting (protected-payload-check, from 2e217e97 on).
function classifyWriting(source: string, normalized: string) {
    const classified = classifyNormalization(source, normalized)
    return classified.pendingNormalization === 'unknown' && wordingOf(source) === wordingOf(normalized)
        ? { ...classified, pendingNormalization: 'knownFormatting' as const } : classified
}

function editNormalization(muya: any, before: { source: string, normalized: string }, requested: string, exported: string) {
    const merged = keptSource(muya, before, exported, false)
    if (merged === requested) return { pendingNormalization: 'none' as const, classifierVersion, reasons: [] as string[], normalized: merged, changes: [] }
    const a = requested.split('\n'), b = merged.split('\n')
    let head = 0
    while (head < a.length && head < b.length && a[head] === b[head]) head++
    let tail = 0
    while (tail < a.length - head && tail < b.length - head && a[a.length - 1 - tail] === b[b.length - 1 - tail]) tail++
    const asked = a.slice(head, a.length - tail).join('\n'), written = b.slice(head, b.length - tail).join('\n')
    const result = classifyWriting(asked, written)
    const cut = (t: string) => t.length > 400 ? t.slice(0, 400) + '…' : t
    return { ...result, normalized: merged, changes: [{ line: head + 1, lines: a.length - tail - head, requested: cut(asked), written: cut(written) }] }
}

/** What is known of the document shown, to tell whether it may be kept when a tab switch replaces it. */
interface ShownDocument {
    text: string
    /** Its source and Muya's export of it (importedRef) and whether the first-edit notice was shown for it. */
    imported: { source: string, normalized: string }
    warn: boolean
    /** Everything the drawing depends on besides the text and the caret, as it was when the document was built. */
    renderKey: string
    /** The caret the host gave with the text, and where the build put it in the blocks. */
    loadCaret: { given: string, at: string }
    blockCount: number
    /** Nothing has been done to it but moving the caret and the page. */
    pristine: boolean
    /** The caret its last report gave the host, and where it was in the blocks then. */
    reported: { caret: string, at: string } | null
}

/** Anything done to the document shown other than moving the caret or the page: it is not kept when left. */
const markEdited = (shown: React.MutableRefObject<ShownDocument | null>) => { if (shown.current) shown.current.pristine = false }

interface KeptDocument extends ShownDocument {
    cursorAt: string
    kept: { blocks: any[], cursor: any, root: HTMLElement, progressive?: any }
}

// The long documents kept for a switch back (keepShown, takeKept): the page's, outliving the editor component - source
// mode or a plain text file takes it away and brings a new one.
const keptStore = new KeptDocuments<KeptDocument>(KEEP_DOCUMENTS, KEEP_CHARS)
// For Tools/EditorBench: what is kept while no editor is there (source mode, a plain text file).
;(window as any).__typedownKeptStore = { size: () => keptStore.size, has: (text: string) => keptStore.has(text) }

/**
 * The top-level block at the top of the window (the first whose bottom is in it), and a function that scrolls the page
 * by what it moved since: for a change above it that the browser's scroll anchoring may not make up for (it is off while
 * a long document is drawn a part at a time). `who` names the scroll for the page's log of its own (scrollWriters).
 */
function holdWindowBlock(who: string): () => void {
    const kids = document.getElementById('ag-editor-id')?.children
    if (!kids || !kids.length) return () => { }
    let lo = 0
    let hi = kids.length - 1
    while (lo < hi) {
        const mid = (lo + hi) >> 1
        if (kids[mid].getBoundingClientRect().bottom <= 0) lo = mid + 1
        else hi = mid
    }
    const block = kids[lo]
    if (block.getBoundingClientRect().bottom <= 0) return () => { }
    const before = block.getBoundingClientRect().top
    return () => {
        if (!block.isConnected) return
        const moved = block.getBoundingClientRect().top - before
        if (Math.abs(moved) < 1) return
        const from = window.scrollY
        window.scrollBy(0, moved)
        noteScroll(who, from)
    }
}

// Where a heading goes when it is chosen in the outline: at the top, a line's breathing room below the
// edge. The caret's 320 put it a third of the way down, and the reader then saw the section before it
// at the top of the window — and the outline, reading the top, marked that one instead.
const OUTLINE_TOP = 16

/** Anything that means the reader is moving the page themselves; the scroll hold stops at the first of them. */
const GIVE_WAY = ['wheel', 'keydown', 'pointerdown', 'touchstart']

// When the mouse last went down on the page: a caret put by a click is where the reader looked, kept clear of the
// window's edges only when moved by the keys (the user, 2026-11-24: a heading the outline put near the top, clicked, and
// the page went 84 px up to keep the caret 100 px from it - a jump).
// A drag to select counts as such until a moment after the button goes up: the selection Muya reports at the release of
// a long drag (the page scrolled under it at the window's edge) has its caret at the selection's start, far above the
// window, and the rule below took the page all the way back up there (the user's 70b, 2026-12-17: "长距离拖动（带有滚动）
// 松开拖动后会跳到最开始，应该保持最后的位置不动"). The page stays where the drag left it.
let lastPointerDown = 0
let lastPointerUp = 0
let pointerHeld = false
document.addEventListener('mousedown', () => { lastPointerDown = performance.now(); pointerHeld = true }, true)
window.addEventListener('mouseup', () => { lastPointerUp = performance.now(); pointerHeld = false }, true)
const putByPointer = () => pointerHeld || performance.now() - Math.max(lastPointerDown, lastPointerUp) < 500

const MuyaEditor: React.FC<IMuyaEditor> = (props) => {
    const { onMarkdownChange, onCursorChange, onStateChange, onOutlineCurrent } = props
    const [editor, setEditor] = useState<Muya>();
    const [marginTop, setMarginTop] = useState(0);
    const markdownRef = useRef('');
    // A report put off while the reader types (MERGE_DEFER_COST): its arguments, its timers, what the last merge took (for
    // the document loaded then), and whether a report is to go at once (a flush).
    const deferredRef = useRef<{ args: any, quiet: any, max: any } | null>(null)
    const mergeCostRef = useRef<{ imported: object | null, ms: number }>({ imported: null, ms: 0 })
    const reportNowRef = useRef(false)
    const reportRef = useRef<(args: any, worked?: string) => void>(() => {})
    const runDeferred = useCallback(() => {
        const deferred = deferredRef.current
        if (!deferred) return
        deferredRef.current = null
        clearTimeout(deferred.quiet)
        clearTimeout(deferred.max)
        reportRef.current(deferred.args)
    }, [])
    const dropDeferred = useCallback(() => {
        const deferred = deferredRef.current
        if (!deferred) return
        deferredRef.current = null
        clearTimeout(deferred.quiet)
        clearTimeout(deferred.max)
    }, [])
    // For page checks: whether a report is waiting.
    ;(window as any).__typedownReportDeferred = () => !!deferredRef.current
    // Import/export normalizes Markdown. Keep the original text while the document
    // still exports to its initial value, including after an undo back to that value.
    const importedRef = useRef<{ source: string, normalized: string }>();
    // For page checks: the document as loaded and as Muya wrote it then (what keptSource keeps the source by).
    (window as any).__typedownImported = () => importedRef.current
    // The notice that the first visual edit may rewrite part of this document is the host's: a card over the window,
    // as the one an export leaves (FirstEditNotice, Typedown.Core MainPage), never in the page - in it, it pushed the
    // document down as it came and up as it went, or lay over its first line. The page says when it is to show and when
    // not, for the load it is about; the host shows it only while that load is the document shown.
    const firstEditWarningRef = useRef(false)
    const firstEditReasonsRef = useRef<string[]>([])
    // The automation edit last applied: the text before it (as the host held it, with Muya's export of it) and the text
    // it asked for, for what writing it back from the visual editor would change (editNormalization).
    const lastEditRef = useRef<{ before: { source: string, normalized: string } | null, textBefore: string, requested: string } | null>(null)
    const readOnlyRef = useRef(!!props.options?.readOnly)
    const firstEditWarningTimerRef = useRef<number | null>(null)
    const firstEditToldRef = useRef<{ show: boolean, loadId: number | undefined } | null>(null)
    const drawFirstEditWarningRef = useRef<() => void>(() => { })
    const showFirstEditWarning = useCallback((show: boolean) => {
        if (firstEditWarningTimerRef.current !== null) window.clearTimeout(firstEditWarningTimerRef.current)
        firstEditWarningTimerRef.current = null
        firstEditWarningRef.current = show
        drawFirstEditWarningRef.current()
        if (show) firstEditWarningTimerRef.current = window.setTimeout(() => {
            firstEditWarningTimerRef.current = null
            firstEditWarningRef.current = false
            drawFirstEditWarningRef.current()
        }, 10000)
    }, [])
    drawFirstEditWarningRef.current = () => {
        const show = firstEditWarningRef.current && !readOnlyRef.current
        const loadId = currentLoadId()
        const told = firstEditToldRef.current
        // Shown: once for the load. Gone: only if it was shown (the host takes it away by itself when another document is
        // shown, so a load that never showed it says nothing).
        if (show ? told?.show && told.loadId === loadId : !told?.show) return
        firstEditToldRef.current = { show, loadId }
        // The text as the page has it (localization.ts): the host shows its own copy of the same string, this is for its log.
        let text = ''
        try { text = JSON.parse(getComputedStyle(document.documentElement).getPropertyValue('--FirstEditWarning') || '""') } catch { text = '' }
        transport.postMessage('FirstEditNotice', { show, loadId, text: show ? text : '', reasons: show ? firstEditReasonsRef.current : [] })
    }
    useEffect(() => {
        readOnlyRef.current = !!props.options?.readOnly
        drawFirstEditWarningRef.current()
    }, [props.options?.readOnly])
    useEffect(() => () => {
        if (firstEditWarningTimerRef.current !== null) window.clearTimeout(firstEditWarningTimerRef.current)
    }, [])
    const searchArgRef = useRef<any>();
    const cursorRef = useRef<any>();
    const shownRef = useRef<ShownDocument | null>(null)
    // The page's, not this editor's: a plain text file shown in the source editor takes this one away, and the long
    // document it left is shown again from here when its tab is back (it was built again, seconds on a long one).
    const keptRef = useRef(keptStore)
    // keepShown as of the last render, for the editor's teardown (set where it is made).
    const keepShownRef = useRef<((leaving?: boolean) => void) | null>(null)
    const optionsRef = useRef<any>(props.options);
    // The heading the outline was last told about in reading mode, and the moment until which a jump the
    // reader asked for stands: the jump's own scroll must not be re-read as the reader moving on.
    const readingSlugRef = useRef<string | null>(null)
    const jumpHoldRef = useRef(0)
    // Where the caret was at the last selection change, so a report of an unmoved caret is not followed.
    const lastSelectionRef = useRef('')

    const relativeScroll = useCallback((delta: number) => {
        const from = window.scrollY
        window.scrollBy(0, delta)
        noteScroll('relative', from)
    }, [])

    const scrollToElement = useCallback((selector, offset = STANDARD_Y) => {
        if (editor == null) {
            return;
        }
        const anchor = document.querySelector(selector)
        if (anchor) {
            const { y } = anchor.getBoundingClientRect()
            relativeScroll(y - offset)
        }
    }, [editor, relativeScroll])

    const scrollToElementIfInvisible = useCallback((selector) => {
        const anchor = document.querySelector(selector)
        if (anchor && toStandardIfOut(anchor.getBoundingClientRect().y, window.innerHeight)) scrollToElement(selector)
    }, [scrollToElement])

    const scrollToCursor = useCallback(() => {
        relativeScroll(toStandard(editor?.getSelection().cursorCoords.y))
    }, [editor, relativeScroll])

    const scrollToCursorIfInvisible = useCallback(() => {
        try {
            const delta = toStandardIfOut(editor?.getSelection().cursorCoords.y, window.innerHeight)
            if (delta) relativeScroll(delta)
        } catch (err) {
            console.log(err)
        }
    }, [editor, relativeScroll])

    // The caret into view by the least scroll, if it is out of view - an undo or a redo: the page stays where the reader
    // has it (scrollToCursorIfInvisible puts the caret a third of the way down, a jump).
    const revealCaretMinimally = useCallback(() => {
        try {
            const coords = editor?.getSelection().cursorCoords
            if (!coords) return
            const delta = leastToShow(coords.y, coords.height || 24, window.innerHeight)
            if (delta) relativeScroll(delta)
        } catch (err) {
            console.log(err)
        }
    }, [editor, relativeScroll])

    // The searches a Search message brought: done by its listener, at once, never again by the effect below. The effect
    // came late for one (React runs it after the next update), did the search for an earlier, shorter text after the last
    // one, and a Find right behind stepped through that text's matches (w10, LT01: Enter went to one of six near the top,
    // the word near the end never came on screen).
    const fromMessageRef = useRef(new WeakSet<object>())
    // The last search a Search message asked for: a Find steps through its matches, whatever else was searched since.
    const lastSearchRef = useRef<any>()
    // Which query is the one asked for now (services/searchSession: the same rule as the source editor's).
    const sessionRef = useRef(new SearchSession())
    const searchAgainRef = useRef<(arg: any) => void>(() => { })
    const search = useCallback(arg => {
        if (arg?.value != "" && arg?.opt?.selection && editor) {
            const { value, opt } = arg
            // A regular expression is tried in a worker first (services/common trySearch): this search finds nothing, and
            // is done again once it came through, if its query - the text and its options - is still the one asked for
            // (services/searchSession; the text alone was compared).
            sessionRef.current.ask(value, opt)
            trySearch(value, opt, () => {
                const texts: string[] = []
                const travel = (blocks: any[]) => blocks.forEach(b => { if (typeof b.text === 'string' && b.text) texts.push(b.text); if (b.children?.length) travel(b.children) })
                travel((editor as any).contentState.blocks)
                return texts
            }, () => {
                if (!sessionRef.current.isLatest(value, opt)) return
                searchAgainRef.current(arg)
                setTimeout(() => scrollToElementIfInvisible('.ag-highlight'), 0)
            })
            const selection = opt.selection.start ? opt.selection : undefined
            // A match not drawn yet is drawn a moment after the typing stops (Muya.search): then put in the window.
            editor.search(value, { ...opt, selection }, () => scrollToElementIfInvisible('.ag-highlight'))
            // The bar's count and the side pane's results list (services/findResults).
            noteFindChange()
        }
    }, [editor, scrollToElementIfInvisible])
    searchAgainRef.current = search

    useEffect(() => {
        searchArgRef.current = props.searchArg
    }, [props.searchArg])

    useEffect(() => {
        optionsRef.current = props.options
        // Editor > Predict the layout of long documents (off by default): read by HeightPredictor.enabled() for the
        // documents drawn from now on. A page given no such option (the checks' own host) predicts.
        ;(window as any).__typedownPredictHeights = props.options?.predictHeights
    }, [props.options])

    useEffect(() => {
        markdownRef.current = ''
        importedRef.current = undefined
        shownRef.current = null
        // The kept documents stay (keptStore): the editor before this one left them for this one to show.
    }, [editor])

    useEffect(() => {
        if (props.searchArg && typeof props.searchArg === 'object' && fromMessageRef.current.has(props.searchArg)) return
        search(props.searchArg)
    }, [editor, props.searchArg, search])

    // One editor, one document. Keeping the document a tab switch moved away from — a second editor held in
    // memory so returning to it was instant — was tried and taken out again. It bought about two seconds on
    // a switch between long documents and cost five faults: a new editor rendering into the document on
    // screen and wiping it, one held in memory answering the keyboard and deleting an image nobody could
    // see, the report after a switch reaching nobody so the outline described the previous document, a loop
    // with the outline that made the page twitch, and one that only ever appeared with the host running and
    // that nothing here could reproduce. Every one was found in use, none by a check.
    //
    // Two things it left behind are worth keeping, because both are right on their own: StateRender renders
    // into its own container rather than looking its root up in the document, and the setters below only
    // push a setting that has actually changed instead of re-rendering the whole document each time.
    //
    // What is kept now (keepShown, takeKept below) is not an editor: the one editor stays the only one, and a long
    // document left by a tab switch is kept as inert parts - its blocks, its caret and its elements, out of the
    // page - that nothing listens to, renders into or reports from. Switching back to it with the same text puts
    // them back into the one editor, and from there the load goes on exactly as a new build's would.

    // Several of Muya's setters re-render the whole document, which is fine once and wasteful every time
    // after: the editor remembers what has been applied to it, so a setting is only pushed when it changed.
    const applyOnce = (muya: any, key: string, value: unknown, apply: () => void) => {
        if (!muya) return
        const applied = muya.__applied || (muya.__applied = {})
        const encoded = JSON.stringify(value ?? null)
        if (applied[key] === encoded) return
        applied[key] = encoded
        apply()
    }

    useEffect(() => {
        const ele = document.getElementById('editor')
        const o = optionsRef.current
        // The diagram renderer set before the first diagram is drawn (public/lazy-mermaid.js).
        const setMermaidRenderer = (window as any).__typedownSetMermaidRenderer
        setMermaidRenderer?.(o?.mermaidRenderer)
        markStartup('muya making')
        const muya = new Muya(ele, o);
        markStartup('muya made');
        // The constructor already built the document with these, so they count as applied.
        (muya as any).__applied = {
            font: JSON.stringify({ fontSize: o?.fontSize, lineHeight: o?.lineHeight }),
            direction: JSON.stringify(o?.textDirection ?? null),
            spellcheck: JSON.stringify(!!o?.spellcheckEnabled),
            renderPlantUml: JSON.stringify([!!o?.renderPlantUml, o?.plantUmlServer ?? '']),
            codeBlockLineNumbers: JSON.stringify(!!o?.codeBlockLineNumbers),
            listIndentation: JSON.stringify(o?.listIndentation ?? null),
            bracketMath: JSON.stringify(!!o?.bracketMath),
            superSubScript: JSON.stringify(!!o?.superSubScript),
            detailsBlocks: JSON.stringify(o?.detailsBlocks !== false),
            readOnly: JSON.stringify(!!o?.readOnly)
        };
        (window as any).__typedownMuya = muya; // for Tools/EditorBench and DevTools inspection
        // The document's text as the host holds it (the reader's own lines kept where unedited, keptSource): a copy
        // button's Markdown is the block as written there (ContentState.copyBlockToClipboard).
        (muya as any).documentText = (exported: string) => {
            const imported = importedRef.current
            return !imported ? exported : exported === imported.normalized ? imported.source : markdownRef.current
        };
        // What the next real visual edit would rewrite in the document (services/normalization): the loaded
        // source against Muya's export of it. Once an edit has made the export the text there is nothing left
        // to rewrite. Null before anything was loaded.
        // Also returns the normalized text itself, for its hash in the automation edit reply.
        const pendingNormalization = () => {
            const imported = importedRef.current
            if (!imported) return null
            // After an automation edit: only what the visual editor would write differently from the text asked for -
            // in the blocks the edit changed, the rest keeping the document's own writing (keptSource). The whole
            // document's writing was judged before, and a real document (a ragged table, blank lines, == marks) had
            // every edit refused (the user, 2026-11-07: "相当于 mcp 失效了").
            const edit = lastEditRef.current
            if (edit && markdownRef.current === edit.requested && imported.source === edit.requested) {
                const base = edit.before && edit.before.source === edit.textBefore ? edit.before.normalized : muya.normalizeMarkdown(edit.textBefore)
                return editNormalization(muya, { source: edit.textBefore, normalized: base }, edit.requested, imported.normalized)
            }
            return markdownRef.current === imported.source
                ? { ...classifyWriting(imported.source, imported.normalized), normalized: imported.normalized }
                : { ...classifyNormalization(markdownRef.current, markdownRef.current), normalized: markdownRef.current }
        };
        (window as any).__typedownPendingNormalization = pendingNormalization
        // For Tools/EditorBench: how many documents are kept, and a way to drop them.
        const keptHook = { size: () => keptRef.current.size, clear: () => keptRef.current.clear(), has: (text: string) => keptRef.current.has(text) };
        (window as any).__typedownKeptDocuments = keptHook
        // For Tools/EditorBench: the same classifier, to judge what a real edit did.
        ;(window as any).__typedownNormalization = { classifyNormalization, extractProtectedPayload }
        setEditor(muya)
        return () => {
            // Source mode has no Muya: a hook left behind would describe the document as it was when Muya went.
            if ((window as any).__typedownPendingNormalization === pendingNormalization) delete (window as any).__typedownPendingNormalization
            if ((window as any).__typedownKeptDocuments === keptHook) delete (window as any).__typedownKeptDocuments
            // The document shown kept for its tab coming back, as a switch to another document keeps it: a plain text
            // file (shown in the source editor) took this editor away, and the long Markdown document left was built
            // again on the way back - 3 to 4 s against half a second between two Markdown tabs (a reader's report).
            // Only one drawn whole: one drawn a part at a time goes on with this editor's drawing, which goes with it.
            keepShownRef.current?.(true)
            muya.destroy()
        }
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, []);

    // A document drawn a part at a time is drawn to the end before anything works on its elements: the reader pressing,
    // clicking, pasting or copying in the page (not the scrollbar, nor the wheel - reading goes on while it is drawn),
    // and every command from the host but those that only set what the page looks like or replace the document.
    useEffect(() => {
        if (!editor) return
        const muya = editor as any
        const finish = (e: Event) => {
            if (!muya.renderPending) return
            if (e.type === 'mousedown' && e.target === document.documentElement) return
            if (e.type === 'keydown') {
                const key = e as KeyboardEvent
                // A modifier pressed alone does nothing to the page: the Ctrl of a shortcut the host takes (Ctrl+F: the key
                // itself never reaches the page) drew the whole of a 1.5 MB document first, and the page stopped answering
                // (LT01).
                if (/^(Control|Shift|Alt|Meta|CapsLock|AltGraph)$/.test(key.key)) return
                // Ctrl+End, Ctrl+Home (the "document end/start" shortcuts as set): that end of the document drawn first, the
                // caret there, the rest drawn on from there (Muya.goToEdge) - not all of it first (LT01: 7 s on w10).
                const end = matchesKey(key, keyBinding(muya.options, 'documentEnd'))
                if ((end || matchesKey(key, keyBinding(muya.options, 'documentStart'))) && muya.goToEdge(end)) {
                    e.preventDefault()
                    return
                }
            }
            muya.completeRender()
        }
        const events = ['keydown', 'mousedown', 'paste', 'cut', 'copy', 'compositionstart', 'dragstart', 'drop', 'contextmenu']
        for (const type of events) document.addEventListener(type, finish, true)
        // A search, a step to its next match (or to one chosen in the results list) and the search bar or its list opening or
        // closing draw only the blocks they change, and the match chosen first where it is not drawn yet
        // (ContentState.renderSearch).
        const passive = new Set(['LoadFile', 'SetMarkdown', 'HoldInput', 'ReleaseInput', 'ThemeChanged', 'SettingsChanged', 'LanguageChanged',
            'OnScroll', 'RestoreScroll', 'FlushContent', 'QueryNormalization', 'QueryEditorStyle', 'AwaitPresentation', 'QuerySelectionMarkdown',
            'Search', 'Find', 'SearchOpenChange', 'FindActivate', 'FindResultsOpen',
            // The find bar's "In selection only" range taken or let go (it reads the selection, draws nothing of the text):
            // not on this list, the bar opening drew all the rest at once, the search behind it (LT01 job 1382 on the Windows test PC: 2.3 s).
            'SearchScope'])
        const hook = (name: string) => { if (muya.renderPending && !passive.has(name) && !name.startsWith('invoke_')) muya.completeRender() }
        beforeHostMessage.add(hook)
        return () => {
            for (const type of events) document.removeEventListener(type, finish, true)
            beforeHostMessage.delete(hook)
        }
    }, [editor])

    useEffect(() => {
        editor && Object.assign(editor.options, props.options)
    }, [editor, props.options])

    useEffect(() => {
        // The keys the page acts on that can be changed (Settings > Shortcuts): Muya's handlers read them from its options.
        const bindings = props.options?.keyBindings
        applyOnce(editor, 'keyBindings', bindings, () => editor?.setOptions({ keyBindings: bindings }))
    }, [editor, props.options?.keyBindings])

    useEffect(() => {
        // Focus mode dims everything but the active block, and reading mode has no active block: together they
        // would grey out the whole document, so reading mode wins.
        editor?.setFocusMode(props.options.focusMode && !props.options.readOnly)
    }, [editor, props.options.focusMode, props.options.readOnly])

    useEffect(() => {
        // Vim keys move around in reading mode (services/vimReading); the visual editor has none.
        if (!props.options?.vimMode || !props.options?.readOnly) {
            setVimState('off')
            return
        }
        setVimState('reading')
        const listener = createReadingKeys(
            () => ({
                top: () => window.scrollY,
                by: dy => { const from = window.scrollY; window.scrollTo({ top: window.scrollY + dy, behavior: 'instant' as ScrollBehavior }); noteScroll('vim keys', from) },
                to: y => { const from = window.scrollY; window.scrollTo({ top: Math.min(y, document.documentElement.scrollHeight), behavior: 'instant' as ScrollBehavior }); noteScroll('vim keys', from) },
                height: () => window.innerHeight
            }),
            () => Array.from(document.querySelectorAll<HTMLElement>('#editor h1, #editor h2, #editor h3, #editor h4, #editor h5, #editor h6')))
        window.addEventListener('keydown', listener, true)
        return () => window.removeEventListener('keydown', listener, true)
    }, [props.options?.vimMode, props.options?.readOnly])

    useEffect(() => {
        const font = { fontSize: props.options?.fontSize, lineHeight: props.options?.lineHeight }
        applyOnce(editor, 'font', font, () => editor?.setFont(font))
    }, [editor, props.options?.fontSize, props.options?.lineHeight])

    // The tab size setting reaches both what a tab key inserts (Muya) and how wide a tab character is drawn
    // (CSS tab-size, inherited from the root below); without the latter, pasted code with tabs showed
    // eight columns per tab whatever the setting said.
    useEffect(() => {
        const tab = Number(props.options?.tabSize) || 4
        applyOnce(editor, 'tabSize', tab, () => editor?.setTabSize(tab))
    }, [editor, props.options?.tabSize])

    useEffect(() => {
        applyOnce(editor, 'direction', props.options?.textDirection, () => editor?.setTextDirection(props.options?.textDirection))
    }, [editor, props.options?.textDirection])

    useEffect(() => {
        // Chromium/WebView2 spell checking on the contenteditable root (upstream #57)
        const on = !!props.options?.spellcheckEnabled
        applyOnce(editor, 'spellcheck', on, () => editor?.setOptions({ spellcheckEnabled: on }))
    }, [editor, props.options?.spellcheckEnabled])

    useEffect(() => {
        // PlantUML is drawn by plantuml.com from the block's source: only when the person turned it on. Rendering again
        // draws the blocks shown, or puts the notice back.
        // The same when the server changes (Settings > Editor > PlantUML server).
        const on = !!props.options?.renderPlantUml
        const server = props.options?.plantUmlServer ?? ''
        applyOnce(editor, 'renderPlantUml', [on, server], () => editor?.setOptions({ renderPlantUml: on, plantUmlServer: server }, true))
    }, [editor, props.options?.renderPlantUml, props.options?.plantUmlServer])

    useEffect(() => {
        // Settings > Editor > Line numbers in code blocks: the document drawn again with or without them.
        const on = !!props.options?.codeBlockLineNumbers
        applyOnce(editor, 'codeBlockLineNumbers', on, () => editor?.setOptions({ codeBlockLineNumbers: on }, true))
    }, [editor, props.options?.codeBlockLineNumbers])

    useEffect(() => {
        // Settings > Editor > Table column widths: tables drawn again with or without the widths in their delimiter rows.
        const on = !!props.options?.tableColumnWidths
        applyOnce(editor, 'tableColumnWidths', on, () => editor?.setOptions({ tableColumnWidths: on }, true))
        // The columns' edges in a header row show they can be dragged (index.css td-table-widths).
        document.body.classList.toggle('td-table-widths', on)
    }, [editor, props.options?.tableColumnWidths])

    useEffect(() => {
        // Settings > Editor > \( \) and \[ \] as formula delimiters: read when the text is taken in (a \[ \] block is a
        // formula block or a paragraph from then on), so the document shown is taken in again - its text as written while
        // nothing has been edited (the reader's own lines), else what the editor holds - with the caret where it was.
        const on = !!props.options?.bracketMath
        applyOnce(editor, 'bracketMath', on, () => {
            if (!editor) return
            editor.setOptions({ bracketMath: on })
            // A paragraph's tokens are kept by its text alone (StateRender.tokenCache): read with \( \) as formulas or
            // not, the same text has other tokens. (The option itself is in Muya's already: props.options are copied
            // into it on every render.)
            ;(editor as any).contentState.stateRender.tokenCache.clear()
            const imported = importedRef.current
            if (!imported) return
            const exported = editor.getMarkdown()
            const text = exported === imported.normalized ? imported.source : exported
            editor.setMarkdown(text, cursorRef.current, true)
            importedRef.current = { source: text, normalized: editor.getMarkdown() }
            shownRef.current = null
        })
    }, [editor, props.options?.bracketMath])

    useEffect(() => {
        // Settings > Editor > Superscript and subscript: ^text^ and ~text~ are inline tokens only (no block changes), so
        // the document is drawn again with its tokens read afresh (render's clearCache empties the tokens kept by text).
        const on = !!props.options?.superSubScript
        applyOnce(editor, 'superSubScript', on, () => editor?.setOptions({ superSubScript: on }, true))
    }, [editor, props.options?.superSubScript])

    useEffect(() => {
        // Settings > Editor > Details blocks: <details> with its summary and the Markdown in it as one block, or as before
        // (an HTML block, the Markdown after it on its own). Read when the text is taken in, so the document shown is taken
        // in again, as for bracketMath above. On unless turned off.
        const on = props.options?.detailsBlocks !== false
        applyOnce(editor, 'detailsBlocks', on, () => {
            if (!editor) return
            editor.setOptions({ detailsBlocks: on })
            const imported = importedRef.current
            if (!imported) return
            const exported = editor.getMarkdown()
            const text = exported === imported.normalized ? imported.source : exported
            editor.setMarkdown(text, cursorRef.current, true)
            importedRef.current = { source: text, normalized: editor.getMarkdown() }
            shownRef.current = null
        })
    }, [editor, props.options?.detailsBlocks])

    // A column's width dragged by its right edge in the header (Settings > Editor > Table column widths): the column and
    // the next one share what they had; the widths kept as shares and written into the delimiter row (services/tableWidths).
    useEffect(() => {
        if (!editor) return
        const root = document.getElementById('ag-editor-id')
        if (!root) return
        // How near an edge, on either side of it, a press takes it (the user, 2026-11-13: 5 px on its left side only - past
        // the edge the pointer is in the next cell - was too small to find).
        const EDGE = 8
        // The edge under the pointer, or the one being dragged, as a line down the whole table: what a drag moves (the
        // user, 2026-11-13: nothing showed a column could be widened). Outside the editable page, over it.
        const guide = document.createElement('div')
        guide.className = 'td-column-edge'
        document.body.appendChild(guide)
        const showGuide = (th: HTMLTableCellElement | null) => {
            const table = th?.closest('table')
            if (!th || !table) { guide.style.display = 'none'; return }
            const t = table.getBoundingClientRect()
            guide.style.display = 'block'
            guide.style.left = `${th.getBoundingClientRect().right - 1}px`
            guide.style.top = `${t.top}px`
            guide.style.height = `${t.height}px`
        }
        const edgeOf = (event: MouseEvent): HTMLTableCellElement | null => {
            if (!(editor as any).options?.tableColumnWidths || optionsRef.current?.readOnly) return null
            const th = (event.target as Element | null)?.closest?.('th') as HTMLTableCellElement | null
            if (!th) return null
            const r = th.getBoundingClientRect()
            if (th.nextElementSibling && Math.abs(event.clientX - r.right) <= EDGE) return th
            const before = th.previousElementSibling as HTMLTableCellElement | null
            return before && Math.abs(event.clientX - r.left) <= EDGE ? before : null
        }
        // The widths dragged are the widths kept: whole percents of the page (services/tableWidths), the table laid out as
        // it will be drawn, so letting go changes nothing (it moved columns by the rounding: the user, 2026-11-13).
        let drag: { table: any, cells: HTMLTableCellElement[], widths: number[], start: number[], x: number, page: number, index: number } | null = null
        const lay = (element: HTMLTableElement, cells: HTMLTableCellElement[], widths: number[]) => {
            element.style.tableLayout = 'fixed'
            element.style.width = `${tableWidth(widths)}%`
            const own = columnShares(widths)
            cells.forEach((c, i) => { c.style.boxSizing = 'border-box'; c.style.width = `${own[i]}%` })
        }
        const move = (event: MouseEvent) => {
            if (!drag) {
                const th = edgeOf(event)
                root.style.cursor = th ? 'col-resize' : ''
                showGuide(th)
                return
            }
            // The edge's two columns only: what one gains the other gives, the table and the other columns as they are.
            const { start, index, page, cells } = drag
            const step = Math.round((event.clientX - drag.x) / page * 100)
            const pair = start[index] + start[index + 1]
            const least = Math.max(1, Math.ceil(30 / page * 100))
            const left = Math.min(Math.max(least, start[index] + step), pair - least)
            drag.widths = start.slice()
            drag.widths[index] = left
            drag.widths[index + 1] = pair - left
            lay(cells[0].closest('table') as HTMLTableElement, cells, drag.widths)
            showGuide(cells[index])
            event.preventDefault()
        }
        const down = (event: MouseEvent) => {
            if (event.button !== 0) return
            const th = edgeOf(event)
            if (!th) return
            const contentState = (editor as any).contentState
            const cell = contentState.getBlock(th.id)
            const table = cell && contentState.closest(cell, 'table')
            if (!table) return
            event.preventDefault()
            event.stopPropagation()
            const cells = Array.from(th.parentElement!.children) as HTMLTableCellElement[]
            const element = th.closest('table') as HTMLTableElement
            // The page's width, which the widths are percents of (the figure is as wide as the page).
            const page = (element.parentElement as HTMLElement).clientWidth
            // Its widths if it has them; a table without, as wide as it is drawn (it used to be made as wide as the page,
            // every column with it), in whole percents.
            const kept = Array.isArray(table.widths) && table.widths.length === cells.length && (editor as any).options?.tableColumnWidths
            const start = kept ? table.widths.slice() : shares(cells.map(c => c.getBoundingClientRect().width),
                Math.min(100, Math.max(MIN_TABLE, element.getBoundingClientRect().width / page * 100)))
            lay(element, cells, start)
            drag = { table, cells, widths: start, start, x: event.clientX, page, index: cells.indexOf(th) }
        }
        const up = () => {
            if (!drag) return
            const { table, widths } = drag
            drag = null
            root.style.cursor = ''
            showGuide(null)
            const contentState = (editor as any).contentState
            table.widths = widths
            contentState.render()
            ;(editor as any).dispatchChange()
        }
        const away = () => { if (!drag) showGuide(null) }
        root.addEventListener('mousemove', move)
        root.addEventListener('mousedown', down, true)
        root.addEventListener('mouseleave', away)
        window.addEventListener('mouseup', up)
        window.addEventListener('scroll', away, true)
        return () => {
            root.removeEventListener('mousemove', move)
            root.removeEventListener('mousedown', down, true)
            root.removeEventListener('mouseleave', away)
            window.removeEventListener('mouseup', up)
            window.removeEventListener('scroll', away, true)
            guide.remove()
        }
    }, [editor])

    useEffect(() => {
        // Settings > Editor > Diagram renderer: Mermaid or Pele draws the Mermaid fences; the drawn ones are drawn again.
        if (editor) (window as any).__typedownSetMermaidRenderer?.(props.options?.mermaidRenderer)
    }, [editor, props.options?.mermaidRenderer])

    useEffect(() => {
        // Muya: 'dfm' = 4-space nested indentation, otherwise the number of spaces after the list marker (1-4).
        const value = props.options?.listIndentation
        applyOnce(editor, 'listIndentation', value, () => editor?.setListIndentation(value === 'dfm' ? 'dfm' : (parseInt(value, 10) || 1)))
    }, [editor, props.options?.listIndentation])

    useEffect(() => transport.addListener<{ slug: string }>('ScrollTo', ({ slug }) => {
        // The reader went somewhere: whatever still puts the page back where the load left it (settleScroll's hold and
        // its delayed second go) gives way, as to the reader's own move. Jumped to while a long document was still drawn,
        // the heading landed right, and the load's delayed go - held back by the drawing the jump finished - put the page
        // back at the top half a second later (300k: 88,648 px away, heading-jump-check).
        holdStopRef.current('jumped')
        // A heading in a closed <details> block: the block opened first (detailsCtrl), or there is nothing to scroll to.
        try {
            const contentState = (editor as any)?.contentState
            const heading = contentState?.getBlock(slug)
            if (heading) contentState.openDetailsAround(heading)
        } catch (err) {
            console.log(err)
        }
        // The caret to the heading too (after its marks), the keyboard left where it is: only scrolled, the caret stayed
        // where it was, and the editor taking the keyboard again (a click in it, Ctrl+A) went back to it - the page jumped
        // from the heading to where the reader had been (the user, 2026-11-24: 4509, then 8177, in hp88's log).
        if (!props.options?.readOnly) {
            try {
                const contentState = (editor as any)?.contentState
                const line = contentState?.getBlock(slug)?.children?.[0]
                if (line?.key) {
                    const offset = (/^ {0,3}#{1,6}[ \t]*/.exec(line.text || '')?.[0].length) ?? 0
                    contentState.cursor = { start: { key: line.key, offset }, end: { key: line.key, offset } }
                    contentState.setCursor()
                }
            } catch (err) {
                console.log(err)
            }
        }
        scrollToElement(`#${slug}`, OUTLINE_TOP)
        // A long document's blocks around the heading only guessed so far (drawn off screen: parser/render
        // predictHeights.js) predicted now, and the page put at the heading again: refined later, they moved it.
        try {
            const stateRender = (editor as any)?.contentState?.stateRender
            if (stateRender?.heights?.settleAround(slug, stateRender.container)) scrollToElement(`#${slug}`, OUTLINE_TOP)
        } catch (err) {
            console.log(err)
        }
        // The reader chose this heading, so this is the one the outline marks — also at the end of the
        // document, where the page cannot scroll far enough to bring it to the top and reading the top
        // would name the section before it.
        if (props.options?.readOnly && readingSlugRef.current !== slug) {
            readingSlugRef.current = slug
            jumpHoldRef.current = performance.now() + 300
            onOutlineCurrent(slug, { y: Math.round(window.scrollY), jump: true })
        }
    }), [editor, scrollToElement, props.options?.readOnly, onOutlineCurrent]);

    // Host -> editor: a heading dragged in the outline, its section moved (contentState/sectionMoveCtrl.js). The reply says
    // whether it was, and if not why, so the outline can go back as it was.
    useEffect(() => transport.addListener<{ from: string, to: string, where: string, token?: number }>('MoveSection', ({ from, to, where, token }) => {
        let result: { ok: boolean, reason?: string }
        try {
            result = (editor as any)?.contentState?.moveSection(from, to, where) ?? { ok: false, reason: 'noEditor' }
        } catch (err) {
            console.log(err)
            result = { ok: false, reason: 'failed' }
        }
        transport.postMessage('SectionMoved', { ...result, from, token })
    }), [editor]);

    // Host -> editor (File > Check Document, and before an export): the formulas and diagrams the page could not draw
    // (PlantUML switched off is one too: the export shows its note, not the diagram), each by its kind and the first line
    // of its source, which the host finds it by; and each heading's anchor and text, which a link's #fragment is matched
    // against as a click on the link matches it (the slug, the text, or both loosely - clickEvent scrollToAnchor).
    useEffect(() => transport.addListener<{ token: number }>('QueryNotDrawn', ({ token }) => {
        const found: Array<{ kind: string, source: string }> = []
        document.querySelectorAll('#ag-editor-id .ag-math-error, #ag-editor-id .ag-plantuml-off').forEach(element => {
            const figure = element.closest('figure') as HTMLElement | null
            const inline = element.previousElementSibling?.classList.contains('ag-math-text') ? element.previousElementSibling.textContent : null
            const code = figure?.querySelector('pre code, code')?.textContent ?? ''
            const source = (inline ?? code).split('\n').map(l => l.trim()).find(l => l.length > 0) ?? ''
            const kind = element.classList.contains('ag-plantuml-off') ? 'plantuml-off' : inline != null ? 'math' : (figure?.dataset.role || 'diagram')
            found.push({ kind, source })
        })
        const slugger = new Slugger()
        const headings: Array<{ slug: string, text: string }> = []
        for (const block of ((editor as any)?.contentState?.blocks ?? [])) {
            if (!/^h\d$/.test(block.type)) continue
            const text = block.children[0].text
            const plain = getHeadingPlainText(block.headingStyle === 'setext' ? text.trim() : text.replace(/^\s*#{1,6}\s{1,}/, '').trim())
            headings.push({ slug: slugger.slug(plain), text: plain })
        }
        transport.postMessage('NotDrawn', { token, found, headings })
    }), [editor]);

    useEffect(() => transport.addListener('UpdateParagraph', type => {
        if (optionsRef.current?.readOnly) return
        markEdited(shownRef)
        editor?.updateParagraph(type)
    }), [editor]);

    // Host -> editor: the selection as Markdown, as Copy as Markdown has it (a template's {{selection}}); nothing selected: ''.
    // `skipDone` (Put in Scratchpad): the done items in it left out, as Hide Done Items has them (the user, 2026-12-03:
    // copying and the rest keep them); `left` says how many were.
    useEffect(() => transport.addListener<{ token: number, skipDone?: boolean }>('QuerySelectionMarkdown', ({ token, skipDone }) => {
        let text = ''
        let left = 0
        try {
            const data = (editor as any)?.contentState?.getClipBoardData(skipDone ? { leaveOut: isDoneBlock } : undefined)
            text = data?.text ?? ''
            left = data?.left ?? 0
        } catch (e) { console.log(e) }
        transport.postMessage('SelectionMarkdown', { token, text, left })
    }), [editor]);

    useEffect(() => transport.addListener('InsertParagraph', pos => {
        if (optionsRef.current?.readOnly) return
        markEdited(shownRef)
        editor?.insertParagraph(pos, '', true)
    }), [editor]);

    useEffect(() => transport.addListener('DeleteParagraph', () => {
        if (optionsRef.current?.readOnly) return
        markEdited(shownRef)
        editor?.deleteParagraph()
    }), [editor]);

    useEffect(() => transport.addListener('Duplicate', () => {
        if (optionsRef.current?.readOnly) return
        markEdited(shownRef)
        editor?.duplicate()
    }), [editor]);

    useEffect(() => transport.addListener('Format', type => {
        if (optionsRef.current?.readOnly) return
        // A press with the caret alone changes no text (the format waits for what is typed): the document stays as
        // it came, its own source kept, and the letters typed next are told as typed (commandChangedNothing).
        if (editor?.format(type) !== 'pending') markEdited(shownRef)
        else commandChangedNothing()
    }), [editor]);

    useEffect(() => transport.addListener('DeleteSelection', () => {
        if (optionsRef.current?.readOnly) return
        markEdited(shownRef)
        editor?.delete()
    }), [editor]);

    useEffect(() => transport.addListener('SelectAll', () => {
        // Reading mode: the page is not editable and never has the focus Muya's select-all asks for, so it
        // selected nothing (and a copy after it copied nothing). The whole document is selected as text instead.
        if (optionsRef.current?.readOnly) {
            selectDocument(editor?.container)
            return
        }
        // Selecting moves nothing on the screen. A step's selection ending in an item folded away by Hide Done Items (of no
        // height) had the page go to show it: the text jumped (the user, trial 1.4.3.6); a word processor's select-all
        // does not scroll either.
        const x = window.scrollX, y = window.scrollY
        editor?.selectAll(!!optionsRef.current?.selectAllInSteps)
        window.scrollTo(x, y)
        requestAnimationFrame(() => { if (window.scrollY !== y || window.scrollX !== x) window.scrollTo(x, y) })
    }), [editor]);

    useEffect(() => transport.addListener<any>('Copy', arg => {
        editor?.clipboard.copy(arg)
    }), [editor]);

    // The menu's Copy table (ContentState.copyTableAtMenu): the table right-clicked as its copy button copies it.
    useEffect(() => transport.addListener<any>('CopyTable', () => {
        (editor as any)?.contentState.copyTableAtMenu()
    }), [editor]);

    // The menu's Copy table as: the table (or the cells) right-clicked, as plain text, CSV or TSV (services/tableCopy).
    useEffect(() => transport.addListener<{ format: TableFormat }>('CopyTableAs', ({ format }) => {
        const contentState = (editor as any)?.contentState
        if (!contentState || !TABLE_FORMATS.includes(format)) return
        const kept = contentState.contextMenuObject?.table ?? visualTableTarget(contentState, contentState.contextMenuTarget ?? null)
        const text = kept && visualTableText(contentState, kept, format)
        if (text != null) putTableText(text, format)
    }), [editor]);

    // The menu's items for the object right-clicked (ContextMenuTarget below): done on that element, as its own button or
    // Ctrl+click does it.
    useEffect(() => transport.addListener<{ action: string }>('ContextMenuAction', ({ action }) => {
        const contentState = (editor as any)?.contentState
        const kept = contentState?.contextMenuObject
        if (!editor || !kept) return
        if (action === 'reviewAccept' || action === 'reviewReject' || action === 'reviewAcceptSource') {
            if (kept.review) actOnRevision(kept.review, action === 'reviewAccept' ? 'accept' : action === 'reviewReject' ? 'reject' : 'acceptSource')
        } else if (action === 'reviewAcceptSelection' || action === 'reviewRejectSelection') {
            // The revisions that were in the selection as the right button went down (the user's 90).
            if (kept.reviewSelection?.length) actOnRevisions(kept.reviewSelection, action === 'reviewAcceptSelection' ? 'accept' : 'reject')
        } else if (action === 'copyCode') {
            const pre = kept.pre && document.getElementById(kept.pre)
            if (pre) contentState.copyCodeBlock({ target: pre })
        } else if (action === 'fitColumns') {
            // Fit columns to content: the table's widths gone, laid out by its content again (and written without them).
            const figure = kept.figure && contentState.getBlock(kept.figure)
            const table = figure?.children?.[0]
            if (table && table.widths) {
                delete table.widths
                contentState.render()
                editor.dispatchChange()
            }
        } else if (action === 'copyBlock') {
            const figure = kept.figure && document.getElementById(kept.figure)
            if (figure) contentState.copyBlockToClipboard(figure, figure.querySelector(':scope > .ag-diagram-copy'))
        } else if (action === 'openLink' || action === 'removeLink' || action === 'editLink') {
            // As a click does it (services/linkActions): opening wants the address only, removing and editing the link's place.
            const link = kept.link
            if (!link) return
            if (action === 'openLink') followLink(editor, link.href)
            else if (action === 'editLink') editLink(contentState, link)
            else removeLink(contentState, link)
        }
    }), [editor]);

    // What a right-click is on, told the host as the button goes down: the host opens its context menu as the button
    // comes up, before the caret the click moved has been reported (SelectionChange), and its Copy table shows by this
    // (EditorViewModel.ContextMenuInTable). The page keeps the element for Copy table (ContentState.copyTableAtMenu).
    useEffect(() => {
        if (!editor) return
        let rightDown = 0
        const down = (event: MouseEvent) => {
            if (event.button !== 2) return
            rightDown = Date.now()
            report(event.target as Element | null)
        }
        // The keyboard's menu key or Shift+F10 (the 2026-11-11 menu report; XM09): a contextmenu with no right button
        // down before it. The host opens its menu only for a right-click; told here, it opens it at the caret, the caret's
        // element taken as what the menu is for.
        const keyboardMenu = (event: MouseEvent) => {
            if (Date.now() - rightDown < 1000) return
            // Source mode (and a plain text file): CodeMirror's caret, in its hidden text box - no selection to read.
            const cmHost = (document.activeElement as Element | null)?.closest?.('.CodeMirror') as any
            if (cmHost?.CodeMirror) {
                event.preventDefault()
                const at = cmHost.CodeMirror.cursorCoords(true, 'window')
                transport.postMessage('KeyboardContextMenu', { x: Math.round(at.left), y: Math.round(at.bottom) })
                return
            }
            const selection = window.getSelection()
            const node = selection && selection.rangeCount ? selection.getRangeAt(0).startContainer : null
            const target = (node && (node.nodeType === 1 ? node : node.parentElement)) as Element | null
            if (!target || !target.closest('#ag-editor-id')) return
            event.preventDefault()
            report(target)
            const range = selection!.getRangeAt(0).cloneRange()
            range.collapse(true)
            let rect = range.getBoundingClientRect()
            if (!rect.height) rect = target.getBoundingClientRect()
            transport.postMessage('KeyboardContextMenu', { x: Math.round(rect.left), y: Math.round(rect.bottom) })
        }
        const report = (target: Element | null) => {
            const contentState = (editor as any).contentState
            if (contentState) contentState.contextMenuTarget = target
            // What the menu's items act on, kept by what stays: the right-click moves the caret and the block it is in is
            // drawn again, the element under the pointer with it - kept as an element, the item found it gone and did nothing.
            if (contentState) {
                const a = target?.closest?.('#ag-editor-id a[href]') as HTMLElement | null
                const span = a?.closest('span[id].ag-paragraph')
                contentState.contextMenuObject = {
                    link: a && span ? { key: span.id, start: Number(a.dataset.start), end: Number(a.dataset.end), raw: a.dataset.raw || '', href: a.getAttribute('href') || '' } : null,
                    pre: (target?.closest?.('#ag-editor-id pre[data-role]') as HTMLElement | null)?.id || null,
                    figure: (target?.closest?.('#ag-editor-id figure[data-role]') as HTMLElement | null)?.id || null,
                    review: reviewAtTarget(target)?.revision || null,
                    // Review mode: the revisions in the selection, taken now (the right-click may move the caret).
                    reviewSelection: reviewActive() ? revisionsSelected() : [],
                    // Copy table as / Copy selected cells as (services/tableCopy): the table and the cells, taken now -
                    // the right-click moves the caret and with it the text selection.
                    table: target?.closest?.('#ag-editor-id figure[data-role="TABLE"]') ? visualTableTarget(contentState, target) : null,
                }
            }
            // The object under the pointer, for the menu's own items (the 2026-11-11 menu report): a link's address, a code
            // block (not a diagram's or a formula's source), a display formula or a diagram (their copy button's copy).
            const link = target?.closest?.('#ag-editor-id a[href]') as HTMLAnchorElement | null
            const figure = target?.closest?.('#ag-editor-id figure[data-role]') as HTMLElement | null
            const role = figure?.dataset?.role || ''
            const found = {
                table: !!target?.closest?.('#ag-editor-id figure[data-role="TABLE"]'),
                // Cells selected in that table (a range Copy table as copies instead of the whole table); 0: none.
                tableCells: (contentState?.contextMenuObject?.table?.cells as number | undefined) ?? 0,
                link: link ? link.getAttribute('href') : null,
                code: !figure && !!target?.closest?.('#ag-editor-id pre[data-role="fencecode"], #ag-editor-id pre[data-role="indentcode"]'),
                block: role === 'MULTIPLEMATH' ? 'math' : /^(MERMAID|FLOWCHART|SEQUENCE|PLANTUML|VEGA-LITE)$/.test(role) ? 'diagram' : null,
                // Review mode: the revision under the pointer, and whether it is a deleted block drawn where it was.
                review: reviewAtTarget(target),
            };
            (window as any).__typedownContextMenuTarget = found
            transport.postMessage('ContextMenuTarget', found)
        }
        document.addEventListener('mousedown', down, true)
        document.addEventListener('contextmenu', keyboardMenu, true)
        return () => {
            document.removeEventListener('mousedown', down, true)
            document.removeEventListener('contextmenu', keyboardMenu, true)
        }
    }, [editor]);

    useEffect(() => transport.addListener<any>('Cut', arg => {
        if (optionsRef.current?.readOnly) return
        markEdited(shownRef)
        editor?.clipboard.cut(arg)
    }), [editor]);

    useEffect(() => transport.addListener<any>('Paste', arg => {
        if (optionsRef.current?.readOnly) {
            // Reading mode takes no paste, but New from Clipboard's into the new document it made (intoNew): it stayed
            // empty (the user, 2026-11-14). Muya draws a paste again around the caret's block, which reading mode has
            // none of (getActiveBlocks), and threw: the paste made as in editing, the document drawn for reading after.
            if (!arg?.intoNew || !editor) return
            markEdited(shownRef)
            const options = (editor as any).options
            options.readOnly = false
            Promise.resolve((editor as any).contentState.pasteHandler(arg.type, arg.text ?? '', arg.html ?? ''))
                .catch((err: unknown) => console.log('paste failed', err))
                .finally(() => {
                    options.readOnly = !!optionsRef.current?.readOnly
                    ;(editor as any).contentState.render(false, true)
                })
            return
        }
        markEdited(shownRef)
        editor?.clipboard.paste(arg)
    }), [editor]);

    // Text typed while this document was on its way (services/inputHold.ts), in at the caret as a plain paste is: Enter
    // a new paragraph.
    useEffect(() => transport.addListener<{ text: string, done: () => void }>('InsertTyped', ({ text, done }) => {
        if (!editor || optionsRef.current?.readOnly) { done(); return }
        markEdited(shownRef)
        const paragraphs = text.replace(/\r\n?/g, '\n').replace(/\n/g, '\n\n')
        Promise.resolve((editor as any).contentState.pasteHandler('normal', paragraphs, ''))
            .catch((err: unknown) => console.log('typed text could not go in', err))
            .finally(() => { (editor as any).flushContentChange?.(); done() })
    }), [editor]);

    // Whether a load is still putting the page back where the document was left (settleScroll's hold): the focus given
    // back then must not scroll to the caret (a tab switched back to, read past its caret: the page showed the caret's
    // place for a frame before the hold put it back - 9,000 px on w10, HJ01).
    const loadHoldingRef = useRef(false)
    useEffect(() => transport.addListener('TakeKeyboard', () => { if (editor) restoreEditorFocus(editor, loadHoldingRef.current) }), [editor]);

    useEffect(() => transport.addListener<string>('InsertTable', arg => {
        if (optionsRef.current?.readOnly) return
        markEdited(shownRef)
        editor?.createTable(arg)
    }), [editor]);

    useEffect(() => transport.addListener<string>('InsertImage', arg => {
        if (optionsRef.current?.readOnly) return
        markEdited(shownRef)
        editor?.insertImage(arg)
    }), [editor]);

    useEffect(() => transport.addListener<{ src: string, alt?: string, title?: string }[]>('InsertImages', arg => {
        if (optionsRef.current?.readOnly) return
        markEdited(shownRef)
        editor?.insertImages(arg)
    }), [editor]);

    // The find bar sends a search for every letter typed: those that came while the page was busy are one search, the last
    // (on a long document each was a search of the whole text and, for a match not drawn yet, the drawing started again
    // there - LT01). A step to the next match, a replace or the bar closing does the search waiting first.
    const pendingSearchRef = useRef<{ timer: number, run: () => void } | null>(null)
    const runPendingSearch = useCallback(() => {
        const pending = pendingSearchRef.current
        if (!pending) return
        pendingSearchRef.current = null
        window.clearTimeout(pending.timer)
        pending.run()
    }, [])
    useEffect(() => () => { runPendingSearch() }, [runPendingSearch])

    // For the checks (LT01 reads it after its search): when each search message came, how long the page took over it, and
    // how many matches it found - whether a slow search is the page's or the messages', on a machine one cannot watch.
    const noteSearch = useCallback((name: string, came: number) => {
        const log = ((window as any).__typedownSearchLog ||= []) as any[]
        log.push({ name, came: Math.round(came), ms: Math.round(performance.now() - came), matches: (editor as any)?.contentState?.searchMatches?.matches?.length ?? null, pending: !!(editor as any)?.renderPending })
        if (log.length > 60) log.splice(0, log.length - 60)
    }, [editor])

    useEffect(() => transport.addListener<{ value: string, opt: unknown }>('Search', (arg) => {
        const came = performance.now()
        findHoldRef.current()
        noteSearch('Search came', came)
        if (arg && typeof arg === 'object') fromMessageRef.current.add(arg)
        lastSearchRef.current = arg
        // Searched here, not only through the state the bar's text is kept in: through it alone the search came after a
        // Find that followed it at once, and the step went to the next match of the search before.
        const run = () => {
            const started = performance.now()
            search(arg)
            noteSearch('Search', started)
            props.onSearchArgChange(arg)
            setTimeout(() => scrollToElementIfInvisible('.ag-highlight'), 0)
        }
        const pending = pendingSearchRef.current
        if (pending) {
            pending.run = run
            return
        }
        const entry = { timer: 0, run }
        entry.timer = window.setTimeout(() => { if (pendingSearchRef.current === entry) { pendingSearchRef.current = null; entry.run() } }, 0)
        pendingSearchRef.current = entry
    }), [editor, props, scrollToElementIfInvisible, search, noteSearch]);

    // After a step to a match (Find), the match's block is kept in the window while the rest of a long document is drawn
    // around it, until the reader moves the page or does anything else, a new search comes, or 3 s: w10, LT01, one run in
    // three, Enter on a word near the end found it (one match), and its block never came into the window in 30 s. If
    // something takes it out, it is put back, and what had just scrolled the page is told to the host's log (FindHold).
    const findHoldRef = useRef<() => void>(() => { })
    const holdMatchInWindow = useCallback(() => {
        findHoldRef.current()
        const mark = document.querySelector('#ag-editor-id .ag-highlight')
        const block = mark?.closest('#ag-editor-id > *') as HTMLElement | null
        if (!block) return
        const key = block.id
        let over = false
        let told = false
        // Anything the host asks for but these may move the page itself (the outline's jump, its scroll bar dragged).
        const quiet = new Set(['FlushContent', 'QueryNormalization', 'QueryEditorStyle', 'AwaitPresentation', 'QuerySelectionMarkdown', 'Find', 'Search', 'FindActivate', 'FindResultsOpen', 'SearchScope'])
        const hostMessage = (name: string) => { if (!quiet.has(name) && !name.startsWith('invoke_')) stop() }
        const stop = () => {
            over = true
            for (const e of GIVE_WAY) window.removeEventListener(e, stop, true)
            beforeHostMessage.delete(hostMessage)
        }
        for (const e of GIVE_WAY) window.addEventListener(e, stop, { capture: true, passive: true })
        beforeHostMessage.add(hostMessage)
        findHoldRef.current = stop
        const startedAt = performance.now()
        const tick = () => {
            if (over) return
            if (performance.now() - startedAt > 3000) return stop()
            const element = document.getElementById(key)
            if (!element) return stop()
            const r = element.getBoundingClientRect()
            if (r.bottom <= 0 || r.top >= window.innerHeight) {
                const writers = recentScrolls(1000)
                const from = window.scrollY
                const now = element.querySelector('.ag-highlight') || element
                window.scrollBy(0, toStandard(now.getBoundingClientRect().top))
                noteScroll('find hold', from)
                if (!told) {
                    told = true
                    transport.postMessage('FindHold', { ms: Math.round(performance.now() - startedAt), top: Math.round(r.top), bottom: Math.round(r.bottom), y: Math.round(from), to: Math.round(window.scrollY), drawing: !!(editor as any)?.renderPending, writers })
                }
            }
            requestAnimationFrame(tick)
        }
        requestAnimationFrame(tick)
    }, [editor])

    useEffect(() => transport.addListener<{ action: string }>('Find', ({ action }) => {
        const came = performance.now()
        runPendingSearch()
        // The matches stepped through are those of the text in the bar: searched again first if anything else was
        // searched since (an option changed, a search done for the host's own reasons).
        const last = lastSearchRef.current
        const matches = (editor as any)?.contentState?.searchMatches
        if (last?.value && matches && matches.value !== last.value) search(last)
        editor?.find(action)
        // Into the window now, in the frame the match is drawn in (a long document's match not drawn before is drawn by
        // the step itself, ContentState.renderSearch), not a task later behind the drawing's next slice.
        scrollToElementIfInvisible('.ag-highlight')
        holdMatchInWindow()
        noteSearch('Find', came)
        noteFindChange()
    }), [editor, scrollToElementIfInvisible, runPendingSearch, noteSearch, search, holdMatchInWindow]);

    // The find bar's results list (services/findResults): the matches of the bar's search as they are in the document's
    // model - previews from the blocks' text, never from what is drawn (a long document is drawn a part at a time) - and an
    // entry chosen there selected as a step to it would go (Find), drawn first where it is not drawn yet.
    useEffect(() => {
        if (!editor) return
        const contentState = (editor as any).contentState
        let blocks = new Map<string, any>()
        const off = setFindProvider({
            begin: () => {
                blocks = new Map()
                const travel = (list: any[]) => { for (const b of list) { blocks.set(b.key, b); if (b.children?.length) travel(b.children) } }
                travel(contentState.blocks)
            },
            state: () => {
                const { matches, index } = contentState.searchMatches
                return { total: matches.length, index: matches.length ? index : -1 }
            },
            preview: (i: number) => {
                const m = contentState.searchMatches.matches[i]
                const block = m && blocks.get(m.key)
                if (!block || typeof block.text !== 'string') return { text: m?.match ?? '', start: 0, end: (m?.match ?? '').length }
                const type = block.functionType
                const raw = type === 'codeContent' || type === 'languageInput' || type === 'footnoteInput' || type === 'thematicBreakLine'
                return previewOf(block.text, m.start, m.end, { raw, heading: type === 'atxLine' })
            },
            token: (i: number) => contentState.searchMatches.matches[i],
            activate: (i: number, token: any) => {
                runPendingSearch()
                const last = lastSearchRef.current
                if (last?.value && contentState.searchMatches.value !== last.value) search(last)
                const { matches } = contentState.searchMatches
                let k = token ? matches.indexOf(token) : -1
                if (k < 0 && token) k = matches.findIndex((m: any) => m.key === token.key && m.start === token.start)
                if (k < 0) k = i
                if (!(k >= 0 && k < matches.length)) return
                const came = performance.now()
                // Selected in visual mode; reading mode has no caret: there it is put in the window and marked only.
                editor.selectMatch(k, !optionsRef.current?.readOnly)
                scrollToElementIfInvisible('.ag-highlight')
                holdMatchInWindow()
                noteSearch('FindActivate', came)
                noteFindChange()
            }
        })
        return off
    }, [editor, runPendingSearch, search, scrollToElementIfInvisible, holdMatchInWindow, noteSearch])

    // An edit while the results list is open: the matches found again once the typing stops (not during a composition),
    // the caret left where it is (Muya.refreshSearch).
    useEffect(() => {
        if (!editor) return
        let timer = 0
        const refresh = () => {
            timer = 0
            if (!findResultsOpen()) return
            if ((editor as any).keyboard?.isComposed) { timer = window.setTimeout(refresh, FIND_EDIT_REFRESH_MS); return }
            if ((editor as any).refreshSearch()) noteFindChange()
        }
        const off = editor.on('contentChange', () => {
            if (!findResultsOpen()) return
            window.clearTimeout(timer)
            timer = window.setTimeout(refresh, FIND_EDIT_REFRESH_MS)
        })
        return () => { window.clearTimeout(timer); if (typeof off === 'function') off() }
    }, [editor])

    useEffect(() => transport.addListener<{ value: string, opt: unknown }>('Replace', ({ value, opt }) => {
        // Review mode's original view shown over the text: it is held, nothing replaced in it unseen.
        if (reviewHoldsText()) return
        runPendingSearch()
        markEdited(shownRef)
        editor?.replace(value, opt)
        noteFindChange()
    }), [editor, scrollToElement, runPendingSearch]);

    useEffect(() => {
        setMarginTop(currentMarginTop => {
            const newMarginTop = { 0: 0, 1: 50, 2: 90 }[props.searchOpen] ?? 0;
            relativeScroll(newMarginTop - currentMarginTop)
            return newMarginTop;
        })
    }, [props.searchOpen, relativeScroll])

    // The find bar's "In selection only" (FloatViewModel.SearchInSelection; ContentState.setFindScope). `fresh`: the bar was
    // just opened - the selection now is the reader's (the range taken if on, kept for the toggle otherwise). On: the
    // selection, unless it is only the match the bar selected, else the one the bar was opened on; none: the bar is told it
    // is off. The range drawn with a faint background (services/pageHighlights); the host searches again.
    const openedOnRef = useRef<Span | null>(null)
    const drawScope = useCallback(() => {
        const contentState = (editor as any)?.contentState
        setHighlight('tl-find-scope', contentState?.findScope ? () => {
            // Its ends moved with any edit since (the reader typing, a replace).
            const scope = contentState.adjustFindScope()
            return scope ? [{ start: scope.start, end: scope.end }] : null
        } : null)
    }, [editor])
    useEffect(() => transport.addListener<{ on: boolean, fresh?: boolean }>('SearchScope', ({ on, fresh }) => {
        if (!editor) return
        const contentState = (editor as any).contentState
        const { start, end } = contentState.cursor || {}
        const selected: Span | null = start && end && !(start.key === end.key && start.offset === end.offset)
            ? { start: { key: start.key, offset: start.offset }, end: { key: end.key, offset: end.offset } } : null
        if (fresh) openedOnRef.current = selected
        let range: Span | null = null
        if (on) {
            const { matches, index } = contentState.searchMatches
            const chosen = matches[index]
            const isMatch = !!selected && !!chosen && selected.start.key === chosen.key && selected.end.key === chosen.key
                && selected.start.offset === chosen.start && selected.end.offset === chosen.end
            range = selected && !isMatch ? selected : openedOnRef.current
        }
        const held = contentState.setFindScope(range)
        drawScope()
        transport.postMessage('SearchScopeState', { on: held })
    }), [editor, drawScope]);
    // The range gone with the text it was in (ContentState.adjustFindScope), or with this editor: the bar is told.
    useEffect(() => {
        if (!editor) return
        const lost = () => { drawScope(); transport.postMessage('SearchScopeState', { on: false }) }
        editor.on('find-scope-lost', lost)
        return () => {
            editor.off('find-scope-lost', lost)
            const contentState = (editor as any).contentState
            if (contentState?.findScope) {
                contentState.setFindScope(null)
                setHighlight('tl-find-scope', null)
                transport.postMessage('SearchScopeState', { on: false })
            }
        }
    }, [editor, drawScope]);

    // Ctrl+D (components/Muya/multiSelect.ts): the places with the same text selected one after another, typing into each.
    // Ended when the host puts other text in (a load, an undo or a redo).
    const multiRef = useRef<MultiSelect | null>(null)
    useEffect(() => {
        if (!editor) return
        const multi = installMultiSelect(editor, () => !!optionsRef.current?.readOnly)
        multiRef.current = multi
        return () => {
            multi.dispose()
            if (multiRef.current === multi) multiRef.current = null
        }
    }, [editor]);
    useEffect(() => { multiRef.current?.end() }, [props.contentVersion]);

    // Alt+Up/Down moves the caret's block, Shift+Alt+Up/Down copies it (ContentState.moveBlocks, copyBlocks), as source
    // mode does with lines (F12). Review mode's Alt+Up/Down (next, previous revision) is taken first, on the window, while
    // the revisions are shown. The key is the editor's even where nothing moves (the first block): the caret stays.
    useEffect(() => {
        if (!editor) return
        const onKey = (e: KeyboardEvent) => {
            if (!e.altKey || e.ctrlKey || e.metaKey || (e.key !== 'ArrowUp' && e.key !== 'ArrowDown')) return
            if (e.isComposing || optionsRef.current?.readOnly) return
            const container = editor.container as HTMLElement
            if (!container || !(e.target instanceof Node) || !container.contains(e.target)) return
            e.preventDefault()
            e.stopPropagation()
            const contentState = (editor as any).contentState
            try {
                if (e.shiftKey) contentState.copyBlocks(e.key === 'ArrowDown')
                else contentState.moveBlocks(e.key === 'ArrowDown')
            } catch (err) { console.log(err) }
        }
        document.addEventListener('keydown', onKey, true)
        return () => document.removeEventListener('keydown', onKey, true)
    }, [editor]);

    useEffect(() => transport.addListener<{ open: number }>('SearchOpenChange', ({ open }) => {
        runPendingSearch()
        if (open == 0 && editor) {
            const { contentState } = editor as any;
            contentState.setFindScope(null)
            openedOnRef.current = null
            drawScope()
            const before = contentState.searchKeys();
            contentState.setCursorToHighlight();
            contentState.searchMatches.matches = [];
            // The blocks that had marks drawn again, not the whole document (ContentState.renderSearch).
            contentState.renderSearch(before, true);
            props.onSearchArgChange(undefined)
            lastSearchRef.current = undefined
            sessionRef.current.clear()
            noteFindChange()
            // Back from the search with the keyboard in the page: the editor has it, not the body.
            if (document.hasFocus()) restoreEditorFocus(editor, loadHoldingRef.current)
        }
    }), [editor, props, relativeScroll, runPendingSearch, drawScope]);

    useEffect(() => transport.addListener<Record<string, unknown>>('SettingsChanged', (newOptions) => {
        for (const name in newOptions) {
            const value = newOptions[name];
            if (name == 'focusMode') {
                editor?.setFocusMode(value)
            } else if (name == 'typewriter') {
                value && scrollToCursor()
            }
        }
    }), [editor, scrollToCursor]);

    // What the last contentChange reported, so the outline can be re-sent with a different current heading
    // without the document having changed. The heading elements are looked up once per document.

    // The outline used to follow the page here in reading mode, where there is no caret for it to follow.
    // It was taken out: it reported the heading it had scrolled to through StateChange, the same message
    // the host reads `cur` from to decide where to scroll — so the page scrolled, reported a heading, was
    // scrolled to it and reported again, with nobody touching it. The outline flickered and collapsed as
    // the host rebuilt it, text could not be dragged because the selection died on every render, and it
    // ended in a crash.
    //
    // Following the page is worth having, but not on the channel the host uses to move the page. It needs a
    // message of its own that only ever sets the highlight. Until then the highlight stays on the caret,
    // which in reading mode means it stays where the caret was left.

    // Reading mode has no caret, so the outline has nothing to follow. Anchor it to the page instead: the
    // section being read is the one whose heading has passed the top of the window. The headings are the
    // top-level h1..h6 of the document and their element id is the slug the outline uses, so this needs
    // nothing from the host and reports nothing but a slug.
    useEffect(() => {
        if (!editor || !props.options?.readOnly) return
        let frame = 0
        let retries = 60
        const anchor = () => {
            frame = 0
            if (performance.now() < jumpHoldRef.current) return
            const root = editor.container?.querySelector?.('#ag-editor-id') || document.getElementById('ag-editor-id')
            const heads = root ? Array.from(root.querySelectorAll(':scope > h1, :scope > h2, :scope > h3, :scope > h4, :scope > h5, :scope > h6')) as HTMLElement[] : []
            if (!heads.length) return
            // Every position read in one pass, before looking at any of them. A binary search reading one
            // rectangle at a time was asking the browser where things are while the page was still moving —
            // each comparison saw a different scroll position, so "the tops only increase" stopped being
            // true and the answer landed anywhere: scrolling down reported headings from further up.
            const tops = heads.map(h => h.getBoundingClientRect().top)
            // Only a finished layout is worth reading. While the document is still being laid out the
            // headings that have no box yet all sit at zero, which reads as "already scrolled past", and the
            // outline was seen to jump to the last heading, then the fifth, then the right one — all in the
            // first tenth of a second after opening. Positions in document order are what a real layout has.
            // An unfinished one is looked at again next frame, for a while: giving up on it left the
            // outline pointing at a place the page had merely passed through on its way somewhere else.
            for (let i = 1; i < tops.length; i++) if (tops[i] <= tops[i - 1]) {
                if (retries-- > 0) frame = requestAnimationFrame(anchor)
                return
            }
            retries = 60
            // A heading counts as reached once it is where a jump would have put it, not only once it has
            // gone past the edge: the two have to agree, or a chosen heading is marked as the one before.
            let found = -1
            for (let i = 0; i < tops.length; i++) { if (tops[i] <= OUTLINE_TOP + 1) found = i; else break }
            const chosen = found >= 0 ? found : 0
            const slug = heads[chosen].id
            if (!slug || slug === readingSlugRef.current) return
            readingSlugRef.current = slug
            // The position goes with it: in the log the heading can then be checked against where the page
            // actually was, which is the only way to tell a wrong answer from a document that simply moved.
            props.onOutlineCurrent(slug, { y: Math.round(window.scrollY), index: chosen, of: heads.length, top: Math.round(tops[chosen]) })
        }
        const onScroll = () => { if (!frame) frame = requestAnimationFrame(anchor) }
        window.addEventListener('scroll', onScroll, { passive: true })
        // Headings also move under a page that has not scrolled: diagrams and images finish rendering
        // and everything below them shifts. The document's height changes with it, and that is watched
        // too — the outline was left on the heading that had been at the top before the diagrams came in.
        const root = editor.container?.querySelector?.('#ag-editor-id') || document.getElementById('ag-editor-id')
        const sizes = typeof ResizeObserver === 'function' && root ? new ResizeObserver(onScroll) : null
        if (root) sizes?.observe(root)
        // A tab switch to or from a kept document swaps the root element (Muya.takeDocument): the one shown is watched.
        const offRoot = editor.on('rootChange', (next: Element) => { if (sizes) { sizes.disconnect(); sizes.observe(next) } })
        frame = requestAnimationFrame(anchor)
        return () => {
            window.removeEventListener('scroll', onScroll)
            offRoot()
            sizes?.disconnect()
            if (frame) cancelAnimationFrame(frame)
            readingSlugRef.current = null
        }
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [editor, props.options?.readOnly, props.contentVersion])

    const lastRenderedThemeRef = useRef<string | undefined>(window.actualTheme);
    useEffect(() => transport.addListener('ThemeChanged', () => {
        if (editor) {
            // Defer so the theme service's listener has updated window.actualTheme first. A full re-render is only
            // needed to recolor mermaid diagrams, and only when the theme really changed (the host also posts
            // ThemeChanged right after startup, which would otherwise re-render the whole document a second time).
            setTimeout(() => {
                const theme = window.actualTheme
                if (theme === lastRenderedThemeRef.current) return
                lastRenderedThemeRef.current = theme
                const { contentState } = editor as any
                const hasMermaid = (blocks: any[]): boolean => blocks.some(b => b.functionType === 'mermaid' || (b.children?.length && hasMermaid(b.children)))
                if (hasMermaid(contentState.getBlocks()))
                    contentState.render(true)
            }, 0)
        }
    }), [editor]);

    // Pictures drawn failed are tried again when a document is loaded (the same text is not drawn again) and when the
    // window gets the focus back - the file may have been saved there meanwhile (image-retry-check.js; IM01 after JT03:
    // the showcase opened without its pictures first, then with them).
    useEffect(() => {
        if (!editor) return
        const retry = () => { try { (editor as any).retryFailedImages?.() } catch (err) { console.log(err) } }
        let timer = 0
        const soon = () => { clearTimeout(timer); timer = window.setTimeout(retry, 1200) }
        const off = transport.addListener('LoadFile', soon)
        window.addEventListener('focus', retry)
        return () => { clearTimeout(timer); off?.(); window.removeEventListener('focus', retry) }
    }, [editor]);

    useEffect(() => editor?.on('selectionChange', (selection: any) => {
        const menuState = createApplicationMenuState(selection)
        const selectionText = window.getSelection()?.toString();
        // Only what the host reads (EditorViewModel.OnSelectionChange, ImageItem): the ends' keys and offsets and the
        // picture chosen. The selection itself holds the blocks, children and all - a 400-row table's every cell for each
        // arrow key (some 800,000 characters; the host's UI thread spent 106 ms a key parsing them, the review's P1), a
        // line with a picture written into it as base64 its megabytes (selection-message-check.js).
        const end = (e: any) => e ? { key: e.key, offset: e.offset } : e
        // The picture's src once (its attrs hold it again; the menu reads src, alt and title).
        const image = selection?.selectedImage
        const selectedImage = image && { key: image.key, token: { type: image.token?.type, src: image.token?.src, alt: image.token?.alt, title: image.token?.title } }
        const told = { start: end(selection?.start), end: end(selection?.end), selectedImage }
        transport.postMessage('SelectionChange', { selection: told, menuState, selectionText });
        // Only a caret the reader moved is worth following. A load reports a selection too, through two
        // timers, which on a long document fire a good while after the page has been put where the
        // document was left — and following that "movement" took the page to wherever the caret had been
        // remembered, the top of the document as often as not. That was the jump to the top after a tab
        // switch, and in reading mode there is no caret to follow at all.
        // And only a caret that actually moved. Muya reports a selection change on every key-up, modifier
        // keys included, so releasing Ctrl after Ctrl+clicking an anchor link reported the unmoved caret —
        // now above the window, since the page had just gone to the anchor — and the rule below scrolled
        // straight back up to it. The link "did nothing". Same for Ctrl+wheel after scrolling away.
        const at = `${selection?.start?.key}:${selection?.start?.offset}:${selection?.end?.key}:${selection?.end?.offset}`
        const moved = at !== lastSelectionRef.current
        lastSelectionRef.current = at
        if (selection?.fromLoad || props.options?.readOnly || !moved) return
        const { y } = selection.cursorCoords
        // Typewriter mode centres the caret line.
        // (Not after a drag to select, which would take the page back to the selection's start.)
        const dragged = putByPointer() && !window.getSelection()?.isCollapsed
        if (props.options?.typewriter) {
            if (!dragged) relativeScroll(y - window.innerHeight / 2 + 136);
        } else if (putByPointer()) {
            // Put by a click, or a drag to select: where it is.
        } else if (window.innerHeight - y < 100) {
            relativeScroll(y - window.innerHeight + 100);
        } else if (y < 100 && window.scrollY > 0) {
            // Keep the caret visible when it moves above the viewport (Up arrow / Page Up), upstream #51.
            relativeScroll(y - 100);
        }
    }), [editor, props.options?.typewriter, props.options?.readOnly, relativeScroll])

    useEffect(() => editor?.on('selectionFormats', (formats: any) => {
        const fotmats_simple = formats.map((e: any) => ({ type: e.type, tag: e.tag }));
        transport.postMessage('SelectionFormats', { formats: fotmats_simple });
    }), [editor])

    // Past this many blocks the browser is told it may skip laying out what is off screen (see the
    // .ag-long-document rule). Below it the bookkeeping costs more than it saves.
    const longDocumentBlocks = 6000

    // The class has to be on the element before the first render, or the browser lays the whole document out
    // once and then has to take it apart again — which costs more than it saves. Before the document is
    // parsed the only measure available is its length; afterwards the block count corrects it.
    // Raised from forty thousand: while the blocks off screen are unlaid out the page can only guess its own
    // height, and the scrollbar is drawn from that guess — the thumb ends up too small and the document runs
    // away from the pointer. Documents this side of three hundred thousand characters open in about a second
    // and type in under twenty milliseconds anyway, so they keep an exact scrollbar instead.
    const longDocumentChars = 300000
    // Kept by its length once drawn whole too (see markLongDocument).
    const keepLongDocumentChars = 1000000

    const markLongDocument = useCallback((markdown?: string, keptBlocks?: number) => {
        // On the wrapper, not on the editor element itself: rendering patches that element and would strip a
        // class it does not know about.
        const root = document.getElementById('editor')
        if (!root) return
        // By its length when the document comes in; after that by its blocks, and by its length too while it is still
        // drawn a part at a time: by the blocks alone, a 1.5 MB document of 3000 blocks lost the class on its first
        // report and was laid out whole after every part drawn, half a second each and growing, for minutes (a tab
        // closed meanwhile waited for them). Once drawn the blocks alone again: kept by its length, a document switched
        // back to was laid out from the stand-ins' 50 px and moved as the real heights came in (JU01).
        const blocks = (editor as any)?.contentState?.blocks?.length ?? 0
        const drawing = !!(editor as any)?.contentState?.stateRender?.progressive
        // A very long one keeps it once drawn too: taken off, the whole page was laid out at once (1.5 MB of HTML-heavy
        // blocks: the page stood still for 10 s as the drawing ended), and every scroll and keystroke after laid out
        // more than the class saves. Below that, the exact layout once drawn (JU01).
        const length = (markdownRef.current ?? '').length
        // A kept document coming back drawn whole (`keptBlocks`): as it was when it was drawn whole. By its length it got the
        // class for a moment and lost it again a fraction of a second later; its blocks, laid out without the class, had no
        // remembered size, so those it skipped stood at the 50 px stand-in meanwhile - on Windows the first block at the
        // top of the window did, and the text under it jumped by 24 px when the class went (JT01).
        const long = keptBlocks != null && markdown != null
            ? keptBlocks > longDocumentBlocks || markdown.length > keepLongDocumentChars
            : markdown != null
                ? markdown.length > longDocumentChars
                : blocks > longDocumentBlocks || (length > longDocumentChars && (drawing || length > keepLongDocumentChars))
        if (root.classList.contains('ag-long-document') === long) return
        // The blocks off screen change from their stand-ins' height to their own, or back: the block at the top of the
        // window stays where it is (taken off once drawn whole, a code block read far down went 276,000 px away).
        const hold = holdWindowBlock('long-document class')
        root.classList.toggle('ag-long-document', long)
        hold()
    }, [editor])

    // Ctrl+D's selection told to the host as a caret (multiSelect.ts): of the text the host holds, as with a change.
    useEffect(() => editor?.on('multi-select-caret', () => {
        runDeferred()
        const { markdown, cursor } = (editor as any).getMarkdownAndCursor()
        const text = markdownRef.current ?? markdown
        onCursorChange(text === markdown ? cursor : cursorIn(markdown, text, cursor))
    }), [editor, onCursorChange, runDeferred])

    useEffect(() => {
        if (!editor) return
        // Ctrl or Command down: the host's shortcuts work on the text it holds (MERGE_DEFER_COST).
        const onKey = (e: KeyboardEvent) => { if (e.key === 'Control' || e.key === 'Meta' || e.ctrlKey || e.metaKey) runDeferred() }
        window.addEventListener('keydown', onKey, true)
        const off = editor.on('contentChange', (args: any) => {
            const imported = importedRef.current
            const merges = !!imported && args.markdown !== imported.normalized
            const keeps = !!imported && imported.source !== imported.normalized && keepsSource(editor, imported)
            const cost = mergeCostRef.current.imported === imported ? mergeCostRef.current.ms
                : keeps && imported.source.length > MERGE_DEFER_LENGTH ? MERGE_DEFER_COST : 0
            if (merges && !reportNowRef.current && cost >= MERGE_DEFER_COST) {
                // Worked out the local way (services/keptSource): it goes now, and a report put off for an earlier
                // change with it. Only a change the whole way is needed for waits.
                const local = keeps ? keptSourceLocal(normalizeWith(editor), imported, args.markdown) : null
                if (local != null) {
                    dropDeferred()
                    reportRef.current(args, local)
                    return
                }
                const deferred = deferredRef.current ?? { args, quiet: 0, max: setTimeout(runDeferred, MERGE_MAX) }
                deferred.args = args
                clearTimeout(deferred.quiet)
                deferred.quiet = setTimeout(runDeferred, MERGE_QUIET)
                deferredRef.current = deferred
                return
            }
            dropDeferred()
            reportRef.current(args)
        })
        return () => {
            window.removeEventListener('keydown', onKey, true)
            if (typeof off === 'function') off()
            runDeferred()
        }
    }, [editor, runDeferred, dropDeferred])

    // `worked`: the text the local way gave for this report already (the contentChange handler).
    reportRef.current = ({ markdown, wordCount, cursor, toc: { toc, cur } }: any, worked?: string) => {
        const imported = importedRef.current
        let text = markdown
        if (imported) {
            if (markdown === imported.normalized) text = imported.source
            else if (worked != null) text = worked
            else {
                const began = performance.now()
                const localBefore = sourceKept.local
                text = keptSource(editor, imported, markdown)
                // What the whole way takes, for putting it off (MERGE_DEFER_COST); the local way's few ms are not it.
                if (sourceKept.local === localBefore) mergeCostRef.current = { imported, ms: performance.now() - began }
            }
        }
        markdownRef.current = text;
        markLongDocument()
        const shown = shownRef.current
        if (shown) {
            if (!imported || markdown !== imported.normalized) shown.pristine = false
            shown.reported = { caret: caretKey(cursor), at: blockCaretKey((editor as any).contentState.cursor) }
        }

        // 同步内容与光标
        // The caret as a line and column of the text the host holds (the source, where it was kept), not of Muya's
        // export: the host puts it back by that text's lines (a reload, an automation edit).
        onMarkdownChange(text)
        onCursorChange(text === markdown ? cursor : cursorInKept(imported, markdown, text, cursor))

        // StateChange 必须在 onMarkdownChange、onCursorChange 之后发送，否则会导致编辑器内容/光标不同步
        onStateChange({ wordCount, toc, cur })
    }

    useEffect(() => {
        if (!editor || !props.flushRef) return
        // ifPending: only a report still due (the host's FlushContent once the load is reported). keepSource: a document
        // past KEEP_SOURCE_UP_TO and edited is reported again with the reader's own text kept (a save they asked for, a
        // close); any other flush as with ifPending.
        // modeSwitch: the visual editor about to give way to source mode - a long edited document's own text kept too, as a
        // save keeps it: handed over as Muya writes it, source mode took that and the compact tables and the blank lines
        // after headings it had not edited were gone for good (the audit's E04); a full flush otherwise, as before.
        // whole: a full flush whatever else is asked - a report of the page's was dropped, and the host may not hold the
        // text on screen though no report is due (Editor's unreportedRef).
        const flush = (opts?: { ifPending?: boolean, keepSource?: boolean, modeSwitch?: boolean, whole?: boolean }) => {
            // A report put off while typing (MERGE_DEFER_COST) goes now, with Muya's own: both are what the host waits for.
            reportNowRef.current = true
            try {
                const imported = importedRef.current
                if ((opts?.keepSource || opts?.modeSwitch) && imported && imported.source.length > KEEP_SOURCE_UP_TO && markdownRef.current !== imported.source) {
                    keepSourceAnyLength = true
                    try {
                        editor.flushContentChange()
                    } finally {
                        keepSourceAnyLength = false
                    }
                    return
                }
                return (opts?.ifPending || opts?.keepSource) && !opts?.whole ? (editor as any).flushPendingContentChange() : editor.flushContentChange()
            } finally {
                runDeferred()
                reportNowRef.current = false
            }
        }
        props.flushRef.current = flush
        return () => {
            if (props.flushRef?.current === flush) props.flushRef.current = null
        }
    }, [editor, props.flushRef, runDeferred])

    // Review mode's marks (services/reviewSession.ts): the revisions' places in the Markdown found in the leaf blocks,
    // drawn with the blocks; the caret's place in the Markdown by the same map.
    useEffect(() => {
        if (!editor) return
        const muya = editor as any
        let map: LeafMap | null = null
        const ghosts = muya.container ? ghostLayer(muya.container) : null
        const tags = muya.container ? tagLayer(muya.container) : null
        const unregister = registerReviewView({
            draw(revisions, text) {
                const leaves = muya.reviewLeaves()
                map = mapLeaves(text, leaves)
                // For page checks: which leaves were found where.
                Object.assign(window, { __typedownReviewMap: { leaves: leaves.map((l: any) => ({ key: l.key, text: l.text })), pieces: map.pieces } })
                muya.setReviewMarks(revisions.length ? leafMarks(map, revisions, text) : null)
                const labels = reviewLabels()
                ghosts?.draw(revisions.length ? ghostsOf(map, revisions, text) : [], labels.changes ?? {})
                if (revisions.some(r => r.source)) tags?.draw()
                else tags?.clear()
            },
            clear() {
                map = null
                muya.setReviewMarks(null)
                ghosts?.clear()
                tags?.clear()
            },
            caretOffset() {
                const caret = muya.reviewCaret()
                return caret && map ? markdownOffsetOf(map, caret.key, caret.offset) : null
            },
            selection() {
                const range = muya.reviewSelection()
                if (!range || !map) return null
                const a = markdownOffsetOf(map, range.start.key, range.start.offset), b = markdownOffsetOf(map, range.end.key, range.end.offset)
                return a === null || b === null || a === b ? null : { from: Math.min(a, b), to: Math.max(a, b) }
            },
            setCaret(offset) {
                const point = map ? leafPointOf(map, offset) : null
                if (point) muya.setReviewCaret(point.key, point.offset)
            },
            rectOf(id) {
                const element = document.querySelector(`#ag-editor-id [data-rid="${id}"], #ag-editor-id [data-del-above-rid="${id}"], #ag-editor-id [data-del-below-rid="${id}"]`)
                return element ? element.getBoundingClientRect() : null
            },
            readOnly: () => !!muya.options?.readOnly,
            revisionOf(element) {
                const marked = element.closest('#ag-editor-id [data-rid], #ag-editor-id [data-del-above-rid], #ag-editor-id [data-del-below-rid]')
                return marked ? marked.getAttribute('data-rid') ?? marked.getAttribute('data-del-above-rid') ?? marked.getAttribute('data-del-below-rid') : null
            },
        })
        return () => { unregister(); ghosts?.dispose(); tags?.dispose() }
    }, [editor])

    // The document's marks (services/marks.ts, the user's 54, 2026-12-03): their lines found among the leaf blocks as
    // review mode finds its revisions (services/reviewMap.ts), drawn beside them (services/marksLayer.ts); the caret's
    // line by the same map, and put on a mark's line by it.
    useEffect(() => {
        if (!editor) return
        const muya = editor as any
        const contentState = muya.contentState
        // A leaf's element, or the nearest of its blocks drawn with one.
        const elementOf = (key: string): HTMLElement | null => {
            try {
                for (let block = contentState.getBlock(key); block; block = contentState.getParent(block)) {
                    const el = document.getElementById(block.key)
                    if (el) return el
                }
            } catch (err) {
                console.log(err)
            }
            return null
        }
        const mapOf = (text: string) => mapLeaves(text, muya.reviewLeaves())
        // A ribbon clicked: the mark of the block it is beside taken off (its key is the leaf the mark was drawn at).
        const layer = muya.container ? marksLayer(muya.container, elementOf, key => removeMarkAt(text => {
            const offset = markdownOffsetOf(mapOf(text), key, 0)
            return offset === null ? null : lineOf(text, offset)
        })) : null
        const pointOf = (map: LeafMap, text: string, line: number) => {
            const at = lineOffset(text, line)
            const end = text.indexOf('\n', at)
            return leafPointOf(map, at + leadLength(text.slice(at, end < 0 ? text.length : end)))
        }
        // A click on an HTML block's rendering puts the page's selection in what it shows, which is no leaf (a formula's or
        // a diagram's opens its code; this one does not): Muya's caret stayed in the block edited before, and Ctrl+F2 there
        // marked or took off that block's mark - the mark beside the HTML block would not go (the user's 68, 2026-12-16).
        // The block clicked is the one meant: its leaf (the code it is drawn from).
        const previewCaret = () => {
            const node = window.getSelection()?.anchorNode
            const element = node && (node.nodeType === 1 ? node as Element : node.parentElement)
            if (!element || !muya.container?.contains(element) || !element.closest('.ag-container-preview, .ag-html-preview')) return null
            const leaf = element.closest('figure, .ag-container-block')?.querySelector('.ag-code-content[id], code [id]')
            return leaf ? { key: leaf.id, offset: 0 } : null
        }
        let pending = 0
        const unregister = registerMarksView({
            caretLine(text) {
                const caret = previewCaret() ?? muya.reviewCaret()
                const offset = caret ? markdownOffsetOf(mapOf(text), caret.key, caret.offset) : null
                return offset === null ? null : lineOf(text, offset)
            },
            goTo(text, line) {
                const point = pointOf(mapOf(text), text, line)
                if (point) muya.setReviewCaret(point.key, point.offset)
            },
            draw(text, lines) {
                clearTimeout(pending)
                if (!lines.length) { layer?.draw([]); return }
                // Once the typing pauses for a moment: the map is the whole document's.
                pending = window.setTimeout(() => {
                    const map = mapOf(text)
                    layer?.draw(lines.map(line => pointOf(map, text, line)?.key).filter((k): k is string => !!k))
                }, 60)
            },
            readOnly: () => !!muya.options?.readOnly,
            topLine(text) {
                const map = mapOf(text)
                for (const key of map.order) {
                    const r = elementOf(key)?.getBoundingClientRect()
                    if (!r || !r.height || r.bottom <= 0) continue
                    const offset = markdownOffsetOf(map, key, 0)
                    if (offset !== null) return lineOf(text, offset)
                }
                return null
            },
            inView(text, line) {
                const point = pointOf(mapOf(text), text, line)
                const r = point ? elementOf(point.key)?.getBoundingClientRect() : null
                return !!r && r.height > 0 && r.bottom > 0 && r.top < window.innerHeight
            },
        })
        return () => { clearTimeout(pending); unregister(); layer?.dispose() }
    }, [editor])

    useEffect(() => {
        if (!editor || !props.finishLoadRef) return
        const finish = () => editor.finishLoadNow()
        props.finishLoadRef.current = finish
        return () => {
            if (props.finishLoadRef?.current === finish) props.finishLoadRef.current = null
        }
    }, [editor, props.finishLoadRef])

    useEffect(() => {
        const ele = document.getElementById('editor');
        if (ele) {
            ele.style.boxSizing = `border-box`
            ele.style.minHeight = `100vh`
            if (props.options?.typewriter && !props.options?.readOnly) {
                ele.style.paddingTop = `calc(50vh - ${136 - marginTop}px)`
                ele.style.paddingBottom = 'calc(50vh - 54px)'
            } else {
                ele.style.paddingTop = `${marginTop}px`
                // Settings > Editor > Scroll past the end: the last line can come up to the middle of the window, as in
                // typewriter mode, instead of staying at its bottom (the Shazao forum, #52).
                ele.style.paddingBottom = props.options?.scrollPastEnd ? 'calc(50vh - 54px)' : '0'
            }
        }
    }, [marginTop, props.options?.typewriter, props.options?.readOnly, props.options?.scrollPastEnd])

    useEffect(() => {
        document.body.style.setProperty('--editorAreaWidth', props.options?.editorAreaWidth)
    }, [props.options?.editorAreaWidth])

    useEffect(() => {
        document.body.classList.toggle('hide-paragraph-marker', props.options?.showParagraphMarker === false)
    }, [props.options?.showParagraphMarker])

    // Extra blank lines (empty paragraphs) keep their height in reading mode too (assets/styles/index.css).
    useEffect(() => {
        document.body.classList.toggle('show-blank-lines', props.options?.showBlankLines === true)
    }, [props.options?.showBlankLines])

    // Settings > Editor > Join the lines of a paragraph, in reading mode (assets/styles/index.css): no block drawn again.
    // The editor's own options get it too, for Copy as HTML (the exports read it from the page's options).
    useEffect(() => {
        const on = props.options?.joinSoftBreaks === true
        document.body.classList.toggle('join-soft-breaks', on)
        editor?.setOptions({ joinSoftBreaks: on })
    }, [editor, props.options?.joinSoftBreaks])

    // Settings > Editor > Always show Markdown marks: the marks shown everywhere as they are in the block with the caret
    // (assets/styles/index.css), no block drawn again.
    useEffect(() => {
        document.body.classList.toggle('show-markdown-marks', props.options?.showMarkdownMarks === true)
    }, [props.options?.showMarkdownMarks])

    useEffect(() => {
        const readOnly = !!props.options?.readOnly
        document.body.classList.toggle('read-only', readOnly)
        editor?.container?.setAttribute('contenteditable', String(!readOnly))
        // Re-render so the Markdown markers and the editing affordances of the active block disappear (and come
        // back with the caret when reading mode is switched off) instead of waiting for the next edit.
        applyOnce(editor, 'readOnly', readOnly, () => editor?.contentState?.render(!readOnly, true))
        // Review's buttons are not for reading mode (they accept and reject).
        reviewReadingChanged()
    }, [editor, props.options?.readOnly])

    // Reading mode hides what is done when the reader asks (services/hideDone.ts): after the effect above has drawn the
    // document for reading.
    useEffect(() => {
        if (!editor) return
        // A document being loaded is placed by the load, not kept in place by the folds (applyHideDone).
        const muya = editor as any
        setHideDoneLoad(() => muya.loadCursorPending ? 'placing' : muya.renderPending ? 'drawing' : null)
        setHideDone(props.options?.hideDone === true, props.options?.hideDoneLabel)
    }, [editor, props.options?.readOnly, props.options?.hideDone, props.options?.hideDoneLabel])

    // A paste the browser does itself (Ctrl+V reaching the page while the host's shortcut did not take it) put the
    // clipboard's HTML straight into the document, as foreign elements Muya does not know and never reports: the
    // document on screen and the text saved parted ways. Every paste goes through the host's (Edit > Paste), which
    // brings images and files along and hands the page the text and HTML; reading mode takes none.
    useEffect(() => {
        if (!editor) return
        const onPaste = (event: ClipboardEvent) => {
            const container = editor.container as HTMLElement
            if (!(event.target instanceof Node) || !container.contains(event.target)) return
            event.preventDefault()
            event.stopPropagation()
            if (optionsRef.current?.readOnly) return
            transport.postMessage('PasteRequested', { type: 'normal' })
        }
        // Copy and cut the same way: the browser's own copy (Ctrl+C reaching the page) put the page's markup on the
        // clipboard, with the editor's internal picture addresses Word cannot load and text without the Markdown.
        const onCopy = (event: ClipboardEvent) => {
            const container = editor.container as HTMLElement
            const state = editor.contentState as any
            // Table cells selected as cells: their own copy (a Markdown table), which nothing called.
            if (state?.selectedTableCells) {
                event.preventDefault()
                event.stopPropagation()
                state.docCopyHandler()
                if (event.type === 'cut' && !optionsRef.current?.readOnly) state.docCutHandler()
                return
            }
            const selection = window.getSelection()
            const text = !!selection && !selection.isCollapsed && selection.rangeCount > 0 && selection.getRangeAt(0).intersectsNode(container)
            if (!text && !state?.selectedImage) return
            event.preventDefault()
            event.stopPropagation()
            if (event.type === 'cut' && !optionsRef.current?.readOnly) editor.clipboard.cut({ type: 'normal', copyInfo: null })
            else editor.clipboard.copy({ type: 'normal', copyInfo: null })
        }
        document.addEventListener('paste', onPaste, true)
        document.addEventListener('copy', onCopy, true)
        document.addEventListener('cut', onCopy, true)
        return () => {
            document.removeEventListener('paste', onPaste, true)
            document.removeEventListener('copy', onCopy, true)
            document.removeEventListener('cut', onCopy, true)
        }
    }, [editor])

    // What the reader does to the document in the page itself (typing, pasting, dropping, the editor's own tools)
    // makes the document shown one that is not kept when a tab switch replaces it. Moving the caret or the page does not.
    useEffect(() => {
        if (!editor) return
        const container = editor.container as HTMLElement
        const edited = () => markEdited(shownRef)
        const onKey = (event: KeyboardEvent) => {
            if (MOVING_KEYS.has(event.key) && !event.altKey) return
            if ((event.ctrlKey || event.metaKey) && !event.altKey && event.key.toLowerCase() === 'c') return
            if (optionsRef.current?.readOnly) return
            markEdited(shownRef)
        }
        // The tools Muya puts beside the document (the paragraph menu, table, picture and link tools, the pickers).
        const onPointer = (event: Event) => {
            if (event.target instanceof Element && event.target.closest('.ag-float-container, .ag-front-icon')) markEdited(shownRef)
        }
        const kinds = ['beforeinput', 'input', 'compositionstart', 'paste', 'drop', 'cut', 'dragstart']
        for (const kind of kinds) container.addEventListener(kind, edited, true)
        document.addEventListener('keydown', onKey, true)
        document.addEventListener('pointerdown', onPointer, true)
        return () => {
            for (const kind of kinds) container.removeEventListener(kind, edited, true)
            document.removeEventListener('keydown', onKey, true)
            document.removeEventListener('pointerdown', onPointer, true)
        }
    }, [editor])

    // Reading mode has no caret, so Muya reports no selection change, and the host kept Copy disabled whatever
    // the reader selected. Here the page says whether text in the document is selected; the host enables the
    // copy commands by it (EditorViewModel.OnReadingSelectionChange).
    useEffect(() => {
        if (!editor || !props.options?.readOnly) return
        let last: boolean | null = null
        let frame = 0
        const report = () => {
            frame = 0
            const selection = window.getSelection()
            const container = editor.container as HTMLElement
            const selected = !!selection && !selection.isCollapsed && selection.rangeCount > 0 &&
                selection.getRangeAt(0).intersectsNode(container) && selection.toString().trim() !== ''
            if (selected === last) return
            last = selected
            transport.postMessage('ReadingSelectionChange', { selected })
        }
        const onChange = () => { if (!frame) frame = requestAnimationFrame(report) }
        // The browser's own Ctrl+A would select the whole page, the tools around the document included: the "select all"
        // shortcut as set selects the document, and a Ctrl+A given away from it selects nothing.
        const onKey = (event: KeyboardEvent) => {
            if (matchesKey(event, keyBinding(editor.options, 'selectAll'))) {
                event.preventDefault()
                selectDocument(editor.container)
            } else if ((event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey && event.key.toLowerCase() === 'a') {
                event.preventDefault()
            }
        }
        document.addEventListener('selectionchange', onChange)
        document.addEventListener('keydown', onKey, true)
        report()
        return () => {
            document.removeEventListener('selectionchange', onChange)
            document.removeEventListener('keydown', onKey, true)
            if (frame) cancelAnimationFrame(frame)
        }
    }, [editor, props.options?.readOnly])

    useEffect(() => {
        if (props.options?.fontFamily) {
            document.body.style.setProperty('--editorFontFamily', props.options.fontFamily)
        } else {
            document.body.style.removeProperty('--editorFontFamily')
        }
    }, [props.options?.fontFamily])

    // Content is applied after every font/direction/padding/CSS-variable effect above so that the render's
    // selection placement (in the frame after it) forces exactly one layout; style changes after the render
    // would make the following focus() force a second full layout of the document.
    useEffect(() => {
        cursorRef.current = props.cursor
    }, [props.cursor])

    // Puts the page back where the document was left and keeps it there while the layout settles. Shared by
    // both ways a document arrives: rebuilt from its text, or restored from the one kept in memory.
    // The hold of the load before this one. Switching tabs quickly starts a new load while the previous
    // hold is still putting the page back to its own offset: two holds then pull the page to two places
    // every frame until the older one's budget runs out. It is ended here before the next one begins.
    // Also ended by the outline's jump (ScrollTo): the page then belongs where the reader asked for, not to the load.
    const holdStopRef = useRef<(why?: string) => void>(() => { })
    // `to` is an offset, or where to be found anew each time: a document drawn a part at a time grows above the window
    // as it is drawn, and the block that was at the top of the window moves down with it (the offset that puts it back
    // changes; the browser's scroll anchoring keeps it in view meanwhile).
    const settleScroll = useCallback((to: number | (() => number | null), keepScroll: boolean) => {
        holdStopRef.current()
        holdStopRef.current = () => { }
        let last = typeof to === 'function' ? (to() ?? 0) : to
        const target = () => typeof to === 'function' ? (last = to() ?? last) : to
        const scrollTop = last
        const settleFrom = window.scrollY
        window.scrollTo(window.scrollX, scrollTop)
        noteScroll('settle', settleFrom)
        // An undo or a redo: the caret into view by the least scroll, here and in the second go below alike.
        const minimal = !!props.revealCaretRef?.current
        if (props.revealCaretRef) props.revealCaretRef.current = false
        const revealCaret = minimal ? revealCaretMinimally : scrollToCursorIfInvisible
        if (!keepScroll) revealCaret()
        // One flag for everything that puts the page back, the frame-by-frame hold and the delayed second
        // go alike: the moment the reader moves the page, none of them may touch it again. The delayed one
        // used to ignore this and yanked the page back a tenth of a second after a drag.
        let yielded = false
        const giveWay = () => { yielded = true; for (const e of GIVE_WAY) window.removeEventListener(e, giveWay) }
        for (const e of GIVE_WAY) window.addEventListener(e, giveWay, { once: true, passive: true })
        holdStopRef.current = giveWay
        // Laying a long document out goes on for a while after the first paint, and the page can be put
        // back to the top by that work with nobody scrolling it — which is what made switching tabs show
        // the top of the document for a moment. Keep putting it back until the layout has settled, or
        // until the reader scrolls themselves.
        if (keepScroll && scrollTop > 0) {
            // Counted in frames, not milliseconds: laying out a long document blocks the main thread for
            // whole seconds, and a deadline in wall-clock time would expire while nothing could run.
            // Only frames in which the document is tall enough to be scrolled that far count towards the
            // budget: while it is still being built the offset cannot be applied at all, the page sits at
            // the top, and a budget spent there ran out just as the document became tall enough — the
            // reader then saw the top of the new document for a third of a second before it moved.
            let frames = 40
            let cap = 600
            let done = false
            const startedAt = { innerHeight: window.innerHeight, scrollHeight: document.documentElement.scrollHeight }
            // A viewport with no height is a page that is not in a window yet: the host navigates the web
            // view to this page while putting it back into a rebuilt window, and the document is laid out
            // at no width, absurdly tall, before the window arrives. An offset applied then lands somewhere
            // near the start once the real layout comes, and the browser keeps that content in view — the
            // page was at the top after leaving the settings, every time. Such frames do not count.
            const tall = () => window.innerHeight > 0 && document.documentElement.scrollHeight >= target() + window.innerHeight
            // The knock arrives as a scroll event, so answer it there as well as on the next frame:
            // during the layout a frame can be a hundred milliseconds long, and that is a hundred
            // milliseconds of looking at the top of the document. Correcting puts scrollY back where it
            // belongs, so the event this fires in turn finds nothing to do.
            const putBack = () => {
                if (done || yielded || Math.abs(window.scrollY - target()) <= 2) return
                const from = window.scrollY
                window.scrollTo(window.scrollX, target())
                noteScroll('settle hold', from)
            }
            const stop = (why: string) => {
                done = true; loadHoldingRef.current = false; window.removeEventListener('scroll', putBack); for (const e of GIVE_WAY) window.removeEventListener(e, giveWay)
                // What the hold saw, for the host's log: the only way to tell from a machine one cannot watch.
                transport.postMessage('ScrollSettled', { asked: Math.round(target()), at: Math.round(window.scrollY), why, framesLeft: frames, capLeft: cap, innerHeight: window.innerHeight, scrollHeight: document.documentElement.scrollHeight, startedAt })
            }
            const hold = () => {
                if (done) return
                // Dragging the scrollbar raises no wheel event, so watching the wheel alone left the hold
                // pulling the page back from under the pointer — the reader drags, it yanks.
                if (yielded) return stop('reader moved')
                if (cap-- <= 0) return stop('gave up')
                if (tall() && frames-- <= 0) return stop('held')
                putBack()
                requestAnimationFrame(hold)
            }
            window.addEventListener('scroll', putBack, { passive: true })
            loadHoldingRef.current = true
            requestAnimationFrame(hold)
            holdStopRef.current = (why = 'replaced') => { giveWay(); if (!done) stop(why) }
        }
        setTimeout(() => {
            if (!yielded) {
                const from = window.scrollY
                window.scrollTo(window.scrollX, target())
                noteScroll('settle later', from)
                if (!keepScroll) revealCaret()
            }
            // The hold above decides for itself when it is over; ending it here ended it after six frames,
            // whatever its budget said. The reader's own movement still ends everything at once.
            if (!keepScroll) giveWay()
            search(searchArgRef.current)
        }, 100);
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [props.scrollFromHostRef, props.revealCaretRef, scrollToCursorIfInvisible, revealCaretMinimally, search])

    // The host takes the web view out of its window and puts it back when it navigates between its own
    // pages (leaving the settings does that), and the browser is at the top when it comes back. The host
    // sends the offset it last heard of; the page waits for a window to exist again before going there.
    useEffect(() => transport.addListener<{ y: number }>('RestoreScroll', ({ y }) => {
        if (!(y > 0)) return
        let tries = 120
        const go = () => { if (window.innerHeight > 0 || tries-- <= 0) settleScroll(y, true); else requestAnimationFrame(go) }
        go()
    }), [settleScroll]);

    // Everything a document's drawing depends on besides its text and its caret: the settings (fonts, reading mode,
    // direction, diagrams, the CSS...), the folder pictures are found in, the theme and the pictures' freshness.
    const renderKey = () => JSON.stringify([props.options ?? null, window.basePath ?? null, window.actualTheme ?? null, (editor as any)?.imageEpoch ?? 0])

    // A long document a tab switch replaces is kept, built - its blocks, its caret, its elements - when it is drawn
    // exactly as a new build of its text would draw it, and only then: nothing has been done to it but moving the
    // caret and the page (no typing, no edit from the host, nothing Muya reports as changed), its last report is its
    // state (no report on its way, the caret where that report put it), nothing is selected or highlighted in it,
    // no table tool bar is drawn, no picture is still loading and it has no diagram, whose drawing comes later and
    // would be lost while it is out.
    const keepShown = (leaving = false) => {
        const shown = shownRef.current
        shownRef.current = null
        const muya = editor as any
        // Leaving (the editor goes): a document still being drawn a part at a time is kept as far as it got too, and the
        // next editor draws on (showDocument) - but what this one was to do once it was all drawn goes, with it.
        if (leaving && muya?.contentState?.stateRender?.progressive) muya.contentState.stateRender.progressive.done = null
        // A document still being drawn a part at a time is kept as far as it got, and drawn on when it is back
        // (Muya.takeDocument, showDocument): switching between long documents should not wait for one to finish.
        if (!muya || !shown || !shown.pristine || !shown.reported) return
        if (muya.loadCursorPending || muya.contentChangeDue) return
        const { contentState } = muya
        const root = contentState.stateRender.container as HTMLElement | null
        if (!root || importedRef.current?.source !== shown.text || markdownRef.current !== shown.text) return
        if (contentState.blocks.length !== shown.blockCount) return
        const cursorAt = blockCaretKey(contentState.cursor)
        if (cursorAt !== shown.reported.at) return
        if (contentState.searchMatches?.matches?.length || contentState.selectedImage || contentState.selectedTableCells || contentState.selectedBlock) return
        // A table's tool bar: a new build draws one on every table while the caret is in a cell (renderContainerBlock),
        // the editor only on the table the caret went into - and one is left on the others when the caret came with
        // the load. A document with one in it is not drawn as a new build would draw it.
        if (root.querySelector('.ag-image-loading, .ag-tool-table')) return
        keptRef.current.put({ ...shown, cursorAt, kept: muya.takeDocument() })
    }
    keepShownRef.current = keepShown

    // The kept document with this text, when showing it is showing what a new build would: the same settings, and a
    // caret that the build would put where the kept one is. Either the very caret this document was built with and has
    // not left, or the caret it last reported (in lines of Muya's export) when the build would put that caret in the
    // same place: the text and the export agree line for line up to the line after the caret, and the caret sits where
    // nothing moves it (addCursorToMarkdown moves one off a blank line, a fence, a table edge, a list or heading marker).
    const takeKept = (text: string, cursor: any) => {
        const kept = keptRef.current.take(text)
        if (!kept || kept.renderKey !== renderKey()) return null
        if (!(editor as any).canShowDocument(kept.kept) || kept.kept.root.querySelector('.ag-image-loading')) return null
        const given = caretKey(cursor)
        if (given === kept.loadCaret.given && kept.cursorAt === kept.loadCaret.at) return kept
        if (!kept.reported || given !== kept.reported.caret || !isForward(cursor)) return null
        if (kept.text !== kept.imported.normalized && sameLines(kept.text, kept.imported.normalized) <= Math.max(cursor.anchor.line, cursor.focus.line) + 1) return null
        const marked = markedAt(text, cursor, CURSOR_ANCHOR_DNA, CURSOR_FOCUS_DNA)
        if (marked === null) return null
        try {
            if ((editor as any).contentState.addCursorToMarkdown(text, cursor).markdown !== marked) return null
        } catch {
            return null
        }
        return kept
    }

    useEffect(() => {
        if (!editor) return
        const local = props.localChangeRef?.current
        if (props.localChangeRef) props.localChangeRef.current = false
        const scrollToChange = !!props.scrollToChangeRef?.current
        if (props.scrollToChangeRef) props.scrollToChangeRef.current = false
        const undoCaretTop = props.undoCaretTopRef?.current ?? null
        if (props.undoCaretTopRef) props.undoCaretTopRef.current = null
        const fromHistory = !!props.fromHistoryRef?.current
        if (props.fromHistoryRef) props.fromHistoryRef.current = false
        // A load whose caret is still to be placed reports itself applied once it is (see below), not before.
        if (importedRef.current && markdownRef.current === props.markdown) { if (!editor.loadCursorPending) props.onContentApplied?.(); return }
        // After an actual edit the host may hand the exported text back. Reuse the
        // existing model when it already matches, avoiding another load and caret scroll.
        if (editor.getMarkdown() === props.markdown) {
            markdownRef.current = props.markdown
            importedRef.current = { source: props.markdown, normalized: props.markdown }
            shownRef.current = null
            showFirstEditWarning(false)
            if (!editor.loadCursorPending) props.onContentApplied?.()
            return
        }
        // An undo or a redo: into the document shown as an edit - the blocks it did not change stay as they are drawn, the
        // page where the reader has it, the caret where the history says (brought into view by the least scroll if it is
        // out of view). As a new document a long one was drawn anew a part at a time, and the page changed under the
        // reader for most of a second: what is drawn from the text (folded done items, pictures) came in part by part and
        // the text moved with it (the user: "Ctrl+Y / Ctrl+Z make the page jump"). Where that cannot be done
        // (setMarkdownInPlace says why), a new document as before.
        // Where the reader is: the lines on the screen and their heights in the window, the first of them still there after
        // the change put back at its height.
        // The host's text replaces the document: a report put off for the text before it is not sent (MERGE_DEFER_COST).
        dropDeferred()
        const onScreen = fromHistory && !local ? linesOnScreen() : []
        if (fromHistory && !local && !props.options?.readOnly && editor.setMarkdownInPlace(props.markdown, cursorRef.current)) {
            // Done items folded at once in the blocks drawn again (Hide Done Items' observer would come after this task):
            // measured before, a list drawn again was all unfolded, the caret far below where it would be, and the page
            // was taken there - then the folds came back and the caret was above the window, and the key's release took
            // the page back up to it (the user's 1.4.4.2: 415 -> 1905 -> 990 on each Ctrl+Z).
            applyHideDone()
            for (const { id, top } of onScreen) {
                const line = document.getElementById(id)
                const box = line?.getBoundingClientRect()
                if (!box || box.height <= 0) continue
                const moved = Math.round(box.top - top)
                if (moved) window.scrollBy(0, moved)
                break
            }
            shownRef.current = null
            markdownRef.current = props.markdown
            markLongDocument(props.markdown)
            lastEditRef.current = null
            ;(window as any).__typedownLastApply = 'in place'
            // The document as written out, which setMarkdownInPlace has just done (not done a second time).
            const inPlace = (editor as any).inPlaceMarkdown
            ;(editor as any).inPlaceMarkdown = null
            importedRef.current = { source: props.markdown, normalized: typeof inPlace === 'string' ? inPlace : editor.getMarkdown() }
            if (props.revealCaretRef) props.revealCaretRef.current = false
            // The caret where the history put it is where the editor has it now: the keys' release (Ctrl, Z) reports the
            // selection again, and a caret taken for one just moved within 100 px of the window's edge took the page
            // there a second time (the selectionChange handler below).
            const at = (editor as any).contentState?.cursor
            if (at?.start && at?.end) lastSelectionRef.current = `${at.start.key}:${at.start.offset}:${at.end.key}:${at.end.offset}`
            // On the screen nothing moves; out of it, the caret brought in once, as far from the edge as a key moving it.
            try {
                const coords = editor.getSelection().cursorCoords
                const height = coords?.height || 24
                if (coords && (coords.y < 0 || coords.y + height > window.innerHeight)) {
                    const delta = leastToShow(coords.y, height, window.innerHeight, 100)
                    if (delta) relativeScroll(delta)
                }
            } catch (err) {
                console.log(err)
            }
            setTimeout(() => search(searchArgRef.current), 100)
            props.onContentApplied?.()
            return
        }
        // A whole new document: the one shown may be kept for a switch back (keepShown), and the one coming may be one
        // kept (takeKept).
        if (!local) keepShown()
        else shownRef.current = null
        const kept = local ? null : takeKept(props.markdown, cursorRef.current)
        const textBeforeEdit = markdownRef.current
        markdownRef.current = props.markdown
        markLongDocument(props.markdown, kept && !kept.kept.progressive ? kept.kept.blocks.length : undefined)
        // An automation edit keeps the blocks it did not change, with the reader's cursor and scroll position; the
        // browser keeps what is on screen in place when blocks above it change. Otherwise, a whole new document.
        const blocksBefore = local ? editor.contentState.blocks : null
        lastEditRef.current = local ? { before: importedRef.current ?? null, textBefore: textBeforeEdit, requested: props.markdown } : null
        const replacedLocally = !!local && editor.replaceMarkdownLocally(props.markdown)
        // A whole new document is built now; its caret is placed, the page put back where it was left and the load
        // reported applied in the next frame (Muya.setMarkdown says why). Where to put it back is taken now: the
        // page's own scroll events in between (the old document gone, the new one not laid out) would overwrite it.
        const scrollTop = props.scrollTopRef.current
        const keepScroll = !!props.scrollFromHostRef?.current
        // Taken now, for this load: cleared by the timer of the load before, a load following within a tenth of a second
        // (a quick tab switch) lost the place it was to go back to and was put where its caret is instead.
        if (props.scrollFromHostRef) props.scrollFromHostRef.current = false
        const anchor = props.scrollAnchorRef?.current ?? null
        if (props.scrollAnchorRef) props.scrollAnchorRef.current = null
        // A long document is drawn a part at a time (docs/todo.md, "方案 A"): first the block that was at the top of the
        // window when it was left (its scroll anchor), or the caret's; the rest while the page is idle. Not where only an
        // offset says where the page was (no anchor yet): an offset means something only with the whole document laid out.
        let anchorLeaf: string | null = null
        let picked = { how: 'none', index: -1 }
        const startedAt = performance.now()
        const drawingLoad = currentLoadId()
        // Off in the settings (Editor > Draw long documents progressively), or by a test: all at once, as before.
        const progressive = props.markdown.length >= PREVIEW_FROM_CHARS && props.options?.progressiveRendering !== false && !(window as any).__typedownProgressiveOff ? {
            pick: (blocks: any[], cursorIndex: number) => {
                const found = anchor ? findAnchorBlock(blocks, anchor) : null
                if (found) { anchorLeaf = found.leafKey; picked = { how: 'anchor', index: found.index }; return found.index }
                if (keepScroll && scrollTop > 0) { picked = { how: anchor ? 'anchor not found, offset' : 'offset, no anchor', index: -1 }; return -1 }
                picked = { how: 'caret', index: cursorIndex >= 0 ? cursorIndex : 0 }
                return cursorIndex >= 0 ? cursorIndex : 0
            },
            done: () => {
                (window as any).__typedownProgressiveDone = performance.now()
                // Drawn whole: the long-document class by its blocks again (markLongDocument).
                markLongDocument()
                // How long the rest took, for the host's log.
                const log = (window as any).__typedownProgressiveLog || []
                const last = log[log.length - 1]
                transport.postMessage('LoadDrawnWhole', { loadId: drawingLoad, ms: Math.round(performance.now() - startedAt), slices: last ? last.slices : 0 })
            },
        } : null
        // On the screen where it was left - its first part, or the whole of a document that fits in one go - the host takes
        // away its "Opening…" (it waited for the load to be reported, which comes later, and covered what was already
        // there to see). Only once the page is put back and that frame painted: told before the frame was painted, the cover went and the document left showed again for 30-60 ms (JT02); told before the
        // page was put back, its first frame, drawn where the page was, showed (JU01, a window opening with it).
        let reportShown: { loadId: number | undefined } | null = null
        const loaded = () => {
            // The block that was at the top of the window back at the height it was; drawn a part at a time, followed as
            // the document grows above it. The offset alone where it is not found (the document changed meanwhile).
            const leaf = anchorLeaf
            const at = anchor
            if (keepScroll && at && leaf) settleScroll(() => {
                const element = document.getElementById(leaf)
                return element ? Math.max(0, window.scrollY + element.getBoundingClientRect().top - at.top) : null
            }, keepScroll)
            // An undo or a redo with the caret in view: its line back at the height it was in the window, measured on the
            // page drawn (the second go too, a tenth of a second on). The old offset meant something only with the page
            // above the caret as tall as before, and a long document drawn anew a part at a time has the part above it
            // guessed at first: the caret's line was 150 px off for some frames, and ended a few pixels off.
            else if (!keepScroll && undoCaretTop !== null) settleScroll(() => {
                const now = visualCaretTop()
                return now === null ? scrollTop : Math.max(0, window.scrollY + now - undoCaretTop)
            }, keepScroll)
            else settleScroll(keepScroll ? scrollForAnchor(anchor) ?? scrollTop : scrollTop, keepScroll)
            if (reportShown !== null) {
                // From the frame it is put back in (this runs in its callbacks), the first task after that frame was
                // painted - before the first slice drawing the rest: after it, or two frames on, the cover stayed up
                // 0.2-0.7 s longer.
                const shown = reportShown
                ;(editor as any).afterThisFrame(() => transport.postMessage('LoadPreviewShown', shown))
            }
            props.onContentApplied?.()
        }
        // A kept document goes back in as it was left, and everything after it happens as after a new build: the caret
        // and the page in the next frame, then the report, the handshake and the outline.
        if (kept) {
            editor.showDocument(kept.kept, loaded)
            ;(window as any).__typedownLastApply = 'kept'
            importedRef.current = kept.imported
            firstEditReasonsRef.current = kept.warn ? classifyNormalization(kept.imported.source, kept.imported.normalized).reasons : []
            showFirstEditWarning(kept.warn)
            shownRef.current = {
                text: kept.text, imported: kept.imported, warn: kept.warn, renderKey: kept.renderKey, loadCaret: kept.loadCaret,
                blockCount: kept.blockCount, pristine: true, reported: null,
            }
            return
        }
        if (!blocksBefore && !replacedLocally && props.markdown.length >= PREVIEW_FROM_CHARS) reportShown = { loadId: currentLoadId() }
        if (!replacedLocally) editor.setMarkdown(props.markdown, cursorRef.current, true, blocksBefore ? null : loaded, blocksBefore ? null : progressive)
        ;(window as any).__typedownLastProgressive = !blocksBefore && !replacedLocally && (editor as any).renderPending
        // How a long document was drawn, for the host's log: the only way to tell from a machine one cannot watch.
        if (!blocksBefore && !replacedLocally && props.markdown.length >= PREVIEW_FROM_CHARS) {
            const drawnLoad = currentLoadId()
            const part = (window as any).__typedownLastProgressive
            const blocks = (editor as any).contentState?.blocks?.length ?? 0
            requestAnimationFrame(() => transport.postMessage('LoadDrawn', {
                loadId: drawnLoad, chars: props.markdown.length, blocks, progressive: !!part, how: picked.how, center: picked.index,
                // The anchor by its place and length, not its text: the host's log never holds the document's words.
                anchorBlock: anchor ? (anchor.block ?? null) : null, anchorChars: anchor ? (anchor.text ?? '').length : null,
                firstPaintMs: Math.round(performance.now() - startedAt),
            }))
        }
        // In review mode the change stays marked as a revision instead (HighlightAutomationChanges merged into it).
        if (blocksBefore && props.options?.highlightAutomationChanges !== false && !reviewActive())
            highlightExternalChange(editor.changedBlockKeys(blocksBefore).map((key: string) => document.getElementById(key)))
        ;(window as any).__typedownLastApply = replacedLocally ? 'local' : 'whole'
        importedRef.current = { source: props.markdown, normalized: editor.getMarkdown() }
        // What a later switch away needs to know to keep this document (keepShown).
        const { contentState } = editor as any
        const imported = importedRef.current
        const shown: ShownDocument | null = !blocksBefore && props.markdown.length >= KEEP_FROM_CHARS && !hasDiagram(contentState.blocks) ? {
            text: props.markdown, imported, warn: false, renderKey: renderKey(),
            loadCaret: { given: caretKey(cursorRef.current), at: blockCaretKey(contentState.cursor) },
            blockCount: contentState.blocks.length, pristine: true, reported: null,
        } : null
        shownRef.current = shown
        // Text the first visual edit would change in a way that loses something (today: some raw HTML) gets a notice
        // that does not block editing; source mode keeps it exactly. Told once the document is on the screen, not before:
        // working it out took a quarter of a second for a 1.5 MB document, in the task that puts it on the screen (LT01).
        // The notice lies over the top of the page (assets/styles/index.css), so coming a frame later moves nothing.
        showFirstEditWarning(false)
        const markdown = props.markdown
        requestAnimationFrame(() => setTimeout(() => {
            if (importedRef.current !== imported) return
            const result = classifyNormalization(markdown, imported.normalized)
            const warn = result.pendingNormalization === 'unsafe'
            // What it would rewrite, for the host's words (HTML, links, footnotes...).
            firstEditReasonsRef.current = warn ? result.reasons : []
            if (shown) shown.warn = warn
            showFirstEditWarning(warn)
        }, 0))
        // reveal: "change": the first changed block into view unless the reader can already see it. Measured in page
        // coordinates against where the page is (a local edit) or is about to be put back (a whole new document).
        let changeY: number | null = null
        if (blocksBefore && scrollToChange) {
            const key = editor.changeAnchorKey(blocksBefore)
            const element = key ? document.getElementById(key) : null
            if (element) {
                const rect = element.getBoundingClientRect()
                changeY = scrollTargetForChange(rect.top + window.scrollY, rect.bottom + window.scrollY,
                    replacedLocally ? window.scrollY : props.scrollTopRef.current)
            }
        }
        if (replacedLocally) {
            if (props.scrollFromHostRef) props.scrollFromHostRef.current = false
            if (changeY !== null) {
                const from = window.scrollY
                window.scrollTo(window.scrollX, changeY)
                noteScroll('edit applied', from)
            }
        }
        // An automation edit that had to be applied as a whole new document: at once, as before.
        else if (blocksBefore) {
            if (changeY !== null) settleScroll(changeY, true)
            else settleScroll(scrollTop, keepScroll)
        }
        // A plain load: `loaded` above runs once its caret is placed.
        else return
        props.onContentApplied?.()
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [editor, props.markdown, props.contentVersion, props.scrollTopRef, settleScroll, markLongDocument, showFirstEditWarning])

    useEffect(() => {
        try {
            editor?.focus()
        } catch (err) {
            console.log(err)
        }
    }, [editor])

    // The host hands the page the keyboard (a new tab, the find bar closed, a menu or a dialog gone) while nothing in it
    // has the focus - the search took it away, or the document was replaced under it: the keys went to the page's body
    // and nowhere. Then the editor takes it, with its caret where it was.
    useEffect(() => {
        if (!editor) return
        const onFocus = () => restoreEditorFocus(editor, loadHoldingRef.current)
        window.addEventListener('focus', onFocus)
        return () => window.removeEventListener('focus', onFocus)
    }, [editor])

    useEffect(() => {
        const onscroll = () => {
            props.scrollTopRef.current = window.scrollY
        }
        addEventListener('scroll', onscroll);
        return () => removeEventListener('scroll', onscroll)
    }, [props.scrollTopRef])

    return (
        <div style={{
            tabSize: Number(props.options?.tabSize) || 4,
            fontSize: props.options?.fontSize,
            // The document's size for what review draws among the blocks (a deleted paragraph beside a heading).
            ['--td-font-size' as any]: props.options?.fontSize ? (typeof props.options.fontSize === 'number' ? `${props.options.fontSize}px` : props.options.fontSize) : undefined,
            lineHeight: props.options?.lineHeight,
            fontFamily: props.options?.fontFamily ? `${props.options.fontFamily}, "Open Sans", "Segoe UI", sans-serif` : undefined
        }}>
            <div id="editor" />
        </div>
    )

}


/**
 * The page has the keyboard and nothing in it has the focus (the body has it): the editor takes it. A selection the
 * reader made in the text is kept - only the focus goes back to the text - and reading mode, where nothing is typed,
 * is left alone: Muya's focus() puts the caret back and so dropped a selection made to copy from.
 */
function restoreEditorFocus(editor: any, keepPlace = false) {
    try {
        if (document.activeElement && document.activeElement !== document.body) return
        const container = editor?.container as HTMLElement | undefined
        if (!container || container.getAttribute('contenteditable') !== 'true') return
        const selection = document.getSelection()
        if (selection && selection.rangeCount > 0 && !selection.isCollapsed && container.contains(selection.anchorNode)) {
            container.focus({ preventScroll: true })
            return
        }
        editor.focus(keepPlace ? { preventScroll: true } : undefined)
    } catch (err) {
        console.log(err)
    }
}

export default MuyaEditor

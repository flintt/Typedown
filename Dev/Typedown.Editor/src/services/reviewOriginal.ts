// Review mode's original view (services/reviewSession.ts, as Word's "Original"): the text before the revisions - the
// baseline - shown over the editor, read-only. The editor under it keeps the document's own text: nothing here is ever
// the document (not saved, not sent, not exported, not copied as its text), and the reader cannot type into it; the
// editor is held read-only meanwhile (the editor shell, reviewHoldsText).
//
// The visual editor's original is the baseline rendered as the exports render a document (services/exportHtml: the
// same Markdown, its formulas and diagrams), in the page's own styles; source mode's is the baseline's Markdown as it
// is written.

import ExportHtml from './exportHtml'
import { absoluteImageUrls } from './localPaths'
import { editorScroller, setScrollerOver } from './scrollbar'
import transport from './transport'

export const ORIGINAL_ID = 'td-review-original'
export const ORIGINAL_SHOWN = 'td-review-original-shown'

let generation = 0
// Where the original was put when it came (the editor's place): moved from there by the reader, the editor follows it
// when the original goes.
let placedAt = 0

// ---- tables ----

const FENCE = /^ {0,3}(`{3,}|~{3,})/
const DELIMITER = /^ {0,3}\|?[ \t]*:?-+:?[ \t]*(\|[ \t]*:?-+:?[ \t]*)*\|?[ \t]*$/

/** A table row's cells: split at the pipes not escaped and not in code, the outer pipes left out. */
export function tableCells(line: string): string[] {
    const cells: string[] = []
    let cell = '', tick = 0
    for (let i = 0; i < line.length; i++) {
        const c = line[i]
        if (c === '\\' && i + 1 < line.length) { cell += c + line[++i]; continue }
        if (c === '`') { let n = 1; while (line[i + n] === '`') n++; tick = tick === 0 ? n : tick === n ? 0 : tick; cell += line.slice(i, i + n); i += n - 1; continue }
        if (c === '|' && tick === 0) { cells.push(cell); cell = ''; continue }
        cell += c
    }
    cells.push(cell)
    if (cells.length > 1 && cells[0].trim() === '') cells.shift()
    if (cells.length > 1 && cells[cells.length - 1].trim() === '') cells.pop()
    return cells
}

// With a pipe: a line of dashes alone under a line with a pipe in it is a heading's underline, not a table's.
export const isDelimiter = (line: string) => line.includes('|') && line.includes('-') && DELIMITER.test(line)

/**
 * The original's tables made tables again where review mode's baseline broke them: what it takes in as writing (a table's
 * delimiter row grown by the column a reader added, the header's new cell still a revision) left a delimiter row with
 * more cells than its header - no table to Markdown, a paragraph of pipes (the user on 1.4.5.23). Such a delimiter row is
 * written with as many cells as its header, the alignment of those kept. Only for showing: the baseline is not changed.
 * `found`: the tables there are (a delimiter row under a row with a pipe), `repaired`: those written again.
 */
export function repairedTables(markdown: string, within?: { from: number, to: number }): { text: string, found: number, repaired: number } {
    const lines = markdown.split('\n')
    // Each line's start: with `within`, only a table whose header or delimiter row is in that part of the text.
    const starts: number[] = []
    for (let i = 0, at = 0; i < lines.length; at += lines[i].length + 1, i++) starts.push(at)
    const touches = (i: number) => !within || (starts[i - 1] <= within.to && within.from <= starts[i] + lines[i].length)
    let fence = '', found = 0, repaired = 0
    for (let i = 0; i < lines.length; i++) {
        const m = FENCE.exec(lines[i])
        if (m) { if (!fence) fence = m[1][0]; else if (m[1][0] === fence) fence = ''; continue }
        if (fence || i === 0 || !isDelimiter(lines[i]) || !lines[i - 1].includes('|') || isDelimiter(lines[i - 1])) continue
        found++
        const head = tableCells(lines[i - 1]).length
        const cells = tableCells(lines[i])
        if (cells.length === head || !touches(i)) continue
        const kept = cells.slice(0, head).map(c => c.trim())
        while (kept.length < head) kept.push('---')
        lines[i] = '| ' + kept.join(' | ') + ' |'
        repaired++
    }
    return { text: repaired ? lines.join('\n') : markdown, found, repaired }
}

// ---- the place ----

/** How far down the editor is, 0 to 1 (the page's scroll, or the source editor's scroller). */
function editorFraction(): number {
    const s = editorScroller()
    const max = s ? s.scrollHeight - s.clientHeight : document.documentElement.scrollHeight - window.innerHeight
    const at = s ? s.scrollTop : window.scrollY
    return max > 0 ? Math.min(1, Math.max(0, at / max)) : 0
}

function setEditorFraction(f: number) {
    const s = editorScroller()
    if (s) s.scrollTop = f * (s.scrollHeight - s.clientHeight)
    else window.scrollTo(window.scrollX, f * (document.documentElement.scrollHeight - window.innerHeight))
}

const escape = (s: string) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')

export interface OriginalOptions {
    /** Source mode (or a plain text file): the Markdown as written, not rendered. */
    source: boolean
    /** The words of the banner over it. */
    banner: string
    /** The editor's options, for the rendering (math delimiters, details blocks...). */
    options?: Record<string, unknown>
}

/** The original shown (`baseline` a string), drawn again, or gone (null). */
export async function showOriginal(baseline: string | null, how: OriginalOptions) {
    const run = ++generation
    let host = document.getElementById(ORIGINAL_ID)
    if (baseline === null) {
        if (host) {
            // Moved in the original: the editor where the reader was in it.
            const max = host.scrollHeight - host.clientHeight
            if (Math.abs(host.scrollTop - placedAt) > 40 && max > 0) setEditorFraction(host.scrollTop / max)
        }
        setScrollerOver(null)
        host?.remove()
        document.body.classList.remove(ORIGINAL_SHOWN)
        return
    }
    const started = performance.now()
    const tables = repairedTables(baseline)
    let body = ''
    if (how.source) body = `<pre class="td-review-original-source">${escape(baseline)}</pre>`
    else {
        try {
            body = absoluteImageUrls(await new ExportHtml(tables.text, { ...(how.options ?? {}), diagramsAsPictures: false }).renderHtml(''))
        } catch (e) {
            // Not rendered (a renderer that failed): its Markdown, still the original.
            console.log('review: the original could not be rendered', e)
            body = `<pre class="td-review-original-source">${escape(baseline)}</pre>`
        }
    }
    if (run !== generation) return
    const fresh = !host
    if (!host) {
        host = document.createElement('div')
        host.id = ORIGINAL_ID
        // Only to look at: the keys and the mouse's edits go nowhere (the editor under it is read-only too); a
        // right-click opens nothing of the page's own.
        host.tabIndex = -1
        for (const type of ['drop', 'dragover', 'paste', 'cut']) host.addEventListener(type, e => {
            if (e instanceof DragEvent && e.dataTransfer) e.dataTransfer.dropEffect = 'none'
            e.preventDefault()
            e.stopPropagation()
        })
        document.body.appendChild(host)
    }
    const fraction = fresh ? editorFraction() : 0
    const scroll = host.scrollTop
    host.innerHTML = `<div class="td-review-original-banner" role="note">${escape(how.banner)}</div>` +
        `<div class="td-review-original-page${how.source ? ' td-review-original-page-source' : ''}">${body}</div>`
    // The editor's own measures and font, as the reader had them.
    const page = host.lastElementChild as HTMLElement
    const editor = document.getElementById('ag-editor-id') ?? document.querySelector('.CodeMirror')
    if (editor) {
        const style = getComputedStyle(editor)
        page.style.fontSize = style.fontSize
        page.style.lineHeight = style.lineHeight
        if (!how.source) page.style.fontFamily = style.fontFamily
    }
    host.setAttribute('aria-label', how.banner)
    document.body.classList.add(ORIGINAL_SHOWN)
    // One scroll bar: the host's, showing the original while it is there (it draws none of its own); come where the
    // editor was, drawn again (the editor's mode changed) where it was.
    if (fresh) placedAt = host.scrollTop = Math.round(fraction * Math.max(0, host.scrollHeight - host.clientHeight))
    else host.scrollTop = scroll
    setScrollerOver(host)
    // For the log (no text): what it had of tables and how many were drawn as tables, how long it took.
    const rendered = how.source ? 0 : page.querySelectorAll('table').length
    try {
        transport.postMessage('ReviewOriginalDrawn', {
            mode: how.source ? 'source' : 'visual', chars: baseline.length, tables: tables.found, repaired: tables.repaired, rendered,
            ms: Math.round(performance.now() - started), fresh,
        })
    } catch (err) { console.log(err) }
}

export const originalShown = () => !!document.getElementById(ORIGINAL_ID)

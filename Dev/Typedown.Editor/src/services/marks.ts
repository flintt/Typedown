// Marks in a document (the user's 54, 2026-12-03: "文档可以添加标记，快捷键在标记之间快速跳动"): a block (a paragraph, a
// heading, a list item...) marked, and keys to go from one mark to the next. The marks are never in the file: the host
// keeps them in the app's data by the document's path, and sends them with each load. Here they are lines of the
// Markdown, each with its text (the line without its block marks), so that they follow the text: an edit moves the
// lines after it, a mark whose line was edited takes the new text, and a document changed outside is searched for the
// texts again - a mark whose text is gone is dropped.

import transport from './transport'

/** A mark as the host keeps it: the block's first line in the Markdown (from 0) and that line's text. */
export interface StoredMark {
    line: number
    text: string
}

/** How an editor shows the marks and moves its caret: Muya's and CodeMirror's. Lines are the Markdown's. */
export interface MarksView {
    /** The caret's line in `text`, or null (none: reading mode with nothing selected). */
    caretLine(text: string): number | null
    /** The caret to that line (after its block marks) and the line brought into view. */
    goTo(text: string, line: number): void
    /** The marks shown beside these lines (none: taken away). */
    draw(text: string, lines: number[]): void
    /** Reading mode: no caret moved; next and previous go on from the window (or from the mark gone to, still in it). */
    readOnly(): boolean
    /** Reading mode: the line of the first block in the window, and whether a line's block is in the window. */
    topLine?(text: string): number | null
    inView?(text: string, line: number): boolean
}

/** The editor shell's: the page's text now (its typing taken in first). */
export interface MarksHost {
    text: () => string
    flush: () => void
    loadId: () => number | undefined
    /** The caret's line as the editor last reported it: where the editor cannot say now (no caret placed yet). */
    caretLine?: () => number | null | undefined
}

// A line's block marks: indent, quotation marks, a list's marker or number, a task box, a heading's #s.
const LEAD = /^[ \t]*(?:>[ \t]?)*[ \t]*(?:(?:[*+-]|\d{1,9}[.)])[ \t]+)?(?:\[[ xX]\][ \t]+)?(?:#{1,6}(?=[ \t]|$)[ \t]*)?/

/** Where a line's own text starts, after its block marks (where the caret goes). */
export const leadLength = (line: string) => LEAD.exec(line)?.[0].length ?? 0

/**
 * A line's text as a mark keeps it: without its block marks and a closing heading's #s, trimmed - the visual editor
 * writes "* item" back as "- item", and the mark is still the item's.
 */
export function markText(line: string): string {
    const text = line.slice(leadLength(line)).replace(/[ \t]+#+[ \t]*$/, '').trim()
    // A table's row by its cells, whatever the padding between the pipes (the visual editor may line the columns up).
    if (text.startsWith('|')) return text.replace(/[ \t]*\|[ \t]*/g, ' | ').trim()
    return text || line.trim()
}

// A line's containers: its indent before any quotation mark, and how many quotation marks.
function containerOf(line: string): { indent: number, quotes: number } {
    // (A list item's marker counts as indent: "6. > ```" has its quotation where the item's text starts.)
    const m = /^((?:[ \t]*(?:[*+-]|\d{1,9}[.)])(?=[ \t]))*[ \t]*)((?:>[ \t]?)*)/.exec(line)!
    return { indent: m[1].replace(/\t/g, '    ').length, quotes: (m[2].match(/>/g) || []).length }
}

const isBlank = (line: string) => !/\S/.test(line) || /^[ \t]*(?:>[ \t]*)+$/.test(line)
// A fence, after the quotation marks and list markers it may come after ("6. > ```text" opens one in a quotation in a
// list item: not seen as one, its closing "   > ```" was taken for an opening, a user's document, 2026-12-04).
const FENCE = /^(?:[ \t]*(?:>|(?:[*+-]|\d{1,9}[.)])(?=[ \t])))*[ \t]*(`{3,}|~{3,})/
// A table's delimiter row ("| --- | :-: |"), in a quotation or a list item too.
const DELIMITER = /^[ \t]*(?:>[ \t]?)*[ \t]*\|?[ \t]*:?-+:?[ \t]*(?:\|[ \t]*:?-+:?[ \t]*)*\|?[ \t]*$/
// A line that begins a block of its own: a heading, a list item, a fence, a formula's $$, a thematic break.
const STARTER = /^[ \t]*(?:>[ \t]?)*[ \t]*(?:#{1,6}(?:[ \t]|$)|(?:[*+-]|\d{1,9}[.)])(?:[ \t]|$)|`{3,}|~{3,}|\$\$)/
// A line that is a block by itself: what follows it begins another.
const SINGLE = /^[ \t]*(?:>[ \t]?)*[ \t]*(?:#{1,6}(?:[ \t]|$)|(?:[-*_][ \t]*){3,}$)/

/**
 * The first line of the block a line is in: a paragraph's (or a table's) first line, a list item's, a heading, a
 * fenced block's opening fence. A blank line gives the next block's (or, at the end, the one before). Null: no text.
 */
export function blockStart(lines: string[], line: number): number | null {
    if (!lines.length) return null
    let at = Math.max(0, Math.min(line, lines.length - 1))
    // Fenced blocks (code, formulas) and a front matter, from the top: a line in one is in the block its fence opened.
    let open: { line: number, fence: string, indent: number, quotes: number } | null = null
    if (/^---[ \t]*$/.test(lines[0])) {
        for (let i = 1; i < lines.length; i++) if (/^(?:---|\.\.\.)[ \t]*$/.test(lines[i])) {
            if (at <= i) return 0
            break
        }
    }
    for (let i = 0; i <= at; i++) {
        const l = lines[i]
        if (open) {
            // A fence in a quotation or a list item ends with it: a line out of that container (fewer ">", less indent)
            // is not the fence's. An unclosed "```" in a quotation in a list took every block after it for its code -
            // Ctrl+F2 anywhere below marked a fence's line (a user's document, 2026-12-04).
            const c = containerOf(l)
            const out = !isBlank(l) && (c.quotes < open.quotes || (c.quotes === open.quotes && c.indent < open.indent))
            if (out) open = null
            else {
                const closes = open.fence === '$$' ? /^[ \t]*(?:>[ \t]?)*[ \t]*\$\$[ \t]*$/.test(l) : new RegExp(`^[ \\t]*(?:>[ \\t]?)*[ \\t]*${open.fence[0] === '`' ? '`' : '~'}{${open.fence.length},}[ \\t]*$`).test(l)
                if (i === at) return open.line
                if (closes) open = null
                continue
            }
        }
        const fence = FENCE.exec(l)
        if (fence) { if (i === at) return i; open = { line: i, fence: fence[1], ...containerOf(l) }; continue }
        if (/^[ \t]*(?:>[ \t]?)*[ \t]*\$\$[ \t]*$/.test(l)) { if (i === at) return i; open = { line: i, fence: '$$', ...containerOf(l) } }
    }
    if (isBlank(lines[at])) {
        let down = at
        while (down < lines.length && isBlank(lines[down])) down++
        if (down < lines.length) return blockStart(lines, down)
        let up = at
        while (up >= 0 && isBlank(lines[up])) up--
        return up >= 0 ? blockStart(lines, up) : null
    }
    const asked = at
    while (at > 0 && !STARTER.test(lines[at]) && !isBlank(lines[at - 1]) && !SINGLE.test(lines[at - 1]) && !FENCE.test(lines[at - 1]) && !/^[ \t]*\$\$[ \t]*$/.test(lines[at - 1])) at--
    // A table: each row is a block of its own (the delimiter row is the header's). The whole table was one block, its first
    // line - a row marked anywhere was marked at the table's top (the user's 68, 2026-12-16).
    for (let k = at + 1; k <= Math.min(asked + 1, lines.length - 1); k++) {
        if (isBlank(lines[k])) break
        if (DELIMITER.test(lines[k]) && lines[k].includes('|') && lines[k - 1].includes('|')) {
            if (asked >= k - 1) return asked === k ? k - 1 : asked
            break
        }
    }
    return at
}

/** Marks in order of their lines, one a line. */
function tidy(marks: StoredMark[]): StoredMark[] {
    const seen = new Set<number>()
    return marks.filter(m => !seen.has(m.line) && seen.add(m.line)).sort((a, b) => a.line - b.line)
}

// The line with this text nearest to `near` among lines[from, to), or -1.
function nearest(lines: string[], text: string, near: number, from = 0, to = lines.length): number {
    if (!text) return -1
    let best = -1
    for (let i = from; i < to; i++) {
        if (isBlank(lines[i]) || markText(lines[i]) !== text) continue
        if (best < 0 || Math.abs(i - near) < Math.abs(best - near)) best = i
    }
    return best
}

/**
 * Marks kept from before put on a text that may have changed since (outside the app, or another way the app does not
 * see): each on its line if that line still has its text, else on the nearest line that has; a mark whose text is
 * nowhere is dropped.
 */
export function resolveMarks(marks: StoredMark[], text: string): StoredMark[] {
    const lines = text.split('\n')
    const out: StoredMark[] = []
    for (const m of marks) {
        if (!m || typeof m.line !== 'number' || typeof m.text !== 'string') continue
        const there = m.line >= 0 && m.line < lines.length && !isBlank(lines[m.line]) && markText(lines[m.line]) === m.text
        const line = there ? m.line : nearest(lines, m.text, m.line)
        if (line >= 0) out.push({ line, text: m.text })
    }
    return tidy(out)
}

/**
 * Marks carried through an edit, from the text before it to the text after: the lines before the change and after it
 * keep their marks (moved by the lines the change added or took away); a mark in the changed lines goes to its text
 * where it is still among them, or else stays on the line at its place, which has its new text (its block edited, or
 * split, or joined with the one before) - and is dropped where the change left no text there.
 */
export function trackMarks(marks: StoredMark[], before: string, after: string): StoredMark[] {
    if (!marks.length || before === after) return marks
    const a = before.split('\n'), b = after.split('\n')
    let p = 0
    const most = Math.min(a.length, b.length)
    while (p < most && a[p] === b[p]) p++
    let s = 0
    while (s < most - p && a[a.length - 1 - s] === b[b.length - 1 - s]) s++
    const aEnd = a.length - s, bEnd = b.length - s, shift = b.length - a.length
    const out: StoredMark[] = []
    for (const m of marks) {
        if (m.line < p) out.push(m)
        else if (m.line >= aEnd) out.push({ line: m.line + shift, text: m.text })
        else {
            const at = Math.min(p + (m.line - p), bEnd - 1)
            const found = nearest(b, m.text, at, p, bEnd)
            if (found >= 0) out.push({ line: found, text: m.text })
            else if (bEnd > p && !isBlank(b[at])) out.push({ line: at, text: markText(b[at]) })
        }
    }
    return tidy(out)
}

const same = (a: StoredMark[], b: StoredMark[]) => a.length === b.length && a.every((m, i) => m.line === b[i].line && m.text === b[i].text)

// The document shown: its marks, the text they are lines of, its path and load (what a report is for).
let marks: StoredMark[] = []
let text = ''
let path: string | null = null
let loadId: number | undefined
// Reading mode has no caret: next and previous go on from the mark gone to last.
let readingAt: number | null = null
let view: MarksView | null = null
let host: MarksHost | null = null
let reportTimer = 0
let reportDue = false

export function connectMarksHost(h: MarksHost) {
    host = h
}

export function registerMarksView(v: MarksView): () => void {
    view = v
    // The editor that comes shows what there is (a switch between the visual editor and source mode).
    setTimeout(() => { if (view === v) redraw() }, 0)
    return () => { if (view === v) view = null }
}

function redraw() {
    view?.draw(text, marks.map(m => m.line))
}

// For page checks: the marks as the page has them.
const expose = () => Object.assign(window, { __typedownMarks: { marks: marks.map(m => ({ ...m })), loadId, path } })

/** The marks told to the host (now, or soon: an edit moves them at every report of the typing). */
function report(now: boolean) {
    expose()
    reportDue = true
    clearTimeout(reportTimer)
    if (now) flushMarksReport()
    else reportTimer = window.setTimeout(flushMarksReport, 400)
}

/** A report still waiting goes now, for the document it is about (before another one comes in). */
export function flushMarksReport() {
    clearTimeout(reportTimer)
    if (!reportDue) return
    reportDue = false
    transport.postMessage('MarksChanged', { loadId, path, marks })
}

/**
 * A document in (a load): its marks as the host keeps them, put on its text. Always told back - what the host shows
 * (whether there are marks) is for this load, and marks moved or dropped are kept so.
 */
export function loadMarks(stored: StoredMark[] | null | undefined, newText: string, newPath: string | null | undefined, newLoadId: number | undefined) {
    flushMarksReport()
    text = newText ?? ''
    path = newPath ?? null
    loadId = newLoadId
    readingAt = null
    marks = stored?.length ? resolveMarks(stored, text) : []
    if (stored?.length || marks.length) report(true)
    else expose()
    redraw()
}

/** The page's text changed (typing, an undo, an automation edit): the marks follow it. */
export function syncMarks(newText: string | undefined) {
    if (typeof newText !== 'string' || newText === text) return
    const before = text
    text = newText
    if (!marks.length) return
    const next = trackMarks(marks, before, newText)
    if (!same(next, marks)) {
        marks = next
        report(false)
    }
    redraw()
}

/** One of the commands: toggle (the caret's block), next, previous (round from the end), clear (all in the document). */
export function marksCommand(command: string) {
    if (!host || !view) return
    host.flush()
    syncMarks(host.text())
    const lines = text.split('\n')
    const reading = view.readOnly()
    if (command === 'toggle') {
        // Reading mode has no caret of its own (todo 54: "阅读模式里不能用 Ctrl+F2 加标记（没有选区时）" - it took the caret
        // the editor last had, somewhere out of sight, or nothing): what was clicked or selected; else the mark gone to
        // last; else the block at the window's top - each only while it is in the window (the page scrolled away from
        // the mark gone to, Ctrl+F2 took that mark off, out of sight).
        const seen = (line: number | null) => line !== null && (view!.inView?.(text, line) ?? true) ? line : null
        const caret = reading
            ? seen(view.caretLine(text)) ?? seen(readingAt) ?? view.topLine?.(text) ?? null
            : view.caretLine(text) ?? host.caretLine?.() ?? null
        const start = caret === null ? null : blockStart(lines, caret)
        if (start === null) return
        // A mark anywhere in the block (an edit may have left it on a later line of its paragraph) is the block's.
        const inBlock = marks.filter(m => m.line === start || blockStart(lines, m.line) === start)
        marks = inBlock.length ? marks.filter(m => !inBlock.includes(m)) : tidy([...marks, { line: start, text: markText(lines[start]) }])
        report(true)
        redraw()
    } else if (command === 'next' || command === 'previous') {
        if (!marks.length) return
        let from: number
        if (reading && readingAt !== null && view.inView?.(text, readingAt)) from = readingAt
        else if (reading && view.topLine) {
            // From the window: next is the first mark below the block at its top (that one is in sight), previous the last
            // above it.
            const top = view.topLine(text)
            from = top === null ? (command === 'next' ? -1 : lines.length) : top
        } else {
            const caret = reading && readingAt !== null ? readingAt : (view.caretLine(text) ?? host.caretLine?.() ?? null)
            from = caret === null ? (command === 'next' ? -1 : lines.length) : (blockStart(lines, caret) ?? caret)
        }
        const target = command === 'next'
            ? (marks.find(m => m.line > from) ?? marks[0])
            : ([...marks].reverse().find(m => m.line < from) ?? marks[marks.length - 1])
        readingAt = target.line
        view.goTo(text, target.line)
    } else if (command === 'clear') {
        if (!marks.length) return
        marks = []
        report(true)
        redraw()
    }
}

/** A mark's ribbon clicked (todo 54: "标记旁的书签图标不能点"): that mark taken off, as Notepad++'s bookmark margin does. */
export function removeMarkAt(lineIn: (text: string) => number | null) {
    if (host) { host.flush(); syncMarks(host.text()) }
    const line = lineIn(text)
    if (line === null) return
    const lines = text.split('\n')
    const start = blockStart(lines, line) ?? line
    const gone = marks.filter(m => m.line === line || m.line === start || blockStart(lines, m.line) === start)
    if (!gone.length) return
    marks = marks.filter(m => !gone.includes(m))
    if (readingAt !== null && gone.some(m => m.line === readingAt)) readingAt = null
    report(true)
    redraw()
}

/** The offset in `text` where a line starts. */
export function lineOffset(text: string, line: number): number {
    let at = 0
    for (let i = 0; i < line; i++) {
        const next = text.indexOf('\n', at)
        if (next < 0) return text.length
        at = next + 1
    }
    return at
}

/** The line an offset in `text` is on. */
export function lineOf(text: string, offset: number): number {
    let line = 0
    for (let at = text.indexOf('\n'); at >= 0 && at < offset; at = text.indexOf('\n', at + 1)) line++
    return line
}

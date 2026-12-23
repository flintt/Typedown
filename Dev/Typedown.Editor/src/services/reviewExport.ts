// Review mode's revisions carried into an export that can hold them (Word: its own revisions, docs/todo.md "审阅模式").
// The Markdown is rendered as always, with marks around each revision's text - characters of the private use area, which
// no Markdown rule takes - and the deleted text put back where it was, escaped so it renders as written; the rendered
// page then has the marks turned into <ins> and <del> elements (data-rev, data-rev-source, data-rev-time), or for a
// paragraph added or deleted whole, its element marked data-rev-para. No HTML goes into the Markdown (it would break a
// code span or a code block), and the text exported without them is the document's, untouched.
import type { Revision } from './review'

const INS = '', DEL = '', SEP = '', CLOSE_INS = '', CLOSE_DEL = '', PARA = ''
const ANY_MARK = /[-]/

// The deleted text as it reads: Markdown's punctuation escaped, its lines one.
const literal = (text: string) => text.replace(/\n+/g, ' ').replace(/([\\`*_{}[\]()#+\-.!|~<>$=^&])/g, '\\$1')

const LIST_ITEM_START = /^[ \t]*(?:>[ \t]?)*[ \t]*(?:[*+-]|\d{1,9}[.)])[ \t]/

/**
 * A revision inside a line's block marks only (a task's box ticked, an item's indent): no marks there - they made
 * "- [<del> </del><ins>x</ins>] a" plain text "[x]" - the line goes as it is now, a task still a task.
 */
function inBlockMarks(text: string, r: Revision): boolean {
    const lineStart = text.lastIndexOf('\n', r.curStart - 1) + 1
    const marks = /^[ \t]*(?:>[ \t]?)*[ \t]*(?:(?:[*+-]|\d{1,9}[.)])[ \t]+)?(?:\[[ xX]\][ \t]*)?/.exec(text.slice(lineStart))![0]
    return marks.length > 0 && r.curEnd <= lineStart + marks.length && /^[ \t>*+\-\d.)[\]xX]*$/.test(r.oldText + r.newText)
}

const wholeLines = (text: string, start: number, end: number) =>
    (start === 0 || text[start - 1] === '\n') && (end === text.length || text[end - 1] === '\n')

// Tables. A mark outside a cell breaks the table it is in: one after a row's last | is a cell more than the delimiter
// row has, one in the delimiter row is no delimiter row, deleted text put back between two rows ends the table - and the
// rows came out as paragraphs of pipes (a reader's Word export, 2026-12-08: most of the tables of a document revised in
// review mode). So in a table the marks go inside the cells, a cell each, and the delimiter row is never touched.
const DELIMITER_ROW = /^ {0,3}\|?[ \t]*:?-+:?[ \t]*(?:\|[ \t]*:?-+:?[ \t]*)*\|?[ \t]*$/
const FENCE = /^ {0,3}(`{3,}|~{3,})/
const NONE = 0, ROW = 1, DELIMITER = 2

/** Each line's start and what it is of a table: none of one, a row (the header too), the delimiter row. */
function tableLines(text: string) {
    const lines = text.split('\n')
    const starts: number[] = [], kinds: number[] = new Array(lines.length).fill(NONE)
    for (let i = 0, at = 0; i < lines.length; at += lines[i].length + 1, i++) starts.push(at)
    let fence: string | null = null
    for (let i = 0; i < lines.length; i++) {
        const f = FENCE.exec(lines[i])
        if (f) {
            if (!fence) fence = f[1][0]
            else if (f[1][0] === fence && !lines[i].slice(f[0].length).trim()) fence = null
            continue
        }
        if (fence || i === 0 || kinds[i - 1] !== NONE) continue
        if (!DELIMITER_ROW.test(lines[i]) || !lines[i - 1].includes('|') || !(lines[i].includes('|') || /\|/.test(lines[i - 1].trim().slice(1, -1)))) continue
        if (!lines[i - 1].trim() || FENCE.test(lines[i - 1])) continue
        kinds[i - 1] = ROW
        kinds[i] = DELIMITER
        for (let j = i + 1; j < lines.length && lines[j].trim() && lines[j].includes('|') && !FENCE.test(lines[j]); j++) { kinds[j] = ROW; i = j }
    }
    const lineOf = (offset: number) => {
        let lo = 0, hi = starts.length - 1
        while (lo < hi) { const mid = (lo + hi + 1) >> 1; if (starts[mid] <= offset) lo = mid; else hi = mid - 1 }
        return lo
    }
    return { lines, starts, kinds, lineOf, any: kinds.some(k => k !== NONE) }
}

// Text with a mark around it, inside the emphasis marks it begins and ends with: a mark is a letter to Markdown, and
// "**bold（note）**" with one after it is no bold (its closing ** between a bracket and a letter closes nothing) - a
// bold line put in, a table's bold header cells came out with their asterisks.
const around = (text: string, open: string, close: string) => {
    const [, lead, core, trail] = /^([*_~]*)([\s\S]*?)([*_~]*)$/.exec(text)!
    return core ? lead + open + core + close + trail : open + text + close
}
// The same for a mark that only follows the text (a paragraph's).
const followed = (line: string, mark: string) => {
    const trail = /[*_~]+$/.exec(line)
    return trail && trail.index > 0 ? line.slice(0, trail.index) + mark + trail[0] : line + mark
}
const wrapped = (text: string, open: string, close: string, as: (text: string) => string) => {
    const written = as(text)
    return written === text ? around(text, open, close) : open + written + close
}

// A row's cells (the part of a row given) with a mark around each one's text; the pipes and the spaces by them stay.
const markedCells = (part: string, open: string, close: string, as: (text: string) => string = t => t) =>
    part.split(/((?<!\\)\|)/).map(piece => {
        if (piece === '|') return piece
        const [, lead, core, trail] = /^(\s*)([\s\S]*?)(\s*)$/.exec(piece)!
        return core ? lead + wrapped(core, open, close, as) + trail : piece
    }).join('')

// What a line begins with that makes it the block it is (a quote's >, an item's marker and box, a heading's #).
const BLOCK_MARKS = /^[ \t]*(?:>[ \t]?)*[ \t]*(?:(?:[*+-]|\d{1,9}[.)])[ \t]+)?(?:\[[ xX]\][ \t]+)?(?:#{1,6}[ \t]+)?/
const BLOCK_MARKS_ALONE = /^\s*(?:[>*+-]|#{1,6}|\d{1,9}[.)])\s*$/
// A line with nothing to read in it (a rule, a fence, a formula's $$, a setext underline): no marks.
const NOTHING_TO_READ = /^[\s\-*_=~`$>#|:+.\\]*$/

// A line (or the part of one given) with the mark around its text: after the marks its block begins with when the part
// is the line's start - a mark before a heading's # or an item's marker left them as text.
const markedLine = (part: string, atStart: boolean, open: string, close: string, as: (text: string) => string = t => t) => {
    if (NOTHING_TO_READ.test(part)) return part
    if (atStart && BLOCK_MARKS_ALONE.test(part)) return part
    const marks = atStart ? BLOCK_MARKS.exec(part)![0] : ''
    const rest = part.slice(marks.length)
    return rest.trim() ? marks + wrapped(rest, open, close, as) : part
}

// Deleted text put back as a block (a line, a cell): its bold and italics as they were; with anything else in it that a
// mark could break or that leaves deleted text out (code, a formula, a link, HTML), as it is written.
const asWritten = (text: string) => /[`$<>[\]!\\|]/.test(text) ? literal(text) : text

const TABLE_MARKS_ONLY = /^[\s|:-]*$/
const PIPE = /(?<!\\)\|/

/**
 * Deleted text for the middle of a line, as it reads. Text of several lines, or of a table's source (rows, parts of a
 * delimiter row - a table written again, a table made prose), is its words: no pipes, no delimiter row, no marks of
 * the blocks its lines were, the lines one - as the run of escaped source it was, a deleted table read "\| a \| b \|
 * \| --- \|". '' when it has no words.
 */
function struck(old: string, inRow: boolean): string {
    const lines = old.split('\n')
    const several = lines.filter(l => l.trim()).length > 1
    const trimmed = old.trim()
    const ofTable = inRow ? PIPE.test(old) || TABLE_MARKS_ONLY.test(old)
        : several ? lines.some(l => DELIMITER_ROW.test(l) && l.includes('-')) || lines.filter(l => l.includes('|')).length > 1
            : (TABLE_MARKS_ONLY.test(old) && /\||-{3,}/.test(old)) || /^\|/.test(trimmed) || /(?<!\\)\|$/.test(trimmed)
    const lineWise = several || /\n/.test(old.replace(/\n+$/, '').replace(/^\n+/, '')) || (old.includes('\n') && BLOCK_MARKS.exec(trimmed)![0].length > 0)
    if (!lineWise && !ofTable) return literal(old)
    const words = lines.map((line, i) => {
        if (ofTable) {
            if (TABLE_MARKS_ONLY.test(line)) return ''
            line = line.replace(/(^|(?<!\\)\|)[ \t]*:?-{3,}:?[ \t]*(?=(?<!\\)\||$)/g, '$1').replace(/(?<!\\)\|/g, ' ')
        }
        if (lineWise) line = BLOCK_MARKS_ALONE.test(line) ? '' : line.slice(BLOCK_MARKS.exec(line)![0].length)
        return line.replace(/\*\*|__|~~/g, '').trim()
    }).filter(Boolean).join(' ').replace(/[ \t]+/g, ' ')
    return literal(words)
}

type Table = ReturnType<typeof tableLines>

/**
 * The text put in (start to end of the document's text) with its marks: lines put in whole are paragraphs marked at the
 * end of their first line, as before; a table's rows are marked a cell each; of text put in from the middle of a line
 * over several lines, each line is marked after its block's marks.
 */
function insertion(text: string, table: Table, start: number, end: number, tag: string): string {
    const inserted = text.slice(start, end)
    const first = table.lineOf(start), last = table.lineOf(Math.max(start, end - 1))
    let inTable = false
    for (let i = first; i <= last; i++) if (table.kinds[i] !== NONE) inTable = true
    const whole = wholeLines(text, start, end)
    if (!inTable) {
        if (whole) return /\S/.test(inserted) ? paragraphs(inserted, PARA + 'i' + tag) : inserted
        if (first === last) return start === table.starts[first] ? markedLine(inserted, true, INS + tag, CLOSE_INS) : around(inserted, INS + tag, CLOSE_INS)
    }
    const open = INS + tag
    // Each line's part of it; the lines whole and of no table are gathered and marked as paragraphs, but those of the
    // paragraph the text begins or ends in the middle of (marked as a paragraph, all of it would be an insertion).
    const parts: { text: string, mode: 'done' | 'para' }[] = []
    for (let i = first; i <= last; i++) {
        const lineStart = table.starts[i], lineEnd = lineStart + table.lines[i].length
        const from = Math.max(start, lineStart), to = Math.min(end, lineEnd)
        const part = text.slice(from, to), newline = end > lineEnd ? '\n' : ''
        const full = from === lineStart && (newline === '\n' || (to === lineEnd && end === text.length))
        if (table.kinds[i] === DELIMITER) parts.push({ text: part + newline, mode: 'done' })
        else if (table.kinds[i] === ROW) parts.push({ text: markedCells(part, open, CLOSE_INS) + newline, mode: 'done' })
        else if (full) parts.push({ text: part + newline, mode: 'para' })
        else parts.push({ text: markedLine(part, from === lineStart, open, CLOSE_INS) + newline, mode: 'done' })
    }
    const inLine = (p: { text: string, mode: 'done' | 'para' }) => { p.text = markedLine(p.text.replace(/\n$/, ''), true, open, CLOSE_INS) + (p.text.endsWith('\n') ? '\n' : ''); p.mode = 'done' }
    if (start !== table.starts[first]) for (let k = 1; k < parts.length && parts[k].mode === 'para' && parts[k].text.trim(); k++) inLine(parts[k])
    if (!whole && parts.length && parts[parts.length - 1].mode === 'done') for (let k = parts.length - 2; k >= 0 && parts[k].mode === 'para' && parts[k].text.trim(); k--) inLine(parts[k])
    let out = ''
    for (let k = 0; k < parts.length;) {
        if (parts[k].mode === 'done') { out += parts[k++].text; continue }
        let run = ''
        while (k < parts.length && parts[k].mode === 'para') run += parts[k++].text
        out += /\S/.test(run) ? paragraphs(run, PARA + 'i' + tag) : run
    }
    return out
}

/**
 * Deleted lines put back a line each, as the blocks they were: a table's rows with each cell's text marked deleted, the
 * other lines marked after their block's marks. `rows`: the lines were rows of the table they go back into. Null when
 * they cannot go back this way (a code block: what is deleted in one is left out of the page).
 */
function deletedLines(old: string, tag: string, rows: boolean): string | null {
    if (/^ {0,3}(?:`{3,}|~{3,}|\$\$|<[a-zA-Z!/?])/m.test(old)) return null
    const table = tableLines(old)
    const open = DEL + tag
    return table.lines.map((line, i) => {
        if (!line.trim()) return line
        if (rows ? DELIMITER_ROW.test(line) && !/[^\s|:-]/.test(line) : table.kinds[i] === DELIMITER) return rows ? null : line
        if (rows || table.kinds[i] === ROW) return markedCells(line, open, CLOSE_DEL, asWritten)
        return markedLine(line, true, open, CLOSE_DEL, asWritten)
    }).filter(line => line !== null).join('\n')
}

/**
 * The stretches of a text inside fenced code: from the line after the opening fence to the start of the closing one.
 * Marks there were highlighted with the code (a revision's number came out as a digit of the code in Word: "items.6size")
 * and a line put in marked the whole block as new; the code goes as it is now, as it always did (markRendered).
 */
function codeStretches(text: string): [number, number][] {
    const out: [number, number][] = []
    let open: { mark: string, from: number } | null = null
    for (let at = 0; at <= text.length;) {
        const end = text.indexOf('\n', at) < 0 ? text.length : text.indexOf('\n', at)
        const line = text.slice(at, end)
        const f = /^[ \t]*(?:>[ \t]?)*[ \t]*(`{3,}|~{3,})/.exec(line)
        if (f && !open) open = { mark: f[1], from: end + 1 }
        else if (f && open && f[1][0] === open.mark[0] && f[1].length >= open.mark.length && !line.slice(f[0].length).trim()) { out.push([open.from, at]); open = null }
        at = end + 1
    }
    if (open) out.push([open.from, text.length])
    return out
}

const FENCE_IN = /^[ \t>]*(?:`{3,}|~{3,})/m

/**
 * The text with the marks in: each revision by its index in `revisions`. A whole-line insertion or deletion is marked as
 * paragraphs (a mark at the end of each of its paragraphs' first line); the rest in the line; in a table, in the cells.
 * `only`: the revisions marked (by their index), the others left out - the text there as it is now (markedForExport).
 */
export function markedMarkdown(text: string, revisions: Revision[], options: { only?: Set<number> } = {}): string {
    // A format's marks (Ctrl+B's **) are left as they are: marks around them would break the format. The text goes to
    // Word formatted as it is now (Word's own format revisions are for later).
    // Nor in fenced code (codeStretches): the code as it is now.
    const code = codeStretches(text)
    const inCode = (r: Revision) => !FENCE_IN.test(r.oldText) && !FENCE_IN.test(r.newText) && code.some(([a, b]) => r.curStart >= a && r.curEnd <= b)
    const sorted = revisions.map((r, i) => ({ r, i })).filter(({ r, i }) => !r.format && !inBlockMarks(text, r) && !inCode(r) && (!options.only || options.only.has(i))).sort((a, b) => b.r.curStart - a.r.curStart || b.r.curEnd - a.r.curEnd || b.r.baseStart - a.r.baseStart)
    // (Blocks deleted together, a deletion each at one place: the later in the baseline put in first, so they read in order.)
    const table = tableLines(text)
    let out = text
    for (let n = 0; n < sorted.length; n++) {
        const { r, i } = sorted[n]
        const tag = `${i}${SEP}`
        const before = out.slice(0, r.curStart), inserted = out.slice(r.curStart, r.curEnd), after = out.slice(r.curEnd)
        let line = table.lineOf(r.curStart)
        let atStart = r.curStart === table.starts[line]
        const atEnd = r.curStart === text.length || text[r.curStart] === '\n'
        let old = r.oldText, head = before, lineBreak = ''
        // Lines deleted are told three ways: "line\n" at a line's start, "\nline" at the end of the line above, "line"
        // on the line left empty (its line ending a revision of its own). Read as the first here.
        if (!inserted && old && /\S/.test(old)) {
            if (!atStart && atEnd && old[0] === '\n') {
                old = old.replace(/^\n+/, '') + '\n'
                lineBreak = '\n'
                line++
                atStart = true
            } else if (atStart && atEnd && !old.endsWith('\n')) old += '\n'
        }
        // The line the deleted text goes back into (or before), and the line above it.
        const here = lineBreak && after[0] !== '\n' ? NONE : table.kinds[line] ?? NONE, above = atStart && line > 0 ? table.kinds[line - 1] : NONE
        const oldHasTable = !!old && old.includes('|') && tableLines(old).any
        const ins = inserted ? insertion(text, table, r.curStart, r.curEnd, tag) : ''
        let del = '', rest = ins + after
        if (lineBreak) { head += '\n'; if (rest[0] === '\n') rest = rest.slice(1) }
        if (old && /\S/.test(old)) {
            const wholeOld = atStart && old.endsWith('\n')
            const inline = () => { const words = struck(old, here === ROW); return words ? DEL + tag + words + CLOSE_DEL : '' }
            const apart = (blocks: string) => blocks.replace(/\n*$/, '\n\n')
            // Into a row: inside a cell - after the row's first | when at its start, before its last | when at its
            // end (not when a revision still to be put in is at that place: its place would move - left out then).
            const intoRow = () => {
                del = inline()
                const lead = del && atStart ? /^[ \t]*\|/.exec(rest) : null
                const tail = del && !lead && (rest === '' || rest[0] === '\n') ? /\|[ \t]*$/.exec(head) : null
                if (lead) { head += lead[0]; rest = rest.slice(lead[0].length) }
                else if (tail) {
                    const next = sorted[n + 1]?.r
                    if (next && Math.max(next.curStart, next.curEnd) > tail.index) del = ''
                    else { rest = head.slice(tail.index) + rest; head = head.slice(0, tail.index) }
                }
            }
            if (wholeOld && !inserted) {
                if (above !== NONE) {
                    // Under a row of a table: rows deleted go back as rows; anything else only below the table, a
                    // blank line between; inside the table (it would end it there) as words in the next row's first cell.
                    const rows = !/\n[ \t]*\n/.test(old.trimEnd()) && old.trimEnd().split('\n').every(l => l.includes('|'))
                    const back = rows && here !== DELIMITER ? deletedLines(old.replace(/\n+$/, ''), tag, true) : null
                    if (back !== null && back !== '') del = back + '\n'
                    else if (here === NONE) del = '\n' + apart((oldHasTable ? deletedLines(old, tag, false) : null) ?? paragraphs(old, PARA + 'd' + tag))
                    else if (here === ROW) intoRow()
                } else if (oldHasTable) {
                    del = apart(deletedLines(old, tag, false) ?? inline())
                } else {
                    // A list item deleted whole goes back as the item it was, in its list: a blank line after it split the list
                    // there, the item came out as an empty box and a paragraph, and the next item was split too (the store
                    // pictures' review.docx, 2026-11-07).
                    del = paragraphs(LIST_ITEM_START.test(old) ? old : old.replace(/\n*$/, '\n\n'), PARA + 'd' + tag)
                }
            } else if (wholeOld && above === NONE && here !== DELIMITER && wholeLines(text, r.curStart, r.curEnd) && (oldHasTable || old.indexOf('\n') < old.length - 1)) {
                // Lines replaced by lines (a section written again): the old ones back as the blocks they were, before
                // the new - in one run of escaped text they read as the Markdown's source, a table as its pipes.
                const back = deletedLines(old, tag, false)
                del = back !== null ? apart(back) : inline()
            } else if (here === DELIMITER) {
                // In the delimiter row: nothing can be written there.
            } else if (atStart && BLOCK_MARKS_ALONE.test(old)) {
                // A block's mark alone, changed for another (an item's "-" now "1."): the line is what it is now.
            } else if (here === ROW) {
                intoRow()
            } else del = inline()
        }
        out = head + del + rest
    }
    return out
}

/**
 * The text with the marks in for an export, made sure of. Marks written into Markdown can undo what they are written
 * into (a table, an item's marker, a link), and what a document's revisions are is not foreseen: so the marked text is
 * rendered (`render`: the Markdown as a page, as the export reads it) and must read, with what is deleted taken out,
 * exactly as the document does, with every table and cell the document has. Where it does not, the revisions that undo
 * it are found (by halves) and left out - the text there as it is now, without its revision - and the rest are kept.
 * `left`: how many were left out. `budgetMs`: the time the search may take; what is not settled by then is left out.
 */
export function markedForExport(text: string, revisions: Revision[], render: (markdown: string) => HTMLElement, budgetMs = 5000): { text: string, left: number } {
    const read = (markdown: string, marked: boolean) => {
        const body = render(markdown)
        if (marked) markRendered(body, revisions)
        const tables = body.querySelectorAll('table').length, cells = body.querySelectorAll('td, th').length
        for (const el of Array.from(body.querySelectorAll('del[data-rev], [data-rev-para="del"]'))) el.remove()
        return { words: (body.textContent || '').replace(/\s+/g, ''), tables, cells }
    }
    const want = read(text, false)
    const started = Date.now()
    const good = (only: number[], timed = true) => {
        if (timed && Date.now() - started > budgetMs) return false
        const got = read(markedMarkdown(text, revisions, { only: new Set(only) }), true)
        return got.words === want.words && got.tables >= want.tables && got.cells >= want.cells
    }
    const keep = (list: number[]): number[] => {
        if (!list.length || good(list)) return list
        if (list.length === 1) return []
        const half = list.length >> 1
        return [...keep(list.slice(0, half)), ...keep(list.slice(half))]
    }
    let kept = keep(revisions.map((_, i) => i))
    // (Revisions each fine alone and not together: fewer, until they are. Whatever the time: what is kept is checked.)
    while (kept.length && !good(kept, false)) kept = kept.slice(0, kept.length >> 1)
    return { text: markedMarkdown(text, revisions, { only: new Set(kept) }), left: revisions.length - kept.length }
}

// Each paragraph of whole lines with the mark at the end of its first line (not at its start, where it would hide a
// list marker, a heading's #, a fence).
function paragraphs(text: string, mark: string): string {
    return text.split(/(\n{2,})/).map(part => {
        if (!/\S/.test(part) || /^\n+$/.test(part)) return part
        // (After the line endings a part begins with: the mark was a line of its own there, a paragraph of nothing.)
        const from = part.length - part.replace(/^\n+/, '').length
        const nl = part.indexOf('\n', from)
        return nl < 0 ? part.slice(0, from) + followed(part.slice(from), mark) : part.slice(0, from) + followed(part.slice(from, nl), mark) + part.slice(nl)
    }).join('')
}

const BLOCK = new Set(['P', 'LI', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6', 'BLOCKQUOTE', 'PRE', 'TABLE', 'TR', 'DIV', 'FIGURE'])

/**
 * The rendered page's marks turned into elements. Inside code, formulas and diagrams the revision is not split out: the
 * text there is the document's (what was deleted left out).
 */
export function markRendered(body: HTMLElement, revisions: Revision[]) {
    const doc = body.ownerDocument
    const meta = (el: Element, r: Revision | undefined) => {
        el.setAttribute('data-rev', r?.id ?? '')
        el.setAttribute('data-rev-source', r?.source ?? '')
        el.setAttribute('data-rev-time', String(r?.time ?? ''))
    }
    // Marks in attributes (a link's address an edit went through): taken out.
    for (const el of Array.from(body.querySelectorAll('*')))
        for (const a of Array.from(el.attributes)) if (ANY_MARK.test(a.value)) el.setAttribute(a.name, a.value.replace(/[][di]?\d+|[]/g, ''))
    // A revision open across elements (an insertion with a bold word in it): every text node until it closes is in it.
    let open: { kind: 'ins' | 'del', r: Revision | undefined } | null = null
    const walker = doc.createTreeWalker(body, NodeFilter.SHOW_TEXT)
    const texts: Text[] = []
    for (let n = walker.nextNode(); n; n = walker.nextNode()) texts.push(n as Text)
    for (const node of texts) {
        const inCode = !!node.parentElement?.closest('pre, code, .math-tex, .math-tex-display, .katex, svg')
        const data = node.data
        if (!ANY_MARK.test(data) && !open) continue
        const parts: (string | { kind: 'ins' | 'del', r: Revision | undefined, text: string })[] = []
        let i = 0
        let buffer = ''
        const push = () => {
            if (!buffer) return
            parts.push(open ? { kind: open.kind, r: open.r, text: buffer } : buffer)
            buffer = ''
        }
        while (i < data.length) {
            const c = data[i]
            if (c === INS || c === DEL || c === PARA) {
                const kind = c === PARA ? data[i + 1] : null
                const from = i + 1 + (kind ? 1 : 0)
                const sep = data.indexOf(SEP, from)
                const index = sep > 0 ? parseInt(data.slice(from, sep), 10) : NaN
                const r = Number.isFinite(index) ? revisions[index] : undefined
                i = sep > 0 ? sep + 1 : i + 1
                if (c === PARA) {
                    const block = (node.parentElement?.closest('p, li, h1, h2, h3, h4, h5, h6, pre, blockquote, td, th') ?? node.parentElement) as Element | null
                    if (block && !block.hasAttribute('data-rev-para')) { block.setAttribute('data-rev-para', kind === 'd' ? 'del' : 'ins'); meta(block, r) }
                    continue
                }
                push()
                open = { kind: c === INS ? 'ins' : 'del', r }
                continue
            }
            if (c === CLOSE_INS || c === CLOSE_DEL) {
                push()
                open = null
                i++
                continue
            }
            buffer += c
            i++
        }
        push()
        const fragment = doc.createDocumentFragment()
        for (const p of parts) {
            if (typeof p === 'string') fragment.append(p)
            else if (inCode) { if (p.kind === 'ins') fragment.append(p.text) }
            else {
                const el = doc.createElement(p.kind)
                meta(el, p.r)
                el.textContent = p.text
                fragment.append(el)
            }
        }
        node.replaceWith(fragment)
    }
    // Only blocks are marked whole.
    for (const el of Array.from(body.querySelectorAll('[data-rev-para]'))) if (!BLOCK.has(el.tagName)) el.removeAttribute('data-rev-para')
}

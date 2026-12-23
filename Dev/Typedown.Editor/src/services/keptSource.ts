// The reader's own text kept where they did not edit (sourceMerge.ts), worked out at each change for the part that
// changed only (the user, 2026-12-23: "为啥不在较小的区域进行读取比较").
//
// The whole way (keptSourceWhole, as it was): the export now merged with the source line by line over the whole
// document, the result read back by Muya over the whole document and used only when it reads back as the export - at
// 140,000 characters some 50 ms a change (11 ms the merge, 40 the reading back), at 300,000 some 90.
//
// The local way, from the text the last change gave (which was read back): the lines that changed since then, a window
// of whole top-level blocks around them with at least one block more on each side, the alignment of base and export
// brought up to date by that window (lineMatcher.ts, the same alignment the whole would find, or no local way), the
// merge walked over the window only (mergeWalk passes every base line matched on all sides as the whole walk does, so
// it writes there what the whole walk writes), its ordered lists numbered (they are its own: see the window's edges),
// and the window alone read back - its merged lines and the export's, each between two plain paragraphs. The rest of
// the document is the text the last change gave, as it was. The result is used only when every check below holds;
// anything else, and any exception, and the whole way is taken (and its result is what the local way starts from next).
//
// The window's edges, in the merged text (the last change's, read back with where each top-level block starts):
//   - a block's first line as Muya read it (its lexer's outermost step began there), after a blank line, at a line that
//     does not begin with a space, a tab, ">" or a list marker: every block before it has ended (a list or quotation
//     goes on only by such lines), and the reading of the lines before it does not look past its first line;
//   - not inside a code fence as the list numbering reads fences (orderedLists' own, looser reading);
//   - a line matched on all three sides (base, source, export) - the merge walk passes it whatever came before;
//   - the export's line there after a blank line too.
// The block on each side of the change within the window must come out of the merge as it was, line for line.
//
// Refused, the whole way taken instead, when the window (merged or export, before or after the change) has:
//   - an HTML block or comment, display math ($$, \[ \]): they can run on past blank lines to a closing line of their
//     own, and their ends are not all lines the checks below look at (an HTML block ends at a blank line or at "-->",
//     "</details>" in a line of text);
//   - code fences other than before the change, or left open: a fence opened or closed by the change re-reads every
//     line after it (the check is by the lines that could open or close one, in any container - more than real fences);
//   - a link reference definition ([id]: url) or anything of a footnote ([^): they are the document's, not a block's -
//     Muya moves footnote definitions to the end and a definition anywhere decides what a reference is;
//   - a table's line (a "|"): a table's padding and widths are the table's own, but a row taken in by the paragraph
//     above it or a delimiter row typed under a line turns blocks into one another across what looked like edges;
//   - a line of = or - under a line of text (a setext heading's underline), a lazy line (a quotation's or list item's
//     line written without its marks, which the block above takes in);
//   - the document's first line, as front matter's (---, +++, ;;;, {);
//   - in the lines the change touched: an ordered list's item (its numbers are the list's, and Muya renumbers it from
//     its first item; a list around the change is numbered by the window alone, which reads it whole);
// or when the window's merged text does not read back as the export's window, the export's window does not read back as
// itself (its edges are not a block's), or the two read as other blocks (another count or kind).
//
// Where the source does not end its last line, the last change's way of ending is kept while the window does not reach
// the end; reaching it, the whole way. Found to give exactly what the whole way gives by keep-source-local-check
// (documents of the repository and generated ones, random edits of every kind above, each change worked out both ways).

import { alignmentOf, masked, mergeKeepingNotes, mergeSource, mergeWalk, splitLines, MergeTrace, TopLevel, alignment, cursorIn } from './sourceMerge'
import { endsInFence, fenceStates, isListItem, isOrderedItem, numberedAsSource, orderedLists, Item } from './orderedLists'
import { LineMatcher } from './lineMatcher'

export interface BlockStart { line: number, type: string }
/** Muya's reading back of a text (normalizeMarkdown), with where its top-level blocks start if asked. */
export type Normalize = (text: string, blockStarts?: BlockStart[]) => string
export interface Imported { source: string, normalized: string }

/** For page checks: what was kept, what fell back, which way and why not the local one. */
export const sourceKept = { kept: 0, fellBack: 0, last: '', local: 0, whole: 0, why: {} as Record<string, number> }

// What does not change for a load: its lines, masked (alignment), matched, its source's ordered lists.
interface Load { source: string[], base: string[], mBase: string[], toSource: Int32Array, sourceLists: Item[][] }
const loads = new WeakMap<object, Load>()
function loadOf(imported: Imported): Load {
    let load = loads.get(imported)
    if (!load) {
        const source = splitLines(imported.source), base = splitLines(imported.normalized)
        load = { source, base, mBase: base.map(masked), toSource: alignment(base, source), sourceLists: orderedLists(source) }
        loads.set(imported, load)
    }
    return load
}

// The last change's text and what it gave, with what a change after it is worked out from.
interface State {
    markdown: string
    lines: string[]
    /** Where each of `lines` starts in `markdown`, and its length at the end. */
    offsets: Int32Array
    /** Base (masked) -> export (masked) lines. */
    align: LineMatcher
    /** The merge: its lines (numbered), their text, where each line starts in it. */
    out: string[]
    text: string
    outOffsets: Int32Array
    /** mergeWalk's trace: out index of each base line matched on all sides; whether each step kept the source's writing. */
    outAt: Int32Array
    keptAt: Uint8Array
    keptCount: number
    /** Each out line: whether Muya's reading began a top-level block there; whether orderedLists is in a fence there. */
    blockStart: Uint8Array
    olFence: Uint8Array
    /** The text given (the merge, its last line break left out where the source has none). */
    result: string
    /** The caret's lines, export -> result (cursorIn), once asked for. */
    cursor: LineMatcher | null
}
const states = new WeakMap<object, State>()

/**
 * For page checks only: a check of the local way left out on purpose (`skip`, comma-separated: 'read back', 'fences',
 * 'lines', 'blocks', or 'numbering': the window's ordered lists not numbered),
 * to show the comparison with the whole way finds what it guards against (keep-source-local-check).
 */
export const keepSourceTesting = { skip: '' }

const blank = (line: string | undefined) => line != null && /^[ \t]*\n?$/.test(line)
// A line that ends every block and list before it (after a blank line): text from its first column, not a quotation's
// or a list item's.
const starter = (line: string) => /^[^ \t>\n]/.test(line) && !isListItem(line)
const SENTINEL = 'typedownwindowedgeq7z'

/**
 * The text to give the host for Muya's export `markdown` of a document loaded as `imported`: the source's own lines
 * where they were not edited (sourceMerge), else the export. `local`: worked out from the last change's where it can.
 */
export function keptSource(normalize: Normalize, imported: Imported, markdown: string, local = true): string {
    if (imported.source === imported.normalized) return withSourceEnd(normalize, imported.source, markdown, markdown)
    const load = loadOf(imported)
    if (local) {
        const state = states.get(imported)
        if (state) {
            let why: string
            try {
                const result = localMerge(normalize, imported, load, state, markdown)
                if (typeof result === 'string') {
                    sourceKept.local++
                    sourceKept.kept++
                    sourceKept.last = 'kept'
                    return result
                }
                why = result.why
            } catch (e) {
                why = 'exception: ' + (e as Error).message
            }
            sourceKept.why[why] = (sourceKept.why[why] ?? 0) + 1
            // The state stays the last change's, good for the next one (the whole way below puts this one's in its
            // place where it can); after an exception it is not trusted.
            if (why.startsWith('exception')) states.delete(imported)
        }
    }
    sourceKept.whole++
    return keptSourceWhole(normalize, imported, load, markdown, local)
}

/**
 * keptSource the local way only: null where it cannot be worked out so (the caller puts the whole way off while the
 * reader types, Muya/index.tsx MERGE_DEFER_COST).
 */
export function keptSourceLocal(normalize: Normalize, imported: Imported, markdown: string): string | null {
    if (imported.source === imported.normalized) return null
    const state = states.get(imported)
    if (!state) return null
    try {
        const result = localMerge(normalize, imported, loadOf(imported), state, markdown)
        if (typeof result === 'string') {
            sourceKept.local++
            sourceKept.kept++
            sourceKept.last = 'kept'
            return result
        }
        sourceKept.why[result.why] = (sourceKept.why[result.why] ?? 0) + 1
    } catch (e) {
        const why = 'exception: ' + (e as Error).message
        sourceKept.why[why] = (sourceKept.why[why] ?? 0) + 1
        states.delete(imported)
    }
    return null
}

/** Whether the next change can be worked out locally (a state is kept for the load). */
export const hasLocalState = (imported: Imported) => states.has(imported)

/** Forgets the local state of a load (the page checks, to compare both ways from the same start). */
export const forgetLocalState = (imported: Imported) => { states.delete(imported) }

// The whole way, as it was; `seed`: the state for the local way kept when it took the plain merge.
function keptSourceWhole(normalize: Normalize, imported: Imported, load: Load, markdown: string, seed: boolean): string {
    let merged: string | null
    // Whether a text reads back as the export: the same merged text was asked about three times on the way that keeps the
    // source, a whole parse each (8 keys in a 149,000-character document: 24 parses, ~62 ms a key - the audit's P02).
    let askedText: string | null = null, askedAnswer = false
    let askedStarts: BlockStart[] | undefined
    const readsBack = (text: string) => {
        if (text !== askedText) {
            askedText = text
            askedStarts = seed ? [] : undefined
            askedAnswer = normalize(text, askedStarts) === markdown
        }
        return askedAnswer
    }
    let plainWay: { current: string[], mCurrent: string[], toCurrent: Int32Array, top: TopLevel, trace: MergeTrace, merged: string } | null = null
    try {
        const current = splitLines(markdown)
        const mCurrent = current.map(masked)
        const top = {} as TopLevel
        const toCurrent = alignmentOf(load.mBase, mCurrent, top)
        const trace: MergeTrace = { outAt: new Int32Array(load.base.length).fill(-1), keptAt: new Uint8Array(load.base.length + 1) }
        merged = mergeSource(load.source, load.base, current, load.toSource, true, toCurrent, trace)
        if (merged != null) plainWay = { current, mCurrent, toCurrent, top, trace, merged }
        // A list numbered the document's way that does not read back the same (its first number changed): as Muya
        // numbers it, the rest of the source still kept.
        if (merged != null && !readsBack(merged)) {
            const plain = mergeSource(load.source, load.base, current, load.toSource, false, toCurrent)
            if (plain != null && readsBack(plain)) merged = plain
        }
        // Footnote definitions where the source has them: Muya writes them all at the end, and the merge could not keep
        // one an edit was next to (or of) - it came out moved, the paragraph after it before it.
        if (merged == null || !readsBack(merged)) {
            const kept = mergeKeepingNotes(load.source, load.base, current)
            if (kept != null && readsBack(kept)) merged = kept
        }
        if (merged == null) return withSourceEnd(normalize, imported.source, markdown, markdown)
        if (!readsBack(merged)) {
            sourceKept.fellBack++
            sourceKept.last = 'fell back: the merge did not read back as the export'
            return markdown
        }
    } catch (e) {
        sourceKept.fellBack++
        sourceKept.last = 'fell back: ' + (e as Error).message
        return markdown
    }
    sourceKept.kept++
    sourceKept.last = 'kept'
    const result = withSourceEnd(normalize, imported.source, merged, markdown)
    if (seed && plainWay && merged === plainWay.merged && askedText === merged && askedStarts) {
        try {
            states.set(imported, seeded(load, markdown, plainWay, askedStarts, result))
        } catch {
            states.delete(imported)
        }
    }
    return result
}

function lineOffsets(lines: string[]): Int32Array {
    const offsets = new Int32Array(lines.length + 1)
    for (let i = 0; i < lines.length; i++) offsets[i + 1] = offsets[i] + lines[i].length
    return offsets
}

function seeded(load: Load, markdown: string, way: { current: string[], mCurrent: string[], toCurrent: Int32Array, top: TopLevel, trace: MergeTrace, merged: string },
    starts: BlockStart[], result: string): State {
    const out = way.trace.lines ?? []
    const blockStart = new Uint8Array(out.length)
    for (const s of starts) if (s.line < out.length) blockStart[s.line] = 1
    let keptCount = 0
    for (let i = 0; i < way.trace.keptAt.length; i++) keptCount += way.trace.keptAt[i]
    return {
        markdown, lines: way.current, offsets: lineOffsets(way.current),
        align: LineMatcher.from(load.mBase, way.mCurrent, way.toCurrent, way.top),
        out, text: way.merged, outOffsets: lineOffsets(out),
        outAt: way.trace.outAt, keptAt: way.trace.keptAt, keptCount,
        blockStart, olFence: fenceStates(out), result, cursor: null
    }
}

// The line that holds offset x of a text of these line offsets (x at the end of a text ending in a line break: the
// line after the last).
function lineAt(offsets: Int32Array, lineCount: number, text: string, x: number): number {
    let lo = 0, hi = lineCount
    while (lo < hi) {
        const mid = (lo + hi + 1) >> 1
        if (offsets[mid] <= x) lo = mid
        else hi = mid - 1
    }
    if (lo === lineCount && lineCount > 0 && !text.endsWith('\n')) lo = lineCount - 1
    return lo
}

type Local = string | { why: string }

// What makes a window's lines the whole way's to work out (see the head of the file), on lines of any of its versions:
// in the whole window (`changed` false) the document's own things - definitions, footnotes, front matter; in the blocks
// the change is in (`changed` true) the rest.
function refusedLines(lines: string[], from: number, to: number, documentStart: boolean, changed: boolean): string | null {
    let quoted = false, listed = false
    for (let i = from; i < to; i++) {
        const line = lines[i]
        if (!changed) {
            if (line.includes('[^') || /^[ \t>]*(?:(?:[*+-]|\d{1,9}[.)])[ \t]+)*\[[^\]]*\]:/.test(line)) return 'definition'
            if (i === 0 && documentStart && /^(?:---|\+\+\+|;;;|\{)[ \t]*\n?$/.test(line)) return 'front matter'
            continue
        }
        if (/^[ \t>]*</.test(line) || line.includes('-->')) return 'html'
        if (line.includes('$$') || /^[ \t>]*\\[[\]]/.test(line)) return 'math'
        if (line.includes('|')) return 'table'
        if (blank(line)) { quoted = false; listed = false; continue }
        const previousText = i > from && !blank(lines[i - 1])
        if (previousText && /^ {0,3}(?:=+|-+)[ \t]*\n?$/.test(line)) return 'setext'
        const quote = /^ {0,3}>/.test(line)
        if (quoted && !quote) return 'lazy line'
        if (listed && !/^[ \t]/.test(line) && !isListItem(line)) return 'lazy line'
        quoted = quote || (quoted && previousText)
        listed = isListItem(line) || (listed && /^[ \t]/.test(line))
    }
    return null
}

// The lines that could open or close a code fence, in any container (more than Muya's fences).
const FENCE_LIKE = /^[ \t>]*(?:(?:[*+-]|\d{1,9}[.)])[ \t]+)*(`{3,}|~{3,})/
const fenceLines = (lines: string[], from: number, to: number) => {
    const found: string[] = []
    for (let i = from; i < to; i++) if (FENCE_LIKE.test(lines[i])) found.push(lines[i])
    return found.join('\u0000')
}
// Whether the lines, read from outside a fence, leave one open (top-level fences as CommonMark closes them).
const leavesFenceOpen = (lines: string[], from: number, to: number) => {
    let fence: string | null = null
    for (let i = from; i < to; i++) {
        const m = /^ {0,3}(`{3,}|~{3,})(.*)$/.exec(lines[i].replace(/\n$/, ''))
        if (!m) continue
        if (fence) { if (m[1][0] === fence[0] && m[1].length >= fence.length && !m[2].trim()) fence = null }
        else fence = m[1]
    }
    return fence !== null
}

function localMerge(normalize: Normalize, imported: Imported, load: Load, st: State, C: string): Local {
    const P = st.markdown
    if (C === P) return st.result
    const nP = st.lines.length
    // The lines changed: [a, pe) of the last text, `fresh` in their place.
    const n = Math.min(P.length, C.length)
    let x = 0
    while (x < n && P.charCodeAt(x) === C.charCodeAt(x)) x++
    let y = 0
    while (y < n - x && P.charCodeAt(P.length - 1 - y) === C.charCodeAt(C.length - 1 - y)) y++
    const shift = C.length - P.length
    const a = lineAt(st.offsets, nP, P, x)
    const tailStart = P.length - y
    let pe = a
    while (pe < nP && (st.offsets[pe] < tailStart || (st.offsets[pe] === tailStart && !(tailStart + shift === 0 || C.charCodeAt(tailStart + shift - 1) === 10)))) pe++
    const freshText = C.slice(st.offsets[a], (pe < nP ? st.offsets[pe] : P.length) + shift)
    const fresh = splitLines(freshText)
    const lineShift = fresh.length - (pe - a)
    const Clines = st.lines.slice(0, a).concat(fresh, st.lines.slice(pe))
    const nC = Clines.length

    const B = load.base, S = load.source, nB = B.length
    const curToBase = st.align.yToX
    const out = st.out
    // A window's edge at line p of the last text (see the head of the file).
    const edge = (p: number) => {
        if (p === 0 || p === nP) return true
        if (!blank(st.lines[p - 1])) return false
        const b = curToBase[p]
        if (b < 0 || load.toSource[b] < 0) return false
        const o = st.outAt[b]
        return o > 0 && blank(out[o - 1]) && st.blockStart[o] === 1 && starter(out[o]) && st.olFence[o] === 0
    }
    // The chunks the change is in (between blank lines of the export): from c1, to c2 (each the first line of a chunk,
    // after an unchanged blank line on both sides of the change). The window: from an edge before c1 to one after c2 -
    // a block or more on each side of the change.
    const chunkStart = (p: number) => p === 0 || (blank(st.lines[p - 1]) && !blank(st.lines[p]))
    let c1 = Math.min(a, nP)
    while (c1 > 0 && (c1 === nP || !chunkStart(c1))) c1--
    let ps = c1 > 0 ? c1 - 1 : 0
    while (ps > 0 && !edge(ps)) ps--
    let c2 = pe < nP ? pe + 1 : nP
    while (c2 < nP && !chunkStart(c2)) c2++
    // After: the first edge from c2 on (c2 itself, or the end of a list the change is in - a list's items are no edges),
    // then the next: a whole block after the one the change is in.
    let e = c2
    while (e < nP && !edge(e)) e++
    if (e < nP) e++
    while (e < nP && !edge(e)) e++
    const bs = ps === 0 ? 0 : curToBase[ps]
    const be = e === nP ? nB : curToBase[e]
    const os = ps === 0 ? 0 : st.outAt[bs]
    const oe = e === nP ? out.length : st.outAt[be]
    const j0 = ps === 0 ? 0 : load.toSource[bs]
    const jE = e === nP ? S.length : load.toSource[be]
    const k0 = ps
    const kE = e === nP ? nC : e + lineShift

    // The alignment of base and export, brought up to date by the lines changed.
    const update = st.align.update(null, { from: a, to: pe, lines: fresh.map(masked) })
    if (!update.ok) return { why: update.why }
    const toCur = update.xToY
    const oldToCur = st.align.xToY
    for (let b = update.range.x0; b < update.range.x1; b++) {
        if (b >= bs && b < be) continue
        const was = oldToCur[b]
        const moved = was < 0 ? -1 : was < a ? was : was >= pe ? was + lineShift : -2
        if (toCur[b] !== moved) return { why: 'alignment changed outside the window' }
    }
    if (ps > 0 && toCur[bs] !== ps) return { why: 'window start not matched' }
    if (e < nP && toCur[be] !== kE) return { why: 'window end not matched' }

    // The merge of the window.
    const segment: string[] = []
    const origins: number[] = []
    const outAt = st.outAt.slice()
    outAt.fill(-1, bs, be)
    const keptAt = st.keptAt.slice()
    keptAt.fill(0, bs, be)
    if (be === nB) keptAt[nB] = 0
    mergeWalk(S, B, Clines, load.toSource, toCur, bs, j0, k0, be, jE, kE, segment, origins, { outAt, keptAt }, os)
    let keptCount = st.keptCount
    for (let i = bs; i < be; i++) keptCount += keptAt[i] - st.keptAt[i]
    if (be === nB) keptCount += keptAt[nB] - st.keptAt[nB]
    // Nothing of the source kept: the whole way says whether its numbers still make it the source's.
    if (keptCount === 0) return { why: 'nothing kept' }
    // Its ordered lists numbered: each lies within it (its edges end every list), read from outside a fence.
    const seg = keepSourceTesting.skip.includes('numbering') ? segment : numberedAsSource(segment, origins, S, load.sourceLists)

    // The blocks on each side of the change as they were.
    let cp = 0
    const oldLength = oe - os
    while (cp < seg.length && cp < oldLength && seg[cp] === out[os + cp]) cp++
    let cs = 0
    while (cs < seg.length - cp && cs < oldLength - cp && seg[seg.length - 1 - cs] === out[oe - 1 - cs]) cs++
    // The blocks the change is in, in the merged text (as Muya read the last one): [o1, o2) - after a block or more
    // of it the same as before, and before one (where the document goes on).
    let o1 = os + cp
    while (o1 > os && !st.blockStart[o1]) o1--
    let o2 = oe - cs
    while (o2 < oe && !st.blockStart[o2]) o2++
    if (os > 0 && o1 <= os) return { why: 'block before changed' }
    if (oe < out.length && o2 >= oe) return { why: 'block after changed' }

    // What the window may hold.
    const atStart = ps === 0
    const testingSkips = (what: string) => keepSourceTesting.skip.split(',').includes(what)
    // The blocks the change is in: between the blocks before and after it (the same lines in every version).
    const refused = testingSkips('lines') ? null
        : refusedLines(st.lines, ps, e, atStart, false) ?? refusedLines(Clines, ps, kE, atStart, false)
        ?? refusedLines(out, os, oe, atStart, false) ?? refusedLines(seg, 0, seg.length, atStart, false)
        ?? refusedLines(st.lines, c1, c2, atStart, true) ?? refusedLines(Clines, c1, c2 < nP ? c2 + lineShift : nC, atStart, true)
        ?? refusedLines(out, o1, o2, atStart, true) ?? refusedLines(seg, o1 - os, seg.length - (oe - o2), atStart, true)
    if (refused) return { why: refused }
    if (!testingSkips('fences')) {
        if (fenceLines(out, os, oe) !== fenceLines(seg, 0, seg.length) || fenceLines(st.lines, ps, e) !== fenceLines(Clines, ps, kE)) return { why: 'fence changed' }
        if (leavesFenceOpen(seg, 0, seg.length) || leavesFenceOpen(Clines, ps, kE) || endsInFence(seg)) return { why: 'fence open' }
    }
    for (let i = a; i < pe; i++) if (isOrderedItem(st.lines[i])) return { why: 'ordered list' }
    for (const line of fresh) if (isOrderedItem(line)) return { why: 'ordered list' }
    for (let i = cp; i < seg.length - cs; i++) if (isOrderedItem(seg[i])) return { why: 'ordered list' }
    for (let i = os + cp; i < oe - cs; i++) if (isOrderedItem(out[i])) return { why: 'ordered list' }

    // The window read back: the merged lines as the export's, between two plain paragraphs (where the document goes on).
    const before = os > 0 ? SENTINEL + '\n\n' : ''
    const after = oe < out.length ? SENTINEL + '\n' : ''
    const segText = seg.join('')
    const currentWindow = before + Clines.slice(k0, kE).join('') + after
    const startsM: BlockStart[] = [], startsC: BlockStart[] = []
    if (normalize(before + segText + after, startsM) !== currentWindow && !testingSkips('read back')) return { why: 'window does not read back' }
    if (normalize(currentWindow, startsC) !== currentWindow) return { why: "export's window does not read back" }
    const skip = before ? 2 : 0
    const inside = (starts: BlockStart[], lines: number) => starts.filter(s => s.line >= skip && s.line < skip + lines)
    const blocksM = inside(startsM, seg.length), blocksC = inside(startsC, kE - k0)
    if ((blocksM.length !== blocksC.length || blocksM.some((s, i) => s.type !== blocksC[i].type)) && !testingSkips('blocks')) return { why: 'blocks differ' }

    // The text: the last one's outside the window. Its end: as the last change had it while the window does not reach it.
    const text = st.text.slice(0, st.outOffsets[os]) + segText + st.text.slice(st.outOffsets[oe])
    let result = text
    if (!imported.source.endsWith('\n') && text.endsWith('\n')) {
        if (oe === out.length) return { why: 'end' }
        result = st.result.length === st.text.length ? text : text.slice(0, -1)
    }

    // Taken: the state is this change's.
    update.commit()
    const outShift = seg.length - oldLength
    for (let b = be; b < nB; b++) if (outAt[b] >= 0) outAt[b] += outShift
    const newOut = out.slice(0, os).concat(seg, out.slice(oe))
    const blockStart = new Uint8Array(newOut.length)
    blockStart.set(st.blockStart.subarray(0, os), 0)
    for (const s of blocksM) blockStart[os + s.line - skip] = 1
    blockStart.set(st.blockStart.subarray(oe), os + seg.length)
    const olFence = new Uint8Array(newOut.length)
    olFence.set(st.olFence.subarray(0, os), 0)
    olFence.set(fenceStates(seg), os)
    olFence.set(st.olFence.subarray(oe), os + seg.length)
    const outOffsets = new Int32Array(newOut.length + 1)
    outOffsets.set(st.outOffsets.subarray(0, os + 1), 0)
    for (let i = 0; i < seg.length; i++) outOffsets[os + i + 1] = outOffsets[os + i] + seg[i].length
    const textShift = text.length - st.text.length
    for (let i = oe + 1; i <= out.length; i++) outOffsets[i + outShift] = st.outOffsets[i] + textShift
    const offsets = new Int32Array(nC + 1)
    offsets.set(st.offsets.subarray(0, a + 1), 0)
    for (let i = 0; i < fresh.length; i++) offsets[a + i + 1] = offsets[a + i] + fresh[i].length
    for (let i = pe + 1; i <= nP; i++) offsets[i + lineShift] = st.offsets[i] + shift

    // The caret's match (export -> result), by the same lines changed on each side, while it holds.
    let cursor: LineMatcher | null = null
    if (st.cursor && (P.endsWith('\n') === C.endsWith('\n')) && (st.result.endsWith('\n') === result.endsWith('\n')) && oe < out.length && pe < nP) {
        const u = st.cursor.update({ from: a, to: pe, lines: fresh }, { from: os + cp, to: oe - cs, lines: seg.slice(cp, seg.length - cs) })
        if (u.ok) { u.commit(); cursor = st.cursor }
    }

    Object.assign(st, {
        markdown: C, lines: Clines, offsets, out: newOut, text, outOffsets, outAt, keptAt, keptCount,
        blockStart, olFence, result, cursor
    })
    return result
}

/**
 * The caret of the export `markdown` where it is in `text` (cursorIn), by the match kept for the load's last change
 * where `text` is what it gave.
 */
export function cursorInKept<T extends { anchor?: { line: number, ch: number }, focus?: { line: number, ch: number } }>(imported: Imported | undefined, markdown: string, text: string, cursor: T): T {
    const st = imported && states.get(imported)
    if (!st || st.markdown !== markdown || st.result !== text || !cursor || markdown === text || !cursor.anchor || !cursor.focus) return cursorIn(markdown, text, cursor)
    if (!st.cursor) {
        const from = splitLines(markdown), to = splitLines(text)
        if (markdown.endsWith('\n')) from.push('')
        if (text.endsWith('\n')) to.push('')
        st.cursor = LineMatcher.of(from, to)
    }
    const m = st.cursor
    const place = (pos: { line: number, ch: number }) => {
        const toLines = m.y
        const length = (line: string | undefined) => line == null ? 0 : line.endsWith('\n') ? line.length - 1 : line.length
        if (pos.line >= 0 && pos.line < m.x.length && m.xToY[pos.line] >= 0) return { line: m.xToY[pos.line], ch: Math.min(pos.ch, length(toLines[m.xToY[pos.line]])) }
        let bi = Math.min(pos.line - 1, m.x.length - 1)
        while (bi >= 0 && m.xToY[bi] < 0) bi--
        let ai = Math.max(pos.line + 1, 0)
        while (ai < m.x.length && m.xToY[ai] < 0) ai++
        const lo = bi >= 0 ? m.xToY[bi] + 1 : 0
        const hi = ai < m.x.length ? m.xToY[ai] - 1 : toLines.length - 1
        let line = bi >= 0 ? m.xToY[bi] + (pos.line - bi) : pos.line
        line = Math.max(lo, Math.min(line, Math.max(lo, hi)))
        line = Math.max(0, Math.min(line, toLines.length - 1))
        return { line, ch: Math.min(pos.ch, length(toLines[line])) }
    }
    return { ...cursor, anchor: place(cursor.anchor), focus: place(cursor.focus) }
}

// The document's end as the source has it: Muya writes a line break at the end of every document, and one written
// without (the user's file) got one at the first edit. Only where it reads back the same.
export function withSourceEnd(normalize: Normalize, source: string, text: string, markdown: string): string {
    if (source.endsWith('\n') || !text.endsWith('\n')) return text
    const trimmed = text.replace(/\n$/, '')
    try {
        return normalize(trimmed) === markdown ? trimmed : text
    } catch {
        return text
    }
}

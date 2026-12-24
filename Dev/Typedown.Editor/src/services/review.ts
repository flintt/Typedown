// Review mode (docs/todo.md, "审阅模式"): the revisions are the differences between the document and its baseline - the
// text as last saved when review began, with the revisions accepted since written into it. Nothing is written into the
// Markdown: the host keeps the baseline and each revision's metadata (who made it, when) in the app's own data.
//
// The differences are worked out afresh after every change (a line diff, then a word diff inside the lines that
// differ; a CJK character counts as a word), and each one is matched with the revisions known before the change, so
// that the source and time of a revision stay with it while the text around it is edited. A revision the change
// touched is the change's; one it did not keeps what it had.

import { numbersMasked } from './orderedLists'

export type RevisionKind = 'insert' | 'delete' | 'replace'

/** A place where the document differs from the baseline, by offsets in both. */
export interface Hunk {
    baseStart: number
    baseEnd: number
    curStart: number
    curEnd: number
}

/** Who made a change: the reader (name '') or an automation client by its program name and session. */
export interface RevisionSource {
    name: string
    session?: string
    /** The automation edit that made it (its operationId): the client asks by it whether it was accepted or rejected. */
    op?: string
}

export const YOU: RevisionSource = { name: '' }

export interface Revision extends Hunk {
    id: string
    kind: RevisionKind
    /** The baseline's text here (deleted or replaced). */
    oldText: string
    /** The document's text here (inserted or the replacement). */
    newText: string
    /** The program's name, '' for the reader. */
    source: string
    session?: string
    /** The automation edit (operationId) it came from, if one did. */
    op?: string
    /** When it was made (ms since 1970). */
    time: number
    /**
     * One format the reader applied (the two ** of a bold made with Ctrl+B): the id of the group's first revision, and
     * the mark - accepted, rejected and counted together.
     */
    group?: string
    format?: string
    /** What it changes of the structure, its words the same (structureChange): drawn at the block's left. */
    structure?: string
}

/** What a revision is known by when the host keeps it: its place in the baseline and its text there and now. */
export interface StoredRevision {
    id: string
    kind?: RevisionKind
    baseStart: number
    baseEnd: number
    oldText?: string
    newText: string
    source: string
    op?: string
    session?: string
    time: number
    /** Where its text is in the document as reported (matched again only where that text still is). */
    curStart?: number
    curEnd?: number
    group?: string
    format?: string
    /** The line it starts on in the document (1-based) and that line's beginning: "the block it is in", for the record. */
    line?: number
    block?: string
}

// ---- tokens ----

// A word of letters or digits; any CJK character (and kana, hangul) alone; a run of spaces; a line break; any other
// character alone. Words make a replaced word one revision instead of a few letters of it.
const TOKEN = /[぀-ヿ㐀-䶿一-鿿豈-﫿가-힯]|[\p{L}\p{N}_]+|[ \t]+|\n|[\s\S]/gu

export function tokenize(text: string): string[] {
    return text.match(TOKEN) ?? []
}

// ---- the diff ----

type Op = { a: number, b: number, aLen: number, bLen: number }

/**
 * Which ways the last diffTexts took, for the page checks (Tools/EditorBench/review-matrix.js): lines paired and
 * compared by words, lines taken as deleted or added whole, groups too big to pair compared as one run of words, and
 * comparisons given up past their cost (the whole middle one replacement).
 */
export const diffPaths = { local: 0, pairs: 0, wholeLines: 0, unpairedGroups: 0, gaveUp: 0 }

/**
 * The edits turning a into b (Myers' algorithm, the common ends taken off first), as runs: aLen items of a at a replaced
 * by bLen items of b at b. Equal items compare with ===. Gives up past maxCost differences and reports the whole middle
 * as one replacement.
 */
export function diffSequences<T>(a: T[], b: T[], maxCost = 4000): Op[] {
    let start = 0
    while (start < a.length && start < b.length && a[start] === b[start]) start++
    let endA = a.length, endB = b.length
    while (endA > start && endB > start && a[endA - 1] === b[endB - 1]) { endA--; endB-- }
    const n = endA - start, m = endB - start
    if (n === 0 && m === 0) return []
    if (n === 0 || m === 0) return [{ a: start, b: start, aLen: n, bLen: m }]
    const max = Math.min(n + m, maxCost)
    const offset = max + 1
    const v = new Int32Array(2 * max + 3)
    const trace: Int32Array[] = []
    let found = -1
    for (let d = 0; d <= max && found < 0; d++) {
        // V as it was, only the diagonals this step can read (all of it each step took 64 MB at 2,000 steps).
        trace.push(v.slice(offset - d - 1, offset + d + 2))
        for (let k = -d; k <= d; k += 2) {
            let x = k === -d || (k !== d && v[offset + k - 1] < v[offset + k + 1]) ? v[offset + k + 1] : v[offset + k - 1] + 1
            let y = x - k
            while (x < n && y < m && a[start + x] === b[start + y]) { x++; y++ }
            v[offset + k] = x
            if (x >= n && y >= m) { found = d; break }
        }
    }
    if (found < 0) { diffPaths.gaveUp++; return [{ a: start, b: start, aLen: n, bLen: m }] }
    // Back through the trace: each step one deletion or insertion, the equal runs between them skipped.
    const steps: { a: number, b: number, del: boolean }[] = []
    let x = n, y = m
    for (let d = found; d > 0; d--) {
        const vd = trace[d]
        const o = d + 1
        const k = x - y
        const down = k === -d || (k !== d && vd[o + k - 1] < vd[o + k + 1])
        const prevK = down ? k + 1 : k - 1
        const prevX = vd[o + prevK]
        const prevY = prevX - prevK
        while (x > prevX + (down ? 0 : 1) && y > prevY + (down ? 1 : 0)) { x--; y-- }
        if (down) { y--; steps.push({ a: x, b: y, del: false }) }
        else { x--; steps.push({ a: x, b: y, del: true }) }
        x = prevX
        y = prevY
    }
    steps.reverse()
    // Runs of adjacent steps into one edit each.
    const ops: Op[] = []
    for (const s of steps) {
        const last = ops[ops.length - 1]
        if (last && last.a + last.aLen === s.a && last.b + last.bLen === s.b) {
            if (s.del) last.aLen++
            else last.bLen++
        } else ops.push({ a: s.a, b: s.b, aLen: s.del ? 1 : 0, bLen: s.del ? 0 : 1 })
    }
    return ops.map(o => ({ a: o.a + start, b: o.b + start, aLen: o.aLen, bLen: o.bLen }))
}

const lineStarts = (text: string) => {
    const starts = [0]
    for (let i = text.indexOf('\n'); i >= 0; i = text.indexOf('\n', i + 1)) starts.push(i + 1)
    return starts
}

const splitLines = (text: string) => {
    // Each line with its line break, so that the lines joined are the text.
    const lines = text.split(/(?<=\n)/)
    return lines.length === 1 && lines[0] === '' ? [] : lines
}

/**
 * Where current differs from baseline: the lines that differ, then within them the words. Pure insertions and
 * deletions of whole lines are moved to begin at a line's start where they can, so that a paragraph added between two
 * others is that paragraph and its line break, not the break before it and the paragraph.
 */
export function diffTexts(baseline: string, current: string): Hunk[] {
    diffPaths.local = diffPaths.pairs = diffPaths.wholeLines = diffPaths.unpairedGroups = diffPaths.gaveUp = 0
    if (baseline === current) return []
    return wholeWords(baseline, current, diffParts(baseline, current))
}

/**
 * The hunks widened to whole words: an edge inside a word (letters, digits; not CJK) taken out to the word's edge, in
 * both texts, so a word changed is the word deleted and the word put in - "there" made "this" was "ere" deleted and
 * "is" added (the user's 91, 2026-12-24). Only where the hunk's own text at that edge is a letter too: two marks put
 * inside a word ("para**graph**") or a space splitting one stay what they are. Two hunks the widening brings together
 * inside one word are one. CJK characters are words of their own (no spaces to tell a word by; a run of them up to the
 * punctuation would mark a whole clause for one character), so "天气" made "天空" is still "气" made "空".
 */
export function wholeWords(baseline: string, current: string, hunks: Hunk[]): Hunk[] {
    const letter = (c: string | undefined) => !!c && WORD_CHAR.test(c) && !CJK_CHAR.test(c)
    const out: Hunk[] = []
    for (let i = 0; i < hunks.length; i++) {
        const h = { ...hunks[i] }
        const prev = out[out.length - 1]
        const next = hunks[i + 1]
        const firstIsLetter = () => (h.baseEnd > h.baseStart && letter(baseline[h.baseStart])) || (h.curEnd > h.curStart && letter(current[h.curStart]))
        const lastIsLetter = (x: Hunk) => (x.baseEnd > x.baseStart && letter(baseline[x.baseEnd - 1])) || (x.curEnd > x.curStart && letter(current[x.curEnd - 1]))
        // (Between two hunks the texts are the same: a step back in one is the same step in the other.)
        const fromB = prev ? prev.baseEnd : 0, fromC = prev ? prev.curEnd : 0
        while (h.baseStart > fromB && h.curStart > fromC && letter(baseline[h.baseStart - 1]) && firstIsLetter()) { h.baseStart--; h.curStart-- }
        const toB = next ? next.baseStart : baseline.length, toC = next ? next.curStart : current.length
        while (h.baseEnd < toB && h.curEnd < toC && letter(baseline[h.baseEnd]) && lastIsLetter(h)) { h.baseEnd++; h.curEnd++ }
        if (prev && prev.baseEnd === h.baseStart && prev.curEnd === h.curStart && lastIsLetter(prev) && firstIsLetter()) {
            prev.baseEnd = h.baseEnd
            prev.curEnd = h.curEnd
        } else out.push(h)
    }
    return out
}

// diffTexts before the hunks are widened to whole words.
function diffParts(baseline: string, current: string): Hunk[] {
    // An ordered list's items compared whatever their numbers: an item taken out of 1, 2, 3 (the rest numbered on) is
    // that item deleted, not "第二步 ¶ 3. 第" read across two (the user, 2026-11-07). The numbers that differ are hunks
    // of their own, after (the writing: reviewSession takes them into the baseline).
    const maskedBase = numbersMasked(baseline), maskedCurrent = numbersMasked(current)
    if (maskedBase === baseline && maskedCurrent === current) return diffWords(baseline, current)
    const hunks = maskedBase === maskedCurrent ? [] : diffWords(maskedBase, maskedCurrent)
    const out: Hunk[] = []
    let a = 0, b = 0
    const numbers = (aEnd: number) => {
        // Between hunks the masked texts are the same, character for character: where the texts are not, a number.
        let i = 0
        while (a + i < aEnd) {
            if (baseline[a + i] === current[b + i]) { i++; continue }
            let j = i
            while (a + j < aEnd && baseline[a + j] !== current[b + j]) j++
            out.push({ baseStart: a + i, baseEnd: a + j, curStart: b + i, curEnd: b + j })
            i = j
        }
    }
    for (const h of hunks) {
        numbers(h.baseStart)
        out.push(h)
        a = h.baseEnd; b = h.curEnd
    }
    numbers(baseline.length)
    return out
}

/**
 * diffTexts, compared again only around what changed when there are many hunks: a key typed with 300 revisions compared
 * the whole document's words each time - 344 ms a key on the reviewer's machine, 17 ms more than with review off here (the
 * performance review's P14; the user, 2026-11-24: typing lagged with the revision marks shown). The last texts and their
 * hunks kept; the same baseline and at least LOCAL_DIFF_MIN_HUNKS hunks, the change is widened to the paragraphs about it
 * (at blank lines in no hunk and no fenced code), that stretch compared, the hunks before it kept and those after it
 * moved. No hunk, or no such place: the whole, as before.
 * It was 40 hunks: what the whole costs is the document's length times what differs, not the hunks - the user's 71
 * revisions, long passages added, made 25 hunks, and each key compared the whole (40 to 70 ms here; 2026-11-24).
 */
export const LOCAL_DIFF_MIN_HUNKS = 1

/** A stretch between blank lines longer than this is narrowed to the lines about the change. */
const LOCAL_STRETCH = 2000

let lastDiff: { baseline: string, current: string, hunks: Hunk[] } | null = null

/** For the tests: how many times diffTextsAround compared only about the change, the whole, and kept an addition grown or shrunk. */
export const diffAroundCounts = { around: 0, whole: 0, within: 0 }

export function diffTextsAround(baseline: string, current: string): Hunk[] {
    const before = lastDiff
    let hunks = before && before.baseline === baseline && before.hunks.length >= LOCAL_DIFF_MIN_HUNKS ? diffAround(before, current) : null
    if (hunks) diffAroundCounts.around++
    else { diffAroundCounts.whole++; hunks = diffTexts(baseline, current) }
    lastDiff = { baseline, current, hunks }
    return hunks
}

/** For the tests: the last texts forgotten. */
export function forgetLastDiff() { lastDiff = null }

function diffAround(before: { baseline: string, current: string, hunks: Hunk[] }, current: string): Hunk[] | null {
    const old = before.current
    const region = changedRegion(old, current)
    if (!region) return before.hunks
    // Inside a passage added (not at its first or last character): the same addition, longer or shorter, those after it
    // moved. A key in a passage of 20,032 added compared it again with the baseline, 70 to 270 ms (a user's document,
    // 2026-11-24).
    const delta = current.length - old.length
    const within = before.hunks.findIndex(h => h.baseStart === h.baseEnd && h.curStart < region.from && region.oldTo < h.curEnd)
    if (within >= 0) {
        diffAroundCounts.within++
        return before.hunks.map((h, i) => i < within ? h
            : i === within ? { ...h, curEnd: h.curEnd + delta }
            : { ...h, curStart: h.curStart + delta, curEnd: h.curEnd + delta })
    }
    const fenced = fencedRanges(old)
    // A place between paragraphs the comparison may start or end at: in no hunk (nor at its edge), in no fenced code.
    const free = (p: number) => !before.hunks.some(h => h.curStart <= p && p <= h.curEnd) && !fenced.some(([a, b]) => p > a && p < b)
    // The stretch about the change between two separators (blank lines, or line breaks) at free places.
    const around = (sep: string): [number, number] => {
        const n = sep.length
        let from = 0
        // (From before the change: lastIndexOf took a negative start as 0, and a change at 1 was compared from 2 - its
        // start left out, rejecting all did not give the baseline back.)
        for (let p = region.from >= n ? old.lastIndexOf(sep, region.from - n) : -1; p >= 0; p = p > 0 ? old.lastIndexOf(sep, p - 1) : -1) {
            if (free(p + n) && free(p)) { from = p + n; break }
        }
        let to = old.length
        for (let p = old.indexOf(sep, region.oldTo); p >= 0; p = old.indexOf(sep, p + 1)) {
            if (free(p) && free(p + n)) { to = p; break }
        }
        return [from, to]
    }
    let [from, to] = around('\n\n')
    // A long stretch with no blank line free (a list of many items, each revised): between line breaks - its 150 lines
    // were paired with each other at each key, 33 ms against 7.5 with review off (review-typing-perf-check.js).
    if (to - from > LOCAL_STRETCH) {
        const [lineFrom, lineTo] = around('\n')
        if (lineTo - lineFrom < to - from) [from, to] = [lineFrom, lineTo]
    }
    if (from === 0 && to === old.length) return null
    // The baseline's place for a place in no hunk: the hunks before it moved it by their lengths' difference.
    const toBase = (p: number) => p - before.hunks.filter(h => h.curEnd < p).reduce((d, h) => d + (h.curEnd - h.curStart) - (h.baseEnd - h.baseStart), 0)
    // The document's ends are the baseline's: a deletion at the very end (or start) is at no place in no hunk, and toBase
    // left it out - the last paragraph deleted, then an edit reaching the end, showed the paragraph added (B15, B16).
    const baseFrom = from === 0 ? 0 : toBase(from), baseTo = to === old.length ? before.baseline.length : toBase(to)
    const inside = diffTexts(before.baseline.slice(baseFrom, baseTo), current.slice(from, to + delta))
        .map(h => ({ baseStart: h.baseStart + baseFrom, baseEnd: h.baseEnd + baseFrom, curStart: h.curStart + from, curEnd: h.curEnd + from }))
        // Slid in the whole texts, as the whole's are: in the stretch alone a deletion could not slide past its end ("\n\n2. 二"
        // kept at the item before, not "2. 二\n\n" at its own - reviewMap's 3.15).
        .map(h => slide(before.baseline, current, h))
    return [
        ...before.hunks.filter(h => h.curEnd < from),
        ...inside,
        ...before.hunks.filter(h => h.curStart > to).map(h => ({ ...h, curStart: h.curStart + delta, curEnd: h.curEnd + delta })),
    ]
}

function diffWords(baseline: string, current: string): Hunk[] {
    if (baseline === current) return []
    // The words of everything between what the two have in common at their ends, the fewest words changed: fast while
    // few differ, however long the document (Myers: the length times the words changed). Line by line first, a group of
    // lines was compared apart from the rest - blank lines matched across paragraphs, a letter typed marked its word,
    // Enter deleted a paragraph and added two (review-matrix.js, 2026-11-06). Only when too much differs for that, line
    // by line (diffByLines).
    // The fewest words is not always what reads best: a paragraph edited beside one deleted had the deleted one's words
    // serve the edited one's ("paragraph" kept, ".\n\nThird" made ","). So line by line too (each group of changed lines
    // its best way), and the one marking less taken, a few characters counted for each hunk: one clean deletion beats a
    // few scraps.
    const lines = diffByLines(baseline, current)
    const linePaths = { ...diffPaths }
    const [pre, suf] = wordEnds(baseline, current)
    const words: Hunk[] = []
    const gaveUp = diffPaths.gaveUp
    wordHunks(words, baseline.slice(pre, baseline.length - suf), current.slice(pre, current.length - suf), pre, pre, 3000)
    const cost = (list: Hunk[]) => hunksCost(baseline, current, list)
    // Line by line only where it marks hardly more than the fewest words would (it reads better, it must not mark more).
    const marked = (list: Hunk[]) => list.reduce((n, h) => n + (h.baseEnd - h.baseStart) + (h.curEnd - h.curStart), 0)
    if (diffPaths.gaveUp === gaveUp && (cost(words) <= cost(lines) || marked(lines) > marked(words) + 2)) {
        Object.assign(diffPaths, { local: 1, pairs: 0, wholeLines: 0, unpairedGroups: 0 })
        return words.map(h => slide(baseline, current, h))
    }
    Object.assign(diffPaths, linePaths)
    return lines
}

/**
 * How much a way of telling the differences marks: its characters, a few more for each hunk (one clean deletion beats a
 * few scraps), and more for one that takes a line break with part of a line ("." and the next paragraph's first word made
 * "," - a paragraph deleted, read across two).
 */
function hunksCost(baseline: string, current: string, list: Hunk[]): number {
    let n = 0
    for (const h of list) {
        const a = baseline.slice(h.baseStart, h.baseEnd), b = current.slice(h.curStart, h.curEnd)
        n += a.length + b.length + 3
        const across = (t: string) => t.includes('\n') && /[^\n]/.test(t.replace(/^[^\n]*\n/, '').replace(/\n[^\n]*$/, '')) === false && /[^\n]/.test(t) && !/^\n|\n$/.test(t)
        if ((a.includes('\n') && b.length > 0 && /\S/.test(b)) || (b.includes('\n') && a.length > 0 && /\S/.test(a)) || across(a) || across(b)) n += 10
    }
    return n
}

/** diffTexts line by line, for texts too different to compare word by word at once. */
function diffByLines(baseline: string, current: string): Hunk[] {
    const aLines = splitLines(baseline), bLines = splitLines(current)
    const aStarts = lineStarts(baseline), bStarts = lineStarts(current)
    const hunks: Hunk[] = []
    for (const op of diffSequences(aLines, bLines)) {
        const aFrom = aStarts[op.a] ?? baseline.length, aTo = op.a + op.aLen < aStarts.length ? aStarts[op.a + op.aLen] : baseline.length
        const bFrom = bStarts[op.b] ?? current.length, bTo = op.b + op.bLen < bStarts.length ? bStarts[op.b + op.bLen] : current.length
        if (op.aLen === 0 || op.bLen === 0) {
            hunks.push({ baseStart: aFrom, baseEnd: aTo, curStart: bFrom, curEnd: bTo })
            continue
        }
        // Lines changed, two ways, the one marking less taken (each hunk counting a little, so that one clean deletion
        // beats a few scraps): (1) what the two sides do not have in common at their ends, its words compared - one edit
        // in one place (a letter typed, a word, Enter splitting a paragraph, a format) is exactly that; (2) each line
        // paired with the one it most resembles, the words of a pair compared, a line paired with none added or deleted
        // whole - several edits apart, or a paragraph edited beside one deleted. Line by line alone, a letter typed in a
        // word marked the word and Enter in a paragraph deleted it and added two (review-matrix.js, 2026-11-06).
        const aText = baseline.slice(aFrom, aTo), bText = current.slice(bFrom, bTo)
        const [pre, suf] = commonEnds(aText, bText)
        let local: Hunk[] | null = null
        if (aText.length - pre - suf <= LOCAL_EDIT && bText.length - pre - suf <= LOCAL_EDIT) {
            local = []
            wordHunks(local, aText.slice(pre, aText.length - suf), bText.slice(pre, bText.length - suf), aFrom + pre, bFrom + pre)
        }
        const paired = pairedHunks(aLines.slice(op.a, op.a + op.aLen), bLines.slice(op.b, op.b + op.bLen), aText, bText, aFrom, bFrom)
        const cost = (list: Hunk[]) => hunksCost(baseline, current, list)
        if (local && cost(local) <= cost(paired.hunks)) {
            diffPaths.local++
            hunks.push(...local)
        } else {
            diffPaths.pairs += paired.pairs
            diffPaths.wholeLines += paired.whole
            if (paired.unpaired) diffPaths.unpairedGroups++
            hunks.push(...paired.hunks)
        }
    }
    return hunks.map(h => slide(baseline, current, h))
}

// A group of changed lines compared line by line (diffTexts' second way): the hunks, and how many lines were paired and
// taken whole; too many to pair, its words compared as one run (unpaired).
function pairedHunks(aGroup: string[], bGroup: string[], aText: string, bText: string, aFrom: number, bFrom: number) {
    const hunks: Hunk[] = []
    let pairs = 0, whole = 0
    if (aGroup.length * bGroup.length > 40000) {
        wordHunks(hunks, aText, bText, aFrom, bFrom)
        return { hunks, pairs, whole, unpaired: true }
    }
    // Each line cut into words once, for pairing and then for comparing the pair (P14: cut again for each pair).
    const aTokens = aGroup.map(tokenize), bTokens = bGroup.map(tokenize)
    const steps = pairLines(aTokens, bTokens)
    aGroup = [...aGroup]
    bGroup = [...bGroup]
    let ai = 0, bi = 0
    let a = aFrom, b = bFrom
    let run: Hunk | null = null
    const flush = () => { if (run) hunks.push(run); run = null }
    for (const step of steps) {
        if (step === 'pair') {
            pairs++
            flush()
            const aLine = aGroup.shift()!, bLine = bGroup.shift()!
            wordHunks(hunks, aLine, bLine, a, b, undefined, aTokens[ai++], bTokens[bi++])
            a += aLine.length
            b += bLine.length
        } else if (step === 'del') {
            whole++
            const aLine = aGroup.shift()!
            ai++
            if (run && run.curStart === run.curEnd) run.baseEnd += aLine.length
            else { flush(); run = { baseStart: a, baseEnd: a + aLine.length, curStart: b, curEnd: b } }
            a += aLine.length
        } else {
            whole++
            const bLine = bGroup.shift()!
            bi++
            if (run && run.baseStart === run.baseEnd) run.curEnd += bLine.length
            else { flush(); run = { baseStart: a, baseEnd: a, curStart: b, curEnd: b + bLine.length } }
            b += bLine.length
        }
    }
    flush()
    return { hunks, pairs, whole, unpaired: false }
}

// The words of two texts compared, the hunks at their offsets.
function wordHunks(hunks: Hunk[], aText: string, bText: string, aFrom: number, bFrom: number, maxCost = 2000,
    aTokens = tokenize(aText), bTokens = tokenize(bText)) {
    const aPos = positions(aTokens), bPos = positions(bTokens)
    const ops = diffSequences(aTokens, bTokens, maxCost)
    // Words changed only a space or a mark apart are looked at together as well ("# review" to "eview": the "# r" gone,
    // not "#" made "eview" and "review " deleted - the same number of words).
    for (let i = 0; i < ops.length;) {
        let j = i
        while (j + 1 < ops.length && ops[j + 1].a - (ops[j].a + ops[j].aLen) <= 2 && aPos[ops[j + 1].a] - aPos[ops[j].a + ops[j].aLen] <= 3) j++
        const one = (t: Op) => letters(aText, bText, aPos[t.a], aPos[t.a + t.aLen], bPos[t.b], bPos[t.b + t.bLen])
        const apart = ops.slice(i, j + 1).flatMap(one)
        const together = j > i ? letters(aText, bText, aPos[ops[i].a], aPos[ops[j].a + ops[j].aLen], bPos[ops[i].b], bPos[ops[j].b + ops[j].bLen]) : null
        const size = (list: Hunk[]) => list.reduce((n, h) => n + h.baseEnd - h.baseStart + h.curEnd - h.curStart, 0)
        for (const h of together && size(together) < size(apart) ? together : apart)
            hunks.push({ baseStart: aFrom + h.baseStart, baseEnd: aFrom + h.baseEnd, curStart: bFrom + h.curStart, curEnd: bFrom + h.curEnd })
        i = j + 1
    }
}

/**
 * aText[aS, aE) made bText[bS, bE): its ends in common taken off, then by letters where that marks at most three
 * quarters as much ("paragraph" to "paraZgraph" is a "Z" added; a word put for a wholly different one stays one
 * replacement). Offsets in the two texts.
 */
function letters(aText: string, bText: string, aS: number, aE: number, bS: number, bE: number): Hunk[] {
    const [pre, suf] = commonEnds(aText.slice(aS, aE), bText.slice(bS, bE))
    const h = { baseStart: aS + pre, baseEnd: aE - suf, curStart: bS + pre, curEnd: bE - suf }
    const x = aText.slice(h.baseStart, h.baseEnd), y = bText.slice(h.curStart, h.curEnd)
    if (x && y && x.length <= 160 && y.length <= 160) {
        const ops = diffSequences([...x], [...y])
        const offsets = (str: string) => { const o = [0]; for (const ch of str) o.push(o[o.length - 1] + ch.length); return o }
        const xo = offsets(x), yo = offsets(y)
        const marked = ops.reduce((n, o) => n + (xo[o.a + o.aLen] - xo[o.a]) + (yo[o.b + o.bLen] - yo[o.b]), 0)
        // And in one or two places only: "Body" made "Word" stays one replacement, not three scraps of letters.
        if ((ops.length <= 2 && marked * 4 <= (x.length + y.length) * 3) || marked * 2 < x.length + y.length)
            return ops.map(o => ({ baseStart: h.baseStart + xo[o.a], baseEnd: h.baseStart + xo[o.a + o.aLen], curStart: h.curStart + yo[o.b], curEnd: h.curStart + yo[o.b + o.bLen] }))
    }
    return [h]
}

// A letter of a word (not CJK, whose characters are words of their own).
const WORD_CHAR = /[\p{L}\p{N}_]/u
const CJK_CHAR = /[\u3040-\u30ff\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff\uac00-\ud7af]/
const inWord = (t: string, i: number) => i > 0 && i < t.length && WORD_CHAR.test(t[i - 1]) && WORD_CHAR.test(t[i]) && !CJK_CHAR.test(t[i - 1]) && !CJK_CHAR.test(t[i])

/**
 * commonEnds moved back to the edges of words: the words around an edit are compared whole (and then by letters), so
 * "gamma" and "delta" sharing their last "a" does not cut both (" delta" added, not "a delt").
 */
function wordEnds(a: string, b: string): [number, number] {
    let [pre, suf] = commonEnds(a, b)
    while (pre > 0 && (inWord(a, pre) || inWord(b, pre))) pre--
    while (suf > 0 && (inWord(a, a.length - suf) || inWord(b, b.length - suf))) suf--
    return [pre, suf]
}

/** A change in one place as long as this (on either side) is compared on its own, not line by line. */
const LOCAL_EDIT = 400

const lowSurrogate = (c: number) => c >= 0xdc00 && c <= 0xdfff

/** How many characters two texts have in common at their start and at their end (not overlapping, never half a pair). */
export function commonEnds(a: string, b: string): [number, number] {
    const max = Math.min(a.length, b.length)
    let pre = 0
    while (pre < max && a.charCodeAt(pre) === b.charCodeAt(pre)) pre++
    if (pre > 0 && pre < max && lowSurrogate(a.charCodeAt(pre))) pre--
    let suf = 0
    while (suf < max - pre && a.charCodeAt(a.length - 1 - suf) === b.charCodeAt(b.length - 1 - suf)) suf++
    if (suf > 0 && lowSurrogate(a.charCodeAt(a.length - suf))) suf--
    return [pre, suf]
}

// A line's words (not spaces), for similarity.
const wordsOf = (tokens: string[]) => tokens.filter(t => /\S/.test(t))

// How alike two lines are, 0 to 1: the share of their words (not spaces) they have in common. Two blank lines are alike.
function similarity(x: string[], y: string[]): number {
    if (!x.length && !y.length) return 1
    if (!x.length || !y.length) return 0
    const counts = new Map<string, number>()
    for (const t of x) counts.set(t, (counts.get(t) ?? 0) + 1)
    let common = 0
    for (const t of y) {
        const n = counts.get(t) ?? 0
        if (n > 0) { common++; counts.set(t, n - 1) }
    }
    return 2 * common / (x.length + y.length)
}

/**
 * The lines of two runs paired in order (each pair alike enough), the others added or deleted: the cheapest way, a pair
 * costing how unlike its lines are and a line on its own costing one.
 */
function pairLines(a: string[][], b: string[][]): ('pair' | 'del' | 'ins')[] {
    const n = a.length, m = b.length
    const cost = new Float64Array((n + 1) * (m + 1))
    const at = (i: number, j: number) => i * (m + 1) + j
    // Each line's words once, not for every pair: a key typed in a long list, each item revised, had its 150 lines paired
    // with 150 and each pair's two lines cut into words - 127 ms a key (review-typing-perf-check.js, 2026-11-24).
    const aWords = a.map(wordsOf), bWords = b.map(wordsOf)
    const alike = (i: number, j: number) => similarity(aWords[i], bWords[j])
    const sims = new Float64Array(n * m)
    for (let i = 0; i < n; i++) for (let j = 0; j < m; j++) sims[i * m + j] = alike(i, j)
    for (let i = n; i >= 0; i--) for (let j = m; j >= 0; j--) {
        if (i === n && j === m) continue
        let best = Infinity
        if (i < n) best = Math.min(best, 1 + cost[at(i + 1, j)])
        if (j < m) best = Math.min(best, 1 + cost[at(i, j + 1)])
        if (i < n && j < m && sims[i * m + j] >= 0.3) best = Math.min(best, 2 * (1 - sims[i * m + j]) + cost[at(i + 1, j + 1)])
        cost[at(i, j)] = best
    }
    const steps: ('pair' | 'del' | 'ins')[] = []
    let i = 0, j = 0
    while (i < n || j < m) {
        const here = cost[at(i, j)]
        if (i < n && j < m && sims[i * m + j] >= 0.3 && Math.abs(here - (2 * (1 - sims[i * m + j]) + cost[at(i + 1, j + 1)])) < 1e-9) { steps.push('pair'); i++; j++ }
        else if (i < n && Math.abs(here - (1 + cost[at(i + 1, j)])) < 1e-9) { steps.push('del'); i++ }
        else { steps.push('ins'); j++ }
    }
    return steps
}

const positions = (tokens: string[]) => {
    const pos = [0]
    for (const t of tokens) pos.push(pos[pos.length - 1] + t.length)
    return pos
}

// A pure insertion or deletion that could as well sit a few characters earlier (its text ends as the text before it
// does) is moved there when that puts its start at a line's start: "a\n\n" + "b\n\n" reads as the paragraph added.
function slide(baseline: string, current: string, h: Hunk): Hunk {
    const insert = h.baseStart === h.baseEnd
    const remove = h.curStart === h.curEnd
    if (insert === remove) return h
    const text = insert ? current : baseline
    const start = insert ? h.curStart : h.baseStart, end = insert ? h.curEnd : h.baseEnd
    const atLineStart = (i: number) => i === 0 || text[i - 1] === '\n'
    const moved = (s: number, e: number) => {
        const shift = s - start
        return insert ? { ...h, baseStart: h.baseStart + shift, baseEnd: h.baseEnd + shift, curStart: s, curEnd: e }
            : { ...h, baseStart: s, baseEnd: e, curStart: h.curStart + shift, curEnd: h.curEnd + shift }
    }
    if (atLineStart(start)) {
        // Starting with the blank line before a block ("\nthree\n" after "two\n\n"): moved on to the block's own start,
        // where it is that block - put back between the right ones when blocks deleted together are split.
        if (text[start] !== '\n') return h
        let s = start, e = end
        for (let i = 0; i < 200 && e < text.length && text[s] === text[e]; i++) {
            s++; e++
            if (atLineStart(s) && text[s] !== '\n') return moved(s, e)
        }
        return h
    }
    let s = start, e = end
    for (let i = 0; i < 200 && s > 0 && text[s - 1] === text[e - 1]; i++) {
        s--; e--
        if (atLineStart(s)) {
            const shift = start - s
            return insert ? { ...h, baseStart: h.baseStart - shift, baseEnd: h.baseEnd - shift, curStart: s, curEnd: e }
                : { ...h, baseStart: s, baseEnd: e, curStart: h.curStart - shift, curEnd: h.curEnd - shift }
        }
    }
    // Starting with the line break at the end of the line before ("\n- [ ] gone" after "two"): moved on past it, to the
    // start of the line it took away.
    if (text[start] === '\n') {
        s = start; e = end
        for (let i = 0; i < 200 && e < text.length && text[s] === text[e]; i++) {
            s++; e++
            if (atLineStart(s) && text[s] !== '\n') return moved(s, e)
        }
    }
    return h
}

// ---- revisions ----

export function kindOf(h: Hunk): RevisionKind {
    return h.baseStart === h.baseEnd ? 'insert' : h.curStart === h.curEnd ? 'delete' : 'replace'
}

let idCounter = 0
export const newRevisionId = () => `r${Date.now().toString(36)}${(idCounter++).toString(36)}`

/** What a text change was: where it is in the new text, who made it, and when. */
export interface ChangeInfo {
    /** The changed region of the new text (offsets); none: a change of nothing (the baseline moved, a load). */
    from?: number
    to?: number
    /** Where the changed region ended in the text before (to when not given: a change of the same length). */
    oldTo?: number
    source: RevisionSource
    time: number
    /** The caret was put somewhere else before this change (an arrow, a click): typing on is not the revision before. */
    moved?: boolean
}

/**
 * How long a pause may be inside one revision: typing on at the end of one's own revision after longer is a new one
 * (the user, 2026-11-07: list items written at different times were one revision, rejecting the last took the others).
 * Changed for the tests (setRevisionPause).
 */
export let REVISION_PAUSE_MS = 3 * 60 * 1000
export function setRevisionPause(ms: number) { REVISION_PAUSE_MS = ms }

// The last texts' fenced ranges: asked for each hunk (blockStarts), they were worked out anew each time - 300 revisions
// read the whole text 300 times a key (the performance review's P14; the user, 2026-11-24: typing lagged with review on).
const fencedCache: { text: string, ranges: [number, number][] }[] = []

// The ranges of a text inside fenced code (and a formula's $$): a revision is split at its line breaks, except there.
function fencedRanges(text: string): [number, number][] {
    const hit = fencedCache.find(c => c.text === text)
    if (hit) return hit.ranges
    const ranges = findFencedRanges(text)
    fencedCache.unshift({ text, ranges })
    if (fencedCache.length > 2) fencedCache.pop()
    return ranges
}

function findFencedRanges(text: string): [number, number][] {
    const ranges: [number, number][] = []
    let open: { at: number, mark: string } | null = null
    let at = 0
    for (const line of text.split('\n')) {
        const m = /^ {0,3}(`{3,}|~{3,}|\$\$(?=[ \t]*$))/.exec(line)
        if (m && !open) open = { at, mark: m[1][0] }
        else if (m && open && m[1][0] === open.mark) { ranges.push([open.at, at + line.length]); open = null }
        at += line.length + 1
    }
    if (open) ranges.push([open.at, text.length])
    return ranges
}

const touches = (aStart: number, aEnd: number, bStart: number, bEnd: number) => aStart <= bEnd && bStart <= aEnd

/** The region of `after` that differs from `before`: what an edit changed (`oldTo`: where it ended in `before`). */
export function changedRegion(before: string, after: string): { from: number, to: number, oldTo: number } | null {
    if (before === after) return null
    let start = 0
    const max = Math.min(before.length, after.length)
    while (start < max && before.charCodeAt(start) === after.charCodeAt(start)) start++
    let endB = before.length, endA = after.length
    while (endB > start && endA > start && before.charCodeAt(endB - 1) === after.charCodeAt(endA - 1)) { endB--; endA-- }
    return { from: start, to: endA, oldTo: endB }
}

type Known = Revision | StoredRevision

/**
 * Where the text of a revision known before is in the current text: its old place moved over the change (the part the
 * change replaced is not its any more). A stored one (the host's, after a load) is where it says, if its text is there.
 */
function placesOf(p: Known, current: string, region: { from: number, to: number, oldTo: number } | null): { start: number, end: number }[] {
    if (typeof p.curStart !== 'number' || typeof p.curEnd !== 'number' || p.curEnd <= p.curStart) return []
    if (!region) {
        // Not moved: only where its text is.
        return current.slice(p.curStart, p.curEnd) === p.newText ? [{ start: p.curStart, end: p.curEnd }] : []
    }
    const delta = region.to - region.oldTo
    const out: { start: number, end: number }[] = []
    if (p.curStart < region.from) out.push({ start: p.curStart, end: Math.min(p.curEnd, region.from) })
    if (p.curEnd > region.oldTo) out.push({ start: Math.max(p.curStart, region.oldTo) + delta, end: p.curEnd + delta })
    return out.filter(x => x.end > x.start)
}

/**
 * The revisions between baseline and current, each matched with those known before (`previous`): what each revision's
 * text is made of is followed through the change, so a hunk of new text is split where its parts are of different
 * sources (the reader typing inside a program's insertion: the program's text stays the program's, the letters typed are
 * the reader's), and a part keeps the id and time of the revision it was. Text the change put in is the change's; text no
 * one is known for, the revision it touches or else the change's. A hunk with no new text (a deletion) is the one at
 * the same place in the baseline, or the change's if the change touched it.
 */
export function trackRevisions(baseline: string, current: string, previous: Known[], change: ChangeInfo): Revision[] {
    const hunks = diffTextsAround(baseline, current)
    const used = new Set<string>()
    const region = change.from !== undefined && change.to !== undefined ? { from: change.from, to: change.to, oldTo: change.oldTo ?? change.to } : null
    // Where each known before is now, by where it starts, so a hunk looks only at those that can reach it (each hunk went
    // over every one: 150 by 150 at each key in a long list's items). Applied in the order of previous, as that loop did.
    const spans = previous.flatMap((p, order) => placesOf(p, current, region).map(x => ({ p, order, start: x.start, end: x.end }))).sort((a, b) => a.start - b.start)
    const longest = spans.reduce((m, x) => Math.max(m, x.end - x.start), 0)
    const spansIn = (from: number, to: number) => {
        let lo = 0, hi = spans.length
        while (lo < hi) { const mid = (lo + hi) >> 1; if (spans[mid].start < from - longest) lo = mid + 1; else hi = mid }
        const hits: typeof spans = []
        for (let k = lo; k < spans.length && spans[k].start < to; k++) if (spans[k].end > from) hits.push(spans[k])
        return hits.sort((a, b) => a.order - b.order)
    }
    const exact = new Map<string, Known>()
    for (const p of previous) exact.set(`${p.baseStart}:${p.baseEnd}:${p.newText}`, p)
    // One automation edit's revisions stay apart from another's of the same client: each is asked about by its own.
    const sameSource = (p: Known, s: RevisionSource) => p.source === s.name && (p.session ?? '') === (s.session ?? '') && ((p as Revision).op ?? '') === (s.op ?? '')
    const out: Revision[] = []
    for (const h of hunks) {
        const newText = current.slice(h.curStart, h.curEnd)
        const oldText = baseline.slice(h.baseStart, h.baseEnd)
        const touched = !!region && touches(h.curStart, h.curEnd, region.from, region.to)
        const make = (piece: Hunk, oldPart: string, from: Known | null, source: RevisionSource, time: number): Revision => {
            const id = from && !used.has(from.id) ? from.id : newRevisionId()
            used.add(id)
            const keeps = from && from.id === id && from.group ? { group: from.group, format: from.format } : {}
            return { ...piece, id, kind: kindOf(piece), oldText: oldPart, newText: current.slice(piece.curStart, piece.curEnd), source: source.name, session: source.session, ...(source.op ? { op: source.op } : {}), time, ...keeps }
        }
        // The new text, a character at a time: whose it is - a revision known before, or the change's.
        if (h.curEnd > h.curStart && (spans.length || region)) {
            const owner: (Known | null)[] = new Array(h.curEnd - h.curStart).fill(null)
            let known = false
            for (const x of spansIn(h.curStart, h.curEnd))
                for (let i = Math.max(x.start, h.curStart); i < Math.min(x.end, h.curEnd); i++) { owner[i - h.curStart] = x.p; known = true }
            // Text the change did not put in and no one is known for: the revision next to it (before, else after).
            const isNew = (i: number) => !!region && i >= region.from && i < region.to
            if (known) for (let i = 0; i < owner.length; i++) if (!owner[i] && !isNew(h.curStart + i)) owner[i] = owner[i - 1] ?? owner.find(o => !!o) ?? null
            // What the change put in grows a revision of its own source beside it only when typed on at once: not after
            // a pause, not after the caret went elsewhere (the user, 2026-11-07).
            const grows = (p: Known | null) => !!p && sameSource(p, change.source) && !change.moved && change.time - p.time <= REVISION_PAUSE_MS
            for (let i = 0; i < owner.length; i++) {
                if (owner[i]) continue
                let j = i
                while (j < owner.length && !owner[j]) j++
                const left = owner[i - 1] ?? null, right = owner[j] ?? null
                const p = grows(left) ? left : grows(right) ? right : null
                for (let k = i; k < j; k++) owner[k] = p
                i = j
            }
            // Split where a new block starts (a list item, a paragraph: a line's start, outside fenced code), and where
            // the owner changes.
            const startsBlock = blockStarts(current, current.slice(h.curStart, h.curEnd))
            const blockStart = (i: number) => i > 0 && startsBlock(h.curStart + i)
            const sourceOf = (o: Known | null): RevisionSource => o ? { name: o.source, session: o.session, op: (o as Revision).op } : change.source
            let start = 0
            let first = true
            const from = out.length
            for (let i = 1; i <= owner.length; i++) {
                // Two revisions of one source side by side, made within a pause of each other (one split by text
                // typed in it and rejected since), are one again.
                const together = (a: Known | null, b: Known | null) => a === b ||
                    (!!a && !!b && sameSource(a, { name: b.source, session: b.session, op: (b as Revision).op }) && Math.abs(a.time - b.time) <= REVISION_PAUSE_MS)
                // (Line breaks and marks alone before a block go with it: Enter in a quotation is one revision.)
                const newBlock = blockStart(i) && /[\p{L}\p{N}]/u.test(current.slice(h.curStart + start, h.curStart + i))
                if (i < owner.length && together(owner[i], owner[start]) && !newBlock) continue
                const piece: Hunk = first
                    ? { baseStart: h.baseStart, baseEnd: h.baseEnd, curStart: h.curStart + start, curEnd: h.curStart + i }
                    : { baseStart: h.baseEnd, baseEnd: h.baseEnd, curStart: h.curStart + start, curEnd: h.curStart + i }
                const was = owner[start] && !used.has(owner[start]!.id) ? owner[start] : null
                const grew = owner.slice(start, i).some((o, k) => isNew(h.curStart + start + k)) && !!was
                out.push(make(piece, first ? oldText : '', was, sourceOf(owner[start]), grew || !was ? change.time : was.time))
                first = false
                start = i
            }
            // Line breaks alone, left over at a revision's end (more typed before them later): with the one before.
            for (let k = out.length - 1; k > from; k--) {
                const piece = out[k], prev = out[k - 1]
                if (/^\n+$/.test(piece.newText) && !piece.oldText && prev.curEnd === piece.curStart && prev.source === piece.source) {
                    prev.curEnd = piece.curEnd
                    prev.newText += piece.newText
                    prev.kind = kindOf(prev)
                    out.splice(k, 1)
                }
            }
            continue
        }
        // Whole blocks deleted together (three links, two list items): a deletion each, each accepted or rejected alone
        // (the user, 2026-11-07).
        for (const piece of h.curEnd === h.curStart ? deletedBlocks(baseline, current, h) : [h]) {
            const old = baseline.slice(piece.baseStart, piece.baseEnd)
            const same = exact.get(`${piece.baseStart}:${piece.baseEnd}:${newText}`)
            if (same && !used.has(same.id)) { out.push(make(piece, old, same, { name: same.source, session: same.session }, same.time)); continue }
            const overlapping = previous.filter(p => touches(p.baseStart, p.baseEnd, piece.baseStart, piece.baseEnd) && !used.has(p.id))
            if (touched) {
                const grown = overlapping.find(p => sameSource(p, change.source)) ?? null
                out.push(make(piece, old, grown, change.source, change.time))
                continue
            }
            if (overlapping.length) {
                const p = overlapping[0]
                out.push(make(piece, old, p, { name: p.source, session: p.session }, p.time))
                continue
            }
            out.push(make(piece, old, null, change.source, change.time))
        }
    }
    return out
}

/**
 * Where a block starts in a text (a revision's stretch of it, `part`, is split there): a line's start, not inside
 * fenced code or a formula, after a blank line, or at a list item, a heading, a table row of rows put in or taken out
 * alone (a whole table is one block) - not a paragraph's next line, or an item's (pasted lines in an item are one).
 */
function blockStarts(text: string, part: string): (i: number) => boolean {
    const fenced = fencedRanges(text)
    const inFence = (at: number) => fenced.some(([a, b]) => at > a && at < b)
    const wholeTable = /^[ \t]*\|?[ \t]*:?-+:?[ \t]*(\|[ \t]*:?-+:?[ \t]*)*\|?[ \t]*$/m.test(part)
    const lineAt = (i: number) => text.slice(i, (text.indexOf('\n', i) + 1 || text.length + 1) - 1)
    return (i: number) => i > 0 && text[i - 1] === '\n' && text[i] !== '\n' && !inFence(i) && (text[i - 2] === '\n' ||
        /^[ \t]*(?:>[ \t]?)*[ \t]*(?:[*+-]|\d{1,9}[.)])(?:[ \t]|$)/.test(lineAt(i)) || /^[ \t]{0,3}#{1,6}(?:[ \t]|$)/.test(lineAt(i)) ||
        (!wholeTable && /^[ \t]*\|/.test(lineAt(i))))
}

/**
 * A deletion of whole lines split where a block of the baseline starts (a paragraph, a list item; not inside fenced
 * code), as new text is: line breaks and marks alone go with the block after them. One inside a line is one.
 */
function deletedBlocks(baseline: string, current: string, h: Hunk): Hunk[] {
    const atLineStart = (h.curStart === 0 || current[h.curStart - 1] === '\n') && (h.baseStart === 0 || baseline[h.baseStart - 1] === '\n')
    if (!atLineStart || !baseline.slice(h.baseStart, h.baseEnd - 1).includes('\n')) return [h]
    const startsBlock = blockStarts(baseline, baseline.slice(h.baseStart, h.baseEnd))
    const out: Hunk[] = []
    let start = h.baseStart
    for (let i = h.baseStart + 1; i < h.baseEnd; i++) {
        if (!startsBlock(i)) continue
        if (!/[\p{L}\p{N}]/u.test(baseline.slice(start, i))) continue
        out.push({ baseStart: start, baseEnd: i, curStart: h.curStart, curEnd: h.curStart })
        start = i
    }
    out.push({ baseStart: start, baseEnd: h.baseEnd, curStart: h.curStart, curEnd: h.curStart })
    return out
}

/** The baseline with the revision written in (accepted): the revisions after it move by the difference. */
export function acceptInto(baseline: string, revision: Hunk & { newText: string }): string {
    return baseline.slice(0, revision.baseStart) + revision.newText + baseline.slice(revision.baseEnd)
}

/** The document with the revision taken back (rejected): its place has the baseline's text again. */
export function rejectFrom(current: string, revision: Hunk & { oldText: string }): string {
    return current.slice(0, revision.curStart) + revision.oldText + current.slice(revision.curEnd)
}

/**
 * The previous revisions with their baseline places moved as accepting `accepted` moves them: for matching after the
 * baseline changed. Those before it stay, those after it shift by how much longer the baseline became.
 */
export function shiftAfterAccept(revisions: Revision[], accepted: Revision[]): Revision[] {
    const sorted = [...accepted].sort((a, b) => a.baseStart - b.baseStart)
    const ids = new Set(sorted.map(r => r.id))
    return revisions.filter(r => !ids.has(r.id)).map(r => {
        let shift = 0
        // Before it in the baseline, or at the same place and before it in the document (two insertions there).
        for (const a of sorted) if (a.baseEnd < r.baseStart || (a.baseEnd === r.baseStart && a.curEnd <= r.curStart)) shift += a.newText.length - (a.baseEnd - a.baseStart)
        return { ...r, baseStart: r.baseStart + shift, baseEnd: r.baseEnd + shift }
    })
}

/** Accepts the given revisions at once: the new baseline. */
export function acceptAll(baseline: string, revisions: Revision[]): string {
    let text = baseline
    // From the end; two at one place in the baseline, the later in the document first.
    for (const r of [...revisions].sort((a, b) => b.baseStart - a.baseStart || b.curStart - a.curStart)) text = acceptInto(text, r)
    return text
}

/** Rejects the given revisions at once: the new document text. */
export function rejectAll(current: string, revisions: Revision[]): string {
    let text = current
    // From the end; at one place, the insertion taken out before the deletion is put back there (the other way round the
    // text put back was taken out again).
    // Deletions at one place (blocks deleted together, a revision each): the later in the baseline put back first.
    for (const r of [...revisions].sort((a, b) => b.curStart - a.curStart || b.curEnd - a.curEnd || b.baseStart - a.baseStart)) text = rejectFrom(text, r)
    return text
}

/** The revisions counted for the status bar: how many add text, how many take text away, and by source. */
export function countRevisions(revisions: Revision[]) {
    const sources = new Map<string, number>()
    let inserted = 0, deleted = 0
    for (const r of revisions) {
        // A format's group counts once.
        if (r.group && r.group !== r.id) continue
        if (r.newText) inserted++
        if (r.oldText) deleted++
        sources.set(r.source, (sources.get(r.source) ?? 0) + 1)
    }
    return { inserted, deleted, sources: [...sources.entries()].map(([name, count]) => ({ name, count })) }
}

/** A revision as the host keeps it, with the line it is on and that line's start for the record. */
export function storedOf(r: Revision, current: string, line = lineOf(current, r.curStart)): StoredRevision {
    const lineStart = current.lastIndexOf('\n', r.curStart - 1) + 1
    const lineEnd = current.indexOf('\n', r.curStart)
    return {
        id: r.id, kind: r.kind, baseStart: r.baseStart, baseEnd: r.baseEnd, curStart: r.curStart, curEnd: r.curEnd, oldText: r.oldText, newText: r.newText,
        source: r.source, session: r.session, ...(r.op ? { op: r.op } : {}), time: r.time, line, ...(r.group ? { group: r.group, format: r.format } : {}),
        block: current.slice(lineStart, lineEnd < 0 ? current.length : lineEnd).slice(0, 60),
    }
}

/** The line (from 1) an offset of a text is on. */
function lineOf(text: string, offset: number): number {
    let line = 1
    for (let i = text.indexOf('\n'); i >= 0 && i < offset; i = text.indexOf('\n', i + 1)) line++
    return line
}

/**
 * The revisions as the host keeps them (storedOf), their lines counted in one pass through the text - not each from the
 * start (the performance review's P14: 300 revisions read a 100,000-character text 300 times for each report).
 */
export function storedAll(revisions: Revision[], current: string): StoredRevision[] {
    const order = revisions.map((r, i) => i).sort((a, b) => revisions[a].curStart - revisions[b].curStart)
    const lines = new Array<number>(revisions.length)
    let line = 1, at = current.indexOf('\n')
    for (const i of order) {
        while (at >= 0 && at < revisions[i].curStart) { line++; at = current.indexOf('\n', at + 1) }
        lines[i] = line
    }
    return revisions.map((r, i) => storedOf(r, current, lines[i]))
}

/** The revision at a place in the document (the caret's): one whose text holds it, or a deletion right there. */
export function revisionAt(revisions: Revision[], offset: number): Revision | null {
    return revisions.find(r => r.curStart <= offset && offset <= r.curEnd) ?? null
}

/**
 * The revisions a selection of the document [from, to) takes in, for accepting or rejecting them together (the user's
 * 90, 2026-12-24): each with text of its own in it, even in part (taken whole, as Word does), and each deletion at a
 * place in it or at its edges (a deletion has no width: one at the selection's edge is drawn against what is selected).
 */
export function revisionsIn<T extends Hunk>(revisions: T[], from: number, to: number): T[] {
    if (to < from) [from, to] = [to, from]
    return revisions.filter(r => r.curEnd > r.curStart ? r.curStart < to && r.curEnd > from : r.curStart >= from && r.curStart <= to)
}

/** The next revision after the offset (or the previous before it), wrapping round. */
export function nextRevision(revisions: Revision[], offset: number, back = false): Revision | null {
    if (!revisions.length) return null
    const sorted = [...revisions].sort((a, b) => a.curStart - b.curStart)
    if (back) return [...sorted].reverse().find(r => r.curStart < offset) ?? sorted[sorted.length - 1]
    return sorted.find(r => r.curStart > offset) ?? sorted[0]
}

// ---- the writing, not the words ----

// Asked again at every key of the same lines (each revision's, in absorbWriting and in redraw's structureChange: four
// times a revision, 150 revisions in a long list's items - 0.7 ms a key of regular expressions, the most of what review
// mode cost there): kept by the text, a line or a few, bounded.
const WORDING_CACHED_LENGTH = 1000
const WORDING_CACHE_SIZE = 4000
const wordingCache = [new Map<string, string>(), new Map<string, string>()]

/**
 * A text's words without its Markdown writing: block marks (quotation, list markers and their numbers, task boxes,
 * heading marks), fences of either mark, setext underlines, emphasis marks, escapes, spaces at line ends and blank lines.
 */
export function wordingOf(text: string, structure = true): string {
    const cache = wordingCache[structure ? 1 : 0]
    const known = cache.get(text)
    if (known !== undefined) return known
    const words = wordingOfLines(text, structure)
    if (text.length <= WORDING_CACHED_LENGTH) {
        if (cache.size >= WORDING_CACHE_SIZE) cache.clear()
        cache.set(text, words)
    }
    return words
}

function wordingOfLines(text: string, structure: boolean): string {
    return text.split('\n').map(line => /^[ \t]*\|?[ \t]*:?-+:?[ \t]*(\|[ \t]*:?-+:?[ \t]*)*\|?[ \t]*$/.test(line) ? '|-|' : withStructure(line, line
        .replace(/^[ \t]*(?:>[ \t]?)*[ \t]*/, '')
        .replace(/^(?:[*+-]|\d+[.)])[ \t]+/, '')
        .replace(/^\[[ xX]\][ \t]+/, '')
        .replace(/^#{1,6}(?:[ \t]+|$)/, '')
        .replace(/^(`{3,}|~{3,})/, '```')
        .replace(/^(?:=+|-+)[ \t]*$/, '')
        .replace(/[*_]+/g, '')
        .replace(/\\(?=[^\w\s])/g, '')
        // A table's cells padded or not.
        .replace(/[ \t]*\|[ \t]*/g, '|')
        .replace(/[ \t]+/g, ' ')
        .replace(/[ \t]+$/, ''), structure))
        .filter(line => line.length).join('\n')
}

// A line's words after what its marks say; a line of marks alone (a blank line in a quotation) is no line, an empty
// list item is one.
function withStructure(line: string, words: string, structure = true): string {
    const marks = structure ? structureOf(line) : ''
    return words || /[•.]/.test(marks) ? marks + words : ''
}

/**
 * What a line's block marks say rather than how they are written: how deep in quotations, whether a list item and of
 * which kind (bullet or numbered - not which marker or number), nested or not, and its task box ticked or not. Such a
 * change is the document's, a revision (the user, 2026-11-07: a task ticked, an item indented or out-dented, an item
 * made a paragraph showed nothing); a marker of the same kind, a number moved on, are the writing.
 */
function structureOf(line: string): string {
    const m = /^([ \t]*)((?:>[ \t]?)*)([ \t]*)(?:([*+-])|\d+[.)])[ \t]+(\[[ xX]\][ \t]+)?/.exec(line)
    const quotes = (/^[ \t]*((?:>[ \t]?)*)/.exec(line)?.[1].match(/>/g) ?? []).length
    const heading = /^[ \t]*(?:>[ \t]?)*[ \t]{0,3}(#{1,6})(?=[ \t]|$)/.exec(line)
    if (heading) return '>'.repeat(quotes) + 'H' + heading[1].length + ' '
    if (!m) return quotes ? '>'.repeat(quotes) + ' ' : ''
    const nested = (m[1] + m[3]).length > 0 ? '›' : ''
    const task = m[5] ? (/\[[xX]\]/.test(m[5]) ? '☑' : '☐') : ''
    return '>'.repeat(quotes) + nested + (m[4] ? '•' : '#.') + task + ' '
}

const lineStartOf = (text: string, at: number) => text.lastIndexOf('\n', at - 1) + 1
const lineEndOf = (text: string, at: number) => { const i = text.indexOf('\n', at); return i < 0 ? text.length : i }

/**
 * A revision that changes only how the text is written, not its words (the user's decision, 2026-11-06: "格式改动不算
 * 修订"): the whole lines it is in read the same word for word on both sides - an ordered list numbered on after an
 * item put in, a fence's mark, a blank line, a list's marker.
 */
export function onlyWriting(baseline: string, current: string, r: Hunk): boolean {
    // The baseline's lines around it, and the same with only this revision made (another one on the line is not this one's).
    const start = lineStartOf(baseline, r.baseStart), end = lineEndOf(baseline, r.baseEnd)
    const a = baseline.slice(start, end)
    const b = baseline.slice(start, r.baseStart) + current.slice(r.curStart, r.curEnd) + baseline.slice(r.baseEnd, end)
    return a !== b && wordingOf(a) === wordingOf(b)
}

/**
 * What a revision changes in the document's structure when its words stay the same: a task ticked ("check") or not
 * ("uncheck"), an item nested ("indent") or brought out ("outdent"), a paragraph made a list item ("toList"), an item or
 * a heading made a paragraph ("toParagraph"), made a heading ("toHeading") or another level ("headingLevel"), quoted
 * ("quote") or not ("unquote"). Null for a revision of words, or of the writing only.
 */
export function structureChange(baseline: string, current: string, r: Hunk): string | null {
    const start = lineStartOf(baseline, r.baseStart), end = lineEndOf(baseline, r.baseEnd)
    const a = baseline.slice(start, end)
    const b = baseline.slice(start, r.baseStart) + current.slice(r.curStart, r.curEnd) + baseline.slice(r.baseEnd, end)
    if (a === b || wordingOf(a, false) !== wordingOf(b, false) || wordingOf(a) === wordingOf(b)) return null
    const la = a.split('\n').filter(l => l.trim()), lb = b.split('\n').filter(l => l.trim())
    for (let i = 0; i < Math.max(la.length, lb.length); i++) {
        const x = structureOf(la[i] ?? ''), y = structureOf(lb[i] ?? '')
        if (x === y) continue
        const list = (t: string) => /[•.]/.test(t), heading = (t: string) => /H\d/.exec(t)?.[0]
        if (x.includes('☐') && y.includes('☑')) return 'check'
        if (x.includes('☑') && y.includes('☐')) return 'uncheck'
        if (heading(x) && heading(y)) return 'headingLevel'
        if (heading(y)) return 'toHeading'
        if (heading(x) || (list(x) && !list(y))) return 'toParagraph'
        if (!list(x) && list(y)) return 'toList'
        if (!x.includes('›') && y.includes('›')) return 'indent'
        if (x.includes('›') && !y.includes('›')) return 'outdent'
        const q = (t: string) => (t.match(/>/g) ?? []).length
        if (q(y) > q(x)) return 'quote'
        if (q(y) < q(x)) return 'unquote'
        return 'structure'
    }
    return 'structure'
}

const FORMAT_MARKS: Record<string, string> = { '**': 'bold', '__': 'bold', '*': 'italic', '_': 'italic', '~~': 'strike', '`': 'code', '==': 'mark' }

/** A revision that is a format's mark put on or taken off (a "**" alone). */
export const isFormatMark = (r: Revision) => (r.kind === 'insert' || r.kind === 'delete') && !!FORMAT_MARKS[r.newText || r.oldText]

/**
 * The reader's format put on or taken off (Ctrl+B: a ** before and after the words): the two revisions of its marks,
 * both made by the change, one each side of the words on one line, as a group.
 */
export function groupFormats(revisions: Revision[], current: string, region: { from: number, to: number } | null) {
    // Any two marks of one format put on or taken off around words of one line, however they came - Ctrl+B, typed, a
    // program's write, a document loaded with them (the user, 2026-11-07: "~~文字~~" written by hand was two
    // insertions of "~~", drawn on the hidden marks). `region` is no longer needed.
    void region
    const marks = revisions.filter(r => !r.group && isFormatMark(r))
    for (let i = 0; i + 1 < marks.length; i++) {
        const a = marks[i], b = marks[i + 1]
        if (a.kind !== b.kind || (a.newText || a.oldText) !== (b.newText || b.oldText) || a.source !== b.source) continue
        // The words between: on one line, not empty, not starting or ending with a space (or they are no emphasis).
        const inner = current.slice(a.kind === 'insert' ? a.curEnd : a.curStart, b.curStart)
        if (!inner || inner.includes('\n') || /^\s|\s$/.test(inner)) continue
        a.group = b.group = a.id
        a.format = b.format = FORMAT_MARKS[a.newText || a.oldText]
        i++
    }
}

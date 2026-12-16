/**
 * A table, or a rectangle of its cells, as text for other programs (the user's no. 69, 2026-12-16): plain text, CSV and
 * TSV. The same in the visual editor, reading mode and source mode: each cell is taken as its Markdown (the cell's text
 * in the editor, or the row split in the source) and reduced to what it reads as by the editor's own inline parser.
 *
 * - A cell's inline Markdown goes: a link gives its text, an image its alt text, code and a formula their source, bold,
 *   italic, strike-through and highlight their text, raw HTML its text, an entity its character, an escape (`\|`, `\*`)
 *   the character escaped, a footnote reference `[1]` (as Copy as plain text gives it).
 * - A `<br>` (the only way to break a line in a cell) is kept as a line break where the format can hold one, and
 *   given as a space where it cannot - the same in every cell of a copy:
 *     plain text: a line break, the cell over two lines of its row;
 *     CSV: a line break inside the quoted field (RFC 4180 allows it; Excel and LibreOffice read it as one cell);
 *     TSV: a space (a line break would start a new row in every program that reads TSV; a tab inside a cell, which
 *     Markdown can only hold as a literal tab, is a space too).
 *
 * Plain text is the columns lined up with spaces (two between columns, a rule of dashes under the header row), not
 * tabs: it is the format for where nothing parses a table - a mail, a chat, a commit message, a code comment, a text
 * file - and there tabs line up only by chance (tab stops of 8 against cells of any width) while spaces line up in any
 * fixed-width font and still read as rows and columns in a proportional one. Wide characters (CJK, full-width) count as
 * two columns. Anything that should be taken as cells by another program is what CSV and TSV are for (a spreadsheet
 * pastes TSV as cells).
 */

import { tokenizer } from '../components/Muya/lib/parser'

export type TableFormat = 'text' | 'csv' | 'tsv'
export type Align = 'left' | 'center' | 'right' | ''
/** The editor's inline syntax options (Muya's): footnotes, superscript and subscript, raw HTML. */
export type ParserOptions = { footnote?: boolean, superSubScript?: boolean, disableHtml?: boolean, bracketMath?: boolean }
const DEFAULT_PARSER: ParserOptions = { footnote: true }

const ENTITIES: Record<string, string> = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'", nbsp: '\u00a0', copy: '©', reg: '®', trade: '™', hellip: '…', mdash: '—', ndash: '–', laquo: '«', raquo: '»' }

/** An HTML character reference as the character (an unknown named one stays as written). */
export function decodeEntity(raw: string): string {
    const m = /^&(?:#(\d+)|#[xX]([0-9a-fA-F]+)|(\w+));$/.exec(raw)
    if (!m) return raw
    try {
        if (m[1]) return String.fromCodePoint(parseInt(m[1], 10))
        if (m[2]) return String.fromCodePoint(parseInt(m[2], 16))
    } catch {
        return raw
    }
    return ENTITIES[m[3].toLowerCase()] ?? raw
}

function tokensText(tokens: any[] | string | undefined): string {
    if (!tokens || typeof tokens === 'string') return tokens || ''
    let out = ''
    for (const t of tokens) {
        switch (t.type) {
            // A numeric character reference is not one of the parser's entities: the character too (the page shows it).
            case 'text': out += String(t.content ?? t.raw ?? '').replace(/&#(?:\d+|[xX][0-9a-fA-F]+);/g, decodeEntity); break
            case 'backlash': break // the character escaped follows as text
            case 'html_escape': out += decodeEntity(t.raw); break
            // In a table cell `\|` is the pipe even inside code (GFM): the code's own text otherwise.
            case 'inline_code': out += String(t.content ?? '').replace(/\\\|/g, '|'); break
            case 'inline_math': out += t.content ?? ''; break
            case 'emoji': out += t.raw; break
            case 'strong': case 'em': case 'del': case 'mark': case 'link': case 'reference_link':
                out += tokensText(t.children); break
            case 'image': case 'reference_image': out += String(t.alt ?? '').replace(/\\(.)/g, '$1'); break
            case 'auto_link': out += t.href || t.email || ''; break
            case 'auto_link_extension': out += t.www || t.url || t.email || t.raw; break
            case 'footnote_identifier': out += `[${t.content}]`; break
            case 'super_sub_script': out += t.content ?? ''; break
            case 'html_tag':
                if (/^br$/i.test(t.tag)) out += '\n'
                else if (t.tag !== '<!---->') out += tokensText(t.children)
                break
            case 'soft_line_break': case 'hard_line_break': out += '\n'; break
            default: out += t.raw ?? ''
        }
    }
    return out
}

/** What a cell's Markdown reads as: the text without its syntax, a `<br>` as "\n". Spaces at its ends trimmed. */
export function cellText(markdown: string, parser: ParserOptions = DEFAULT_PARSER): string {
    if (!markdown) return ''
    let tokens: any[]
    try {
        tokens = tokenizer(markdown, { hasBeginRules: false, options: parser })
    } catch {
        return markdown.trim()
    }
    return tokensText(tokens).replace(/\u200b/g, '').split('\n').map(l => l.trim()).join('\n').trim()
}

/** A source row's cells as written (their Markdown, trimmed) and where each starts in the line: split at the pipes that
 *  are not escaped and not inside a code span, the row's outer pipes left out. */
export function splitRow(line: string): { text: string, start: number, end: number }[] {
    const cells: { text: string, start: number, end: number }[] = []
    let i = 0
    const n = line.length
    while (i < n && /\s/.test(line[i])) i++
    if (line[i] === '|') i++
    let start = i
    let ticks = 0 // the open code span's backtick count, 0 outside one
    const push = (end: number) => {
        const raw = line.slice(start, end)
        const lead = raw.length - raw.trimStart().length
        cells.push({ text: raw.trim(), start: start + lead, end })
    }
    while (i < n) {
        const ch = line[i]
        if (ch === '\\' && i + 1 < n) { i += 2; continue }
        if (ch === '`') {
            let run = 0
            while (line[i + run] === '`') run++
            if (ticks === 0) {
                // A code span only when it closes on this line.
                if (line.indexOf('`'.repeat(run), i + run) >= 0) ticks = run
            } else if (run === ticks) ticks = 0
            i += run
            continue
        }
        if (ch === '|' && ticks === 0) {
            push(i)
            start = i + 1
        }
        i++
    }
    // The text after the last pipe is a cell unless it is only spaces (the row's closing pipe).
    if (line.slice(start).trim() || cells.length === 0) push(n)
    return cells
}

const DELIMITER = /^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$/

/** Whether a line is a table's delimiter row (`| --- | :-: |`). */
export function isDelimiterRow(line: string): boolean {
    return DELIMITER.test(line) && line.includes('|')
}

function aligns(delimiter: string): Align[] {
    return splitRow(delimiter).map(c => {
        const t = c.text
        return t.startsWith(':') && t.endsWith(':') ? 'center' : t.endsWith(':') ? 'right' : t.startsWith(':') ? 'left' : ''
    })
}

const FENCE = /^ {0,3}(`{3,}|~{3,})/

/** A Markdown table in the source around a line: its first line (the header), its last, the column alignments. Null when
 *  the line is not in a table (or is in a fenced code block). Lines are 0-based. */
export function findSourceTable(lines: string[], line: number): { from: number, to: number, aligns: Align[] } | null {
    if (line < 0 || line >= lines.length) return null
    // Fenced code blocks are not tables: where they are, read from the top.
    let fence: string | null = null
    const inFence: boolean[] = []
    for (let i = 0; i < lines.length; i++) {
        const m = FENCE.exec(lines[i])
        if (fence) {
            inFence[i] = true
            if (m && m[1][0] === fence[0] && m[1].length >= fence.length && !lines[i].slice(m[0].length).trim()) fence = null
        } else if (m) {
            fence = m[1]
            inFence[i] = true
        } else inFence[i] = false
    }
    const isRow = (i: number) => i >= 0 && i < lines.length && !inFence[i] && lines[i].trim() !== '' && lines[i].includes('|')
    if (!isRow(line)) return null
    let from = line
    while (isRow(from - 1)) from--
    // The header is the line above the first delimiter row of the block (the block may start with lines of a paragraph).
    let header = -1
    for (let i = from; i < lines.length - 1 && isRow(i); i++) {
        if (isRow(i + 1) && isDelimiterRow(lines[i + 1]) && splitRow(lines[i + 1]).length === splitRow(lines[i]).length) { header = i; break }
    }
    if (header < 0 || header > line) return null
    let to = header + 1
    while (isRow(to + 1)) to++
    if (line > to) return null
    return { from: header, to, aligns: aligns(lines[header + 1]) }
}

export interface Grid {
    /** Each row's cells as Markdown; row 0 is the header row. Short rows are padded with empty cells. */
    rows: string[][]
    aligns: Align[]
}

/** The table's rows from its source lines (header, delimiter, body). */
export function sourceGrid(lines: string[], table: { from: number, to: number, aligns: Align[] }): Grid {
    const columns = table.aligns.length
    const rows: string[][] = []
    for (let i = table.from; i <= table.to; i++) {
        if (i === table.from + 1) continue
        const cells = splitRow(lines[i]).map(c => c.text).slice(0, columns)
        while (cells.length < columns) cells.push('')
        rows.push(cells)
    }
    return { rows, aligns: table.aligns }
}

/** Where a position in the source is in the table: its row in the grid (null on the delimiter row) and column. */
export function sourceCell(lines: string[], table: { from: number }, line: number, ch: number): { row: number, column: number } | null {
    if (line === table.from + 1) return null
    const row = line === table.from ? 0 : line - table.from - 1
    const cells = splitRow(lines[line])
    // A cell runs up to the pipe after it; past the last one is the last cell.
    let column = cells.findIndex(c => ch <= c.end)
    if (column < 0) column = Math.max(0, cells.length - 1)
    return { row, column }
}

/** A rectangle of cells, inclusive, rows counted with the header as 0. */
export interface CellRange { r1: number, c1: number, r2: number, c2: number }

/** The rectangle two cells span; null when they are one cell (a selection within one cell copies the whole table). */
export function rangeOf(a: { row: number, column: number } | null, b: { row: number, column: number } | null): CellRange | null {
    if (!a || !b || (a.row === b.row && a.column === b.column)) return null
    return { r1: Math.min(a.row, b.row), c1: Math.min(a.column, b.column), r2: Math.max(a.row, b.row), c2: Math.max(a.column, b.column) }
}

/** The cells a copy takes: the range, or the whole table. */
export function cut(grid: Grid, range: CellRange | null): { rows: string[][], aligns: Align[], header: boolean } {
    if (!range) return { rows: grid.rows, aligns: grid.aligns, header: true }
    const rows = grid.rows.slice(range.r1, range.r2 + 1).map(r => r.slice(range.c1, range.c2 + 1))
    return { rows, aligns: grid.aligns.slice(range.c1, range.c2 + 1), header: range.r1 === 0 }
}

/** How many columns a text takes in a fixed-width font: wide and full-width characters two, combining marks none. */
export function displayWidth(s: string): number {
    let w = 0
    for (const ch of s) {
        const c = ch.codePointAt(0)!
        if ((c >= 0x300 && c <= 0x36f) || (c >= 0x200b && c <= 0x200f) || c === 0xfe0f) continue
        const wide = (c >= 0x1100 && c <= 0x115f) || (c >= 0x2e80 && c <= 0xa4cf && c !== 0x303f) || (c >= 0xac00 && c <= 0xd7a3)
            || (c >= 0xf900 && c <= 0xfaff) || (c >= 0xfe30 && c <= 0xfe4f) || (c >= 0xff00 && c <= 0xff60) || (c >= 0xffe0 && c <= 0xffe6)
            || (c >= 0x1f300 && c <= 0x1faff) || (c >= 0x20000 && c <= 0x3fffd)
        w += wide ? 2 : 1
    }
    return w
}

function pad(s: string, width: number, align: Align): string {
    const room = width - displayWidth(s)
    if (room <= 0) return s
    if (align === 'right') return ' '.repeat(room) + s
    if (align === 'center') return ' '.repeat(Math.floor(room / 2)) + s + ' '.repeat(room - Math.floor(room / 2))
    return s + ' '.repeat(room)
}

function csvField(s: string): string {
    return /[",\r\n]|^\s|\s$/.test(s) ? '"' + s.replace(/"/g, '""') + '"' : s
}

/**
 * The cells (their Markdown) as one of the formats. <paramref name="header"/>: the first row is the table's header row
 * (plain text draws a rule under it). Line breaks: "\n" in plain text and TSV, "\r\n" between CSV records (RFC 4180),
 * "\n" inside a CSV field.
 */
export function formatTable(rows: string[][], format: TableFormat, options: { header?: boolean, aligns?: Align[], parser?: ParserOptions } = {}): string {
    const texts = rows.map(r => r.map(c => cellText(c, options.parser ?? DEFAULT_PARSER)))
    if (format === 'tsv') return texts.map(r => r.map(t => t.replace(/[\t\r\n]+/g, ' ')).join('\t')).join('\n')
    if (format === 'csv') return texts.map(r => r.map(csvField).join(',')).join('\r\n')
    // Plain text: each cell's lines, the columns as wide as their widest line.
    const cells = texts.map(r => r.map(t => t.replace(/\t/g, ' ').split('\n')))
    const columns = Math.max(0, ...cells.map(r => r.length))
    const widths: number[] = []
    for (let c = 0; c < columns; c++) widths[c] = Math.max(0, ...cells.map(r => Math.max(0, ...(r[c] ?? ['']).map(displayWidth))))
    const aligns = options.aligns ?? []
    const out: string[] = []
    cells.forEach((row, i) => {
        const height = Math.max(1, ...row.map(lines => lines.length))
        for (let l = 0; l < height; l++) {
            const parts: string[] = []
            for (let c = 0; c < columns; c++) parts.push(pad(row[c]?.[l] ?? '', widths[c], i === 0 && options.header ? '' : aligns[c] ?? ''))
            out.push(parts.join('  ').replace(/\s+$/, ''))
        }
        if (i === 0 && options.header && cells.length > 1) out.push(widths.map(w => '-'.repeat(Math.max(1, w))).join('  '))
    })
    return out.join('\n')
}

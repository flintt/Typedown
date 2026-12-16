// Review mode's tables as Markdown reads them: the rows' cells, the delimiter row, and a baseline's tables mended where
// review mode broke them. Apart from services/reviewOriginal (which draws the original with services/exportHtml) so that
// services/reviewSession can mend what it writes without the export's styles: its unit test runs without the bundler's
// raw-loader.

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

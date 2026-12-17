/**
 * The context menu's "Copy table as" (and "Copy selected cells as"): plain text, CSV or TSV (services/tableText), from
 * the visual editor and reading mode (Muya's table blocks) and from source mode (the Markdown lines). What is copied is
 * decided as the right button goes down, before the click moves the caret:
 *  - cells selected in the table (a drag across cells), right-clicked on one of them: those cells (they stay selected
 *    and highlighted while the menu is open, Muya's isInSelectedCells);
 *  - a text selection from one cell of the table to another: the rectangle the two cells span;
 *  - otherwise (nothing selected, or a selection within one cell): the whole table.
 * The clipboard gets the text only.
 */
import remote from './remote/common'
import { Align, CellRange, Grid, TableFormat, cut, findSourceTable, formatTable, rangeOf, sourceCell, sourceGrid } from './tableText'

/** What a right-click's copy will take: the table (a figure's key, or its first source line) and the range, if any. */
export interface TableCopyTarget {
    figure?: string
    line?: number
    range: CellRange | null
    /** How many cells the range holds; 0 for the whole table. */
    cells: number
}

const count = (r: CellRange | null) => r ? (r.r2 - r.r1 + 1) * (r.c2 - r.c1 + 1) : 0

interface CellRef { key: string, contentKey: string, text: string, align: Align }

function visualCells(table: any): CellRef[][] {
    const rows: CellRef[][] = []
    for (const part of table?.children ?? []) {
        for (const tr of part.children ?? []) {
            rows.push((tr.children ?? []).map((cell: any) => ({
                key: cell.key,
                contentKey: cell.children?.[0]?.key,
                text: cell.children?.[0]?.text ?? '',
                align: cell.align || '',
            })))
        }
    }
    return rows
}

function gridOf(cells: CellRef[][]): Grid {
    const columns = Math.max(0, ...cells.map(r => r.length))
    return {
        rows: cells.map(r => { const t = r.map(c => c.text); while (t.length < columns) t.push(''); return t }),
        aligns: (cells[0] ?? []).map(c => c.align),
    }
}

function find(cells: CellRef[][], key: string, which: 'key' | 'contentKey') {
    for (let row = 0; row < cells.length; row++) {
        const column = cells[row].findIndex(c => c[which] === key)
        if (column >= 0) return { row, column }
    }
    return null
}

/** The table block a click (or else the caret) is in, as a figure block. */
function tableFigure(contentState: any, target: Element | null): any {
    const figure = target?.closest?.('#ag-editor-id figure[data-role="TABLE"]')
    let block = figure ? contentState.getBlock(figure.id) : null
    if (!block && contentState.cursor?.start) {
        block = contentState.getBlock(contentState.cursor.start.key)
        while (block && !(block.type === 'figure' && block.functionType === 'table')) block = block.parent ? contentState.getBlock(block.parent) : null
    }
    return block && block.type === 'figure' && block.functionType === 'table' ? block : null
}

/** The cells the page's selection goes from and to in this table (by the cells' elements, whose ids are their keys). */
function domRange(cells: CellRef[][], figureKey: string): CellRange | null {
    const selection = typeof window !== 'undefined' ? window.getSelection() : null
    if (!selection || selection.rangeCount === 0 || selection.isCollapsed) return null
    const cellAt = (node: Node | null) => {
        const element = node instanceof Element ? node : node?.parentElement
        const cell = element?.closest?.('th, td')
        if (!cell || cell.closest('figure')?.id !== figureKey) return null
        return find(cells, cell.id, 'key')
    }
    return rangeOf(cellAt(selection.anchorNode), cellAt(selection.focusNode))
}

/** The visual editor's copy target at a right-click on <paramref name="target"/>; null outside a table. */
export function visualTableTarget(contentState: any, target: Element | null): TableCopyTarget | null {
    const figure = tableFigure(contentState, target)
    if (!figure) return null
    const table = figure.children?.[0]
    const cells = visualCells(table)
    let range: CellRange | null = null
    const selected = contentState.selectedTableCells
    // (Right-clicked on a cell outside them: the click takes them away, as a left click there; the whole table.)
    const onThem = !target?.closest?.('th, td') || !contentState.isInSelectedCells || contentState.isInSelectedCells(target)
    if (selected && selected.tableId === table?.key && selected.cells?.length && onThem) {
        const a = find(cells, selected.cells[0].key, 'key')
        const b = find(cells, selected.cells[selected.cells.length - 1].key, 'key')
        if (a && b) range = { r1: Math.min(a.row, b.row), c1: Math.min(a.column, b.column), r2: Math.max(a.row, b.row), c2: Math.max(a.column, b.column) }
    } else if (selected && selected.cells?.length) {
        // Cells are selected but not right-clicked: no text selection goes with them (the caret Muya keeps is an old one).
    } else {
        const { start, end } = contentState.cursor ?? {}
        if (start && end && start.key !== end.key) range = rangeOf(find(cells, start.key, 'contentKey'), find(cells, end.key, 'contentKey'))
        // Reading mode keeps no caret of its own: the page's selection, by the cells its two ends are in.
        if (!range) range = domRange(cells, figure.key)
    }
    return { figure: figure.key, range, cells: count(range) }
}

/** The visual editor's table (as kept at the right-click) in the format; null when it is gone. */
export function visualTableText(contentState: any, kept: TableCopyTarget, format: TableFormat): string | null {
    const figure = kept.figure ? contentState.getBlock(kept.figure) : null
    if (!figure) return null
    const grid = gridOf(visualCells(figure.children?.[0]))
    if (!grid.rows.length) return null
    const part = cut(grid, kept.range && kept.range.r2 < grid.rows.length && kept.range.c2 < grid.aligns.length ? kept.range : null)
    const o = contentState.muya?.options ?? {}
    return formatTable(part.rows, format, { header: part.header, aligns: part.aligns, parser: { footnote: o.footnote !== false, superSubScript: !!o.superSubScript, disableHtml: !!o.disableHtml, bracketMath: !!o.bracketMath } })
}

/** Source mode's copy target at a position (0-based line and column), with the selection then; null outside a table. */
export function sourceTableTarget(lines: string[], at: { line: number, ch: number }, selection?: { anchor: { line: number, ch: number }, head: { line: number, ch: number } }): TableCopyTarget | null {
    const table = findSourceTable(lines, at.line)
    if (!table) return null
    let range: CellRange | null = null
    const inTable = (p: { line: number }) => p.line >= table.from && p.line <= table.to
    if (selection && inTable(selection.anchor) && inTable(selection.head))
        range = rangeOf(sourceCell(lines, table, selection.anchor.line, selection.anchor.ch), sourceCell(lines, table, selection.head.line, selection.head.ch))
    return { line: table.from, range, cells: count(range) }
}

/** Source mode's table (as kept at the right-click) in the format; null when it is gone. */
export function sourceTableText(lines: string[], kept: TableCopyTarget, format: TableFormat): string | null {
    const table = kept.line != null ? findSourceTable(lines, kept.line) : null
    if (!table) return null
    const grid = sourceGrid(lines, table)
    const part = cut(grid, kept.range && kept.range.r2 < grid.rows.length && kept.range.c2 < grid.aligns.length ? kept.range : null)
    return formatTable(part.rows, format, { header: part.header, aligns: part.aligns })
}

/** The text on the clipboard, as the only thing there (no HTML). */
export async function putTableText(text: string, format: TableFormat) {
    try {
        await remote.setClipboard({ type: 'text/html', data: '' })
        await remote.setClipboard({ type: 'text/plain', data: text })
    } catch (e) {
        console.log('copy table as ' + format + ': the clipboard was not written', e)
    }
}

export const TABLE_FORMATS: TableFormat[] = ['text', 'csv', 'tsv']

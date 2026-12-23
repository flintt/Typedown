import { trackRevisions, YOU } from './review'
import { markedForExport, markedMarkdown, markRendered } from './reviewExport'

const revisionsOf = (baseline: string, current: string) => trackRevisions(baseline, current, [], { from: 0, to: current.length, source: { name: 'Bot' }, time: 5 })

// The marked text as a renderer would put a paragraph a line (enough for the marks: they are in its text).
const render = (markdown: string) => {
    const body = document.createElement('body')
    for (const block of markdown.split(/\n{2,}/)) if (block.trim()) {
        const p = document.createElement('p')
        p.textContent = block.replace(/\\(.)/g, '$1')
        body.append(p)
    }
    return body
}

test('a revision in a line: an <ins> and a <del> with its source and time; the deleted text written as it reads', () => {
    const current = 'The new *word* here.\n'
    const revs = revisionsOf('The old *word* here.\n', current)
    const marked = markedMarkdown(current, revs)
    expect(marked).not.toContain('<')
    expect(marked.replace(/[-]\d*?|[]/g, '')).toContain('new')
    const body = render(marked)
    markRendered(body, revs)
    const ins = body.querySelector('ins')!, del = body.querySelector('del')!
    expect(ins.textContent).toBe('new')
    expect(del.textContent).toBe('old')
    expect(ins.getAttribute('data-rev-source')).toBe('Bot')
    expect(ins.getAttribute('data-rev-time')).toBe('5')
    expect(body.textContent).not.toMatch(/[-]/)
})

test('a paragraph added whole: its element marked, not its words', () => {
    const baseline = 'One.\n\nThree.\n'
    const current = 'One.\n\nTwo added.\n\nThree.\n'
    const revs = trackRevisions(baseline, current, [], { from: 0, to: current.length, source: YOU, time: 7 })
    const body = render(markedMarkdown(current, revs))
    markRendered(body, revs)
    const p = body.querySelector('[data-rev-para]')!
    expect(p.getAttribute('data-rev-para')).toBe('ins')
    expect(p.textContent).toBe('Two added.')
    expect(body.querySelectorAll('ins').length).toBe(0)
})

test('a paragraph deleted whole comes back as a paragraph marked deleted', () => {
    const revs = revisionsOf('One.\n\nGone.\n\nThree.\n', 'One.\n\nThree.\n')
    const body = render(markedMarkdown('One.\n\nThree.\n', revs))
    markRendered(body, revs)
    const p = body.querySelector('[data-rev-para="del"]')!
    expect(p.textContent).toBe('Gone.')
    expect([...body.querySelectorAll('p')].map(x => x.textContent!.trim())).toEqual(['One.', 'Gone.', 'Three.'])
})

test('paragraphs deleted together are a deleted paragraph each, in their order', () => {
    const revs = revisionsOf('One.\n\nA gone.\n\nB gone.\n\nC gone.\n\nThree.\n', 'One.\n\nThree.\n')
    expect(revs.length).toBe(3)
    const body = render(markedMarkdown('One.\n\nThree.\n', revs))
    markRendered(body, revs)
    expect([...body.querySelectorAll('[data-rev-para="del"]')].map(x => x.textContent)).toEqual(['A gone.', 'B gone.', 'C gone.'])
    expect([...body.querySelectorAll('p')].map(x => x.textContent!.trim())).toEqual(['One.', 'A gone.', 'B gone.', 'C gone.', 'Three.'])
})

test('revisions inside fenced code: no marks in the code (it goes as it is now); a code block put in whole is still marked', () => {
    const doc = (lines: string[]) => 'Intro.\n\n```js\n' + lines.join('\n') + '\n```\n\nOutro.\n'
    const current = doc(['const total = items.size;', 'added();'])
    const revs = revisionsOf(doc(['const total = items.length;', 'gone();']), current)
    expect(revs.length).toBeGreaterThan(0)
    expect(markedMarkdown(current, revs)).toBe(current)
    // In a quotation and with ~~~ too; the paragraph after it still marked.
    const quoted = (c: string, after: string) => '> ~~~\n> ' + c + '\n> ~~~\n\n' + after + '\n'
    const now = quoted('new code', 'After, changed.')
    const qrevs = revisionsOf(quoted('old code', 'After.'), now)
    const marked = markedMarkdown(now, qrevs)
    expect(marked.slice(0, marked.indexOf('After'))).toBe(now.slice(0, now.indexOf('After')))
    expect(marked).toMatch(/[\ue000-\ue005]/)
    const whole = revisionsOf('Intro.\n\nOutro.\n', doc(['x();']))
    expect(markedMarkdown(doc(['x();']), whole)).not.toBe(doc(['x();']))
})

test('no revisions: the text as it is', () => {
    expect(markedMarkdown('a\n', [])).toBe('a\n')
})

test('a task ticked stays a task (no marks in its box); a task deleted whole goes back as an item of its list', () => {
    const baseline = '- [ ] one\n- [ ] two\n- [ ] gone\n- [ ] after\n'
    const current = '- [ ] one\n- [x] two\n- [ ] after\n'
    const revs = revisionsOf(baseline, current)
    const marked = markedMarkdown(current, revs)
    // The ticked box as it is now, no mark in it.
    expect(marked).toContain('- [x] two\n')
    // The deleted item back as an item, its mark at its end, no blank line splitting the list; the next one untouched.
    expect(marked.replace(/[\uE000-\uF8FF]\d*[\uE000-\uF8FF]?d?\d*[\uE000-\uF8FF]?/g, '')).toBe('- [ ] one\n- [x] two\n- [ ] gone\n- [ ] after\n')
    expect(marked).not.toMatch(/gone[^\n]*\n\n/)
})

// Tables (a reader's Word export, 2026-12-08: with the revisions kept, most tables of a document revised in review mode
// came out as paragraphs of pipes, and a section written again as one run of its old source). Rendered by the editor's
// own parser, as the export renders it.
describe('tables', () => {
    // eslint-disable-next-line @typescript-eslint/no-var-requires
    const marked = require('../components/Muya/lib/parser/marked').default
    // eslint-disable-next-line @typescript-eslint/no-var-requires
    const fs = require('fs'), path = require('path')
    const fixture = (name: string) => fs.readFileSync(path.join(__dirname, '../../../../Tools/EditorBench/fixtures/export-tables', name), 'utf8') as string
    const html = (markdown: string) => marked(markdown, { footnote: true, mathRenderer: (m: string) => m, tocRenderer: () => '' }) as string
    const page = (markdown: string) => { const body = document.createElement('body'); body.innerHTML = html(markdown); return body }
    const exported = (baseline: string, current: string) => {
        const revs = revisionsOf(baseline, current)
        const body = page(markedMarkdown(current, revs))
        markRendered(body, revs)
        return { body, revs }
    }
    const words = (el: Element) => (el.textContent || '').replace(/\s+/g, '')
    // The text outside code: no mark left, nothing of a table's or a heading's or a bold's source.
    const prose = (body: HTMLElement) => { const copy = body.cloneNode(true) as HTMLElement; copy.querySelectorAll('pre, code').forEach(e => e.remove()); return copy.textContent || '' }
    const clean = (body: HTMLElement) => {
        const text = prose(body)
        expect(text).not.toMatch(/[-]/)
        expect(text).not.toMatch(/\|/)
        expect(text).not.toMatch(/-{3,}/)
        expect(text).not.toMatch(/^#{1,6} /m)
        expect(text).not.toMatch(/\*\*/)
    }
    // The page as it reads now (what is deleted taken out) is the document's.
    const asNow = (body: HTMLElement) => {
        const copy = body.cloneNode(true) as HTMLElement
        copy.querySelectorAll('del, [data-rev-para="del"]').forEach(e => e.remove())
        return words(copy)
    }
    // And as it read before (what is put in taken out), the baseline's words.
    const asBefore = (body: HTMLElement) => {
        const copy = body.cloneNode(true) as HTMLElement
        copy.querySelectorAll('ins, [data-rev-para="ins"]').forEach(e => e.remove())
        return words(copy)
    }
    const cellsOf = (table: Element) => [...table.querySelectorAll('tr')].map(tr => [...tr.children].map(c => (c.textContent || '').trim()))

    test('a table put in whole is a table, each cell an insertion', () => {
        const baseline = 'One.\n\nTwo.\n'
        const current = 'One.\n\n**Bold line**\n\n| a | b |\n| --- | --- |\n| c | d |\n\nTwo.\n'
        const { body } = exported(baseline, current)
        clean(body)
        expect(body.querySelectorAll('table').length).toBe(1)
        expect(cellsOf(body.querySelector('table')!)).toEqual([['a', 'b'], ['c', 'd']])
        expect([...body.querySelectorAll('td ins, th ins')].map(e => e.textContent)).toEqual(['a', 'b', 'c', 'd'])
        expect(body.querySelector('p[data-rev-para="ins"] strong')!.textContent).toBe('Bold line')
        expect(asNow(body)).toBe(words(page(current)))
    })

    test('a table right under a line put in with it, and one with an empty first header cell', () => {
        const current = 'One.\n\n**Bold line**\n|  | b |\n| --- | --- |\n| c |  |\n\nTwo.\n'
        const { body } = exported('One.\n\nTwo.\n', current)
        clean(body)
        expect(page(current).querySelectorAll('table').length).toBe(1)
        expect(cellsOf(body.querySelector('table')!)).toEqual([['', 'b'], ['c', '']])
        expect(asNow(body)).toBe(words(page(current)))
    })

    test('a bold line and bold cells that end with a bracket or a colon, put in: still bold (the mark inside the asterisks)', () => {
        const current = 'One.\n\n**Direction one：from the phone（first）**\n\n| **Name（id）** | **Step：** |\n| --- | --- |\n| **a-b** **c（d）** | e |\n\nTwo, with **a new note：** in it.\n'
        const baseline = 'One.\n\nTwo, with in it.\n'
        const { body, revs } = exported(baseline, current)
        clean(body)
        expect(body.querySelectorAll('strong').length).toBe(page(current).querySelectorAll('strong').length)
        expect(body.querySelector('p[data-rev-para="ins"] strong')!.textContent).toBe('Direction one：from the phone（first）')
        expect(body.querySelectorAll('th strong ins').length).toBe(2)
        expect(asNow(body)).toBe(words(page(current)))
        expect(markedForExport(current, revs, page).left).toBe(0)
    })

    test('rows put in and rows deleted: rows of the table, their cells marked', () => {
        const baseline = '| a | b |\n| --- | --- |\n| gone 1 | x |\n| stay | y |\n| gone 2 | z |\n\nEnd.\n'
        const current = '| a | b |\n| --- | --- |\n| stay | y |\n| new | w |\n\nEnd.\n'
        const { body } = exported(baseline, current)
        clean(body)
        expect(body.querySelectorAll('table').length).toBe(1)
        const rows = cellsOf(body.querySelector('table')!)
        expect(rows.every(r => r.length === 2)).toBe(true)
        expect([...body.querySelectorAll('td del')].map(e => e.textContent).join(' ')).toContain('gone 1')
        expect(body.querySelectorAll('td ins').length).toBeGreaterThan(0)
        expect(asNow(body)).toBe(words(page(current)))
        expect(asBefore(body)).toBe(words(page(baseline)))
    })

    test('a column added, a column taken out: the delimiter row untouched, the table a table', () => {
        const three = '| a | b | c |\n| --- | --- | --- |\n| 1 | 2 | 3 |\n| 4 | 5 | 6 |\n'
        const two = '| a | b |\n| --- | --- |\n| 1 | 2 |\n| 4 | 5 |\n'
        for (const [baseline, current] of [[two, three], [three, two]]) {
            const { body } = exported(baseline, current)
            clean(body)
            expect(body.querySelectorAll('table').length).toBe(1)
            expect(cellsOf(body.querySelector('table')!).length).toBe(3)
            expect(asNow(body)).toBe(words(page(current)))
            expect(asBefore(body)).toBe(words(page(baseline)))
        }
    })

    test('a cell with <br> edited: one row, its line breaks as they are', () => {
        const baseline = '| k | v |\n| --- | --- |\n| n | **A**：③⑦<br>**M**：⑥⑦ |\n| s | one<br/>two |\n'
        const current = '| k | v |\n| --- | --- |\n| n | **A**：③⑦<br>**M**：⑥⑦<br>**R**：⑧ |\n| s | one<br/>two, longer |\n'
        const { body } = exported(baseline, current)
        clean(body)
        expect(cellsOf(body.querySelector('table')!).length).toBe(3)
        expect(body.querySelectorAll('td br').length).toBe(page(current).querySelectorAll('td br').length)
        expect(body.querySelectorAll('td ins').length).toBeGreaterThan(0)
        expect(asNow(body)).toBe(words(page(current)))
    })

    test('a table deleted whole comes back as a table, each cell marked deleted, the tables by it whole', () => {
        const current = '| a | b |\n| --- | --- |\n| 1 | 2 |\n\nBetween.\n\n| y | z |\n| --- | --- |\n| 8 | 9 |\n'
        const baseline = '| a | b |\n| --- | --- |\n| 1 | 2 |\n\nBetween.\n\n| gone | too |\n| --- | --- |\n| g1 | g2 |\n\n| y | z |\n| --- | --- |\n| 8 | 9 |\n'
        const { body } = exported(baseline, current)
        clean(body)
        const tables = [...body.querySelectorAll('table')]
        expect(tables.length).toBe(3)
        expect(cellsOf(tables[1])).toEqual([['gone', 'too'], ['g1', 'g2']])
        expect(tables[1].querySelectorAll('del').length).toBe(4)
        expect(tables[0].querySelector('del, ins')).toBeNull()
        expect(tables[2].querySelector('del, ins')).toBeNull()
        expect(asNow(body)).toBe(words(page(current)))
        expect(asBefore(body)).toBe(words(page(baseline)))
    })

    test('a section written again: the old blocks back as blocks marked deleted, not as a run of their source', () => {
        const baseline = '# T\n\n### Old part\n\nOld words here.\n\n| Step | Tool |\n| --- | --- |\n| one | old |\n\n- old point\n\n## End\n'
        const current = '# T\n\n### New part\n\n**Direction：first**\n\n| Step | Tool | Filter |\n| ---------- | ---------- | ---------- |\n| first | new | by id |\n\n1. keep the clock\n\n## End\n'
        const { body } = exported(baseline, current)
        clean(body)
        expect(body.querySelectorAll('table').length).toBeGreaterThanOrEqual(1)
        expect(body.querySelectorAll('h3').length).toBeGreaterThanOrEqual(1)
        expect(body.querySelectorAll('ol').length).toBe(1)
        expect(asNow(body)).toBe(words(page(current)))
        // What was deleted is all there, marked.
        const gone = [...body.querySelectorAll('del, [data-rev-para="del"]')].map(e => e.textContent).join(' ')
        for (const word of ['Old', 'words', 'one', 'old', 'point']) expect(gone).toContain(word)
    })

    test('the fixture document (Tools/EditorBench/fixtures/export-tables): every table a table, nothing of the source in the text', () => {
        const baseline = fixture('baseline.md'), current = fixture('current.md')
        const { body, revs } = exported(baseline, current)
        expect(revs.length).toBeGreaterThan(8)
        clean(body)
        // The document's nine (the baseline's "Retired" table is told as changes to the rows of the one above it,
        // its words deleted text there).
        expect(body.querySelectorAll('table').length).toBe(9)
        const gone = [...body.querySelectorAll('del, [data-rev-para="del"]')].map(e => e.textContent).join(' ')
        for (const word of ['card-0002', 'old note to drop', 'Retired', 'This table is deleted whole', 'spring', 'autumn']) expect(gone).toContain(word)
        expect(asNow(body)).toBe(words(page(current)))
        expect(body.querySelectorAll('ins').length).toBeGreaterThan(5)
        expect(body.querySelectorAll('del').length).toBeGreaterThan(5)
        // A table of the current text keeps its rows and columns (deleted rows are more rows of it).
        const now = [...page(current).querySelectorAll('table')]
        const got = [...body.querySelectorAll('table')]
        for (const table of now) {
            const head = cellsOf(table)[0].join('|')
            const same = got.find(t => asNowCells(t)[0]?.join('|') === head)
            expect(same).toBeTruthy()
            expect(cellsOf(same!)[0].length).toBe(cellsOf(table)[0].length)
            expect(cellsOf(same!).length).toBeGreaterThanOrEqual(cellsOf(table).length)
        }
        // The export's own check keeps every one of them.
        expect(markedForExport(current, revs, page)).toEqual({ text: markedMarkdown(current, revs), left: 0 })
    })
    const asNowCells = (table: Element) => { const copy = table.cloneNode(true) as Element; copy.querySelectorAll('del').forEach(e => e.remove()); return cellsOf(copy) }

    test('no revisions in a table: the marked text is as it was before (the paragraph forms)', () => {
        const current = 'One.\n\nTwo added.\n\n| a | b |\n| --- | --- |\n| 1 | 2 |\n\nThe new word.\n'
        const baseline = 'One.\n\n| a | b |\n| --- | --- |\n| 1 | 2 |\n\nThe old word.\n'
        const revs = revisionsOf(baseline, current)
        const marked = markedMarkdown(current, revs)
        expect(marked).toContain('Two added.i')
        expect(marked).toMatch(/\d+old\d+new/)
    })

    test('the export leaves out the revisions whose marks undo the page, and only those', () => {
        const baseline = 'Old word.\n\n| a | b |\n| --- | --- |\n| 1 | 2 |\n\nLast old.\n'
        const current = 'New word.\n\n| a | b |\n| --- | --- |\n| 1 | 3 |\n\nLast new.\n'
        const revs = revisionsOf(baseline, current)
        expect(revs.length).toBe(3)
        expect(markedForExport(current, revs, page)).toEqual({ text: markedMarkdown(current, revs), left: 0 })
        // A renderer that loses a table whenever a mark is in one: the revision in the table is left out.
        const strict = (markdown: string) => page(/\|[^\n]*[\uE000-\uE005]/.test(markdown) ? markdown.replace(/^\|.*$/gm, 'no table') : markdown)
        const result = markedForExport(current, revs, strict)
        expect(result.left).toBe(1)
        expect(result.text).toContain('| 1 | 3 |')
        expect(result.text).toMatch(/\uE000\d+\uE001New\uE002/)
        expect(result.text).toMatch(/\uE000\d+\uE001new\uE002/)
        // One that reads nothing right with a mark in it: none kept, the text as it is.
        const stricter = (markdown: string) => page(/[\uE000-\uE005]/.test(markdown) ? 'nothing' : markdown)
        expect(markedForExport(current, revs, stricter)).toEqual({ text: current, left: 3 })
        // Out of time: the same.
        expect(markedForExport(current, revs, page, -1)).toEqual({ text: current, left: 3 })
        // Out of time part of the way (the clock jumps after the first halves are settled): what was settled is kept.
        const clock = jest.spyOn(Date, 'now')
        let calls = 0
        clock.mockImplementation(() => ++calls > 4 ? 1e15 : 0)
        const partly = markedForExport(current, revs, strict, 1000)
        clock.mockRestore()
        expect(partly.left).toBeGreaterThanOrEqual(1)
        expect(partly.left).toBeLessThan(3)
        expect(partly.text).toMatch(/\uE000\d+\uE001New\uE002/)
    })

    // Documents made of the fixture's lines at random (lines dropped, doubled, moved, taken from the other text; words
    // changed), each exported against each: whatever the revisions are, every table of the document is a table with
    // its rows and cells, the page as it reads now is the document's, and no mark is left in it.
    test('any revisions: the tables stay tables and the page reads as the document', () => {
        let seed = 20261208
        const random = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296 }
        const pick = <T,>(list: T[]) => list[Math.floor(random() * list.length)]
        const pool = [...fixture('baseline.md').split('\n'), ...fixture('current.md').split('\n')]
        const mutate = (text: string) => {
            const lines = text.split('\n')
            for (let k = 0, n = 1 + Math.floor(random() * 12); k < n; k++) {
                const at = Math.floor(random() * lines.length)
                const what = random()
                if (what < 0.25) lines.splice(at, 1 + Math.floor(random() * 4))
                else if (what < 0.45) lines.splice(at, 0, pick(pool))
                else if (what < 0.6) lines.splice(at, 0, ...lines.slice(at, at + 1 + Math.floor(random() * 5)))
                else if (what < 0.75) lines.splice(Math.floor(random() * lines.length), 0, ...lines.splice(at, 1 + Math.floor(random() * 6)))
                else if (what < 0.9) lines[at] = (lines[at] || '').replace(/[A-Za-z]+/g, w => random() < 0.3 ? pick(['new', 'word', 'x', '']) : w)
                else lines[at] = (lines[at] || '').replace(/\|[^|]*$/, '').replace(/^\|/, random() < 0.5 ? '' : '| more |')
            }
            return lines.join('\n')
        }
        let left = 0, all = 0
        for (let round = 0; round < 150; round++) {
            const baseline = round % 3 === 0 ? fixture('baseline.md') : mutate(fixture(round % 2 ? 'baseline.md' : 'current.md'))
            const current = mutate(round % 2 ? fixture('current.md') : baseline)
            const revs = revisionsOf(baseline, current)
            const result = markedForExport(current, revs, page, 60000)
            left += result.left
            all += revs.length
            const body = page(result.text)
            markRendered(body, revs)
            const context = `round ${round}`
            expect([context, prose(body).match(/[\uE000-\uE005]/)]).toEqual([context, null])
            expect([context, body.querySelectorAll('table').length >= page(current).querySelectorAll('table').length]).toEqual([context, true])
            expect([context, asNow(body)]).toEqual([context, words(page(current))])
        }
        // Most revisions are kept, even of documents like these (the fixture's own: all, above).
        expect(left / all).toBeLessThan(0.2)
    })
})

const posted: any[] = []
jest.mock('./transport', () => ({ __esModule: true, default: { postMessage: (name: string, args: any) => posted.push({ name, args }), addListener: () => () => undefined } }))
import { blockStart, connectMarksHost, flushMarksReport, loadMarks, markText, marksCommand, MarksView, registerMarksView, resolveMarks, syncMarks, trackMarks } from './marks'

const doc = [
    '# Title',          // 0
    '',                 // 1
    'First paragraph',  // 2
    'goes on here.',    // 3
    '',                 // 4
    '- one',            // 5
    '- two',            // 6
    '  still two',      // 7
    '',                 // 8
    '```js',            // 9
    'code()',           // 10
    '```',              // 11
    '',                 // 12
    '| a | b |',        // 13
    '| - | - |',        // 14
    '| 1 | 2 |',        // 15
]

test('a line\'s mark text leaves out its block marks', () => {
    expect(markText('## Heading ##')).toBe('Heading')
    expect(markText('  * [x] done')).toBe('done')
    expect(markText('> 12. quoted item')).toBe('quoted item')
    expect(markText('---')).toBe('---')
    expect(markText('- ')).toBe('-')
})

test('the block a line is in starts at its first line', () => {
    expect(blockStart(doc, 0)).toBe(0)
    expect(blockStart(doc, 3)).toBe(2)
    expect(blockStart(doc, 1)).toBe(2)
    expect(blockStart(doc, 6)).toBe(6)
    expect(blockStart(doc, 7)).toBe(6)
    expect(blockStart(doc, 10)).toBe(9)
    expect(blockStart(doc, 11)).toBe(9)
    expect(blockStart(doc, 15)).toBe(15)
    expect(blockStart(doc, 14)).toBe(13)
    expect(blockStart(doc, 13)).toBe(13)
    expect(blockStart(['# H', 'text right after'], 1)).toBe(1)
    // A table's rows are blocks of their own (the user's 68: a row marked was marked at the table's top), in a quotation
    // too, and after a paragraph with no blank line between; a setext heading's underline is not a table.
    const table = ['Text above', '| a | b |', '|:--|--:|', '| 1 | 2 |', '| 3 | 4 |', '', '> | q | r |', '> | - | - |', '> | 5 | 6 |', '', 'Title', '---']
    expect(blockStart(table, 0)).toBe(0)
    expect(blockStart(table, 1)).toBe(1)
    expect(blockStart(table, 2)).toBe(1)
    expect(blockStart(table, 3)).toBe(3)
    expect(blockStart(table, 4)).toBe(4)
    expect(blockStart(table, 8)).toBe(8)
    expect(blockStart(table, 7)).toBe(6)
    expect(blockStart(table, 11)).toBe(10)
    expect(markText('|  1 |2   |')).toBe('| 1 | 2 |')
    expect(blockStart(['---', 'title: x', '---', '', 'body'], 1)).toBe(0)
    expect(blockStart(['', ''], 0)).toBe(null)
    // A fence in a quotation in a list item, never closed there, ends with its container: the blocks after it are their
    // own (a user's document, 2026-12-04: every Ctrl+F2 below such a fence marked the fence's line).
    const nested = ['1. item', '', '   > text', '   > ```', '   > code', '', '2. next item', '', 'After.', '', '```', 'x', '```']
    expect(blockStart(nested, 4)).toBe(3)
    expect(blockStart(nested, 6)).toBe(6)
    expect(blockStart(nested, 8)).toBe(8)
    expect(blockStart(nested, 11)).toBe(10)
    // A fence in a list item, its code indented as the item is; the item after is not code.
    // The fence the user's document had: in a quotation that is a list item's text ("6. > ```"), closed; the items after
    // it are their own blocks, not a fence's.
    const quoted = ['5. item', '6. > ```text', '   > code', '   > ```', '7. after', '', 'Paragraph.']
    expect(blockStart(quoted, 2)).toBe(1)
    expect(blockStart(quoted, 3)).toBe(1)
    expect(blockStart(quoted, 4)).toBe(4)
    expect(blockStart(quoted, 6)).toBe(6)
    expect(blockStart(['- ```js', '  x()', '  ```', '- next'], 3)).toBe(3)
    const listed = ['- a', '  ```', '  code', '  ```', '- b']
    expect(blockStart(listed, 2)).toBe(1)
    expect(blockStart(listed, 4)).toBe(4)
})

test('stored marks are found again by their text, and dropped when it is gone', () => {
    const text = ['new line', ...doc].join('\n')
    expect(resolveMarks([{ line: 6, text: 'two' }, { line: 2, text: 'First paragraph' }, { line: 3, text: 'gone' }], text))
        .toEqual([{ line: 3, text: 'First paragraph' }, { line: 7, text: 'two' }])
    // "* two" written back as "- two" by the visual editor is the same item.
    expect(resolveMarks([{ line: 6, text: 'two' }], doc.join('\n').replace('- two', '* two'))).toEqual([{ line: 6, text: 'two' }])
})

test('an edit moves the marks after it, a mark\'s own line edited keeps it with the new text', () => {
    const before = doc.join('\n')
    const marks = [{ line: 2, text: 'First paragraph' }, { line: 6, text: 'two' }]
    // Two lines added above.
    expect(trackMarks(marks, before, ['# Title', 'a', 'b', ...doc.slice(1)].join('\n'))).toEqual([{ line: 4, text: 'First paragraph' }, { line: 8, text: 'two' }])
    // The marked item typed into.
    expect(trackMarks(marks, before, before.replace('- two', '- two and more'))).toEqual([{ line: 2, text: 'First paragraph' }, { line: 6, text: 'two and more' }])
    // Enter in the middle of the marked line: the mark stays with its first part.
    expect(trackMarks(marks, before, before.replace('First paragraph', 'First\nparagraph'))).toEqual([{ line: 2, text: 'First' }, { line: 7, text: 'two' }])
    // The marked paragraph deleted whole (and its blank line): gone.
    const without = [...doc.slice(0, 2), ...doc.slice(5)].join('\n')
    expect(trackMarks(marks, before, without)).toEqual([{ line: 3, text: 'two' }])
})

test('toggle, next and previous round the document, clear takes them all', () => {
    let text = doc.join('\n')
    let caret: number | null = 3
    const gone: number[] = []
    const drawn: number[][] = []
    const view: MarksView = {
        caretLine: () => caret,
        goTo: (_t, line) => { gone.push(line); caret = line },
        draw: (_t, lines) => drawn.push(lines),
        readOnly: () => false,
    }
    registerMarksView(view)
    connectMarksHost({ text: () => text, flush: () => undefined, loadId: () => 1 })
    loadMarks(null, text, 'C:\\a.md', 1)
    marksCommand('toggle')
    caret = 7
    marksCommand('toggle')
    // A table's row: that row, not the table's first line.
    caret = 15
    marksCommand('toggle')
    expect(drawn[drawn.length - 1]).toEqual([2, 6, 15])
    caret = 0
    marksCommand('next'); marksCommand('next'); marksCommand('next'); marksCommand('next')
    expect(gone).toEqual([2, 6, 15, 2])
    marksCommand('previous')
    expect(gone[gone.length - 1]).toBe(15)
    // Toggled again on its block: off.
    caret = 7
    marksCommand('toggle')
    expect(drawn[drawn.length - 1]).toEqual([2, 15])
    // Typing above moves them; the report tells the host.
    text = 'added\n' + text
    syncMarks(text)
    flushMarksReport()
    const last = posted.filter(p => p.name === 'MarksChanged').pop()
    expect(last.args.marks).toEqual([{ line: 3, text: 'First paragraph' }, { line: 16, text: '| 1 | 2 |' }])
    expect(last.args.path).toBe('C:\\a.md')
    marksCommand('clear')
    expect(drawn[drawn.length - 1]).toEqual([])
})

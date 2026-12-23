import Prism from 'prismjs'
import { codeMarks } from './codeMarks'

const marked = (text, lights, lang = 'javascript') => codeMarks(Prism.highlight(text, Prism.languages[lang], lang), text, lights)
const dom = html => { const div = document.createElement('div'); div.innerHTML = html; return div }

test('no marks and no line end: Prism\'s markup as it is', () => {
  const html = Prism.highlight('const a = 1;', Prism.languages.javascript, 'javascript')
  expect(codeMarks(html, 'const a = 1;', [])).toBe(html)
})

test('the text is kept and each match is one mark holding exactly its characters', () => {
  const text = 'const a = "x < y && z"; // a comment with a\nlet b = a + a;\n'
  const lights = []
  for (let i = text.indexOf('a'); i >= 0; i = text.indexOf('a', i + 1)) lights.push({ start: i, end: i + 1, active: lights.length === 2 })
  const div = dom(marked(text, lights))
  expect(div.textContent).toBe(text)
  const marks = [...div.querySelectorAll('.ag-selection, .ag-highlight')]
  expect(marks.length).toBe(lights.length)
  expect(marks.every(m => m.textContent === 'a')).toBe(true)
  expect(div.querySelectorAll('.ag-highlight').length).toBe(1)
  expect(div.querySelector('.ag-highlight').textContent).toBe('a')
  // The tokens are still there: the string and the comment, inside and around the marks.
  expect([...div.querySelectorAll('.token.string')].map(s => s.textContent).join('')).toBe('"x < y && z"')
  expect([...div.querySelectorAll('.token.comment')].map(s => s.textContent).join('')).toBe('// a comment with a')
  // The last "\n" in a line-end span.
  const end = div.querySelector('.ag-line-end')
  expect(end && end.textContent).toBe('\n')
})

test('a match across tokens and one at the end of the code, round the line end', () => {
  const text = 'let x = "ab" + y\n'
  const start = text.indexOf('"ab" +')
  const div = dom(marked(text, [{ start, end: start + 6, active: true }, { start: text.length - 2, end: text.length, active: false }]))
  expect(div.textContent).toBe(text)
  const chosen = [...div.querySelectorAll('.ag-highlight')]
  expect(chosen.length).toBe(1)
  expect(chosen[0].textContent).toBe('"ab" +')
  expect(chosen[0].querySelector('.token.string').textContent).toBe('"ab"')
  const last = div.querySelector('.ag-selection')
  expect(last.textContent).toBe('y\n')
  expect(last.querySelector('.ag-line-end').textContent).toBe('\n')
})

test('character references count as one character; markup with attributes', () => {
  const text = '<a title="1 > 0">&amp; x</a>\n'
  const i = text.indexOf('x')
  const div = dom(marked(text, [{ start: i, end: i + 1, active: true }, { start: 0, end: 2, active: false }], 'markup'))
  expect(div.textContent).toBe(text)
  expect(div.querySelector('.ag-highlight').textContent).toBe('x')
  expect(div.querySelector('.ag-selection').textContent).toBe('<a')
})

test('3000 matches in one block are marked in well under a second', () => {
  const text = Array.from({ length: 3000 }, (_, i) => `const v${i} = needle; // ${i}`).join('\n') + '\n'
  const lights = []
  for (let i = text.indexOf('needle'); i >= 0; i = text.indexOf('needle', i + 1)) lights.push({ start: i, end: i + 6, active: false })
  const html = Prism.highlight(text, Prism.languages.javascript, 'javascript')
  const t = Date.now()
  const out = codeMarks(html, text, lights)
  expect(Date.now() - t).toBeLessThan(1000)
  expect(dom(out).querySelectorAll('.ag-selection').length).toBe(3000)
})

test('review runs: a span of the run\'s classes with its id and the deleted text, escaped; the text and tokens kept', () => {
  const text = 'const total = items.size;\nlog(total);'
  const at = text.indexOf('size')
  const lights = [
    { start: at, end: at + 4, active: false, review: { start: at, end: at + 4, rid: 'r1', inserted: true, source: 'Bot', deletedBefore: 'length"><img src=x onerror=alert(1)>' } },
    { start: text.indexOf('log'), end: text.indexOf('log') + 1, active: false, review: { rid: 'r2', inserted: false, source: '', deletedBefore: 'gone();\n' } },
    { start: 0, end: 5, active: true }
  ].sort((a, b) => a.start - b.start)
  const div = dom(marked(text, lights))
  expect(div.textContent).toBe(text)
  const ins = div.querySelector('.ag-review-ins')
  expect(ins.classList.contains('ag-review-ext')).toBe(true)
  expect(ins.classList.contains('ag-review-del-before')).toBe(true)
  expect(ins.getAttribute('data-rid')).toBe('r1')
  expect(ins.getAttribute('data-del-before')).toBe('length"><img src=x onerror=alert(1)>')
  expect(ins.textContent).toBe('size')
  expect(div.querySelector('img')).toBeNull()
  const mark = div.querySelector('.ag-review-mark')
  expect(mark.getAttribute('data-del-before')).toBe('gone();\n')
  expect(mark.textContent).toBe('l')
  expect(div.querySelector('.ag-highlight').textContent).toBe('const')
  expect(div.querySelectorAll('.token').length).toBeGreaterThan(3)
})

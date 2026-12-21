import { blockSignature, sameBlock, unchangedEnds } from './blockCompare'

// Blocks shaped as Muya's: type, text, children, keys and links, a parent; now and then undefined, null, NaN, arrays.
let seed = 7
const random = () => { seed = (seed * 16807) % 2147483647; return seed / 2147483647 }
const pick = list => list[Math.floor(random() * list.length)]
let keys = 0
function block(depth) {
  const b = { key: `ag-${keys++}`, type: pick(['p', 'span', 'li', 'ul', 'pre', 'table']), parent: `ag-${keys}`, preSibling: null, nextSibling: `ag-${keys + 1}` }
  b.text = pick(['', 'a', 'some text', 'more **text**'])
  if (random() < 0.3) b.functionType = pick(['paragraphContent', 'codeContent', undefined])
  if (random() < 0.2) b.align = pick([null, 'left', NaN])
  if (random() < 0.2) b.listItemType = pick(['bullet', 'order'])
  if (random() < 0.2) b.attrs = { start: pick([1, 2, undefined]), cells: [1, undefined, 'x'] }
  if (random() < 0.1) b.blankLinesParent = { key: 'x' }
  b.children = depth > 0 ? Array.from({ length: Math.floor(random() * 3) }, () => block(depth - 1)) : []
  return b
}
// A copy with new keys and links (another parse of the same text), changed somewhere or not.
function copy(b, change) {
  const c = {}
  for (const name in b) {
    if (name === 'children') c.children = b.children.map(x => copy(x, change))
    else if (name === 'key' || name === 'parent' || name === 'nextSibling') c[name] = `ag-${keys++}`
    else if (name === 'attrs') c.attrs = { ...b.attrs, cells: [...b.attrs.cells] }
    else c[name] = b[name]
  }
  if (change && random() < 0.3) {
    const what = pick(['text', 'type', 'drop', 'add', 'undefined', 'cell'])
    if (what === 'text') c.text += 'x'
    else if (what === 'type') c.type = c.type === 'p' ? 'span' : 'p'
    else if (what === 'drop') delete c.text
    else if (what === 'add') c.extra = 1
    else if (what === 'undefined') c.functionType = undefined
    else if (what === 'cell' && c.attrs) c.attrs.cells[1] = null
  }
  return c
}

test('the same answer as comparing the written-out signatures', () => {
  let equal = 0, different = 0
  for (let i = 0; i < 3000; i++) {
    const a = block(3)
    const b = copy(a, i % 2 === 1)
    const expected = blockSignature(a) === blockSignature(b)
    expect(sameBlock(a, b)).toBe(expected)
    expected ? equal++ : different++
  }
  // Both kinds of answer were tried, many times.
  expect(equal).toBeGreaterThan(500)
  expect(different).toBeGreaterThan(500)
})

test('the unchanged ends of two lists', () => {
  const old = Array.from({ length: 20 }, () => block(2))
  const same = old.map(b => copy(b, false))
  expect(unchangedEnds(old, same)).toEqual({ head: 20, tail: 0 })
  const changed = [...same.slice(0, 7), { ...same[7], text: same[7].text + 'z' }, ...same.slice(8)]
  expect(unchangedEnds(old, changed)).toEqual({ head: 7, tail: 12 })
  const inserted = [...same.slice(0, 5), block(1), block(1), ...same.slice(5)]
  expect(unchangedEnds(old, inserted)).toEqual({ head: 5, tail: 15 })
  const removed = [...same.slice(0, 3), ...same.slice(6)]
  expect(unchangedEnds(old, removed)).toEqual({ head: 3, tail: 14 })
})

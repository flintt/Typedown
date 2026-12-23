import { getHeadingPlainText } from './headingPlainText'

// What it was (headingPlainText.js): the same text out, in time squared in the heading's length.
const old = content => content
  .replace(/<\/?[a-zA-Z][^>]*>/g, '')
  .replace(/!\[([^\]]*)\]\([^)]*\)/g, '$1')
  .replace(/\[([^\]]+)\]\([^)]*\)/g, '$1')
  .replace(/(`+)([^`]+?)\1/g, '$2')
  .replace(/(\*\*|__)(?=\S)([\s\S]*?\S)\1/g, '$2')
  .replace(/(\*|_)(?=\S)([\s\S]*?\S)\1/g, '$2')
  .replace(/~~(?=\S)([\s\S]*?\S)~~/g, '$1')
  .replace(/==(?=\S)([\s\S]*?\S)==/g, '$1')
  .replace(/\\([\\`*_{}[\]()#+\-.!~|])/g, '$1')
  .replace(/\s+/g, ' ')
  .trim()

test('headings come out as before', () => {
  const cases = ['Plain', '**Bold** and *it*', '__b__ _i_', '`code` and ``a`b``', '~~gone~~ ==marked==', '[link](u "t") ![pic](p.png)',
    '<span class="x">html</span> <br/>', 'a \\* b \\_ c', '**not closed', '*a **b** c*', '``` a ``', '[x]', '![a]', '<1>', 'a  \t b']
  for (const s of cases) expect([s, getHeadingPlainText(s)]).toEqual([s, old(s)])
  expect(getHeadingPlainText('**Bold** and [link](u) `x`')).toBe('Bold and link x')
})

test('random headings come out as before', () => {
  const alpha = ['*', '_', '~', '=', '`', ' ', 'a', '\n', '\\', '<', '>', '/', 'b', '!', '[', ']', '(', ')', '\t', '**', '~~', '==', '``']
  let seed = 41
  const rnd = k => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return seed % k }
  const differ = []
  for (let i = 0; i < 200000 && differ.length < 5; i++) {
    let s = ''
    for (let j = 1 + rnd(20); j > 0; j--) s += alpha[rnd(alpha.length)]
    if (getHeadingPlainText(s) !== old(s)) differ.push(s)
  }
  expect(differ).toEqual([])
})

// Before (node 22): "**a " 20000 times about 3.5 s, the others about 1-3 s; after: a few ms.
test.each([['**a ', 20000], ['*a ', 20000], ['<a ', 30000], ['![a ', 20000], ['[a ', 30000], ['`', 60000], ['~~a ', 20000], ['==a ', 20000], ['![a](', 20000]])(
  'a heading of "%s" %i times, never closed, in linear time', (unit, n) => {
    const text = unit.repeat(n)
    const t0 = performance.now()
    getHeadingPlainText(text)
    expect(performance.now() - t0).toBeLessThan(100)
  })

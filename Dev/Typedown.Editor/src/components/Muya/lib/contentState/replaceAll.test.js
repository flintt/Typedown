// Replace All (searchCtrl.replaceAll): the same texts and match places as replaceOne for every match in turn, and a block
// with many matches in time linear in its length (the audit's P23, 2026-12-23).
import searchCtrl from './searchCtrl'

// Search itself is not used here (it brings an ES module jest does not take).
jest.mock('../../../../services/common', () => ({}))

class State {
  constructor (blocks) { this.blocks = blocks }
  getBlock (key) { return this.blocks.get(key) }
}
searchCtrl(State)

const stateOf = texts => new State(new Map(texts.map((text, i) => ['b' + i, { key: 'b' + i, text }])))
const copy = matches => matches.map(m => ({ ...m }))
// What Replace All did before: replaceOne for each match in turn.
const oneByOne = (state, matches, valueFor) => {
  for (let i = 0; i < matches.length; i++) state.replaceOne(matches, i, valueFor(matches[i]))
}
const textsOf = state => [...state.blocks.values()].map(b => b.text)

let seed = 1223
const rnd = k => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return seed % k }

test('the same texts and match places as one match at a time', () => {
  let runs = 0
  for (let round = 0; round < 20000; round++) {
    const texts = []
    for (let b = 0, n = 1 + rnd(3); b < n; b++) {
      let t = ''
      for (let c = 0, l = rnd(12); c < l; c++) t += 'abx'[rnd(3)]
      texts.push(t)
    }
    // Matches in document order (as search finds them), sometimes empty, sometimes overlapping or going back, and a
    // block's matches sometimes in two runs.
    const matches = []
    for (let b = 0; b < texts.length; b++) {
      let at = 0
      while (at <= texts[b].length && rnd(4)) {
        const start = rnd(5) === 0 ? Math.max(0, at - 2) : at + rnd(3)
        if (start > texts[b].length) break
        const end = Math.min(texts[b].length, start + rnd(3))
        matches.push({ key: 'b' + b, start, end, match: texts[b].slice(start, end), subMatches: [] })
        at = end
      }
    }
    if (matches.length > 2 && rnd(3) === 0) matches.push({ ...matches[0] })
    const values = ['', 'Q', 'QQQ', '$&']
    const value = values[rnd(values.length)]
    const valueFor = m => value === '$&' ? '<' + m.match + '>' : value
    const a = stateOf(texts), b = stateOf(texts)
    const ma = copy(matches), mb = copy(matches)
    oneByOne(a, ma, valueFor)
    b.replaceAll(mb, valueFor)
    expect(textsOf(b)).toEqual(textsOf(a))
    expect(mb).toEqual(ma)
    runs++
  }
  expect(runs).toBe(20000)
})

test('a block of 1,000,000 characters with 50,000 matches in under a second', () => {
  const m = 50000, step = 20
  let text = ''
  for (let i = 0; i < m; i++) text += 'foo' + 'x'.repeat(step - 3)
  const state = stateOf([text])
  const matches = []
  for (let i = 0; i < m; i++) matches.push({ key: 'b0', start: i * step, end: i * step + 3, match: 'foo', subMatches: [] })
  const t0 = Date.now()
  state.replaceAll(matches, () => 'barr')
  const took = Date.now() - t0
  const out = state.getBlock('b0').text
  expect(out.length).toBe(text.length + m)
  expect(out.startsWith('barr' + 'x'.repeat(17) + 'barr')).toBe(true)
  expect(out.includes('foo')).toBe(false)
  expect(took).toBeLessThan(1000)
})

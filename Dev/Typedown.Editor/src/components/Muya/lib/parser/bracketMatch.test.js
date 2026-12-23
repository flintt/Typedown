/**
 * @jest-environment node
 */
// bracketMatch.js against the rules it stands for (rules.js), at every place of short texts of all kinds and of random
// ones, and its time on the texts that made the rules slow. EXL / RANDN make the run longer (the large runs are in
// docs/todo.md, "P 项：编辑器与上报").
import { inlineRules } from './rules'
import { bracketMatcher, bracketOptions } from './bracketMatch'

// The matching by hand on short texts too (the tokenizer uses the rules themselves up to bracketOptions.rulesUpTo).
bracketOptions.rulesUpTo = 0

const RULES = [['image', 'image'], ['link', 'link'], ['reference_link', 'referenceLink'], ['reference_image', 'referenceImage']]
const same = (a, b) => {
  if (a === null || b === null) return a === b
  return a.length === b.length && a.every((v, i) => v === b[i]) && a.index === b.index && a.input === b.input
}

let count = 0
const differences = []
const compare = s => {
  const m = bracketMatcher(s)
  for (let at = 0; at < s.length; at++) {
    const src = s.substring(at)
    for (const [rule, name] of RULES) {
      count++
      const want = inlineRules[rule].exec(src)
      const got = m[name](at, src)
      if (!same(want, got) && differences.length < 10) differences.push({ s, at, rule, want: want && [...want], got: got && [...got] })
    }
  }
}

test('the same as the rules on every text of up to 6 characters', () => {
  const alpha = ['[', ']', '(', ')', '!', '\\', 'a', '\n']
  const L = +(process.env.EXL || 6)
  const rec = (s, k) => {
    if (s) compare(s)
    if (k) for (const c of alpha) rec(s + c, k - 1)
  }
  rec('', L)
  expect(differences).toEqual([])
  expect(count).toBeGreaterThan(1000000)
})

test('the same as the rules on random texts', () => {
  const pieces = ['[', ']', '(', ')', '![', '](', '\\', '\\\\', 'a', 'b c', '\n', '\r', '\u2028', ' ', '[a]', '[a](b)', '![a](b "t")', ')', '((', '[^1]', '`']
  let seed = 20261223
  const rnd = k => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return seed % k }
  for (let i = 0, N = +(process.env.RANDN || 30000); i < N; i++) {
    let s = ''
    for (let j = 0, n = 1 + rnd(24); j < n; j++) s += pieces[rnd(pieces.length)]
    compare(s)
  }
  expect(differences).toEqual([])
})

// Every place of each text tried, as a tokenizer that finds nothing there does.
const tryAll = s => {
  const m = bracketMatcher(s)
  const t0 = Date.now()
  for (let at = 0; at < s.length; at++) {
    const src = s.substring(at)
    m.image(at, src)
    m.link(at, src)
    m.referenceLink(at, src)
    m.referenceImage(at, src)
  }
  return Date.now() - t0
}

test.each([
  ['[a ', 16000], ['![a ', 16000], ['[a](', 16000], ['![a](', 16000], ['![a](b', 16000], ['[a] ', 16000], ['\\', 64000], ['[\\', 32000], ['](', 32000]
])('%p repeated %p times: every place in under 200 ms', (unit, n) => {
  expect(tryAll(unit.repeat(n))).toBeLessThan(200)
})

import '../config' // first: config and utils import each other, and config needs utils done
import { tokenizer, closings } from './index'
import { beginRules, inlineRules } from './rules'
import { execOutsideCode } from './utils'

// The 2026-12-23 audit's H4: rules whose backtracking on a line of a few thousand characters froze the page (html_tag,
// reference_definition) or made it quadratic (image, link, reference_link, reference_image). Rewritten to fail in
// linear time with the same matches and groups as before; the old ones are kept here to check the new against.
const OLD = {
  reference_definition: /^( {0,3}\[)([^\]]+?)(\\*)(\]: *)(<?)([^\s>]+)(>?)(?:( +)(["'(]?)([^\n"'\(\)]+)\9)?( *)$/, // eslint-disable-line no-useless-escape
  html_tag: /^(<!--[\s\S]*?-->|(<([a-zA-Z]{1}[a-zA-Z\d-]*) *[^\n<>]* *(?:\/)?>)(?:([\s\S]*?)(<\/\3 *>))?)/, // eslint-disable-line no-useless-escape
  image: /^(\!\[)(.*?)(\\*)\]\((.*)(\\*)\)/, // eslint-disable-line no-useless-escape
  link: /^(\[)((?:\[[^\]]*\]|[^\[\]]|\](?=[^\[]*\]))*?)(\\*)\]\((.*)(\\*)\)/, // eslint-disable-line no-useless-escape
  reference_link: /^\[([^\]]+?)(\\*)\](?:\[([^\]]*?)(\\*)\])?/,
  reference_image: /^\!\[([^\]]+?)(\\*)\](?:\[([^\]]*?)(\\*)\])?/ // eslint-disable-line no-useless-escape
}
const NEW = name => name === 'reference_definition' ? beginRules[name] : inlineRules[name]
const groups = m => m && Array.from(m)

// The time of the slowest of three runs, in ms.
const slowest = f => {
  let worst = 0
  for (let i = 0; i < 3; i++) {
    const t0 = performance.now()
    f()
    worst = Math.max(worst, performance.now() - t0)
  }
  return worst
}

// Before (node 22 on the dev box): "<a" and 2000 spaces 3.1 s, "[a]: u", 2000 spaces and '"' 2.8 s (both cubic); "[" or
// "![" and 20000 backslashes about 0.5 s each (quadratic). After: well under a millisecond each.
const slow = [
  ['html_tag', '<a' + ' '.repeat(2000)],
  ['html_tag', '<' + 'a'.repeat(20000)],
  ['reference_definition', '[a]: u' + ' '.repeat(2000) + '"'],
  ['reference_definition', '[' + '\\'.repeat(20000)],
  ['image', '![' + '\\'.repeat(20000)],
  ['link', '[' + '\\'.repeat(20000)],
  ['link', '[a](' + '\\'.repeat(20000)],
  ['reference_link', '[' + '\\'.repeat(20000)],
  ['reference_image', '![' + '\\'.repeat(20000)]
]

test.each(slow)('%s fails fast on a long line that cannot match (%#)', (name, text) => {
  expect(NEW(name).exec(text)).toBe(null)
  expect(slowest(() => NEW(name).exec(text))).toBeLessThan(50)
})

// Before: 12 seconds (the image line alone, its link inside cubic in the backslashes; at three times these lengths,
// over three minutes); after: under 10 ms.
test('a paragraph of such lines tokenizes in linear time', () => {
  const text = ['<a' + ' '.repeat(1000), '[' + '\\'.repeat(2000), '![' + '\\'.repeat(2000) + '](' + '\\'.repeat(2000), '[a]: u' + ' '.repeat(1000) + '"'].join('\n')
  expect(slowest(() => tokenizer(text))).toBeLessThan(300)
})

test('open tags match as before: spaces, a slash, attributes, a name with a hyphen, the name the longest', () => {
  const cases = ['<a>', '<a  >', '<a/>', '<br/>', '<br />', '<x-y>', '<x-y>t</x-y>', '<a href="x">t</a >', '<a"x">', '<a.b>',
    '<img/src=x>', '<A1 b>', '<a\n>', '<a<b>', '<1>', '< a>', '<!-- c -->', '<!-- a\nb -->', '<u>a<u>b</u>c</u>', '<abc>x</ab>', '<a b>x</a>']
  for (const s of cases) expect([s, groups(NEW('html_tag').exec(s))]).toEqual([s, groups(OLD.html_tag.exec(s))])
  expect(groups(NEW('html_tag').exec('<br/>'))).toEqual(['<br/>', '<br/>', '<br/>', 'br', undefined, undefined])
  expect(groups(NEW('html_tag').exec('<x-y a="1">t</x-y>'))).toEqual(['<x-y a="1">t</x-y>', '<x-y a="1">t</x-y>', '<x-y a="1">', 'x-y', 't', '</x-y>'])
})

// Every string over a small alphabet up to a few characters after the rule's opening, and random strings of the rules'
// own pieces: the old and new rule give the same groups, or both no match. (A wider run, 600 million strings and
// 18 million built ones plus the whole tokenizer over the repository's Markdown, the CommonMark examples and the XSS
// corpus, found no difference either: see docs/todo.md, the 2026-12-23 audit.)
const plans = {
  reference_definition: { prefixes: ['[a]:', '[\\]: ', ' [a\\\\]: <', '[a]: u'], alpha: [']', '\\', 'a', ' ', '"', "'", '(', ')', '<', '>', '\n'], len: 4 },
  html_tag: { prefixes: ['<', '<a', '<!--'], alpha: ['<', '>', '/', 'a', '-', '1', ' ', '\n', '"'], len: 5 },
  image: { prefixes: ['!['], alpha: ['[', ']', '(', ')', '\\', 'a', '\n'], len: 6 },
  link: { prefixes: ['['], alpha: ['[', ']', '(', ')', '\\', 'a', '\n'], len: 6 },
  reference_link: { prefixes: ['[', '[\\'], alpha: ['[', ']', '\\', 'a', '\n'], len: 6 },
  reference_image: { prefixes: ['!['], alpha: ['[', ']', '\\', 'a', '\n'], len: 6 }
}

test.each(Object.keys(plans))('%s gives the same groups as before on every short string', name => {
  const { prefixes, alpha, len } = plans[name]
  const differ = []
  const check = s => {
    const a = groups(OLD[name].exec(s))
    const b = groups(NEW(name).exec(s))
    if (JSON.stringify(a) !== JSON.stringify(b) || (a && a.some((x, i) => x !== b[i]))) differ.push(s)
  }
  const walk = (s, d) => {
    check(s)
    if (d < len) for (const c of alpha) walk(s + c, d + 1)
  }
  for (const p of prefixes) walk(p, 0)
  let seed = 7
  const rnd = k => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return seed % k }
  for (let i = 0; i < 20000; i++) {
    let s = prefixes[rnd(prefixes.length)]
    for (let j = 6 + rnd(20); j > 0; j--) s += alpha[rnd(alpha.length)]
    check(s)
  }
  expect(differ.slice(0, 5)).toEqual([])
})

// H4 (d) and the html tag's closing: strong, em, del and mark searched the rest of the text for their closing marks from
// every opening that had none, html_tag for "</name>" after every unclosed <name> and for "-->" after every "<!--". Before
// (node 22, dev/1.4.7 1d383f458): "**a " 16000 times 13 s a tokenize, "*a " and "~~a " 3-4 s; with html drawn as text,
// "<b>a " 48000 times about 15 s. After: about 50 ms for the marks, under 200 ms for the tags (closings in index.js). The
// limits leave room for a busy machine (the whole suite runs in parallel).
const unclosed = [
  ['**a ', 16000, 600], ['__a ', 16000, 600], ['*a ', 16000, 600], ['_a ', 16000, 600], ['~~a ', 16000, 600], ['==a ', 16000, 600],
  ['<b>a ', 48000, 1000], ['<b>', 48000, 1000], ['<!--a ', 36000, 1000]
]
test.each(unclosed)('"%s" repeated %i times, never closed, tokenizes in linear time', (unit, n, limit) => {
  const text = unit.repeat(n)
  // (HTML drawn as text: the tags' DOMParser, not what is measured here, takes the time otherwise in jsdom.)
  expect(slowest(() => tokenizer(text, { options: { disableHtml: true } }))).toBeLessThan(limit)
})

// After H4 the rules that begin with "[" or "![" still searched from every "[" to the end of the line or the text, and
// image's address part went to the line's end and back at every "](" it passed. Before (jest on the dev box, dev/1.4.7
// 7dacd8ef7): "[a " 4000 times 0.22 s, "![a " 0.59 s (16000: 3.3 s and 9.1 s), "![a](" 1000 times 1.7 s (cubic); "[a](b) "
// 16000 times on one line, all closed, about 1 s. Matched by hand since (bracketMatch.js), the same matches.
const brackets = [
  ['[a ', 16000, 600], ['![a ', 16000, 600], ['[a](', 16000, 600], ['![a](', 16000, 600], ['![a](b', 16000, 600], ['[a] ', 16000, 600],
  ['[a](b) ', 16000, 800], ['![a](b) ', 16000, 800], ['[\\', 16000, 600]
]
test.each(brackets)('"%s" repeated %i times tokenizes in linear time', (unit, n, limit) => {
  const text = unit.repeat(n)
  expect(slowest(() => tokenizer(text, { options: { disableHtml: true } }))).toBeLessThan(limit)
  // With reference definitions (labels), as in a document that has one.
  const labels = new Map([['zz', { href: 'u', title: '' }]])
  expect(slowest(() => tokenizer(text, { labels, options: { disableHtml: true } }))).toBeLessThan(limit)
})

test('a link inside emphasis that does not close tokenizes in linear time (lowerPriority tries the rules at every place)', () => {
  const text = '**' + '[a '.repeat(8000) + 'a**'
  expect(slowest(() => tokenizer(text, { options: { disableHtml: true } }))).toBeLessThan(600)
})

// The same answers as the rules themselves, from every place of random texts in turn (as the tokenizer asks: forward).
test('closings give what the rules give, at every place of random texts', () => {
  const pieces = ['**', '*', '__', '_', '~~', '==', '`', '<b>', '</b>', '<B>', '</b >', '<i x="1">', '</i>', '<!--', '-->', '<b\nc>', '\\', 'a', ' ', '\n', '[x](u)', '!']
  let seed = 1223
  const rnd = k => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return seed % k }
  const differ = []
  for (let i = 0; i < 20000 && differ.length < 5; i++) {
    let s = ''
    for (let j = 1 + rnd(14); j > 0; j--) s += pieces[rnd(pieces.length)]
    const closing = closings(inlineRules)
    for (let at = 0; at < s.length; at++) {
      const src = s.substring(at)
      for (const name of ['strong', 'em', 'del', 'mark']) {
        if (JSON.stringify(closing.marks(name, src, at)) !== JSON.stringify(execOutsideCode(inlineRules[name], src, inlineRules.inline_code))) differ.push([name, s, at])
      }
      if (JSON.stringify(groups(closing.html(src, at))) !== JSON.stringify(groups(inlineRules.html_tag.exec(src)))) differ.push(['html_tag', s, at])
    }
  }
  expect(differ).toEqual([])
})

// The second audit review 2026-12-24, 5.1: url(#id) in a style was rewritten by a rule with \s* on both sides of an
// optional quote - quadratic on url( and a long run of spaces (60,000 took 5.9 s to open in Chrome).
describe('url(#id) rewriting', () => {
  const { prefixIdReferences } = require('../utils/dompurify')
  test('linear on url( and spaces', () => {
    const value = 'url(' + ' '.repeat(40000) + 'x'
    expect(slowest(() => prefixIdReferences('div', 'style', value))).toBeLessThan(200)
  })
  test('the same rewriting as before', () => {
    expect(prefixIdReferences('rect', 'fill', 'url(#g)')).toBe('url(#user-content-g)')
    expect(prefixIdReferences('div', 'style', 'fill: url( "#g" ); stroke: url(a.svg#h)')).toBe('fill: url( "#user-content-g" ); stroke: url(a.svg#h)')
    expect(prefixIdReferences('rect', 'fill', "url('#user-content-g')")).toBe("url('#user-content-g')")
  })
})

/**
 * Plain text of a heading for outlines: strips HTML tags and inline Markdown markers
 * (emphasis, code, strikethrough, links, images) but keeps the visible text (upstream #41).
 *
 * It was these replaces, one after another (and gives what they gave):
 *   .replace(/<\/?[a-zA-Z][^>]*>/g, '')                    // HTML tags
 *   .replace(/!\[([^\]]*)\]\([^)]*\)/g, '$1')               // images -> alt text
 *   .replace(/\[([^\]]+)\]\([^)]*\)/g, '$1')                // links -> link text
 *   .replace(/(`+)([^`]+?)\1/g, '$2')                      // inline code
 *   .replace(/(\*\*|__)(?=\S)([\s\S]*?\S)\1/g, '$2')        // bold
 *   .replace(/(\*|_)(?=\S)([\s\S]*?\S)\1/g, '$2')           // italic
 *   .replace(/~~(?=\S)([\s\S]*?\S)~~/g, '$1')              // strikethrough
 *   .replace(/==(?=\S)([\s\S]*?\S)==/g, '$1')              // highlight
 *   .replace(/\\([\\`*_{}[\]()#+\-.!~|])/g, '$1')          // escaped characters
 *   .replace(/\s+/g, ' ')
 *   .trim()
 * Each of the first eight searched the rest of the heading from every opening that had no closing ("**a " repeated,
 * "<a " repeated, "![a " repeated): the heading's length squared, for every heading at every outline update (audit
 * 2026-12-23, H4 (f); 16000 characters 0.14 s). Here each closing is looked for once: where the next one is from a
 * place is kept until the search passes it (scanner).
 */

const isSpace = ch => /\s/.test(ch)
const isNonSpace = ch => ch !== undefined && !isSpace(ch)
const isLetter = ch => ch !== undefined && /[a-zA-Z]/.test(ch)

// next(from): the first i >= from in text where test(i), or -1. The last answer holds for every `from` up to it (none
// between), so for `from`s that do not go down the searches take the text's length in all.
const scanner = (text, test) => {
  let lo = Infinity
  let at = -1
  return from => {
    if (from >= lo && (at < 0 || from <= at)) return at
    let i = from
    while (i < text.length && !test(i)) i++
    lo = from
    at = i < text.length ? i : -1
    return at
  }
}

// text.replace(rule, ...) with the global rule given as matchAt(p): [end, replacement] for a match at p, or null.
const replaceEach = (text, matchAt) => {
  let out = ''
  let last = 0
  let p = 0
  while (p < text.length) {
    const m = matchAt(p)
    if (m) {
      out += text.substring(last, p) + m[1]
      last = p = m[0]
    } else p++
  }
  return last ? out + text.substring(last) : text
}

// <\/?[a-zA-Z][^>]*>  ->  ''
const htmlTags = text => {
  const gt = scanner(text, i => text[i] === '>')
  return replaceEach(text, p => {
    if (text[p] !== '<') return null
    let k = p + 1
    if (text[k] === '/') k++
    if (!isLetter(text[k])) return null
    const e = gt(k + 1)
    return e < 0 ? null : [e + 1, '']
  })
}

// !\[([^\]]*)\]\([^)]*\)  ->  $1, and \[([^\]]+)\]\([^)]*\)  ->  $1 (`marks` "![" or "[")
const links = (text, marks) => {
  const bracket = scanner(text, i => text[i] === ']')
  const paren = scanner(text, i => text[i] === ')')
  const n = marks.length
  return replaceEach(text, p => {
    if (!text.startsWith(marks, p)) return null
    const j = bracket(p + n)
    // ([^\]]+ for a link: at least one character.)
    if (j < 0 || (n === 1 && j === p + 1) || text[j + 1] !== '(') return null
    const c = paren(j + 2)
    return c < 0 ? null : [c + 1, text.substring(p + n, j)]
  })
}

// (`+)([^`]+?)\1  ->  $2: the opening is the rest of the run from p (a shorter one is followed by a backtick, which
// the text may not start with); the text goes to the next backtick, where at least as many must follow.
const inlineCode = text => {
  const notTick = i => text[i] !== '`'
  const runEnd = scanner(text, notTick)
  const closeRunEnd = scanner(text, notTick)
  const tick = scanner(text, i => text[i] === '`')
  const end = (next, from) => { const e = next(from); return e < 0 ? text.length : e }
  return replaceEach(text, p => {
    if (text[p] !== '`') return null
    const s = end(runEnd, p)
    const b = tick(s)
    if (b < 0 || b === s) return null
    const r = s - p
    if (end(closeRunEnd, b) - b < r) return null
    return [b + r, text.substring(s, b)]
  })
}

// (marks)(?=\S)([\s\S]*?\S)(marks)  ->  the text between, for each of `markList`: the closing marks are the first after
// at least one character of text with no white space just before them.
const aroundText = (text, markList) => {
  const closers = new Map(markList.map(m => [m, scanner(text, i => text.startsWith(m, i) && isNonSpace(text[i - 1]))]))
  return replaceEach(text, p => {
    const m = markList.find(m => text.startsWith(m, p))
    if (!m || !isNonSpace(text[p + m.length])) return null
    const c = closers.get(m)(p + m.length + 1)
    return c < 0 ? null : [c + m.length, text.substring(p + m.length, c)]
  })
}

export const getHeadingPlainText = content => {
  let text = htmlTags(content)
  text = links(text, '![')
  text = links(text, '[')
  text = inlineCode(text)
  text = aroundText(text, ['**', '__'])
  text = aroundText(text, ['*', '_'])
  text = aroundText(text, ['~~'])
  text = aroundText(text, ['=='])
  return text
    .replace(/\\([\\`*_{}[\]()#+\-.!~|])/g, '$1') // escaped characters
    .replace(/\s+/g, ' ')
    .trim()
}

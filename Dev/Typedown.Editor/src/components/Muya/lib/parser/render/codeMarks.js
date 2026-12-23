import { reviewAttrsOf, reviewClassOf } from './review'

// Prism's highlighted HTML of `text` with the search's highlights (`lights`: start, end, active; apart from each other, in
// order) and the line end (the code's last "\n", as getHighlightHtml marks it) put round the characters they cover: one
// pass over the HTML, counting text characters (a character reference as one), Prism's own spans closed before a mark
// opens or closes and opened again after it, so the marks hold the tokens.
// Review mode's runs (a light with `review`, render/review.js) too: a span of the run's classes, with its revision's id and
// the deleted text it shows (in pseudo-elements, never in the text).
const attrValue = value => String(value).replace(/&/g, '&amp;').replace(/"/g, '&quot;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
const openTag = l => {
  if (!l.review) return `<span class="${l.active ? 'ag-highlight' : 'ag-selection'}">`
  const attrs = reviewAttrsOf(l.review)
  return `<span class="${reviewClassOf(l.review).split('.').join(' ')}"${Object.keys(attrs).map(k => ` ${k}="${attrValue(attrs[k])}"`).join('')}>`
}

export const codeMarks = (html, text, lights) => {
  const ranges = lights.map(l => ({ start: l.start, end: l.end, tag: openTag(l) }))
  if (text.endsWith('\n')) ranges.push({ start: text.length - 1, end: text.length, tag: '<span class="ag-line-end">' })
  const events = []
  for (const r of ranges) {
    if (r.end > r.start) events.push({ at: r.start, open: 1, r }, { at: r.end, open: 0, r })
  }
  if (!events.length) return html
  // At one place: closes first (the inner one first), then opens (the outer one first).
  events.sort((a, b) => a.at - b.at || a.open - b.open || (a.open ? b.r.end - a.r.end : b.r.start - a.r.start))
  const tokens = []
  let out = ''
  let pos = 0
  let e = 0
  const flush = () => {
    if (e >= events.length || events[e].at !== pos) return
    out += '</span>'.repeat(tokens.length)
    while (e < events.length && events[e].at === pos) {
      const ev = events[e++]
      out += ev.open ? ev.r.tag : '</span>'
    }
    out += tokens.join('')
  }
  let i = 0
  while (i < html.length) {
    flush()
    const c = html[i]
    if (c === '<') {
      let j = i + 1
      let quote = null
      for (; j < html.length; j++) {
        const d = html[j]
        if (quote) {
          if (d === quote) quote = null
        } else if (d === '"' || d === "'") quote = d
        else if (d === '>') break
      }
      const tag = html.slice(i, j + 1)
      if (tag[1] === '/') tokens.pop()
      else tokens.push(tag)
      out += tag
      i = j + 1
      continue
    }
    let n = i + 1
    if (c === '&') {
      const semi = html.indexOf(';', i)
      if (semi > i && semi - i <= 10) n = semi + 1
    }
    out += html.slice(i, n)
    i = n
    pos++
  }
  flush()
  return out
}

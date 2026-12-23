// The rules that begin with "[" or "![" (rules.js: image, link, reference_link, reference_image) matched by hand, in time
// linear in the text over all the places a tokenizer tries them, with what the rule's exec gives: the same match or
// none, the same groups (audit 2026-12-23, after H4). Each rule searched from every "[" to the end of the line or the
// text: "[a " repeated 16,000 times took 3.3 s to tokenize, "![a " 9.1 s, and "![a](" was cubic - its address part
// went to the end of the line and back for every "](" it passed (1,000 times 1.7 s, 4,000 about two minutes).
//
// The rules, read as what they match (src the text from the "[" or "!" on; "." does not take a line's end - \n, \r,
// U+2028, U+2029):
//
// image  /^(\!\[)(.*?)(?<!\\)(\\*)\]\((.*)()\)/
//   After "![", the first "](" on the line (j), if a ")" comes after it on the line. The text up to j is taken lazily and
//   ends where the run of backslashes just before j begins (not before the "!["'s "[": the look-behind there sees "[").
//   A later "](" only has fewer ")" after it, so when the first has none no other does. The address (.*) is greedy: it
//   ends before the last ")" on the line. So: [0] "![" to that ")", [2] the text, [3] the backslashes, [4] the address,
//   [5] "" (always empty, rules.js says why).
//
// link   /^(\[)((?:\[[^\]]*\]|[^\[\]]|\](?=[^\[]*\]))*?)(?<!\\)(\\*)\]\((.*)()\)/
//   The text's three kinds of piece each begin with a different character: "[" up to the first "]" after it (that piece
//   alone takes a "["), one character that is not a bracket (a line's end too), or "]" with another "]" after it before
//   any "[". So from each place there is one way on, and the lazy loop at each place first tries to end there: no
//   backslash just before it (the look-behind), then backslashes, "](", and a ")" later on that line - the address then
//   as for image. The walk from a place, and where it ends or fails, depends only on the place: what is found from one
//   place is kept and a walk that comes to it stops there. Every place is walked once.
//
// reference_link  /^\[([^\]]+?)(?:(?<!\\)|(?<=^\[\\))(\\*)\](?:\[([^\]]*?)(?<!\\)(\\*)\])?/
//   The first "]" after the "[" (r), with at least one character before it. The label ends where the backslashes before
//   r begin, but takes the first character (a backslash then: the second look-behind lets it). Then, when "[" follows r,
//   up to the first "]" after that (r2), the second label ending where the backslashes before r2 begin; with no "]" the
//   optional part is not there (undefined groups). reference_image the same after "![".
//
// Each tried in bracketMatch.test.js against the rule itself at every place of short texts of all kinds and of
// random ones; the whole tokenizer was compared old and new on large corpora (docs/todo.md, "P 项：编辑器与上报").

import { inlineRules } from './rules'

const isLineEnd = c => c === 10 || c === 13 || c === 0x2028 || c === 0x2029
const BACKSLASH = 92

// The tables a text's matching reads, made at the first "[" tried: each Int32Array has a place for every position and one
// past the end.
//   nextClose[i]  the first "]" at or after i, -1 none
//   nextOpen[i]   the first "[" at or after i, -1 none
//   lineEnd[i]    the first line end at or after i (the text's length: none)
//   lastParen[i]  the last ")" from i to lineEnd[i], -1 none
//   nextLink[i]   the first "]" followed by "(" at or after i, -1 none
//   slashesAfter[i]  backslashes from i on; slashesBefore[i] backslashes just before i
const tables = s => {
  const n = s.length
  const nextClose = new Int32Array(n + 1)
  const nextOpen = new Int32Array(n + 1)
  const lineEnd = new Int32Array(n + 1)
  const lastParen = new Int32Array(n + 1)
  const nextLink = new Int32Array(n + 1)
  const slashesAfter = new Int32Array(n + 1)
  const slashesBefore = new Int32Array(n + 1)
  let close = -1
  let open = -1
  let end = n
  let paren = -1
  let link = -1
  nextClose[n] = nextOpen[n] = lastParen[n] = nextLink[n] = -1
  lineEnd[n] = n
  for (let i = n - 1; i >= 0; i--) {
    const c = s.charCodeAt(i)
    if (c === 93) {
      close = i
      if (s.charCodeAt(i + 1) === 40) link = i
    } else if (c === 91) {
      open = i
    } else if (c === 41) {
      if (paren < 0) paren = i
    } else if (isLineEnd(c)) {
      end = i
      paren = -1
    } else if (c === BACKSLASH) {
      slashesAfter[i] = slashesAfter[i + 1] + 1
    }
    nextClose[i] = close
    nextOpen[i] = open
    lineEnd[i] = end
    lastParen[i] = paren
    nextLink[i] = link
  }
  for (let i = 1; i <= n; i++) slashesBefore[i] = s.charCodeAt(i - 1) === BACKSLASH ? slashesBefore[i - 1] + 1 : 0
  return { nextClose, nextOpen, lineEnd, lastParen, nextLink, slashesAfter, slashesBefore }
}

const found = (groups, src) => {
  groups.index = 0
  groups.input = src
  return groups
}

// Up to this length the rules themselves are used (at most this length squared to fail, and no tables to make): most
// lines and paragraphs, which then tokenize as fast as before (the tables cost about a tenth more on ordinary text). The
// tests set it to 0 to try the matching by hand on short texts.
export const bracketOptions = { rulesUpTo: 300 }

/**
 * The four rules for one text `s`. Each takes `at`, a place in s, and `src`, s from `at` on (what the tokenizer holds),
 * and gives what the rule's exec(src) gives.
 */
export const bracketMatcher = s => {
  const n = s.length
  if (n <= bracketOptions.rulesUpTo) {
    return {
      image: (at, src) => inlineRules.image.exec(src),
      link: (at, src) => inlineRules.link.exec(src),
      referenceLink: (at, src) => inlineRules.reference_link.exec(src),
      referenceImage: (at, src) => inlineRules.reference_image.exec(src)
    }
  }
  let t = null
  // link: for each place of the walk, 0 not walked yet, -1 the walk fails, else 1 + the place where it ends.
  let walked = null
  const get = () => t || (t = tables(s))

  // The address after "](" at j and its ")" ([0]'s end), or -1.
  const address = j => get().lastParen[j + 2]

  const image = (at, src) => {
    if (s.charCodeAt(at) !== 33 || s.charCodeAt(at + 1) !== 91) return null
    const { lineEnd, nextLink, slashesBefore } = get()
    const j = nextLink[at + 2]
    if (j < 0 || j >= lineEnd[at + 2]) return null
    const paren = address(j)
    if (paren < 0) return null
    const x = Math.max(at + 2, j - slashesBefore[j])
    return found([s.substring(at, paren + 1), '![', s.substring(at + 2, x), s.substring(x, j), s.substring(j + 2, paren), ''], src)
  }

  // Where the link text's walk from x ends (the place its backslashes and "](" begin), or -1.
  const walk = x0 => {
    const { nextClose, nextOpen, slashesAfter } = get()
    if (!walked) walked = new Int32Array(n + 2)
    const path = []
    let x = x0
    let result
    for (;;) {
      if (walked[x] !== 0) {
        result = walked[x]
        break
      }
      path.push(x)
      if (s.charCodeAt(x - 1) !== BACKSLASH) {
        const j = x + slashesAfter[x]
        if (s.charCodeAt(j) === 93 && s.charCodeAt(j + 1) === 40 && address(j) >= 0) {
          result = x + 1
          break
        }
      }
      if (x >= n) {
        result = -1
        break
      }
      const c = s.charCodeAt(x)
      if (c === 91) {
        const r = nextClose[x + 1]
        if (r < 0) {
          result = -1
          break
        }
        x = r + 1
      } else if (c === 93) {
        const r = nextClose[x + 1]
        const o = nextOpen[x + 1]
        if (r < 0 || (o >= 0 && o < r)) {
          result = -1
          break
        }
        x++
      } else {
        x++
      }
    }
    for (const p of path) walked[p] = result
    return result < 0 ? -1 : result - 1
  }

  const link = (at, src) => {
    if (s.charCodeAt(at) !== 91) return null
    const x = walk(at + 1)
    if (x < 0) return null
    const j = x + get().slashesAfter[x]
    const paren = address(j)
    return found([s.substring(at, paren + 1), '[', s.substring(at + 1, x), s.substring(x, j), s.substring(j + 2, paren), ''], src)
  }

  // reference_link (from = at + 1, after "[") and reference_image (from = at + 2, after "![").
  const reference = (at, from, src) => {
    const { nextClose, slashesBefore } = get()
    const r = nextClose[from]
    if (r < from + 1) return null
    const x = Math.max(from + 1, r - slashesBefore[r])
    let end = r + 1
    let label = undefined
    let slashes = undefined
    if (s.charCodeAt(r + 1) === 91) {
      const r2 = nextClose[r + 2]
      if (r2 >= 0) {
        const y = r2 - slashesBefore[r2]
        label = s.substring(r + 2, y)
        slashes = s.substring(y, r2)
        end = r2 + 1
      }
    }
    return found([s.substring(at, end), s.substring(from, x), s.substring(x, r), label, slashes], src)
  }

  return {
    image,
    link,
    referenceLink: (at, src) => s.charCodeAt(at) === 91 ? reference(at, at + 1, src) : null,
    referenceImage: (at, src) => s.charCodeAt(at) === 33 && s.charCodeAt(at + 1) === 91 ? reference(at, at + 2, src) : null
  }
}

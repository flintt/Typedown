import { beginRules, inlineRules, inlineExtensionRules } from './rules'
import * as ruleSets from './rules'
import { isLengthEven, union } from '../utils'
import { findClosingBracket } from './marked/utils'
import { bracketMatcher, bracketOptions } from './bracketMatch'
import { getAttributes, parseSrcAndTitle, validateEmphasize, lowerPriority, execOutsideCode } from './utils'

// const CAN_NEST_RULES = ['strong', 'em', 'link', 'del', 'a_link', 'reference_link', 'html_tag']
// disallowed html tags in https://github.github.com/gfm/#raw-html
const disallowedHtmlTag = /(?:title|textarea|style|xmp|iframe|noembed|noframes|script|plaintext)/i
// Void elements have no content and no close tag. `<br></br>` is a `<br>` followed by a stray `</br>`,
// not an open/close pair — pairing them dropped a character and, on the next render, tore the editor apart.
const voidHtmlTag = new Set(['area', 'base', 'br', 'col', 'embed', 'hr', 'img', 'input', 'link', 'meta', 'param', 'source', 'track', 'wbr'])
const validateRules = Object.assign({}, inlineRules)
delete validateRules.em
delete validateRules.strong
delete validateRules.tail_header
delete validateRules.backlash

const correctUrl = token => {
  if (token && typeof token[4] === 'string') {
    const lastParenIndex = findClosingBracket(token[4], '()')

    if (lastParenIndex > -1) {
      const len = token[0].length - (token[4].length - lastParenIndex)
      token[0] = token[0].substring(0, len)
      const originSrc = token[4].substring(0, lastParenIndex)
      const match = /(\\+)$/.exec(originSrc)
      if (match) {
        token[4] = originSrc.substring(0, originSrc.length - match[1].length)
        token[5] = match[1]
      } else {
        token[4] = originSrc
        token[5] = ''
      }
    }
  }
}

// How each rule of marks around text begins: its marks and a character that is not white space (as the rules say).
const MARKS_OPEN = { strong: /^(?:\*\*|__)(?=\S)/, em: /^[*_](?=\S)/, del: /^~~(?=\S)/, mark: /^==(?=\S)/ }

// The rules that search the rest of a text for their closing (audit 2026-12-23, H4): strong, em, del and mark for
// their closing marks, html_tag for "-->" after "<!--" and for "</name>" after a <name> open tag. Where there was none,
// every later opening of the same kind searched to the end again: "**a " or "<b>" a few thousand times took the text's
// length squared ("**a " 4000 times 0.8 s). There is none for a later one either - a closing that would close it would
// close this one: it comes after the later one's first character of text (after its open tag: no "<" inside an open
// tag), and what the rule asks of the characters before it does not depend on where the text starts. So for one text,
// searched from places that only go forward, what found nothing is remembered (by rule and marks, or by "<!--" or the
// tag's name, case and all as \3 is) from where it did, and not searched for again.
//   marks(name, src, at): execOutsideCode(rules[name], src, rules.inline_code), src the text from `at` on.
//   html(src, at): rules.html_tag.exec(src) - the same groups.
export const closings = rules => {
  const noClose = new Map()
  const marks = (name, src, at) => {
    const open = MARKS_OPEN[name].exec(src)
    if (!open) return null
    const key = name + open[0]
    if (noClose.get(key) <= at) return null
    const to = rules[name].exec(src)
    if (!to) {
      if (!noClose.has(key)) noClose.set(key, at)
      return null
    }
    return execOutsideCode(rules[name], src, rules.inline_code, to)
  }
  return { marks, html: (src, at) => execHtmlTag(src, at, noClose) }
}

const HTML_OPEN_TAG = /^<([a-zA-Z][a-zA-Z\d-]*)(?![a-zA-Z\d-])[^\n<>]*>/
const execHtmlTag = (src, at, noClose) => {
  const found = (whole, openTag, tag, content, closeTag) => {
    const match = [whole, whole, openTag, tag, content, closeTag]
    match.index = 0
    match.input = src
    return match
  }
  if (src.startsWith('<!--')) {
    if (noClose.get('<!--') <= at) return null
    const end = src.indexOf('-->', 4)
    if (end < 0) {
      if (!noClose.has('<!--')) noClose.set('<!--', at)
      return null
    }
    return found(src.substring(0, end + 3))
  }
  const open = HTML_OPEN_TAG.exec(src)
  if (!open) return null
  const tag = open[1]
  const key = '<' + tag
  if (!(noClose.get(key) <= at)) {
    const close = new RegExp(`</${tag} *>`, 'g')
    close.lastIndex = open[0].length
    const to = close.exec(src)
    if (to) return found(src.substring(0, to.index + to[0].length), open[0], tag, src.substring(open[0].length, to.index), to[0])
    if (!noClose.has(key)) noClose.set(key, at)
  }
  return found(open[0], open[0], tag)
}

const matchHtmlTag = (src, disableHtml, closing, at) => {
  const match = closing.html(src, at)
  if (!match) {
    return null
  }

  // Ignore HTML tag when HTML rendering is disabled and import it as plain text.
  // NB: We have to allow img tag to support image resizer and options.
  if (disableHtml && (!match[3] || !/^img$/i.test(match[3]))) {
    return null
  }
  return match
}

// Characters no inline rule starts with: ASCII letters and digits, and the CJK scripts' letters and punctuation (the
// full-width forms included) - none of them is white space, a mark (* _ ` ! [ : ~ = < \\ $ ^ &), or a character the
// html_escape rule takes (escapeCharacter.js: Latin-1, Greek, arrows, maths, typographic marks - none here).
const isPlainCode = c => (c >= 48 && c <= 57) || (c >= 65 && c <= 90) || (c >= 97 && c <= 122) ||
  (c >= 0x3001 && c <= 0x30ff) || (c >= 0x3400 && c <= 0x4dbf) || (c >= 0x4e00 && c <= 0x9fff) ||
  (c >= 0xac00 && c <= 0xd7a3) || (c >= 0xff01 && c <= 0xff5e)

const tokenizerFac = (src, beginRules, inlineRules, pos = 0, top, labels, options) => {
  const originSrc = src
  const startPos = pos
  // Where the next "@" is in originSrc (from pos - startPos), -1 when there is none; see auto link extension.
  let atAhead = originSrc.indexOf('@')
  const tokens = []
  let pending = ''
  let pendingStartPos = pos
  const { disableHtml, superSubScript, footnote, bracketMath } = options
  // What the rules of marks around text and the html tags found no closing for: see closings.
  const closing = closings(inlineRules)
  const execMarks = name => closing.marks(name, src, pos - startPos)
  // The rules that begin with "[" or "![", matched by hand (bracketMatch.js: the same matches, in time linear in the text;
  // the rules searched from every "[" to the end of the line or the text). Only for this tokenizer's own rules.
  // Short texts with the rules themselves (bracketOptions.rulesUpTo).
  const handMatch = originSrc.length > bracketOptions.rulesUpTo && ['image', 'link', 'reference_link', 'reference_image']
    .every(rule => inlineRules[rule] === ruleSets.inlineRules[rule])
  let brackets = null
  const bracketsOf = () => brackets || (brackets = bracketMatcher(originSrc))
  const byHand = (rule, name) => handMatch ? bracketsOf()[name](pos - startPos, src) : inlineRules[rule].exec(src)
  const bracketsHere = () => handMatch ? { match: bracketsOf(), at: pos - startPos } : null
  const pushPending = () => {
    if (pending) {
      tokens.push({
        type: 'text',
        raw: pending,
        content: pending,
        range: {
          start: pendingStartPos,
          end: pos
        }
      })
    }

    pendingStartPos = pos
    pending = ''
  }

  if (beginRules && pos === 0) {
    const beginRuleList = ['header', 'hr', 'code_fense', 'multiple_math']

    for (const ruleName of beginRuleList) {
      const to = beginRules[ruleName].exec(src)

      if (to) {
        const token = {
          type: ruleName,
          raw: to[0],
          parent: tokens,
          marker: to[1],
          content: to[2] || '',
          backlash: to[3] || '',
          range: {
            start: pos,
            end: pos + to[0].length
          }
        }
        tokens.push(token)
        src = src.substring(to[0].length)
        pos = pos + to[0].length
        break
      }
    }
    const def = beginRules.reference_definition.exec(src)
    if (def && isLengthEven(def[3])) {
      const token = {
        type: 'reference_definition',
        parent: tokens,
        leftBracket: def[1],
        label: def[2],
        backlash: def[3] || '',
        rightBracket: def[4],
        leftHrefMarker: def[5] || '',
        href: def[6],
        rightHrefMarker: def[7] || '',
        leftTitlespace: def[8],
        titleMarker: def[9] || '',
        title: def[10] || '',
        rightTitleSpace: def[11] || '',
        raw: def[0],
        range: {
          start: pos,
          end: pos + def[0].length
        }
      }
      tokens.push(token)
      src = src.substring(def[0].length)
      pos = pos + def[0].length
    }
  }

  while (src.length) {
    // A run of letters no rule starts with, taken at once as text (what the end of the loop does a character at a
    // time, after every rule below was tried on it - 1.5 us a character, a line of 3000 "s" 5 ms a tokenize, a reader's PC).
    // Its first character not where an auto link extension may start: after it, inside the run, none can.
    if (isPlainCode(src.charCodeAt(0)) && !(top && (pos === 0 || /[* _~(]{1}/.test(originSrc[pos - startPos - 1])) &&
      (atAhead >= 0 || src[0] === 'w' || src[0] === 'h'))) {
      let run = 1
      while (run < src.length && isPlainCode(src.charCodeAt(run))) run++
      if (!pending) pendingStartPos = pos
      pending += src.substring(0, run)
      src = src.substring(run)
      pos += run
      continue
    }
    // \( ... \) (Settings > Editor): before the backslash, which would take \( for a bracket. An inline formula like
    // $ ... $, its markers \( and \) (the same length, as the renderer takes them).
    if (bracketMath) {
      const to = inlineRules.bracket_inline_math.exec(src)
      if (to) {
        pushPending()
        tokens.push({
          type: 'inline_math',
          raw: to[0],
          range: {
            start: pos,
            end: pos + to[0].length
          },
          marker: to[1],
          parent: tokens,
          content: to[2],
          backlash: ''
        })
        src = src.substring(to[0].length)
        pos = pos + to[0].length
        continue
      }
    }
    // backlash
    const backTo = inlineRules.backlash.exec(src)
    if (backTo) {
      pushPending()
      tokens.push({
        type: 'backlash',
        raw: backTo[1],
        marker: backTo[1],
        parent: tokens,
        content: '',
        range: {
          start: pos,
          end: pos + backTo[1].length
        }
      })
      pending += pending + backTo[2]
      pendingStartPos = pos + backTo[1].length
      src = src.substring(backTo[0].length)
      pos = pos + backTo[0].length
      continue
    }
    // strong | em
    const emRules = ['strong', 'em']
    let inChunk
    for (const rule of emRules) {
      const to = execMarks(rule)
      if (to && isLengthEven(to[3])) {
        // (The text not yet taken into a token, from originSrc - the same characters as `pending`, which is built by
        // adding to it: reading its last characters made V8 flatten it, the whole of it, at every mark that matched -
        // "__a " repeated, 64000 times 9 s. A part of originSrc is read in place.)
        const before = pending && originSrc.substring(pendingStartPos - startPos, pos - startPos)
        const isValid = validateEmphasize(src, to[0].length, to[1], before, validateRules, bracketsHere())
        if (isValid) {
          inChunk = true
          pushPending()
          const range = {
            start: pos,
            end: pos + to[0].length
          }
          const marker = to[1]
          tokens.push({
            type: rule,
            raw: to[0],
            range,
            marker,
            parent: tokens,
            children: tokenizerFac(to[2], undefined, inlineRules, pos + to[1].length, false, labels, options),
            backlash: to[3]
          })
          src = src.substring(to[0].length)
          pos = pos + to[0].length
        }
        break
      }
    }
    if (inChunk) continue

    // strong | em | emoji | inline_code | del | mark | inline_math
    const chunks = ['inline_code', 'del', 'mark', 'emoji', 'inline_math']
    for (const rule of chunks) {
      const to = rule === 'del' || rule === 'mark' ? execMarks(rule) : inlineRules[rule].exec(src)
      if (to && isLengthEven(to[3])) {
        if (rule === 'emoji' && !lowerPriority(src, to[0].length, validateRules, bracketsHere())) break
        inChunk = true
        pushPending()
        const range = {
          start: pos,
          end: pos + to[0].length
        }
        const marker = to[1]
        if (rule === 'inline_code' || rule === 'emoji' || rule === 'inline_math') {
          tokens.push({
            type: rule,
            raw: to[0],
            range,
            marker,
            parent: tokens,
            content: to[2],
            backlash: to[3]
          })
        } else {
          tokens.push({
            type: rule,
            raw: to[0],
            range,
            marker,
            parent: tokens,
            children: tokenizerFac(to[2], undefined, inlineRules, pos + to[1].length, false, labels, options),
            backlash: to[3]
          })
        }
        src = src.substring(to[0].length)
        pos = pos + to[0].length
        break
      }
    }
    if (inChunk) continue
    // superscript and subscript
    if (superSubScript) {
      const superSubTo = inlineRules.superscript.exec(src) || inlineRules.subscript.exec(src)
      if (superSubTo) {
        pushPending()
        tokens.push({
          type: 'super_sub_script',
          raw: superSubTo[0],
          marker: superSubTo[1],
          range: {
            start: pos,
            end: pos + superSubTo[0].length
          },
          parent: tokens,
          content: superSubTo[2]
        })
        src = src.substring(superSubTo[0].length)
        pos = pos + superSubTo[0].length
        continue
      }
    }

    // footnote identifier
    if (pos !== 0 && footnote) {
      const footnoteTo = inlineRules.footnote_identifier.exec(src)
      if (footnoteTo) {
        pushPending()
        tokens.push({
          type: 'footnote_identifier',
          raw: footnoteTo[0],
          marker: footnoteTo[1],
          range: {
            start: pos,
            end: pos + footnoteTo[0].length
          },
          parent: tokens,
          content: footnoteTo[2]
        })
        src = src.substring(footnoteTo[0].length)
        pos = pos + footnoteTo[0].length
        continue
      }
    }
    // image
    const imageTo = byHand('image', 'image')
    correctUrl(imageTo)
    if (imageTo && isLengthEven(imageTo[3]) && isLengthEven(imageTo[5])) {
      const { src: imageSrc, title } = parseSrcAndTitle(imageTo[4])
      pushPending()
      tokens.push({
        type: 'image',
        raw: imageTo[0],
        marker: imageTo[1],
        srcAndTitle: imageTo[4],
        // This `attrs` used for render image.
        attrs: {
          src: imageSrc + encodeURI(imageTo[5]),
          title,
          alt: imageTo[2] + encodeURI(imageTo[3])
        },
        src: imageSrc,
        title,
        parent: tokens,
        range: {
          start: pos,
          end: pos + imageTo[0].length
        },
        alt: imageTo[2],
        backlash: {
          first: imageTo[3],
          second: imageTo[5]
        }
      })
      src = src.substring(imageTo[0].length)
      pos = pos + imageTo[0].length
      continue
    }
    // link
    const linkTo = byHand('link', 'link')
    correctUrl(linkTo)
    if (linkTo && isLengthEven(linkTo[3]) && isLengthEven(linkTo[5])) {
      const { src: href, title } = parseSrcAndTitle(linkTo[4])
      pushPending()
      tokens.push({
        type: 'link',
        raw: linkTo[0],
        marker: linkTo[1],
        hrefAndTitle: linkTo[4],
        href,
        title,
        parent: tokens,
        anchor: linkTo[2],
        range: {
          start: pos,
          end: pos + linkTo[0].length
        },
        children: tokenizerFac(linkTo[2], undefined, inlineRules, pos + linkTo[1].length, false, labels, options),
        backlash: {
          first: linkTo[3],
          second: linkTo[5]
        }
      })

      src = src.substring(linkTo[0].length)
      pos = pos + linkTo[0].length
      continue
    }

    const rLinkTo = byHand('reference_link', 'referenceLink')
    if (rLinkTo && labels.has((rLinkTo[3] || rLinkTo[1])?.toLowerCase()) && isLengthEven(rLinkTo[2]) && isLengthEven(rLinkTo[4])) {
      pushPending()
      tokens.push({
        type: 'reference_link',
        raw: rLinkTo[0],
        isFullLink: !!rLinkTo[3],
        parent: tokens,
        anchor: rLinkTo[1],
        backlash: {
          first: rLinkTo[2],
          second: rLinkTo[4] || ''
        },
        label: rLinkTo[3] || rLinkTo[1],
        range: {
          start: pos,
          end: pos + rLinkTo[0].length
        },
        children: tokenizerFac(rLinkTo[1], undefined, inlineRules, pos + 1, false, labels, options)
      })

      src = src.substring(rLinkTo[0].length)
      pos = pos + rLinkTo[0].length
      continue
    }

    const rImageTo = byHand('reference_image', 'referenceImage')
    if (rImageTo && labels.has((rImageTo[3] || rImageTo[1])?.toLowerCase()) && isLengthEven(rImageTo[2]) && isLengthEven(rImageTo[4])) {
      pushPending()

      tokens.push({
        type: 'reference_image',
        raw: rImageTo[0],
        isFullLink: !!rImageTo[3],
        parent: tokens,
        alt: rImageTo[1],
        backlash: {
          first: rImageTo[2],
          second: rImageTo[4] || ''
        },
        label: rImageTo[3] || rImageTo[1],
        range: {
          start: pos,
          end: pos + rImageTo[0].length
        }
      })

      src = src.substring(rImageTo[0].length)
      pos = pos + rImageTo[0].length
      continue
    }

    // html escape
    const htmlEscapeTo = inlineRules.html_escape.exec(src)
    if (htmlEscapeTo) {
      const len = htmlEscapeTo[0].length
      pushPending()
      tokens.push({
        type: 'html_escape',
        raw: htmlEscapeTo[0],
        escapeCharacter: htmlEscapeTo[1],
        parent: tokens,
        range: {
          start: pos,
          end: pos + len
        }
      })
      src = src.substring(len)
      pos = pos + len
      continue
    }

    // auto link extension. Tried only where one may start (the tests on the position first), and the address
    // part only with an "@" still ahead: its run of address characters before the "@" is scanned to the end at
    // every position, so a long word without one ("ssss…", 3000 characters) cost the line's length squared per
    // tokenize - 50 ms a key in a long paragraph (a reader's PC).
    if (atAhead >= 0 && atAhead < pos - startPos) atAhead = originSrc.indexOf('@', pos - startPos)
    const autoLinkExtTo = top && (pos === 0 || /[* _~(]{1}/.test(originSrc[pos - startPos - 1])) &&
      (atAhead >= 0 || src[0] === 'w' || src[0] === 'h')
      ? inlineRules.auto_link_extension.exec(src)
      : null
    if (autoLinkExtTo) {
      pushPending()
      tokens.push({
        type: 'auto_link_extension',
        raw: autoLinkExtTo[0],
        www: autoLinkExtTo[1],
        url: autoLinkExtTo[2],
        email: autoLinkExtTo[3],
        linkType: autoLinkExtTo[1] ? 'www' : (autoLinkExtTo[2] ? 'url' : 'email'),
        parent: tokens,
        range: {
          start: pos,
          end: pos + autoLinkExtTo[0].length
        }
      })
      src = src.substring(autoLinkExtTo[0].length)
      pos = pos + autoLinkExtTo[0].length
      continue
    }

    // auto link
    const autoLTo = inlineRules.auto_link.exec(src)
    if (autoLTo) {
      pushPending()
      tokens.push({
        type: 'auto_link',
        raw: autoLTo[0],
        href: autoLTo[1],
        email: autoLTo[2],
        isLink: !!autoLTo[1], // It is a link or email.
        marker: '<',
        parent: tokens,
        range: {
          start: pos,
          end: pos + autoLTo[0].length
        }
      })
      src = src.substring(autoLTo[0].length)
      pos = pos + autoLTo[0].length
      continue
    }

    // html-tag
    const htmlTo = matchHtmlTag(src, disableHtml, closing, pos - startPos)
    let attrs
    // handle comment
    if (htmlTo && htmlTo[1] && !htmlTo[3]) {
      const len = htmlTo[0].length
      pushPending()
      tokens.push({
        type: 'html_tag',
        raw: htmlTo[0],
        tag: '<!---->',
        openTag: htmlTo[1],
        parent: tokens,
        attrs: {},
        range: {
          start: pos,
          end: pos + len
        }
      })
      src = src.substring(len)
      pos = pos + len
      continue
    } else if (htmlTo && !(disallowedHtmlTag.test(htmlTo[3])) && (attrs = getAttributes(htmlTo[0]))) {
      const tag = htmlTo[3]
      // A void element takes only its open tag, whatever the regex paired after it: the `</br>` in
      // `<br></br>` is left in the stream to be read as its own literal text, not swallowed as a close tag.
      const isVoid = voidHtmlTag.has(tag.toLowerCase())
      const openTag = htmlTo[2]
      const html = isVoid ? openTag : htmlTo[0]
      const closeTag = isVoid ? undefined : htmlTo[5]
      const content = isVoid ? '' : htmlTo[4]
      const len = html.length

      pushPending()
      tokens.push({
        type: 'html_tag',
        raw: html,
        tag,
        openTag,
        closeTag,
        parent: tokens,
        attrs,
        content,
        children: content ? tokenizerFac(content, undefined, inlineRules, pos + openTag.length, false, labels, options) : '',
        range: {
          start: pos,
          end: pos + len
        }
      })
      src = src.substring(len)
      pos = pos + len
      continue
    }

    // soft line break
    const softTo = inlineRules.soft_line_break.exec(src)
    if (softTo) {
      const len = softTo[0].length
      pushPending()
      tokens.push({
        type: 'soft_line_break',
        raw: softTo[0],
        lineBreak: softTo[1],
        isAtEnd: softTo.input.length === softTo[0].length,
        parent: tokens,
        range: {
          start: pos,
          end: pos + len
        }
      })
      src = src.substring(len)
      pos += len
      continue
    }
    // hard line break
    const hardTo = inlineRules.hard_line_break.exec(src)
    if (hardTo) {
      const len = hardTo[0].length
      pushPending()
      tokens.push({
        type: 'hard_line_break',
        raw: hardTo[0],
        spaces: hardTo[1], // The space in hard line break
        lineBreak: hardTo[2], // \n
        isAtEnd: hardTo.input.length === hardTo[0].length,
        parent: tokens,
        range: {
          start: pos,
          end: pos + len
        }
      })
      src = src.substring(len)
      pos += len
      continue
    }

    // tail header
    const tailTo = inlineRules.tail_header.exec(src)
    if (tailTo && top) {
      pushPending()
      tokens.push({
        type: 'tail_header',
        raw: tailTo[1],
        marker: tailTo[1],
        parent: tokens,
        range: {
          start: pos,
          end: pos + tailTo[1].length
        }
      })
      src = src.substring(tailTo[1].length)
      pos += tailTo[1].length
      continue
    }

    if (!pending) pendingStartPos = pos
    pending += src[0]
    src = src.substring(1)
    pos++
  }

  pushPending()
  return tokens
}

export const tokenizer = (src, {
  highlights = [],
  hasBeginRules = true,
  labels = new Map(),
  options = {}
} = {}) => {
  const rules = Object.assign({}, inlineRules, inlineExtensionRules)
  const tokens = tokenizerFac(src, hasBeginRules ? beginRules : null, rules, 0, true, labels, options)

  const postTokenizer = tokens => {
    for (const token of tokens) {
      for (const light of highlights) {
        const highlight = union(token.range, light)
        if (highlight) {
          if (token.highlights && Array.isArray(token.highlights)) {
            token.highlights.push(highlight)
          } else {
            token.highlights = [highlight]
          }
        }
      }
      if (token.children && Array.isArray(token.children)) {
        postTokenizer(token.children)
      }
    }
  }
  if (highlights.length) {
    postTokenizer(tokens)
  }

  return tokens
}

// The tokens of a text for the callers that only read them (checkNeedRender, checkNotSameToken,
// checkCursorInTokenType, the formats reported at the caret): one key in a paragraph tokenized its text five times
// over (and the text before the key once more), 3 ms each for a line of 3000 characters (a reader's PC). The last few
// results are kept by the text and what changes them - whether the block rules apply, the options read, and the
// reference labels where the text has a "[" (none apply without one). Never written into: the same objects are
// given to every caller; a caller that changes tokens or asks for highlights uses tokenizer.
const SHARED_KEEP = 4
const sharedTokens = []
export const tokenizeShared = (src, { hasBeginRules = true, labels = new Map(), options = {} } = {}) => {
  const { disableHtml, superSubScript, footnote, bracketMath } = options
  const labelKey = src.includes('[') && labels.size ? [...labels.keys()].join('\n') : ''
  const key = `${hasBeginRules ? 1 : 0}${disableHtml ? 1 : 0}${superSubScript ? 1 : 0}${footnote ? 1 : 0}${bracketMath ? 1 : 0}${labelKey.length}:${labelKey}`
  for (const entry of sharedTokens) {
    if (entry.src === src && entry.key === key) return entry.tokens
  }
  const tokens = tokenizer(src, { hasBeginRules, labels, options })
  sharedTokens.unshift({ src, key, tokens })
  if (sharedTokens.length > SHARED_KEEP) sharedTokens.pop()
  return tokens
}

// transform `tokens` to text ignore the range of token
// the opposite of tokenizer
export const generator = tokens => {
  let result = ''
  for (const token of tokens) {
    result += token.raw
  }
  return result
}

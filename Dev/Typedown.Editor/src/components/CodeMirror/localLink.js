import '../Muya/lib/config'
import { tokenizer, normalizeReferenceLabel } from '../Muya/lib/parser'
import { Lexer } from '../Muya/lib/parser/marked'
import { gfm } from '../Muya/lib/parser/marked/blockRules'
import { matchDetails } from '../Muya/lib/parser/marked/detailsBlock'
import { splitCells } from '../Muya/lib/parser/marked/utils'
import { isLocalLink, sanitizeHyperlink } from '../Muya/lib/utils/url'
import { followLink } from 'services/linkActions'

const BLOCK_PREFIX = /^(?:[ \t]*(?:[-*+]|\d{1,9}[.)]|>|#{1,6})(?=[ \t]))*[ \t]*/
const FENCE_OPEN = /^( *)(`{3,}|~{3,})([^`]*)$/

function expandWithCols(clean, line, prefixChars, stopAt = Infinity) {
  let column = 0
  let out = ''
  const cols = []
  let i = 0
  for (; i < prefixChars && column < stopAt; i++) {
    if (clean[i] === '\t') {
      const spaces = 4 - (column % 4)
      for (let s = 0; s < spaces; s++) cols.push(i)
      out += ' '.repeat(spaces)
      column += spaces
    } else {
      cols.push(i)
      out += clean[i]
      column++
    }
  }
  for (; i < clean.length; i++) {
    cols.push(i)
    out += clean[i]
  }
  cols.push(clean.length)
  return { line, text: out, start: 0, cols }
}

function buildSlices(markdown) {
  let fence = null
  return markdown.split('\n').map((raw, line) => {
    const clean = raw.endsWith('\r') ? raw.slice(0, -1) : raw
    if (clean.indexOf('\t') === -1 && !fence) {
      const open = FENCE_OPEN.exec(clean)
      if (open && open[1].length <= 3) fence = { marker: open[2], indent: open[1].length }
      return { line, text: clean, start: 0, cols: null }
    }
    if (fence) {
      const ch = fence.marker[0] === '`' ? '`' : '~'
      const closing = new RegExp(`^ {0,3}${ch}{${fence.marker.length},}[ \\t]*$`)
      if (closing.test(clean.replace(/^\t+/, m => ' '.repeat(4 * m.length)))) {
        fence = null
        const ws = /^[ \t]+/.exec(clean)?.[0].length ?? 0
        return expandWithCols(clean, line, ws)
      }
      const leading = /^[ \t]*/.exec(clean)[0].length
      return expandWithCols(clean, line, leading, fence.indent)
    }
    const prefix = BLOCK_PREFIX.exec(clean)[0].length
    const expanded = expandWithCols(clean, line, prefix)
    const open = FENCE_OPEN.exec(expanded.text)
    if (open && open[1].length <= 3) fence = { marker: open[2], indent: open[1].length }
    return expanded
  })
}

function sliceLine(slice, from, to = slice.text.length) {
  if (from === 0 && to === slice.text.length) return slice
  return {
    line: slice.line,
    text: slice.text.slice(from, to),
    start: slice.cols ? 0 : slice.start + from,
    cols: slice.cols ? slice.cols.slice(from, to + 1) : null,
    lazyQuote: slice.lazyQuote
  }
}

function offsetInSlice(slice, column) {
  if (slice.text.length === 0) return -1
  if (!slice.cols) {
    return column >= slice.start && column < slice.start + slice.text.length
      ? column - slice.start
      : -1
  }
  if (column < slice.cols[0] || column >= slice.cols[slice.text.length]) return -1
  for (let i = 0; i < slice.text.length; i++) {
    if (column >= slice.cols[i] && (column < slice.cols[i + 1] || i + 1 === slice.text.length)) {
      return i
    }
  }
  return -1
}

function unescapeTableCellSlice(slice) {
  if (!slice.text.includes('\\|')) return slice
  let out = ''
  const cols = []
  const colAt = i => slice.cols ? slice.cols[i] : slice.start + i
  for (let i = 0; i < slice.text.length; i++) {
    if (slice.text[i] === '\\' && slice.text[i + 1] === '|') {
      cols.push(colAt(i))
      out += '|'
      i++
    } else {
      cols.push(colAt(i))
      out += slice.text[i]
    }
  }
  cols.push(colAt(slice.text.length))
  return { line: slice.line, text: out, start: 0, cols }
}

function tableCellSliceAt(rowSlice, targetColumn) {
  const { text } = rowSlice
  const pipes = []
  for (let i = 0; i < text.length; i++) {
    if (text[i] !== '|') continue
    let escaped = false
    for (let j = i - 1; j >= 0 && text[j] === '\\'; j--) escaped = !escaped
    if (!escaped) pipes.push(i)
  }
  const bounds = []
  if (!pipes.length) {
    bounds.push([0, text.length])
  } else {
    if (text.slice(0, pipes[0]).trim() !== '') bounds.push([0, pipes[0]])
    for (let i = 0; i + 1 < pipes.length; i++) bounds.push([pipes[i] + 1, pipes[i + 1]])
    if (text.slice(pipes[pipes.length - 1] + 1).trim() !== '') bounds.push([pipes[pipes.length - 1] + 1, text.length])
  }
  for (let [from, to] of bounds) {
    while (from < to && text[from] === ' ') from++
    while (to > from && text[to - 1] === ' ') to--
    const cell = sliceLine(rowSlice, from, to)
    if (offsetInSlice(cell, targetColumn) >= 0) return unescapeTableCellSlice(cell)
  }
  return null
}

function lineOffsetsOf(slices) {
  const offsets = new Array(slices.length)
  let pos = 0
  for (let i = 0; i < slices.length; i++) {
    offsets[i] = pos
    pos += slices[i].text.length + 1
  }
  return offsets
}

function slicesInCharRange(slices, offsets, startPos, endPos, hintIdx = 0) {
  let first = hintIdx
  while (first + 1 < slices.length && offsets[first + 1] <= startPos) first++
  let last = first
  while (last + 1 < slices.length && offsets[last + 1] <= endPos) last++
  return { slices: slices.slice(first, last + 1), first, last }
}

function containsLine(slices, line) {
  return slices.length > 0 && line >= slices[0].line && line <= slices[slices.length - 1].line
}

// Resolves the leaf Markdown block containing `targetLine` using the same GFM block rules as Marked/Muya,
// keeping the per-line column mapping back to the raw source document.
function findLeafBlock(rawSlices, top, targetLine, targetColumn, opts, checkFrontmatter = false) {
  if (!rawSlices.length || targetLine < rawSlices[0].line || targetLine > rawSlices[rawSlices.length - 1].line) {
    return null
  }
  const slices = rawSlices.map(s => /^ +$/.test(s.text) ? sliceLine(s, 0, 0) : s)
  const offsets = lineOffsetsOf(slices)
  const fullSrc = slices.map(s => s.text).join('\n')
  let srcPos = 0
  let lineIdx = 0

  if (checkFrontmatter && opts.frontMatter && top) {
    const cap = gfm.frontmatter.exec(fullSrc)
    if (cap) {
      const trimmedLen = cap[0].replace(/\n*$/, '').length
      const { slices: fmSlices, last } = slicesInCharRange(slices, offsets, 0, trimmedLen, 0)
      if (containsLine(fmSlices, targetLine)) return null
      srcPos += cap[0].length
      lineIdx = last + 1
    }
  }

  let pendingParagraph = null
  let carried = 0
  let hadBlock = srcPos > 0

  const flushParagraphIfTarget = () => {
    if (pendingParagraph && containsLine(pendingParagraph.slices, targetLine)) {
      return { slices: pendingParagraph.slices, hasBeginRules: pendingParagraph.hasBeginRules }
    }
    return null
  }

  while (srcPos < fullSrc.length) {
    const src = fullSrc.slice(srcPos)
    let rejectedTable = false

    const nl = gfm.newline.exec(src)
    if (nl) srcPos += nl[0].length
    if (nl || carried) {
      const totalNewlines = carried + (nl ? nl[0].length : 0)
      const blanks = !hadBlock ? totalNewlines : totalNewlines - 1
      if (blanks > 0 && pendingParagraph) {
        pendingParagraph.followedByBlankLine = true
        const hit = flushParagraphIfTarget()
        if (hit) return hit
      }
      carried = 0
      if (srcPos >= fullSrc.length) break
    }
    while (lineIdx + 1 < slices.length && offsets[lineIdx + 1] <= srcPos) lineIdx++
    const curSrc = fullSrc.slice(srcPos)

    const consume = (rawMatch, isFencedCode = false) => {
      hadBlock = true
      carried = !rawMatch || /^\n*$/.test(rawMatch) || isFencedCode ? 0 : /\n*$/.exec(rawMatch)[0].length
      const bodyLen = rawMatch.length - carried
      const range = slicesInCharRange(slices, offsets, srcPos, srcPos + Math.max(0, bodyLen - 1), lineIdx)
      srcPos += rawMatch.length
      lineIdx = range.last
      return range.slices
    }

    // Indented code (or lazy continuation of a paragraph right above).
    let cap = gfm.code.exec(curSrc)
    if (cap) {
      const taken = consume(cap[0])
      if (pendingParagraph && !pendingParagraph.followedByBlankLine) {
        let end = taken.length
        while (end > 0 && taken[end - 1].text === '') end--
        const trimmed = taken.slice(0, end).map((s, idx) =>
          idx === end - 1 ? sliceLine(s, 0, s.text.replace(/\s+$/, '').length) : s
        )
        pendingParagraph.slices.push(...trimmed)
      } else {
        const hit = flushParagraphIfTarget()
        if (hit) return hit
        pendingParagraph = null
        if (containsLine(taken, targetLine)) return null
      }
      continue
    }

    // Display math blocks.
    if (opts.math) {
      const mathCap =
        gfm.multiplemath.exec(curSrc) ||
        gfm.multiplemathSingleLine.exec(curSrc) ||
        (opts.bracketMath && (gfm.multiplemathBracket.exec(curSrc) || gfm.multiplemathBracketSingleLine.exec(curSrc))) ||
        (opts.isGitlabCompatibilityEnabled && gfm.multiplemathGitlab.exec(curSrc))
      if (mathCap) {
        const hit = flushParagraphIfTarget()
        if (hit) return hit
        pendingParagraph = null
        const taken = consume(mathCap[0])
        if (containsLine(taken, targetLine)) return null
        continue
      }
    }

    // Footnote definitions.
    if (opts.footnote && top) {
      cap = gfm.footnote.exec(curSrc)
      if (cap) {
        const hit = flushParagraphIfTarget()
        if (hit) return hit
        pendingParagraph = null
        const taken = consume(cap[0])
        if (containsLine(taken, targetLine)) {
          const inner = taken.map((s, idx) => {
            if (idx === 0) {
              const prefix = /^\[\^[^^[\]\s]+?(?<!\\)\]:[ \t]*/.exec(s.text)
              return prefix ? sliceLine(s, prefix[0].length) : s
            }
            return /^ {4}(?=[^\s])/.test(s.text) ? sliceLine(s, 4) : s
          })
          return findLeafBlock(inner, top, targetLine, targetColumn, opts)
        }
        continue
      }
    }

    // Fenced code blocks.
    cap = gfm.fences.exec(curSrc)
    if (cap) {
      const hit = flushParagraphIfTarget()
      if (hit) return hit
      pendingParagraph = null
      const taken = consume(cap[0], true)
      if (containsLine(taken, targetLine)) return null
      continue
    }

    // ATX headings.
    cap = gfm.heading.exec(curSrc)
    if (cap) {
      const hit = flushParagraphIfTarget()
      if (hit) return hit
      pendingParagraph = null
      const taken = consume(cap[0])
      if (containsLine(taken, targetLine)) return { slices: [taken[0]], hasBeginRules: true }
      continue
    }

    // GFM tables without leading pipe.
    cap = gfm.nptable.exec(curSrc)
    if (cap) {
      const header = splitCells(cap[1].replace(/^ *| *\| *$/g, ''))
      const align = cap[2].replace(/^ *|\| *$/g, '').split(/ *\| */)
      if (header.length === align.length) {
        const hit = flushParagraphIfTarget()
        if (hit) return hit
        pendingParagraph = null
        const taken = consume(cap[0].replace(/\n*$/g, ''))
        if (containsLine(taken, targetLine)) {
          if (taken[1] && targetLine === taken[1].line) return null
          const row = taken.find(s => s.line === targetLine)
          const cell = row && tableCellSliceAt(row, targetColumn)
          return cell ? { slices: [cell], hasBeginRules: false } : null
        }
        continue
      }
      rejectedTable = true
    }

    // Thematic break (or setext `---` underline under a multi-line paragraph).
    cap = gfm.hr.exec(curSrc)
    if (cap) {
      const marker = cap[0].replace(/\n*$/, '')
      if (pendingParagraph && !pendingParagraph.followedByBlankLine && /^ {0,3}-+ *$/.test(marker)) {
        pendingParagraph.hasBeginRules = false
        const hit = flushParagraphIfTarget()
        pendingParagraph = null
        const taken = consume(cap[0])
        if (hit) return hit
        if (containsLine(taken, targetLine)) return null
        continue
      }
      const hit = flushParagraphIfTarget()
      if (hit) return hit
      pendingParagraph = null
      const taken = consume(cap[0])
      if (containsLine(taken, targetLine)) return null
      continue
    }

    // Blockquotes.
    cap = gfm.blockquote.exec(curSrc)
    if (cap) {
      const hit = flushParagraphIfTarget()
      if (hit) return hit
      pendingParagraph = null
      const taken = consume(cap[0])
      if (containsLine(taken, targetLine)) {
        const inner = taken.map(s => {
          const prefix = /^ *> ?/.exec(s.text)
          if (prefix) return sliceLine(s, prefix[0].length)
          return { ...s, lazyQuote: true }
        })
        return findLeafBlock(inner, top, targetLine, targetColumn, opts)
      }
      continue
    }

    // Lists.
    cap = gfm.list.exec(curSrc)
    if (cap) {
      const hit = flushParagraphIfTarget()
      if (hit) return hit
      pendingParagraph = null
      let listRaw = cap[0]
      const baseIndent = cap[1].length
      let contentIndent = baseIndent + cap[2].length + 1
      let off = 0
      for (const line of listRaw.split('\n')) {
        const marker = /^( *)([*+-]|\d{1,9}[.)])( +)/.exec(line)
        if (marker && marker[1].length <= baseIndent) {
          const padding = marker[3].length > 4 ? 1 : marker[3].length
          contentIndent = marker[1].length + marker[2].length + padding
        } else if (off > 0) {
          const indent = /^ */.exec(line)[0].length
          if (indent < contentIndent && /^ {0,3}(?:#{1,6}(?:[ \t]|$)|`{3,}[^`]*$|~{3,})/.test(line)) {
            listRaw = listRaw.slice(0, off)
            break
          }
        }
        off += line.length + 1
      }
      listRaw = listRaw.replace(/\n+$/, '')
      const taken = consume(listRaw)
      if (containsLine(taken, targetLine)) {
        const listOffsets = lineOffsetsOf(taken)
        const listSrc = taken.map(s => s.text).join('\n')
        const itemRe = new RegExp(gfm.item.source, 'gm')
        let itemMatch
        while ((itemMatch = itemRe.exec(listSrc))) {
          const rawItem = itemMatch[0]
          const trailing = /\n*$/.exec(rawItem)[0].length
          const bodyLen = rawItem.length - trailing
          if (bodyLen <= 0) continue
          const { slices: itemSlices } = slicesInCharRange(taken, listOffsets, itemMatch.index, itemMatch.index + bodyLen - 1, 0)
          if (containsLine(itemSlices, targetLine)) {
            const bulletMatch = /^ *([*+-]|\d+(?:\.|\))) {0,4}/.exec(itemSlices[0].text)
            const bull = bulletMatch ? bulletMatch[1] : ''
            const bulletLen = bulletMatch ? bulletMatch[0].length : 0
            let firstRest = sliceLine(itemSlices[0], bulletLen)
            let checkboxAdjust = 0
            if (!/\d/.test(bull)) {
              const cb = gfm.checkbox.exec(firstRest.text)
              if (cb) {
                firstRest = sliceLine(firstRest, cb[0].length)
                checkboxAdjust = cb[0].length - 4
              }
            }
            const space = bulletLen + checkboxAdjust
            const stripped = [firstRest, ...itemSlices.slice(1)]
            const hasIndentedLine = stripped.slice(1).some(s => s.text.startsWith(' '))
            const outdented = hasIndentedLine && space > 0
              ? stripped.map(s => {
                  const pad = new RegExp(`^ {1,${space}}`).exec(s.text)
                  return pad ? sliceLine(s, pad[0].length) : s
                })
              : stripped
            return findLeafBlock(outdented, false, targetLine, targetColumn, opts)
          }
        }
        return null
      }
      continue
    }

    // <details> blocks.
    if (opts.details) {
      const details = matchDetails(curSrc)
      if (details) {
        const hit = flushParagraphIfTarget()
        if (hit) return hit
        pendingParagraph = null
        const taken = consume(curSrc.slice(0, details.length))
        if (containsLine(taken, targetLine)) {
          if (details.summaryInline && targetLine === taken[0].line) {
            const open = /^<details( open)?><summary>/.exec(taken[0].text)
            if (!open) return null
            return { slices: [sliceLine(taken[0], open[0].length, taken[0].text.length - '</summary>'.length)], hasBeginRules: false }
          }
          if (!details.summaryInline && details.summary !== null && taken[1] && targetLine === taken[1].line) {
            return { slices: [sliceLine(taken[1], '<summary>'.length, taken[1].text.length - '</summary>'.length)], hasBeginRules: false }
          }
          const at = details.summary !== null && !details.summaryInline ? 2 : 1
          const inner = taken.slice(at + details.leadingBlank, taken.length - 1 - details.trailingBlank)
          return findLeafBlock(inner, top, targetLine, targetColumn, opts)
        }
        continue
      }
    }

    // HTML blocks.
    cap = gfm.html.exec(curSrc)
    if (cap) {
      const hit = flushParagraphIfTarget()
      if (hit) return hit
      pendingParagraph = null
      const taken = consume(cap[0])
      if (containsLine(taken, targetLine)) {
        if (/^ {0,3}(?:<!--|<(?:script|pre|style)[\s>])/i.test(cap[0])) return null
        return { slices: taken, hasBeginRules: false }
      }
      continue
    }

    // Link reference definitions.
    if (top) {
      cap = gfm.def.exec(curSrc)
      if (cap) {
        const hit = flushParagraphIfTarget()
        if (hit) return hit
        pendingParagraph = null
        let consumedLen = 0
        let rest = curSrc
        do {
          consumedLen += cap[0].length
          rest = rest.substring(cap[0].length)
          if (cap[0].endsWith('\n\n')) break
          cap = gfm.def.exec(rest)
        } while (cap)
        const taken = consume(curSrc.slice(0, consumedLen))
        if (containsLine(taken, targetLine)) return null
        continue
      }
    }

    // GFM tables with leading pipe.
    cap = gfm.table.exec(curSrc)
    if (cap) {
      const header = splitCells(cap[1].replace(/^ *| *\| *$/g, ''))
      const align = cap[2].replace(/^ *|\| *$/g, '').split(/ *\| */)
      if (header.length === align.length) {
        const hit = flushParagraphIfTarget()
        if (hit) return hit
        pendingParagraph = null
        const taken = consume(cap[0].replace(/\n*$/g, ''))
        if (containsLine(taken, targetLine)) {
          if (taken[1] && targetLine === taken[1].line) return null
          const row = taken.find(s => s.line === targetLine)
          const cell = row && tableCellSliceAt(row, targetColumn)
          return cell ? { slices: [cell], hasBeginRules: false } : null
        }
        continue
      }
      rejectedTable = true
    }

    // Setext headings (`===` or `---` under a single line, or merging with a preceding paragraph).
    cap = gfm.lheading.exec(curSrc)
    if (cap) {
      const taken = consume(cap[0])
      const textSlice = taken[0]
      const underlineSlice = taken[taken.length - 1]
      const headingSlices = pendingParagraph && !pendingParagraph.followedByBlankLine
        ? [...pendingParagraph.slices, textSlice]
        : [textSlice]
      pendingParagraph = null
      if (underlineSlice && targetLine === underlineSlice.line) return null
      if (containsLine(headingSlices, targetLine)) return { slices: headingSlices, hasBeginRules: false }
      continue
    }

    // Top-level paragraphs.
    if (top) {
      cap = gfm.paragraph.exec(curSrc)
      if (cap) {
        if (/^\[toc\]\n?$/i.test(cap[1])) {
          const hit = flushParagraphIfTarget()
          if (hit) return hit
          pendingParagraph = null
          const taken = consume(cap[0])
          if (containsLine(taken, targetLine)) return null
          continue
        }
        const rawText = cap[1].endsWith('\n') ? cap[1].slice(0, -1) : cap[1]
        const range = slicesInCharRange(slices, offsets, srcPos, srcPos + Math.max(0, rawText.length - 1), lineIdx)
        const pSlices = range.slices
        const underline = pSlices.findIndex((s, i) => i > 0 && !s.lazyQuote && /^ {0,3}=+ *$/.test(s.text))
        if (underline > 0) {
          const hit = flushParagraphIfTarget()
          if (hit) return hit
          pendingParagraph = null
          const headingSlices = pSlices.slice(0, underline)
          const markerSlice = pSlices[underline]
          const endOfMarker = offsets[range.first + underline] + markerSlice.text.length
          srcPos = endOfMarker
          lineIdx = range.first + underline
          hadBlock = true
          carried = 0
          if (targetLine === markerSlice.line) return null
          if (containsLine(headingSlices, targetLine)) return { slices: headingSlices, hasBeginRules: false }
          continue
        }
        consume(cap[0])
        if (rejectedTable && pendingParagraph && !pendingParagraph.followedByBlankLine) {
          pendingParagraph.slices.push(...pSlices)
        } else {
          const hit = flushParagraphIfTarget()
          if (hit) return hit
          pendingParagraph = { slices: [...pSlices], followedByBlankLine: false, hasBeginRules: true }
        }
        continue
      }
    }

    // Tight list item lines (`top === false`).
    cap = gfm.text.exec(curSrc)
    if (cap) {
      const taken = consume(cap[0])
      if (pendingParagraph && !pendingParagraph.followedByBlankLine) {
        pendingParagraph.slices.push(...taken)
      } else {
        const hit = flushParagraphIfTarget()
        if (hit) return hit
        pendingParagraph = { slices: [...taken], followedByBlankLine: false, hasBeginRules: true }
      }
      continue
    }

    break
  }

  return flushParagraphIfTarget()
}

function leafBlockAt(markdown, line, column, options) {
  if (typeof markdown !== 'string' || line < 0 || column < 0) return null
  const slices = buildSlices(markdown)
  if (line >= slices.length) return null
  const opts = {
    frontMatter: options?.frontMatter !== false,
    math: options?.math !== false,
    bracketMath: !!options?.bracketMath,
    isGitlabCompatibilityEnabled: !!options?.isGitlabCompatibilityEnabled,
    footnote: options?.footnote !== false,
    details: options?.detailsBlocks !== false
  }
  const block = findLeafBlock(slices, true, line, column, opts, true)
  if (!block) return null
  const idx = block.slices.findIndex(s => s.line === line)
  if (idx < 0) return null
  const inLine = offsetInSlice(block.slices[idx], column)
  if (inLine < 0) return null
  let offset = inLine
  for (let i = 0; i < idx; i++) offset += block.slices[i].text.length + 1
  return {
    text: block.slices.map(s => s.text).join('\n'),
    offset,
    hasBeginRules: block.hasBeginRules
  }
}

function isPrecededByImageBang(text, start) {
  if (start <= 0 || text[start - 1] !== '!') return false
  let slashes = 0
  for (let i = start - 2; i >= 0 && text[i] === '\\'; i--) slashes++
  return slashes % 2 === 0
}

// CodeMirror colors Markdown links, but draws them as text spans. Resolve the clicked
// address from the containing Markdown block with the same inline parser as the visual editor.
function linkAt(tokens, offset, labels, blockText) {
  const token = tokens.find(({ range }) => offset >= range.start && offset < range.end)
  if (!token) return null
  if (token.type === 'link') {
    return isPrecededByImageBang(blockText, token.range.start) ? null : token.href
  }
  if (token.type === 'reference_link') {
    if (isPrecededByImageBang(blockText, token.range.start)) return null
    const key = normalizeReferenceLabel(token.isFullLink ? token.label + token.backlash.second : token.label + token.backlash.first)
    return labels.get(key)?.href
  }
  if (token.type === 'auto_link' && token.isLink) return token.href
  if (token.type === 'html_tag' && token.tag.toLowerCase() === 'a') return token.attrs.href
  return Array.isArray(token.children) ? linkAt(token.children, offset, labels, blockText) : null
}

export function sourceLocalLinkAt(markdown, line, column, options) {
  const block = leafBlockAt(markdown, line, column, options)
  if (!block) return null
  const parserOptions = {
    footnote: options?.footnote !== false,
    superSubScript: !!options?.superSubScript,
    bracketMath: !!options?.bracketMath,
    isGitlabCompatibilityEnabled: !!options?.isGitlabCompatibilityEnabled
  }
  let labels = new Map()
  let href = linkAt(
    tokenizer(block.text, { hasBeginRules: block.hasBeginRules, labels, options: parserOptions }),
    block.offset,
    labels,
    block.text
  )
  // Only scan the whole document for reference definitions when the clicked block may contain a reference link.
  if (href == null && block.text.includes('[')) {
    const links = new Lexer({
      footnote: parserOptions.footnote,
      isGitlabCompatibilityEnabled: parserOptions.isGitlabCompatibilityEnabled,
      superSubScript: parserOptions.superSubScript,
      bracketMath: parserOptions.bracketMath,
      details: options?.detailsBlocks !== false
    }).lex(markdown).links
    labels = new Map(
      Object.entries(links).map(([key, value]) => [normalizeReferenceLabel(key), value])
    )
    href = linkAt(
      tokenizer(block.text, { hasBeginRules: block.hasBeginRules, labels, options: parserOptions }),
      block.offset,
      labels,
      block.text
    )
  }
  return isLocalLink(href) ? sanitizeHyperlink(href) : null
}

export function bindLocalLinks(editor, getOptions) {
  const wrapper = editor.getWrapperElement()
  const onMouseDown = event => {
    if (event.button !== 0) return
    const target = event.target
    const anchor = target.closest('a[href]')
    let href = anchor?.getAttribute('href')
    if (!anchor && target.closest('.cm-link, .cm-url')) {
      const pos = editor.coordsChar({ left: event.clientX, top: event.clientY }, 'window')
      const lineText = editor.getLine(pos.line) ?? ''
      const rawColumn = pos.xRel < 0 ? Math.max(0, pos.ch - 1) : pos.ch
      const column = lineText.length > 0 ? Math.min(rawColumn, lineText.length - 1) : rawColumn
      href = sourceLocalLinkAt(editor.getValue(), pos.line, column, getOptions?.())
    }
    if (!isLocalLink(href)) return
    event.preventDefault()
    event.stopPropagation()
    followLink(null, href)
  }
  const onClick = event => {
    if (isLocalLink(event.target.closest('a[href]')?.getAttribute('href'))) event.preventDefault()
  }
  wrapper.addEventListener('mousedown', onMouseDown, true)
  wrapper.addEventListener('click', onClick, true)
  return () => {
    wrapper.removeEventListener('mousedown', onMouseDown, true)
    wrapper.removeEventListener('click', onClick, true)
  }
}

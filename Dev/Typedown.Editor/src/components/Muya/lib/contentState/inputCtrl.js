import selection from '../selection'
import { getTextContent } from '../selection/dom'
import { beginRules } from '../parser/rules'
import { tokenizeShared } from '../parser/'
import { CLASS_OR_ID } from '../config'

// Name of the innermost HTML tag that is still open at the end of `text`, or null.
const VOID_HTML_TAGS = new Set(['area', 'base', 'br', 'col', 'embed', 'hr', 'img', 'input', 'link', 'meta', 'param', 'source', 'track', 'wbr'])
const findUnclosedHtmlTag = text => {
  const stack = []
  const tagReg = /<(\/?)([a-zA-Z][a-zA-Z0-9-]*)(?:\s[^<>]*?)?(\/?)>/g
  let match
  while ((match = tagReg.exec(text))) {
    const [, closing, name, selfClosing] = match
    const lower = name.toLowerCase()
    if (selfClosing || VOID_HTML_TAGS.has(lower)) continue
    if (closing) {
      const index = stack.lastIndexOf(lower)
      if (index >= 0) stack.splice(index)
    } else {
      stack.push(lower)
    }
  }
  return stack.length ? stack[stack.length - 1] : null
}

const BRACKET_HASH = {
  '{': '}',
  '[': ']',
  '(': ')',
  '*': '*',
  _: '_',
  '"': '"',
  '\'': '\'',
  $: '$',
  '~': '~'
}

const BACK_HASH = {
  '}': '{',
  ']': '[',
  ')': '(',
  '*': '*',
  _: '_',
  '"': '"',
  '\'': '\'',
  $: '$',
  '~': '~'
}

// TODO: refactor later.
let renderCodeBlockTimer = null

const inputCtrl = ContentState => {
  // Input @ to quick insert paragraph
  ContentState.prototype.checkQuickInsert = function (block) {
    const { type, text, functionType } = block
    if (type !== 'span' || functionType !== 'paragraphContent') return false
    return /^@\S*$/.test(text)
  }

  ContentState.prototype.checkCursorInTokenType = function (functionType, text, offset, type) {
    if (!/atxLine|paragraphContent|cellContent/.test(functionType)) {
      return false
    }

    const tokens = tokenizeShared(text, {
      hasBeginRules: false,
      options: this.muya.options
    })
    return tokens.filter(t => t.type === type).some(t => offset >= t.range.start && offset <= t.range.end)
  }

  ContentState.prototype.checkNotSameToken = function (functionType, oldText, text) {
    if (!/atxLine|paragraphContent|cellContent/.test(functionType)) {
      return false
    }

    const oldTokens = tokenizeShared(oldText, {
      options: this.muya.options
    })
    const tokens = tokenizeShared(text, {
      options: this.muya.options
    })

    const oldCache = {}
    const cache = {}

    for (const { type } of oldTokens) {
      if (oldCache[type]) {
        oldCache[type]++
      } else {
        oldCache[type] = 1
      }
    }

    for (const { type } of tokens) {
      if (cache[type]) {
        cache[type]++
      } else {
        cache[type] = 1
      }
    }

    if (Object.keys(oldCache).length !== Object.keys(cache).length) {
      return true
    }

    for (const key of Object.keys(oldCache)) {
      if (!cache[key] || oldCache[key] !== cache[key]) {
        return true
      }
    }

    return false
  }

  ContentState.prototype.inputHandler = function (event, notEqual = false) {
    const { start, end } = selection.getCursorRange()
    if (!start || !end) {
      return this.lineTakenAway()
    }

    const { start: oldStart, end: oldEnd } = this.cursor
    const key = start.key
    const block = this.getBlock(key)
    const paragraph = document.querySelector(`#${key}`)

    // Formats kept by a press with the caret alone (formatCtrl): the text typed there - a key's or an IME's - goes in
    // inside their marks, the caret after it, so what is typed on is formatted too. Anything else gives them up.
    if (this.pendingFormats) {
      const typing = start.key === end.key && start.offset === end.offset && paragraph &&
        (event.inputType === 'insertText' || event.type === 'compositionend')
      const typed = typing
        ? this.takePendingFormats(key, getTextContent(paragraph, [CLASS_OR_ID.AG_MATH_RENDER, CLASS_OR_ID.AG_RUBY_RENDER]), start.offset)
        : (this.pendingFormats = null)
      if (typed) {
        block.text = typed.text
        this.cursor = { start: { key, offset: typed.offset }, end: { key, offset: typed.offset } }
        return this.partialRender()
      }
    }

    // Fix issue 1447
    // Fixme: any better solution?
    if (
      oldStart.key === oldEnd.key &&
      oldStart.offset === oldEnd.offset &&
      block.text.endsWith('\n') &&
      oldStart.offset === block.text.length &&
      event.inputType === 'insertText'
    ) {
      event.preventDefault()
      block.text += event.data
      const offset = block.text.length
      this.cursor = {
        start: { key, offset },
        end: { key, offset }
      }
      this.singleRender(block)
      return this.inputHandler(event, true)
    }

    let text = getTextContent(paragraph, [CLASS_OR_ID.AG_MATH_RENDER, CLASS_OR_ID.AG_RUBY_RENDER])

    let needRender = false
    let needRenderAll = false
    if (oldStart.key !== oldEnd.key) {
      const startBlock = this.getBlock(oldStart.key)
      const startOutmostBlock = this.findOutMostBlock(startBlock)
      const endBlock = this.getBlock(oldEnd.key)
      const endOutmostBlock = this.findOutMostBlock(endBlock)
      if (startBlock.functionType === 'languageInput') {
        // fix #918.
        if (startOutmostBlock === endOutmostBlock && !endBlock.nextSibling) {
          this.removeBlocks(startBlock, endBlock, false)
          endBlock.text = ''
        } else if (startOutmostBlock !== endOutmostBlock) {
          const preBlock = this.getParent(startBlock)
          const pBlock = this.createBlock('p')
          this.removeBlocks(startBlock, endBlock)
          startBlock.functionType = 'paragraphContent'
          this.appendChild(pBlock, startBlock)
          this.insertBefore(pBlock, preBlock)
          this.removeBlock(preBlock)
        } else {
          this.removeBlocks(startBlock, endBlock)
        }
      } else if (startBlock.functionType === 'paragraphContent' &&
        start.key === end.key && oldStart.key === start.key && oldEnd.key !== end.key) {
        // GH#2269: The end block will lose all soft-lines when removing multiple paragraphs and `oldEnd`
        //          includes soft-line breaks. The normal text from `oldEnd` is moved into the `start`
        //          block but the remaining soft-lines (separated by \n) not. We have to append the
        //          remaining text (soft-lines) to the new start block.
        const matchBreak = /(?<=.)\n./.exec(endBlock.text)
        if (matchBreak && matchBreak.index > 0) {
          // Skip if end block is fully selected and the cursor is in the next line (e.g. via keyboard).
          const lineOffset = matchBreak.index
          if (oldEnd.offset <= lineOffset) {
            text += endBlock.text.substring(lineOffset)
          }
        }
        this.removeBlocks(startBlock, endBlock)
      } else {
        this.removeBlocks(startBlock, endBlock)
      }
      if (this.blocks.length === 1) {
        needRenderAll = true
      }
      needRender = true
    }

    // auto pair (not need to auto pair in math block)
    if (block && (block.text !== text || notEqual)) {
      if (
        start.key === end.key &&
        start.offset === end.offset &&
        event.type === 'input'
      ) {
        const { offset } = start
        const { autoPairBracket, autoPairMarkdownSyntax, autoPairQuote } = this.muya.options
        const inputChar = text.charAt(+offset - 1)
        const preInputChar = text.charAt(+offset - 2)
        const prePreInputChar = text.charAt(+offset - 3)
        const postInputChar = text.charAt(+offset)
        // The closing marks this editor put in after the caret for an opening `*`, `_`, `~` or `$` typed: still there,
        // right after the caret, when the user has only typed on before them (`at`: the caret after the last key).
        let paired = this.autoPairedMarks
        this.autoPairedMarks = null
        if (
          paired && (paired.key !== block.key || paired.at !== offset - 1 || event.inputType !== 'insertText' ||
          text.substr(offset, paired.count) !== paired.mark.repeat(paired.count))
        ) {
          paired = null
        }
        let pairedDone = false
        if (paired && inputChar === paired.mark && !(paired.opening && preInputChar === paired.mark)) {
          // The mark typed again after some text: it closes - over the one put in, not beside it. "*word*" came out
          // "*word* ok*", "**bold**" as "**bold** ok***".
          text = text.substring(0, offset) + text.substring(offset + 1)
          if (paired.count > 1) this.autoPairedMarks = { ...paired, count: paired.count - 1, opening: false, at: offset }
          needRender = pairedDone = true
        } else if (paired && paired.opening && (/\s/.test(inputChar) || (paired.mark === '$' && /\d/.test(inputChar)))) {
          // Right after the opening mark, a space (no emphasis or maths starts with one: "2 * 3") or, after `$`, a digit
          // (an amount: "$5"): it was no opening mark, and what was put in for it comes out. It stayed: "2 * 3 = 6*".
          text = text.substring(0, offset) + text.substring(offset + paired.count)
          needRender = pairedDone = true
        } else if (paired && inputChar !== paired.mark) {
          // Text typed between the marks: they stay as they are, and the next one of the mark closes.
          this.autoPairedMarks = { ...paired, opening: false, at: offset }
        }

        if (pairedDone) {
          // Taken care of above.
        } else if (/^delete/.test(event.inputType)) {
          // handle `deleteContentBackward` or `deleteContentForward`
          const deletedChar = block.text[offset]
          if (event.inputType === 'deleteContentBackward' && postInputChar === BRACKET_HASH[deletedChar]) {
            needRender = true
            text = text.substring(0, offset) + text.substring(offset + 1)
          }
          if (event.inputType === 'deleteContentForward' && inputChar === BACK_HASH[deletedChar]) {
            needRender = true
            start.offset -= 1
            end.offset -= 1
            text = text.substring(0, offset - 1) + text.substring(offset)
          }
          /* eslint-disable no-useless-escape */
        } else if (
          (event.inputType.indexOf('delete') === -1) &&
          (inputChar === postInputChar) &&
          (
            (autoPairQuote && /[']{1}/.test(inputChar)) ||
            (autoPairQuote && /["]{1}/.test(inputChar)) ||
            (autoPairBracket && /[\}\]\)]{1}/.test(inputChar)) ||
            (autoPairMarkdownSyntax && /[$]{1}/.test(inputChar)) ||
            (autoPairMarkdownSyntax && /[*$`~_]{1}/.test(inputChar)) && /[_*~]{1}/.test(prePreInputChar)
          )
        ) {
          needRender = true
          text = text.substring(0, offset) + text.substring(offset + 1)
        } else {
          /* eslint-disable no-useless-escape */
          // Not Unicode aware, since things like \p{Alphabetic} or \p{L} are not supported yet
          const isInInlineMath = this.checkCursorInTokenType(block.functionType, text, offset, 'inline_math')
          const isInInlineCode = this.checkCursorInTokenType(block.functionType, text, offset, 'inline_code')
          // "~" or "`" at a line's start (nothing before it on the line but spaces and the same mark): no closing one put
          // in. "~~" typed there for a strikethrough became the line "~~~~", and "~~~" for a fence "~~~~" too - a code
          // fence once the file was read again, the rest of the document a code block.
          const lineBefore = text.substring(text.lastIndexOf('\n', offset - 2) + 1, offset - 1)
          const fenceStart = /[`~]/.test(inputChar) && new RegExp(`^ {0,3}\\${inputChar}*$`).test(lineBefore)
          if (
            !fenceStart &&
            // Issue 2566: Do not complete markdown syntax if the previous character is
            // alphanumeric.
            !/\\/.test(preInputChar) &&
            ((autoPairQuote && /[']{1}/.test(inputChar) && !(/[\S]{1}/.test(postInputChar)) && !(/[a-zA-Z\d]{1}/.test(preInputChar))) ||
              (autoPairQuote && /["]{1}/.test(inputChar) && !(/[\S]{1}/.test(postInputChar))) ||
              (autoPairBracket && /[\{\[\(]{1}/.test(inputChar) && !(/[\S]{1}/.test(postInputChar))) ||
              (block.functionType !== 'codeContent' && !isInInlineMath && !isInInlineCode && autoPairMarkdownSyntax && !/[a-z0-9]{1}/i.test(preInputChar) && /[*$`~_]{1}/.test(inputChar)))
          ) {
            needRender = true
            text = BRACKET_HASH[event.data]
              ? text.substring(0, offset) + BRACKET_HASH[inputChar] + text.substring(offset)
              : text
            if (BRACKET_HASH[event.data] && /[*$~_]/.test(inputChar)) {
              // A second `*` straight after the first ("**" for strong) adds a second closing one to the same run.
              this.autoPairedMarks = paired && paired.opening && paired.mark === inputChar
                ? { ...paired, count: paired.count + 1, at: offset }
                : { key: block.key, mark: BRACKET_HASH[inputChar], count: 1, opening: true, at: offset }
            }
          }
          /* eslint-enable no-useless-escape */
          // HTML closing-tag completion (upstream #40): typing `</` right after an unclosed `<tag ...>`
          // completes it to `</tag>` and leaves the caret after it.
          if (
            autoPairBracket && inputChar === '/' && preInputChar === '<' &&
            block.functionType !== 'codeContent' && !isInInlineCode &&
            !/^[a-zA-Z]/.test(postInputChar)
          ) {
            const openTag = findUnclosedHtmlTag(text.substring(0, offset - 2))
            if (openTag) {
              text = text.substring(0, offset) + openTag + '>' + text.substring(offset)
              start.offset += openTag.length + 1
              end.offset = start.offset
              needRender = true
            }
          }
          // Delete the last `*` of `**` when you insert one space between `**` to create a bullet list.
          if (
            /\s/.test(event.data) &&
            /^\* /.test(text) &&
            preInputChar === '*' &&
            postInputChar === '*'
          ) {
            text = text.substring(0, offset) + text.substring(offset + 1)
            needRender = true
          }
        }
      }

      if (this.checkNotSameToken(block.functionType, block.text, text)) {
        needRender = true
      }

      // Just work for `Shift + Enter` to create a soft and hard line break.
      if (
        block.text.endsWith('\n') &&
        start.offset === text.length &&
        (event.inputType === 'insertText' || event.type === 'compositionend')
      ) {
        block.text += event.data
        start.offset++
        end.offset++
      } else if (
        block.text.length === oldStart.offset &&
        block.text[oldStart.offset - 2] === '\n' &&
        event.inputType === 'deleteContentBackward'
      ) {
        block.text = block.text.substring(0, oldStart.offset - 1)
        start.offset = block.text.length
        end.offset = block.text.length
      } else {
        block.text = text
      }

      // Update code block language when modify code block identifer
      if (block.functionType === 'languageInput') {
        const parent = this.getParent(block)
        parent.lang = block.text
      }

      if (beginRules.reference_definition.test(text)) {
        needRenderAll = true
      }
    }

    // show quick insert
    const rect = paragraph.getBoundingClientRect()
    const checkQuickInsert = this.checkQuickInsert(block)
    const reference = this.getPositionReference()
    reference.getBoundingClientRect = function () {
      const { x, y, left, top, height, bottom } = rect

      return Object.assign({}, {
        left,
        x,
        top,
        y,
        bottom,
        height,
        width: 0,
        right: left
      })
    }

    this.muya.eventCenter.dispatch('muya-quick-insert', reference, block, !!checkQuickInsert)

    this.cursor = { start, end }

    // Throttle render if edit in code block.
    if (block && block.type === 'span' && block.functionType === 'codeContent') {
      if (renderCodeBlockTimer) {
        clearTimeout(renderCodeBlockTimer)
      }
      if (needRender) {
        this.partialRender()
      } else {
        renderCodeBlockTimer = setTimeout(() => {
          this.partialRender()
        }, 300)
      }
      return
    }

    const checkMarkedUpdate = /atxLine|paragraphContent|cellContent/.test(block.functionType)
      ? this.checkNeedRender()
      : false
    let inlineUpdatedBlock = null
    if (/atxLine|paragraphContent|cellContent|thematicBreakLine/.test(block.functionType)) {
      inlineUpdatedBlock = this.isCollapse() && this.checkInlineUpdate(block)
    }

    // just for fix #707,need render All if in combines pre list and next list into one list.
    if (inlineUpdatedBlock) {
      const liBlock = this.getParent(inlineUpdatedBlock)
      if (liBlock && liBlock.type === 'li' && liBlock.preSibling && liBlock.nextSibling) {
        needRenderAll = true
      }
    }

    if (checkMarkedUpdate || inlineUpdatedBlock || needRender) {
      return needRenderAll ? this.render() : this.partialRender()
    }
  }

  /**
   * An edit the browser made with the line's own element taken away: a line that is only an address the editor links by
   * itself (a URL, an e-mail), its text selected whole and deleted - the browser took the link out with the line's text
   * element and left the caret in the paragraph, no line was found to read the change from, and the model kept the old
   * text: the address came back at the next click, and a save and a version had it (the user's report 41, 2026-11-24).
   * The line the caret was in, gone from the page while its block is still drawn: its text is what that block shows now,
   * the caret at its end, drawn again.
   */
  ContentState.prototype.lineTakenAway = function () {
    const { start: oldStart, end: oldEnd } = this.cursor || {}
    if (!oldStart || !oldEnd || oldStart.key !== oldEnd.key) return
    if (document.getElementById(oldStart.key)) return
    const block = this.getBlock(oldStart.key)
    const parent = block && this.getParent(block)
    const holder = parent && document.getElementById(parent.key)
    if (!holder || !this.muya.container.contains(holder)) return
    // Its own words only: not those of what is drawn beside them and not edited (the paragraph's "P" icon was taken in, and
    // the line became "P" - autolink-delete-check.js).
    let text = ''
    const walker = document.createTreeWalker(holder, NodeFilter.SHOW_TEXT)
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      const off = node.parentElement && node.parentElement.closest('[contenteditable="false"]')
      if (off && holder.contains(off)) continue
      text += node.textContent
    }
    text = text.replace(/​/g, '')
    block.text = text
    const offset = Math.min(oldStart.offset, text.length)
    this.cursor = { start: { key: block.key, offset }, end: { key: block.key, offset } }
    return this.partialRender()
  }
}

export default inputCtrl

import { HAS_TEXT_BLOCK_REG, DEFAULT_TURNDOWN_CONFIG } from '../config'
import { getUniqueId, deepCopy } from '../utils'
import selection from '../selection'
import StateRender from '../parser/render'
import enterCtrl from './enterCtrl'
import updateCtrl from './updateCtrl'
import backspaceCtrl from './backspaceCtrl'
import deleteCtrl from './deleteCtrl'
import codeBlockCtrl from './codeBlockCtrl'
import tableBlockCtrl from './tableBlockCtrl'
import tableDragBarCtrl from './tableDragBarCtrl'
import tableSelectCellsCtrl from './tableSelectCellsCtrl'
import coreApi from './core'
import arrowCtrl from './arrowCtrl'
import pasteCtrl from './pasteCtrl'
import copyCutCtrl from './copyCutCtrl'
import paragraphCtrl from './paragraphCtrl'
import tabCtrl from './tabCtrl'
import formatCtrl from './formatCtrl'
import searchCtrl from './searchCtrl'
import containerCtrl from './containerCtrl'
import htmlBlockCtrl from './htmlBlock'
import clickCtrl from './clickCtrl'
import inputCtrl from './inputCtrl'
import tocCtrl from './tocCtrl'
import emojiCtrl from './emojiCtrl'
import imageCtrl from './imageCtrl'
import dragDropCtrl from './dragDropCtrl'
import listDragCtrl from './listDragCtrl'
import sectionMoveCtrl from './sectionMoveCtrl'
import blockMoveCtrl from './blockMoveCtrl'
import hideDoneCtrl from './hideDoneCtrl'
import footnoteCtrl from './footnoteCtrl'
import detailsCtrl from './detailsCtrl'
import importMarkdown from '../utils/importMarkdown'
import Cursor from '../selection/cursor'

const prototypes = [
  coreApi,
  tabCtrl,
  enterCtrl,
  updateCtrl,
  backspaceCtrl,
  deleteCtrl,
  codeBlockCtrl,
  arrowCtrl,
  pasteCtrl,
  copyCutCtrl,
  tableBlockCtrl,
  tableDragBarCtrl,
  tableSelectCellsCtrl,
  paragraphCtrl,
  formatCtrl,
  searchCtrl,
  containerCtrl,
  htmlBlockCtrl,
  clickCtrl,
  inputCtrl,
  tocCtrl,
  emojiCtrl,
  imageCtrl,
  dragDropCtrl,
  listDragCtrl,
  sectionMoveCtrl,
  blockMoveCtrl,
  hideDoneCtrl,
  footnoteCtrl,
  detailsCtrl,
  importMarkdown
]

// A match not drawn yet, while a search is typed: drawn once the typing has stopped this long (renderSearch). Drawn for
// every letter, each a new start of the drawing (a quarter of a second, more on a slower machine), the letters typed after
// queued behind them (LT01 on w10: the match on screen 2.6 s after Enter). A step to a match (Enter) draws it at once.
const SEARCH_DRAW_AFTER_MS = 250

class ContentState {
  constructor(muya, options) {
    const { bulletListMarker } = options

    this.muya = muya
    Object.assign(this, options)

    // Use to cache the keys which you don't want to remove.
    this.exemption = new Set()
    this.blocks = [this.createBlockP()]
    this.stateRender = new StateRender(muya)
    this.renderRange = [null, null]
    this.currentCursor = null
    // you'll select the outmost block of current cursor when you click the front icon.
    this.selectedBlock = null
    this._selectedImage = null
    this.dropAnchor = null
    this.prevCursor = null
    this.turndownConfig = Object.assign({}, DEFAULT_TURNDOWN_CONFIG, { bulletListMarker })
    // table drag bar
    this.dragInfo = null
    this.isDragTableBar = false
    this.dragEventIds = []
    // table cell select
    this.cellSelectInfo = null
    this._selectedTableCells = null
    this.cellSelectEventIds = []
    this.init()
  }

  set selectedTableCells(info) {
    const oldSelectedTableCells = this._selectedTableCells
    if (!info && !!oldSelectedTableCells) {
      const selectedCells = this.muya.container.querySelectorAll('.ag-cell-selected')

      for (const cell of Array.from(selectedCells)) {
        cell.classList.remove('ag-cell-selected')
        cell.classList.remove('ag-cell-border-top')
        cell.classList.remove('ag-cell-border-right')
        cell.classList.remove('ag-cell-border-bottom')
        cell.classList.remove('ag-cell-border-left')
      }
    }
    this._selectedTableCells = info
  }

  get selectedTableCells() {
    return this._selectedTableCells
  }

  set selectedImage(image) {
    const oldSelectedImage = this._selectedImage
    // if there is no selected image, remove selected status of current selected image.
    if (!image && oldSelectedImage) {
      const selectedImages = this.muya.container.querySelectorAll('.ag-inline-image-selected')
      for (const img of selectedImages) {
        img.classList.remove('ag-inline-image-selected')
      }
    }
    this._selectedImage = image
  }

  get selectedImage() {
    return this._selectedImage
  }

  set cursor(cursor) {
    if (!(cursor instanceof Cursor)) {
      cursor = new Cursor(cursor)
    }
    this.prevCursor =  this.currentCursor
    this.currentCursor = cursor
  }

  get cursor() {
    return this.currentCursor
  }

  init() {
    const lastBlock = this.getLastBlock()
    const { key, text } = lastBlock
    const offset = text.length
    this.searchMatches = {
      value: '', // the search value
      matches: [], // matches
      index: -1 // active match
    }
    this.cursor = {
      start: { key, offset },
      end: { key, offset }
    }
  }

  setCursor() {
    // A caret in a part of the document not drawn yet (renderProgressive): put on the page once its block is drawn -
    // and the rest is drawn before anything the reader does, so it is there before their first key. The model has it
    // already: what the editor reports (the text and the caret's line) is read from the model, not the page.
    const { start, end } = this.cursor || {}
    const root = this.muya.container
    // An editor taken off the page (a switch to source mode just after an edit whose caret comes a moment later): no
    // page to put the caret on - it threw, reading the node of a block no longer there.
    if (!root || !root.isConnected) return
    const progressive = this.stateRender.progressive
    if (progressive && root && ((start && !root.querySelector(`#${start.key}`)) || (end && !root.querySelector(`#${end.key}`)))) {
      progressive.cursorPending = true
      return
    }
    selection.setCursorRange(this.cursor)
  }

  setNextRenderRange() {
    const { start, end } = this.cursor
    const startBlock = this.getBlock(start.key)
    const endBlock = this.getBlock(end.key)
    const startOutMostBlock = this.findOutMostBlock(startBlock)
    const endOutMostBlock = this.findOutMostBlock(endBlock)

    this.renderRange = [startOutMostBlock.preSibling, endOutMostBlock.nextSibling]
  }

  postRender() {
    this.resizeLineNumber()
  }

  // cursorLater: the caller places the caret itself in a later task (Muya.setMarkdown on a whole new document), so
  // the caret is not set here, and the editor is not blurred either - that would take the focus from it.
  // progressive (a whole new document only): { center: the top-level block to draw first, done: once all is drawn } -
  // the document is drawn a part at a time (StateRender.renderProgressive).
  render(isRenderCursor = true, clearCache = false, fresh = false, cursorLater = false, progressive = null) {
    this.revealCaret()
    const { blocks, searchMatches: { matches, index } } = this
    const activeBlocks = this.getActiveBlocks()
    if (clearCache) {
      this.stateRender.tokenCache.clear()
    }
    // A whole new document: the formulas of the one before are not kept (StateRender.mathFor).
    if (fresh) this.stateRender.loadMathMap.clear()
    matches.forEach((m, i) => {
      m.active = i === index
    })
    this.setNextRenderRange()
    this.stateRender.collectLabels(blocks)
    if (fresh && progressive) {
      this.stateRender.renderProgressive(blocks, activeBlocks, matches, progressive.center, () => {
        this.postRender()
        progressive.done && progressive.done()
      })
    } else {
      this.stateRender.render(blocks, activeBlocks, matches, fresh)
    }
    if (cursorLater) {
      // The old document's caret went with its elements, and the selection is left collapsed on the editor itself
      // until the new one is placed. With it there the browser's next style pass over a long document took a second
      // and a half instead of a tenth (measured, 3000 headings); with no selection at all it is the tenth. Only a
      // selection in the editor: one in a text box elsewhere (the input hold's) is not ours to drop.
      const sel = document.getSelection()
      if (sel && sel.rangeCount && this.muya.container.contains(sel.anchorNode)) sel.removeAllRanges()
    } else if (isRenderCursor) {
      this.setCursor()
    } else {
      this.muya.blur()
    }
    this.postRender()
  }

  /**
   * Where a search's marks and the caret are now, for renderSearch after a change: the keys of the blocks with marks
   * (`keys`), and those of the match chosen and the caret (`urgent`: drawn again at once).
   */
  searchKeys() {
    const { matches, index } = this.searchMatches
    const keys = new Set()
    for (const m of matches) keys.add(m.key)
    const urgent = []
    if (matches[index]) urgent.push(matches[index].key)
    const { start, end } = this.cursor || {}
    if (start) urgent.push(start.key)
    if (end) urgent.push(end.key)
    for (const key of urgent) keys.add(key)
    return { keys, urgent }
  }

  /**
   * After a search, a step to the next match or the search closed: draws again the top-level blocks that had marks or the
   * caret before (`before`, searchKeys) and those that have them now, not the whole document - which also drew what was
   * left of a long document drawn a part at a time first, and for a search typed into a long document did both for every
   * letter (LT01: the page stopped answering for minutes). The match chosen, if not drawn yet, is drawn first, from there
   * (StateRender.jumpProgressive). The blocks with the match chosen and the caret, before and now, are drawn at once (a
   * mark left on one would be scrolled to), the others around the window too, the rest in idle time (redrawBlocks).
   */
  // onlyChosen: the matches are the same as before, only the one chosen (and the caret) moved - a step to another match
  // (find, an entry of the results list): only the blocks of the match chosen and the caret, before and now, are drawn
  // again, not every block with a mark.
  renderSearch(before, isRenderCursor = true, onDrawn = null, drawNow = false, onlyChosen = false) {
    this.revealCaret()
    const { blocks, searchMatches: { matches, index } } = this
    matches.forEach((m, i) => {
      m.active = i === index
    })
    const topOf = key => {
      const block = key && this.getBlock(key)
      return block ? this.findOutMostBlock(block) : null
    }
    const after = this.searchKeys()
    const tops = new Set()
    for (const key of onlyChosen ? [...before.urgent, ...after.urgent] : [...before.keys, ...after.keys]) {
      const top = topOf(key)
      if (top) tops.add(top)
    }
    const now = [...before.urgent, ...after.urgent].map(topOf).filter(Boolean)
    const active = matches[index]
    const activeTop = active ? topOf(active.key) : null
    clearTimeout(this.searchJumpTimer)
    this.searchJumpTimer = null
    if (activeTop && this.stateRender.progressive) {
      // At once for a step to a match (Find: Enter in the bar), a moment after the last letter for a search being typed.
      if (drawNow) this.stateRender.jumpProgressive(blocks.indexOf(activeTop))
      else {
        this.searchJumpTimer = setTimeout(() => {
          this.searchJumpTimer = null
          const now = this.searchMatches.matches[this.searchMatches.index]
          if (now !== active || !this.stateRender.progressive) return
          if (this.stateRender.jumpProgressive(this.blocks.indexOf(activeTop)) && onDrawn) onDrawn()
        }, SEARCH_DRAW_AFTER_MS)
      }
    }
    this.setNextRenderRange()
    this.stateRender.redrawBlocks([...tops], now)
    if (isRenderCursor) {
      this.setCursor()
    } else {
      this.muya.blur()
    }
    this.postRender()
  }

  /**
   * The code blocks in `lang` on the page drawn again, now that its highlighting is loaded (importMarkdown). It drew
   * the whole document again: on every start with code in it, a second full drawing of the document - and a document
   * being drawn a part at a time drawn to its end at once. A block not on the page yet is highlighted as it is drawn.
   */
  redrawCodeOf(lang) {
    const root = this.muya.container
    if (!root) return
    const activeBlocks = this.getActiveBlocks()
    const { matches } = this.searchMatches
    const hasLang = block => (block.type === 'pre' && block.lang === lang) || (block.children || []).some(hasLang)
    let caretBlock = null
    try {
      caretBlock = this.cursor && this.findOutMostBlock(this.getBlock(this.cursor.start.key))
    } catch (err) {
      caretBlock = null
    }
    let caretRedrawn = false
    for (const block of this.blocks) {
      if (!hasLang(block)) continue
      const element = root.querySelector(`#${block.key}`)
      if (!element) continue
      element.outerHTML = this.stateRender.blocksHtml([block], activeBlocks, matches)
      if (block === caretBlock) caretRedrawn = true
    }
    this.stateRender.codeCache.clear()
    this.postRender()
    if (caretRedrawn && root.contains(document.activeElement)) this.setCursor()
  }

  partialRender(isRenderCursor = true) {
    this.revealCaret()
    const { blocks, searchMatches: { matches, index } } = this
    const activeBlocks = this.getActiveBlocks()
    const [startKey, endKey] = this.renderRange
    matches.forEach((m, i) => {
      m.active = i === index
    })

    // The `endKey` may already be removed from blocks if range was selected via keyboard (GH#1854).
    // A key no longer among the top-level blocks is dropped for the page as well as for the blocks rendered: the
    // page replaces its elements from startKey to endKey with what is rendered here, and rendering to the end of the
    // document while replacing only up to a stale endKey left the old elements after it on the page a second time
    // (a paragraph command on a selection made with the keyboard drew the block after the selection twice).
    let startIndex = startKey ? blocks.findIndex(block => block.key === startKey) : 0
    let renderStartKey = startKey
    if (startIndex === -1) {
      startIndex = 0
      renderStartKey = null
    }

    let endIndex = blocks.length
    let renderEndKey = null
    if (endKey) {
      const tmpEndIndex = blocks.findIndex(block => block.key === endKey)
      if (tmpEndIndex >= 0) {
        endIndex = tmpEndIndex + 1
        renderEndKey = endKey
      }
    }

    const blocksToRender = blocks.slice(startIndex, endIndex)

    this.setNextRenderRange()
    this.stateRender.collectLabels(blocks)
    this.stateRender.partialRender(blocksToRender, activeBlocks, matches, renderStartKey, renderEndKey)
    if (isRenderCursor) {
      this.setCursor()
    } else {
      this.muya.blur()
    }
    this.postRender()
  }

  singleRender(block, isRenderCursor = true) {
    this.revealCaret()
    const { blocks, searchMatches: { matches, index } } = this
    const activeBlocks = this.getActiveBlocks()
    matches.forEach((m, i) => {
      m.active = i === index
    })
    this.setNextRenderRange()
    this.stateRender.collectLabels(blocks)
    this.stateRender.singleRender(block, activeBlocks, matches)
    if (isRenderCursor) {
      this.setCursor()
    } else {
      this.muya.blur()
    }
    this.postRender()
  }

  /**
   * Only the caret or the selection moved, the text as it was (`before`: the cursor last drawn): what is drawn again is
   * what shows where they are - the top-level blocks with the selection's ends, before and now (the marks shown at an end,
   * the active block and those around it). Nothing between the ends depends on the selection. Ctrl+A drew the whole
   * document again (every element made anew, the page styled and laid out whole: 160 ms of a 750 ms select-all on a
   * document of 200 blocks with the CPU slowed 4x, the user: "Ctrl+A is laggy"), and the click after it did too (its
   * range was the whole document). A document still being drawn a part at a time is drawn whole, as before.
   */
  cursorRender(before, isRenderCursor = true) {
    const tops = new Set()
    for (const cursor of [before, this.cursor]) {
      if (!cursor) continue
      for (const end of [cursor.start, cursor.end, cursor.anchor, cursor.focus]) {
        const block = end && this.getBlock(end.key)
        if (block) tops.add(this.findOutMostBlock(block))
      }
    }
    if (this.stateRender.progressive || !tops.size || !this.stateRender.container) return this.render(isRenderCursor)
    this.revealCaret()
    const { matches, index } = this.searchMatches
    matches.forEach((m, i) => {
      m.active = i === index
    })
    this.setNextRenderRange()
    this.stateRender.collectLabels(this.blocks)
    this.stateRender.redrawNow([...tops])
    if (isRenderCursor) {
      this.setCursor()
    } else {
      this.muya.blur()
    }
    this.postRender()
  }

  /**
   * Taken before an edit that joins two blocks or takes one away (Delete at the end of a block, Backspace at the start
   * of one): the top-level blocks as they are, those of `blocks` (the blocks the edit works on) and of the caret as
   * last drawn, and the link labels. scopedRender draws again only what is around them.
   */
  editScope(...blocks) {
    const tops = new Set()
    const add = block => {
      const top = block && this.findOutMostBlock(block)
      if (top) tops.add(top)
    }
    blocks.forEach(add)
    const { start, end } = this.cursor || {}
    for (const point of [start, end]) add(point && this.getBlock(point.key))
    return { blocks: this.blocks.slice(), tops, labels: JSON.stringify([...this.stateRender.labels]) }
  }

  /**
   * After an edit taken with editScope: the top-level blocks from the one before the first it touched to the one after
   * the last are drawn again (their elements replaced, as typing does), not the whole document. Delete at the end of a
   * paragraph and Backspace at the start of one drew the whole document: 556 ms on 100,000 characters (docs/todo.md
   * P4). The neighbours are drawn too: a paragraph that became a list item by the join can be taken into the list
   * before it (checkInlineUpdate). The whole document is drawn as before when something outside that range changed
   * (blocks taken away or added elsewhere), when a link reference definition changed (links anywhere are drawn with it),
   * or while a long document is still being drawn a part at a time.
   */
  scopedRender(scope, isRenderCursor = true) {
    const { blocks } = this
    const old = scope.blocks
    const render = this.stateRender
    let lo = Infinity
    let hi = -1
    for (const top of scope.tops) {
      const i = old.indexOf(top)
      if (i < 0) continue
      lo = Math.min(lo, i)
      hi = Math.max(hi, i)
    }
    const startBlock = lo > 0 ? old[lo - 1] : null
    const endBlock = hi >= 0 && hi + 1 < old.length ? old[hi + 1] : null
    const startIndex = startBlock ? blocks.indexOf(startBlock) : 0
    const endIndex = endBlock ? blocks.indexOf(endBlock) : blocks.length - 1
    const oldStart = startBlock ? lo - 1 : 0
    const oldEnd = endBlock ? hi + 1 : old.length - 1
    const outsideSame = startIndex === oldStart && blocks.length - endIndex === old.length - oldEnd
    if (hi < 0 || startIndex < 0 || endIndex < startIndex || !outsideSame || render.progressive || !render.container) {
      return this.render(isRenderCursor)
    }
    render.collectLabels(blocks)
    if (JSON.stringify([...render.labels]) !== scope.labels) return this.render(isRenderCursor)
    this.revealCaret()
    const { matches, index } = this.searchMatches
    matches.forEach((m, i) => {
      m.active = i === index
    })
    const activeBlocks = this.getActiveBlocks()
    this.setNextRenderRange()
    render.partialRender(blocks.slice(startIndex, endIndex + 1), activeBlocks, matches,
      startBlock ? startBlock.key : null, endBlock ? endBlock.key : null)
    if (isRenderCursor) {
      this.setCursor()
    } else {
      this.muya.blur()
    }
    this.postRender()
  }

  /**
   * A block in MarkText present a paragraph(block syntax in GFM) or a line in paragraph.
   * a `span` block must in a `p block` or `pre block` and `p block`'s children must be `span` blocks.
   */
  createBlock(type = 'span', extras = {}) {
    const key = getUniqueId()
    const blockData = {
      key,
      text: '',
      type,
      editable: true,
      parent: null,
      preSibling: null,
      nextSibling: null,
      children: []
    }

    // give span block a default functionType `paragraphContent`
    if (type === 'span' && !extras.functionType) {
      blockData.functionType = 'paragraphContent'
    }

    Object.assign(blockData, extras)
    return blockData
  }

  createBlockP(text = '') {
    const pBlock = this.createBlock('p')
    const contentBlock = this.createBlock('span', { text })
    this.appendChild(pBlock, contentBlock)
    return pBlock
  }

  isCollapse(cursor = this.cursor) {
    const { start, end } = cursor
    return start.key === end.key && start.offset === end.offset
  }

  // getBlocks
  getBlocks() {
    return this.blocks
  }

  getCursor() {
    return this.cursor
  }

  // getBlock is called many times per keystroke; a linear search over the whole tree made it O(document) each time.
  // Cache key -> block and verify the cached block is still attached (identity checks up the parent chain), so any
  // structural edit (splice/replace/undo copies) simply causes a miss and a rebuild.
  getBlock(key) {
    if (!key) return null
    const cached = this.blockCache ? this.blockCache.get(key) : undefined
    if (cached && this.isBlockAttached(cached)) {
      return cached
    }
    let result = null
    const cache = new Map()
    const travel = blocks => {
      for (const block of blocks) {
        cache.set(block.key, block)
        if (block.key === key) {
          result = block
        }
        const { children } = block
        if (children && children.length) {
          travel(children)
        }
      }
    }
    travel(this.blocks)
    this.blockCache = cache
    return result
  }

  isBlockAttached(block) {
    let current = block
    for (let depth = 0; depth < 256; depth++) {
      if (!current.parent) {
        return this.blocks.includes(current)
      }
      const parent = this.blockCache.get(current.parent)
      if (!parent || !parent.children || !parent.children.includes(current)) {
        return false
      }
      current = parent
    }
    return false
  }

  copyBlock(origin) {
    const copiedBlock = deepCopy(origin)
    const travel = (block, parent, preBlock, nextBlock) => {
      const key = getUniqueId()
      block.key = key
      block.parent = parent ? parent.key : null
      block.preSibling = preBlock ? preBlock.key : null
      block.nextSibling = nextBlock ? nextBlock.key : null
      const { children } = block
      const len = children.length
      if (children && len) {
        let i
        for (i = 0; i < len; i++) {
          const b = children[i]
          const preB = i >= 1 ? children[i - 1] : null
          const nextB = i < len - 1 ? children[i + 1] : null
          travel(b, block, preB, nextB)
        }
      }
    }

    travel(copiedBlock, null, null, null)
    return copiedBlock
  }

  getParent(block) {
    if (block && block.parent) {
      return this.getBlock(block.parent)
    }
    return null
  }

  // return block and its parents
  getParents(block) {
    const result = []
    result.push(block)
    let parent = this.getParent(block)
    while (parent) {
      result.push(parent)
      parent = this.getParent(parent)
    }
    return result
  }

  getPreSibling(block) {
    return block.preSibling ? this.getBlock(block.preSibling) : null
  }

  getNextSibling(block) {
    return block.nextSibling ? this.getBlock(block.nextSibling) : null
  }

  /**
   * if target is descendant of parent return true, else return false
   * @param  {[type]}  parent [description]
   * @param  {[type]}  target [description]
   * @return {Boolean}        [description]
   */
  isInclude(parent, target) {
    const children = parent.children
    if (children.length === 0) {
      return false
    } else {
      if (children.some(child => child.key === target.key)) {
        return true
      } else {
        return children.some(child => this.isInclude(child, target))
      }
    }
  }

  removeTextOrBlock(block) {
    if (block.functionType === 'languageInput') return
    const checkerIn = block => {
      if (this.exemption.has(block.key)) {
        return true
      } else {
        const parent = this.getBlock(block.parent)
        return parent ? checkerIn(parent) : false
      }
    }

    const checkerOut = block => {
      const children = block.children
      if (children.length) {
        if (children.some(child => this.exemption.has(child.key))) {
          return true
        } else {
          return children.some(child => checkerOut(child))
        }
      } else {
        return false
      }
    }

    if (checkerIn(block) || checkerOut(block)) {
      block.text = ''
      const { children } = block
      if (children.length) {
        children.forEach(child => this.removeTextOrBlock(child))
      }
    } else if (block.editable) {
      this.removeBlock(block)
    }
  }

  /**
   * remove blocks between before and after, and includes after block.
   */
  removeBlocks(before, after, isRemoveAfter = true, isRecursion = false) {
    if (!isRecursion) {
      if (/td|th/.test(before.type)) {
        this.exemption.add(this.closest(before, 'figure'))
      }
      if (/td|th/.test(after.type)) {
        this.exemption.add(this.closest(after, 'figure'))
      }
    }
    let nextSibling = this.getBlock(before.nextSibling)
    let beforeEnd = false
    while (nextSibling) {
      if (nextSibling.key === after.key || this.isInclude(nextSibling, after)) {
        beforeEnd = true
        break
      }
      this.removeTextOrBlock(nextSibling)
      nextSibling = this.getBlock(nextSibling.nextSibling)
    }
    if (!beforeEnd) {
      const parent = this.getParent(before)
      if (parent) {
        this.removeBlocks(parent, after, false, true)
      }
    }
    let preSibling = this.getBlock(after.preSibling)
    let afterEnd = false
    while (preSibling) {
      if (preSibling.key === before.key || this.isInclude(preSibling, before)) {
        afterEnd = true
        break
      }
      this.removeTextOrBlock(preSibling)
      preSibling = this.getBlock(preSibling.preSibling)
    }
    if (!afterEnd) {
      const parent = this.getParent(after)
      if (parent) {
        const removeAfter = isRemoveAfter && (this.isOnlyRemoveableChild(after))
        this.removeBlocks(before, parent, removeAfter, true)
      }
    }
    if (isRemoveAfter) {
      this.removeTextOrBlock(after)
    }
    if (!isRecursion) {
      this.exemption.clear()
    }
  }

  removeBlock(block, fromBlocks = this.blocks) {
    const remove = (blocks, block) => {
      const len = blocks.length
      let i
      for (i = 0; i < len; i++) {
        if (blocks[i].key === block.key) {
          const preSibling = this.getBlock(block.preSibling)
          const nextSibling = this.getBlock(block.nextSibling)

          if (preSibling) {
            preSibling.nextSibling = nextSibling ? nextSibling.key : null
          }
          if (nextSibling) {
            nextSibling.preSibling = preSibling ? preSibling.key : null
          }

          return blocks.splice(i, 1)
        } else {
          if (blocks[i].children.length) {
            remove(blocks[i].children, block)
          }
        }
      }
    }
    remove(Array.isArray(fromBlocks) ? fromBlocks : fromBlocks.children, block)
  }

  getActiveBlocks() {
    const result = []
    // Reading mode shows the rendered document only: with no active block the renderer keeps every Markdown
    // marker hidden and leaves out the editing affordances that hang off the active block (table drag bars and
    // tool bar, the paragraph front icon, the code-fence language input).
    if (this.muya.options.readOnly) {
      return result
    }
    let block = this.getBlock(this.cursor.start.key)
    if (block) {
      result.push(block)
    }
    while (block && block.parent) {
      block = this.getBlock(block.parent)
      result.push(block)
    }
    return result
  }

  insertAfter(newBlock, oldBlock) {
    const siblings = oldBlock.parent ? this.getBlock(oldBlock.parent).children : this.blocks
    const oldNextSibling = this.getBlock(oldBlock.nextSibling)
    const index = this.findIndex(siblings, oldBlock)
    siblings.splice(index + 1, 0, newBlock)
    oldBlock.nextSibling = newBlock.key
    newBlock.parent = oldBlock.parent
    newBlock.preSibling = oldBlock.key
    if (oldNextSibling) {
      newBlock.nextSibling = oldNextSibling.key
      oldNextSibling.preSibling = newBlock.key
    }
  }

  insertBefore(newBlock, oldBlock) {
    const siblings = oldBlock.parent ? this.getBlock(oldBlock.parent).children : this.blocks
    const oldPreSibling = this.getBlock(oldBlock.preSibling)
    const index = this.findIndex(siblings, oldBlock)
    siblings.splice(index, 0, newBlock)
    oldBlock.preSibling = newBlock.key
    newBlock.parent = oldBlock.parent
    newBlock.nextSibling = oldBlock.key
    newBlock.preSibling = null

    if (oldPreSibling) {
      oldPreSibling.nextSibling = newBlock.key
      newBlock.preSibling = oldPreSibling.key
    }
  }

  findOutMostBlock(block) {
    const parent = this.getBlock(block.parent)
    return parent ? this.findOutMostBlock(parent) : block
  }

  findIndex(children, block) {
    return children.findIndex(child => child === block)
  }

  prependChild(parent, block) {
    block.parent = parent.key
    block.preSibling = null
    if (parent.children.length) {
      block.nextSibling = parent.children[0].key
    }
    parent.children.unshift(block)
  }

  appendChild(parent, block) {
    const len = parent.children.length
    const lastChild = parent.children[len - 1]
    parent.children.push(block)
    block.parent = parent.key
    if (lastChild) {
      lastChild.nextSibling = block.key
      block.preSibling = lastChild.key
    } else {
      block.preSibling = null
    }
    block.nextSibling = null
  }

  replaceBlock(newBlock, oldBlock) {
    const blockList = oldBlock.parent ? this.getParent(oldBlock).children : this.blocks
    const index = this.findIndex(blockList, oldBlock)

    blockList.splice(index, 1, newBlock)
    newBlock.parent = oldBlock.parent
    newBlock.preSibling = oldBlock.preSibling
    newBlock.nextSibling = oldBlock.nextSibling
  }

  canInserFrontMatter(block) {
    if (!block) return true
    const parent = this.getParent(block)
    return block.type === 'span' &&
      !block.preSibling &&
      !parent.preSibling &&
      !parent.parent
  }

  isFirstChild(block) {
    return !block.preSibling
  }

  isLastChild(block) {
    return !block.nextSibling
  }

  isOnlyChild(block) {
    return !block.nextSibling && !block.preSibling
  }

  isOnlyRemoveableChild(block) {
    if (block.editable === false) return false
    const parent = this.getParent(block)
    // A task item's checkbox is not content: its paragraph taken (Delete at the end of the item before), the item goes
    // too. It stayed, an empty "- [ ]" left behind.
    return (parent ? parent.children : this.blocks).filter(child => child.editable && child.functionType !== 'languageInput' && child.type !== 'input').length === 1
  }

  getLastChild(block) {
    if (block) {
      const len = block.children.length
      if (len) {
        return block.children[len - 1]
      }
    }
    return null
  }

  firstInDescendant(block) {
    const children = block.children
    if (block.children.length === 0 && HAS_TEXT_BLOCK_REG.test(block.type)) {
      return block
    } else if (children.length) {
      if (
        children[0].type === 'input' ||
        (children[0].type === 'div' && children[0].editable === false)
      ) { // handle task item
        return this.firstInDescendant(children[1])
      } else {
        return this.firstInDescendant(children[0])
      }
    }
  }

  lastInDescendant(block) {
    // A closed <details> block: its summary, what is in it not shown.
    if (block.type === 'figure' && block.functionType === 'details' && !block.expanded) return block.children[0]
    if (block.children.length === 0 && HAS_TEXT_BLOCK_REG.test(block.type)) {
      return block
    } else if (block.children.length) {
      const children = block.children
      let lastChild = children[children.length - 1]
      while (lastChild.editable === false) {
        lastChild = this.getPreSibling(lastChild)
      }
      return this.lastInDescendant(lastChild)
    }
  }

  findPreBlockInLocation(block) {
    const parent = this.getParent(block)
    const preBlock = this.getPreSibling(block)
    if (
      block.preSibling &&
      preBlock.type !== 'input' &&
      preBlock.type !== 'div' &&
      preBlock.editable !== false
    ) { // handle task item and table
      return this.lastInDescendant(preBlock)
    } else if (parent) {
      return this.findPreBlockInLocation(parent)
    } else {
      return null
    }
  }

  findNextBlockInLocation(block) {
    const parent = this.getParent(block)
    // Down from a closed <details> block's summary: past the block, what is in it not shown.
    if (block.functionType === 'detailsSummary' && parent && !parent.expanded) return this.findNextBlockInLocation(parent)
    const nextBlock = this.getNextSibling(block)

    if (
      nextBlock && nextBlock.editable !== false
    ) {
      return this.firstInDescendant(nextBlock)
    } else if (parent) {
      return this.findNextBlockInLocation(parent)
    } else {
      return null
    }
  }

  getPositionReference() {
    const { fontSize, lineHeight } = this.muya.options
    const { start } = this.cursor
    const block = this.getBlock(start.key)
    const { x, y, width } = selection.getCursorCoords()
    const height = fontSize * lineHeight
    const bottom = y + height
    const right = x + width
    const left = x
    const top = y
    return {
      getBoundingClientRect() {
        return { x, y, top, left, right, bottom, height, width }
      },
      clientWidth: width,
      clientHeight: height,
      id: block ? block.key : null
    }
  }

  getFirstBlock() {
    return this.firstInDescendant(this.blocks[0])
  }

  getLastBlock() {
    const { blocks } = this
    const len = blocks.length
    return this.lastInDescendant(blocks[len - 1])
  }

  closest(block, type) {
    if (!block) {
      return null
    }
    if (type instanceof RegExp ? type.test(block.type) : block.type === type) {
      return block
    } else {
      const parent = this.getParent(block)
      return this.closest(parent, type)
    }
  }

  getAnchor(block) {
    const { type, functionType } = block
    if (type !== 'span') {
      return null
    }

    if (functionType === 'codeContent' || functionType === 'cellContent') {
      return this.closest(block, 'figure') || this.closest(block, 'pre')
    } else {
      return this.getParent(block)
    }
  }

  clear() { }
}

prototypes.forEach(ctrl => ctrl(ContentState))

export default ContentState

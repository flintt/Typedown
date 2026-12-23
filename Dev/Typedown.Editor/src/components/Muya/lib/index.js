import ContentState from './contentState'
import EventCenter from './eventHandler/event'
import MouseEvent from './eventHandler/mouseEvent'
import Clipboard from './eventHandler/clipboard'
import Keyboard from './eventHandler/keyboard'
import DragDrop from './eventHandler/dragDrop'
import ListDrag from './eventHandler/listDrag'
import Resize from './eventHandler/resize'
import ImageResize from './eventHandler/imageResize'
import ClickEvent from './eventHandler/clickEvent'
import { CLASS_OR_ID, MUYA_DEFAULT_OPTION } from './config'
import { wordCount } from './utils'
import ExportMarkdown from './utils/exportMarkdown'
import { blockSignature, unchangedEnds } from './utils/blockCompare'
import ExportHtml from '../../../services/exportHtml'
import ToolTip from './ui/tooltip'
import selection from './selection'
import '../../../assets/styles/index.css'

class Muya {
  static plugins = []

  static use(plugin, options = {}) {
    this.plugins.push({
      plugin,
      options
    })
  }

  constructor(container, options) {
    this.options = Object.assign({}, MUYA_DEFAULT_OPTION, options)
    const { markdown } = this.options
    this.markdown = markdown
    this.container = getContainer(container, this.options)
    this.eventCenter = new EventCenter()
    this.tooltip = new ToolTip(this)
    // UI plugins
    if (Muya.plugins.length) {
      for (const { plugin: Plugin, options: opts } of Muya.plugins) {
        this[Plugin.pluginName] = new Plugin(this, opts)
      }
    }

    this.contentState = new ContentState(this, this.options)
    this.clipboard = new Clipboard(this)
    this.clickEvent = new ClickEvent(this)
    this.keyboard = new Keyboard(this)
    this.dragdrop = new DragDrop(this)
    this.listDrag = new ListDrag(this)
    this.resize = new Resize(this)
    this.imageResize = new ImageResize(this)
    this.mouseEvent = new MouseEvent(this)
    this.init()
  }

  init() {
    const { container, contentState, eventCenter } = this
    contentState.stateRender.setContainer(container.children[0])
    eventCenter.subscribe('stateChange', this.dispatchChange)
    const { markdown } = this
    const { focusMode } = this.options
    this.setMarkdown(markdown)
    this.setFocusMode(focusMode, true)
    this.mutationObserver()
    eventCenter.attachDOMEvent(container, 'focus', () => {
      eventCenter.dispatch('focus')
    })
    eventCenter.attachDOMEvent(container, 'blur', () => {
      eventCenter.dispatch('blur')
    })
    // A key held down (the keyboard's auto-repeat): see dispatchChangeContentChangeThrottled.
    eventCenter.attachDOMEvent(container, 'keydown', e => { this.keyRepeatAt = e.repeat ? Date.now() : 0 }, true)
    eventCenter.attachDOMEvent(container, 'keyup', () => { this.keyRepeatAt = 0 }, true)
  }

  mutationObserver() {
    // Select the node that will be observed for mutations
    const { container, eventCenter } = this

    // Options for the observer (which mutations to observe)
    const config = { childList: true, subtree: true }

    // Callback function to execute when mutations are observed
    const callback = (mutationsList, observer) => {
      for (const mutation of mutationsList) {
        if (mutation.type === 'childList') {
          const { removedNodes, target } = mutation
          // If the code executes any of the following `if` statements, the editor has gone wrong.
          // need to report bugs.
          if (removedNodes && removedNodes.length) {
            const hasTable = Array.from(removedNodes).some(node => node.nodeType === 1 && node.closest('table.ag-paragraph'))
            if (hasTable) {
              eventCenter.dispatch('crashed')
              console.warn('There was a problem with the table deletion.')
            }
          }

          if (target.getAttribute('id') === 'ag-editor-id' && target.childElementCount === 0) {
            // TODO: the editor can not be input any more. report bugs and recovery...
            eventCenter.dispatch('crashed')
            console.warn('editor crashed, and can not be input any more.')
          }
        }
      }
    }

    // Create an observer instance linked to the callback function
    const observer = new MutationObserver(callback)

    // Start observing the target node for configured mutations
    observer.observe(container, config)
  }

  dispatchChange = () => {
    this.dispatchChangeContentChangeThrottled()
    setTimeout(() => {
      try {
        this.dispatchSelectionChange()
        this.dispatchSelectionFormats()
      } catch (err) {
        console.log(err)
      }
    });
  }

  // Turning the whole document back into Markdown, working out where the caret lands in it and rebuilding the
  // outline costs tens of milliseconds on a large document, and none of it is needed between two keystrokes.
  // While typing it runs at most every 250 ms; whoever needs the text right now (a save, an export, leaving
  // the editor) calls flushContentChange first. The 250 ms are counted from the end of the last report, not its
  // start: a report that took longer (review mode with 300 revisions: the report, then the revisions worked out
  // again and drawn) made every key the next report's, 30 reports for 30 keys (the performance review's P14).
  // Throttled too when the last report took 10 ms or more, whatever the length: a document of 40,000 characters
  // (a reader's PC's, 1157 lines, a list item of 3000 letters) took 18 ms to report, with the key's own work over 33 ms
  // a key - a held key (auto-repeat every 33 ms) outran the page and the host's messages (a save, a tab switch)
  // waited behind the keys for minutes.
  //
  // While a key is held down (auto-repeat), a throttled report waits for it to be let go (HELD_QUIET after the last
  // repeat), at most HELD_MAX: every 250 ms a report of 60-100 ms on a slower PC (a reader's PC, 1.4.6.12) held the letters back,
  // three at a time, four times a second - the held key ran in jerks. One kind of edit while a key is held (the same
  // letter, or Backspace), so the host's undo steps are as they were; a save or a tab switch flushes as ever.
  dispatchChangeContentChangeThrottled = () => {
    const THROTTLE_ABOVE = 50000
    const THROTTLE_COST = 10
    const INTERVAL = 250
    const HELD_QUIET = 150
    const HELD_MAX = 2000
    const length = this.markdown ? this.markdown.length : 0
    if (length < THROTTLE_ABOVE && !(this.lastContentChangeCost >= THROTTLE_COST)) {
      this.dispatchChangeContentChange()
      return
    }
    const now = Date.now()
    const since = now - (this.lastContentChangeAt || 0)
    clearTimeout(this.contentChangeTimer)
    if (!this.contentChangeDue) this.contentChangeDueSince = now
    const held = this.keyRepeatAt && now - this.keyRepeatAt < HELD_QUIET
    if (held && now - this.contentChangeDueSince < HELD_MAX) {
      this.contentChangeDue = true
      this.contentChangeTimer = setTimeout(this.dispatchChangeContentChangeHeld, HELD_QUIET)
      return
    }
    if (since >= INTERVAL) {
      this.dispatchChangeContentChangeTimed()
      return
    }
    this.contentChangeDue = true
    this.contentChangeTimer = setTimeout(this.dispatchChangeContentChangeTimed, INTERVAL - since)
  }

  // The report a held key put off: put off again while the key repeats (no edit came since, but the key is still down
  // - the caret at a boundary, say), up to HELD_MAX from the first edit it holds.
  dispatchChangeContentChangeHeld = () => {
    if (!this.contentChangeDue) return
    const now = Date.now()
    if (this.keyRepeatAt && now - this.keyRepeatAt < 150 && now - this.contentChangeDueSince < 2000) {
      this.contentChangeTimer = setTimeout(this.dispatchChangeContentChangeHeld, 150)
      return
    }
    this.dispatchChangeContentChangeTimed()
  }

  // A report, its end the time the next throttled one is counted from.
  dispatchChangeContentChangeTimed = () => {
    try {
      this.dispatchChangeContentChange()
    } finally {
      this.lastContentChangeAt = Date.now()
    }
  }

  /// Runs the pending report now, so the text the host holds is the text on screen.
  flushContentChange = () => {
    clearTimeout(this.contentChangeTimer)
    this.dispatchChangeContentChangeTimed()
  }

  /// Runs the pending report now if there is one. With none pending the last report is the text on screen already
  /// (every edit reports through dispatchChange): the document is not written out again - a long one took seconds, and
  /// closing its tab waited for it with the document still on screen.
  flushPendingContentChange = () => {
    if (this.contentChangeDue) this.flushContentChange()
  }

  dispatchChangeContentChange = () => {
    // Whether a throttled report is still to come (the page keeps no document whose last report is not its state).
    this.contentChangeDue = false
    const began = performance.now()
    try {
      const { markdown, cursor } = this.getMarkdownAndCursor()
      const wordCount = this.getWordCountThrottled(markdown)
      this.markdown = markdown
      const toc = this.getTOC()
      this.eventCenter.dispatch('contentChange', { markdown, wordCount, cursor, toc })
    } catch (err) {
      console.log(err)
    } finally {
      // What the report cost, the listeners' work included (the host's text kept, keptSource): see the throttle.
      this.lastContentChangeCost = performance.now() - began
    }
  }

  // Counting words is O(document) with several regex passes; on large documents it is a noticeable share of
  // every keystroke. Recompute at most every 300 ms while typing and dispatch one final update when idle.
  getWordCountThrottled (markdown) {
    const THROTTLE_ABOVE = 50000
    const INTERVAL = 300
    if (markdown.length < THROTTLE_ABOVE) {
      return this.getWordCount(markdown)
    }
    const now = Date.now()
    clearTimeout(this.wordCountTimer)
    if (!this.wordCountCache || now - this.wordCountCache.time >= INTERVAL) {
      this.wordCountCache = { time: now, value: this.getWordCount(markdown) }
      return this.wordCountCache.value
    }
    this.wordCountTimer = setTimeout(() => {
      this.wordCountCache = null
      const { anchor, focus } = this.contentState.cursor || {}
      if (anchor && focus) this.dispatchChangeContentChange()
    }, INTERVAL)
    return this.wordCountCache.value
  }

  // The report a load makes of itself. It is the same report as after an edit, except that the selection
  // change carries a mark saying so: the caret has not moved, a document has arrived, and whoever keeps
  // the caret in view must not treat it as a caret movement — see the selectionChange handler.
  dispatchLoadChange = () => {
    this.dispatchChangeContentChangeThrottled()
    setTimeout(() => {
      try {
        this.dispatchSelectionChange(true)
        this.dispatchSelectionFormats()
      } catch (err) {
        console.log(err)
      }
    })
  }

  dispatchSelectionChange = (fromLoad = false) => {
    // A caret still waiting for its block to be drawn (renderProgressive) is not on the page: the model's is reported
    // (a copy: selectionChange writes into what it is given).
    const { cursor, stateRender } = this.contentState
    const waiting = stateRender.progressive && stateRender.progressive.cursorPending && cursor
    const selection = this.contentState.selectionChange(waiting ? { start: { ...cursor.start }, end: { ...cursor.end } } : undefined)
    if (fromLoad) selection.fromLoad = true
    this.eventCenter.dispatch('selectionChange', selection)
  }

  dispatchSelectionFormats = () => {
    // With the formats a press at the caret alone keeps for the text typed next.
    const { formats } = this.contentState.selectionFormats(selection.getCursorRange(), { pending: true, shared: true })
    this.eventCenter.dispatch('selectionFormats', formats)
  }

  getMarkdown() {
    if (!this.contentState) {
      return ''
    }
    const blocks = this.contentState.getBlocks()
    const { isGitlabCompatibilityEnabled, listIndentation } = this.contentState
    const { tableAlignColumns } = this.options
    return new ExportMarkdown(blocks, listIndentation, isGitlabCompatibilityEnabled, { alignTableColumns: tableAlignColumns !== false, tableColumnWidths: !!this.options.tableColumnWidths }).generate();
  }

  /**
   * A text as the editor writes it back: read into a model of its own and exported, the document shown untouched.
   * `blockStarts`: an array given each top-level block's first line and token type ({ line, type }) as read.
   */
  normalizeMarkdown(markdown, blockStarts) {
    if (!this.contentState) return markdown
    const blocks = this.contentState.markdownToState(markdown, blockStarts)
    const { isGitlabCompatibilityEnabled, listIndentation } = this.contentState
    const { tableAlignColumns } = this.options
    return new ExportMarkdown(blocks, listIndentation, isGitlabCompatibilityEnabled, { alignTableColumns: tableAlignColumns !== false, tableColumnWidths: !!this.options.tableColumnWidths }).generate()
  }

  getTOC() {
    return this.contentState.getTOC()
  }

  exportStyledHTML(options) {
    const { markdown } = this
    return new ExportHtml(markdown, this.options).generate(options)
  }

  exportHtml() {
    const { markdown } = this
    return new ExportHtml(markdown, this.options).renderHtml()
  }

  getWordCount(markdown) {
    return wordCount(markdown)
  }

  getMarkdownAndCursor() {
    return this.contentState.getMarkdownAndCodeMirrorCursor()
  }

  // afterCursor: place the caret in the next frame instead of now, then call afterCursor (the page puts the scroll
  // position back there), then report the load. Placing the caret makes the browser lay the whole new document out
  // at once - on a long document over a second - and in the same task as building it that was one block of two or
  // three seconds in which the page could not take a key or the focus. Split, the browser handles input between the
  // two. A newer document arriving the same way before that frame cancels it: its caret and its scroll position
  // are the ones that count. One set at once (Muya.setCursor) only takes the caret over; the page's part of the
  // earlier load still runs, or that load would never be reported.
  /**
   * progressive: draw a long document a part at a time - { pick(blocks, cursorIndex): the top-level block to draw
   * first, or -1 for all at once; done(): once the whole document is drawn } (StateRender.renderProgressive).
   * @param {(() => void) | null} [afterCursor]
   * @param {{ pick: (blocks: any[], cursorIndex: number) => number, done?: () => void } | null} [progressive]
   */
  setMarkdown(markdown, cursor, isRenderCursor = true, afterCursor = null, progressive = null) {
    const later = isRenderCursor && typeof afterCursor === 'function'
    if (later) this.cancelLoadCursor()
    let newMarkdown = markdown
    let isValid = false
    if (cursor && cursor.anchor && cursor.focus) {
      try {
        const cursorInfo = this.contentState.addCursorToMarkdown(markdown, cursor)
        newMarkdown = cursorInfo.markdown
        isValid = cursorInfo.isValid
      } catch (err) {
        console.log(err)
      }
    }
    // A failed picture of the document before is tried again with this one (StateRender.forgetFailedImages).
    this.contentState.stateRender.forgetFailedImages()
    this.contentState.importMarkdown(newMarkdown)
    this.contentState.importCursor(cursor && isValid)
    // Where to start drawing: what the caller picks, the caret's block in mind (both have to be on the page at once).
    let draw = null
    if (progressive && typeof progressive.pick === 'function') {
      const { blocks } = this.contentState
      let cursorIndex = -1
      try {
        const start = this.contentState.cursor && this.contentState.getBlock(this.contentState.cursor.start.key)
        const top = start && this.contentState.findOutMostBlock(start)
        cursorIndex = top ? blocks.indexOf(top) : -1
      } catch (err) {
        console.log(err)
      }
      const center = progressive.pick(blocks, cursorIndex)
      // The caret may be far from it (the reader scrolled without clicking): it goes on the page with its block.
      if (center >= 0) draw = { center, done: progressive.done }
    }
    // A whole new document: the one on screen has nothing in common with it, so throw it away rather than
    // diff against it (see StateRender.render).
    this.contentState.render(isRenderCursor, false, true, later, draw)
    if (!draw && progressive && progressive.done) setTimeout(() => progressive.done(), 0)
    if (!later) {
      setTimeout(() => {
        this.dispatchLoadChange()
      }, 0)
      return
    }
    this.placeLoadCursor(afterCursor)
  }

  /** Part of the document is still to be drawn (setMarkdown's progressive). */
  get renderPending() {
    return !!this.contentState.stateRender.progressive
  }

  /**
   * Runs `then` in the first task after the frame now coming is painted: before the first slice of a document drawn a
   * part at a time (that slice was queued first, and held a task queued now back by a slice's worth, ~200 ms), else
   * as the next task.
   */
  afterThisFrame(then) {
    const state = this.contentState.stateRender.progressive
    if (state && state.slices === 0) (state.beforeFirstSlice || (state.beforeFirstSlice = [])).push(then)
    else setTimeout(then, 0)
  }

  /** Draws the rest of a document drawn a part at a time, now. */
  completeRender() {
    this.contentState.stateRender.completeRender()
  }

  /** Stops drawing the rest of the document (it is being replaced or put away). */
  cancelProgressiveRender() {
    this.contentState.stateRender.cancelProgressive()
  }

  // The second half of a load shown with afterCursor (setMarkdown, showDocument): the caret, then the page's part,
  // then the report, in the next frame.
  placeLoadCursor(afterCursor) {
    // The caret this load decided on. If the reader put it somewhere else in between (a click on the new
    // document), theirs stays, as it did when the click could only be handled after the load.
    const loadCursor = this.contentState.cursor
    const step = () => {
      this.cancelLoadCursor()
      this.loadCursorStep = null
      try {
        if (this.contentState.cursor === loadCursor) this.contentState.setCursor()
      } catch (err) {
        console.log(err)
      }
      try {
        afterCursor()
      } catch (err) {
        console.log(err)
      }
      // After the caret is placed: the report reads it from the page's selection.
      setTimeout(() => {
        this.dispatchLoadChange()
      }, 0)
    }
    // A frame, so the scroll position is put back before the new document is first painted. A page that is
    // not shown gets no frames; it takes the next task instead.
    this.loadCursorStep = step
    if (document.hidden) {
      this.loadCursorTimer = setTimeout(step, 0)
    } else {
      this.loadCursorFrame = requestAnimationFrame(step)
    }
  }

  /**
   * The second half of a load (placeLoadCursor) now rather than in the next frame: the reader is about to edit the new
   * document, and the edit must come after the load is placed and reported, not be taken for part of it.
   */
  finishLoadNow() {
    const step = this.loadCursorStep
    if (step && this.loadCursorPending) step()
  }

  /**
   * Takes the document shown out of the editor whole - its blocks, its caret and its root element with everything in
   * it - for showDocument to put back later instead of parsing and drawing its text again (the page keeps the last
   * long documents a tab switch left, components/Muya/index.tsx). The editor gets an empty root of the same kind; the
   * caller shows another document in it at once. Swapping the root is one removal and one insertion for the browser,
   * as cheap as emptying it: taking the blocks out of it one by one cost half as much again on a long document.
   */
  takeDocument() {
    const { contentState } = this
    const { stateRender } = contentState
    const root = stateRender.container
    // Put away half drawn (drawn a part at a time): how far it got goes with it, and showDocument carries on.
    const progressive = stateRender.suspendProgressive()
    // The room it keeps for its rest goes with it (roomStyle.js keeps it by root), not to the next document's root.
    const empty = root.cloneNode(false)
    root.replaceWith(empty)
    stateRender.setContainer(empty)
    this.eventCenter.dispatch('rootChange', empty)
    return { blocks: contentState.blocks, cursor: contentState.cursor, root, progressive }
  }

  /** Whether a root taken out by takeDocument is the same element as the one shown, but for what it holds. */
  canShowDocument(kept) {
    // The room a half-drawn document keeps for its rest (StateRender.estimateRest) is not on the root (roomStyle.js).
    return kept.root.cloneNode(false).isEqualNode(this.contentState.stateRender.container.cloneNode(false))
  }

  /**
   * Shows a document taken out by takeDocument, as setMarkdown with afterCursor shows a newly built one: the elements
   * go in now, the caret, afterCursor and the report follow in the next frame. The caller has made sure the document
   * is drawn as a new build of its text would draw it now (the same text, caret and settings).
   */
  showDocument(kept, afterCursor) {
    this.cancelLoadCursor()
    const { contentState } = this
    const { stateRender } = contentState
    contentState.blocks = kept.blocks
    contentState.blockCache = null
    contentState.cursor = kept.cursor
    stateRender.collectLabels(kept.blocks)
    contentState.setNextRenderRange()
    stateRender.cancelProgressive()
    stateRender.container.replaceWith(kept.root)
    stateRender.setContainer(kept.root)
    this.eventCenter.dispatch('rootChange', kept.root)
    stateRender.codeCache.clear()
    // Put away half drawn: the rest is drawn from where it stopped (the caret waits for its block as on a load).
    stateRender.resumeProgressive(kept.progressive)
    // As render does for a whole new document whose caret comes later (contentState.render, cursorLater).
    const sel = document.getSelection()
    if (sel && sel.rangeCount && this.container.contains(sel.anchorNode)) sel.removeAllRanges()
    contentState.postRender()
    this.placeLoadCursor(afterCursor)
  }

  /** Whether a load's caret is still to be placed (setMarkdown with afterCursor). */
  get loadCursorPending() {
    return !!(this.loadCursorFrame || this.loadCursorTimer)
  }

  cancelLoadCursor() {
    this.loadCursorStep = null
    if (this.loadCursorFrame) cancelAnimationFrame(this.loadCursorFrame)
    clearTimeout(this.loadCursorTimer)
    this.loadCursorFrame = 0
    this.loadCursorTimer = 0
  }

  /** The keys of the top-level blocks shown now that differ from oldBlocks (what an automation edit changed). */
  changedBlockKeys(oldBlocks) {
    const blocks = this.contentState.blocks
    const { head, tail } = unchangedEnds(oldBlocks, blocks)
    // Between the first change and the last, a block written as one of the old blocks there was (the same signature)
    // did not change: two edits far apart had every block between them highlighted.
    const before = new Map()
    for (const block of oldBlocks.slice(head, oldBlocks.length - tail)) {
      const signature = blockSignature(block)
      before.set(signature, (before.get(signature) || 0) + 1)
    }
    return blocks.slice(head, blocks.length - tail).filter(block => {
      const signature = blockSignature(block)
      const left = before.get(signature)
      if (left) {
        before.set(signature, left - 1)
        return false
      }
      return true
    }).map(block => block.key)
  }

  /**
   * Where an automation edit happened, for reveal: "change": the key of the first changed top-level block, or after a
   * pure deletion the block now in its place (the last block when the deletion was at the end); null when empty.
   */
  changeAnchorKey(oldBlocks) {
    const blocks = this.contentState.blocks
    if (!blocks.length) return null
    const { head } = unchangedEnds(oldBlocks, blocks)
    return blocks[Math.min(head, blocks.length - 1)].key
  }

  /**
   * An automation edit of the document shown (docs/automation-api-spec.md, section 2.2). The new text is parsed as a
   * whole, but the top-level blocks that did not change keep their objects and their DOM: the reader's cursor, the
   * scroll position and whatever is drawn there stay, and only the changed blocks are rendered. Returns false and
   * changes nothing when that cannot be shown to give the state setMarkdown would: the cursor is in a changed
   * block, reference definitions changed (they change how other blocks render), or the assembled blocks do not
   * export exactly what the whole new document exports. The caller then uses setMarkdown.
   */
  replaceMarkdownLocally(markdown) {
    const { contentState } = this
    const { stateRender } = contentState
    const oldBlocks = contentState.blocks
    const newBlocks = contentState.markdownToState(markdown)
    const { head, tail } = unchangedEnds(oldBlocks, newBlocks)
    if (head === 0 && tail === 0) return false

    const removed = oldBlocks.slice(head, oldBlocks.length - tail)
    const inserted = newBlocks.slice(head, newBlocks.length - tail)
    const kept = block => !removed.includes(block)
    const { start, end } = contentState.cursor || {}
    const outMost = key => {
      const block = key && contentState.getBlock(key)
      return block ? contentState.findOutMostBlock(block) : null
    }
    const startBlock = outMost(start && start.key)
    const endBlock = outMost(end && end.key)
    if (!startBlock || !endBlock || !kept(startBlock) || !kept(endBlock)) return false

    const labelsOf = blocks => {
      stateRender.collectLabels(blocks)
      return JSON.stringify([...stateRender.labels.entries()])
    }
    const oldLabels = labelsOf(oldBlocks)
    const newLabels = labelsOf(newBlocks)
    if (oldLabels !== newLabels) {
      stateRender.collectLabels(oldBlocks)
      return false
    }

    const assembled = [...oldBlocks.slice(0, head), ...inserted, ...oldBlocks.slice(oldBlocks.length - tail)]
    const link = blocks => blocks.forEach((block, i) => {
      block.preSibling = i > 0 ? blocks[i - 1].key : null
      block.nextSibling = i < blocks.length - 1 ? blocks[i + 1].key : null
    })
    const exportOf = blocks => {
      const { isGitlabCompatibilityEnabled, listIndentation } = contentState
      return new ExportMarkdown(blocks, listIndentation, isGitlabCompatibilityEnabled, { alignTableColumns: this.options.tableAlignColumns !== false, tableColumnWidths: !!this.options.tableColumnWidths }).generate()
    }
    link(assembled)
    // The same blocks as a new parse, not only the same text written out: an empty paragraph the old blocks kept (Enter
    // at the end, then the text put back by a reject) writes out as nothing, and came out as an extra line break at the
    // next edit (Ctrl+B in review-matrix.js).
    if (assembled.length !== newBlocks.length || exportOf(assembled) !== exportOf(newBlocks)) {
      link(oldBlocks)
      stateRender.collectLabels(oldBlocks)
      return false
    }

    contentState.blocks = assembled
    contentState.blockCache = null
    stateRender.collectLabels(assembled)
    const { matches } = contentState.searchMatches
    stateRender.replaceBlocks(removed.map(b => b.key), inserted, tail > 0 ? assembled[assembled.length - tail].key : null,
      contentState.getActiveBlocks(), matches)
    contentState.postRender()
    setTimeout(() => {
      this.dispatchLoadChange()
    }, 0)
    return true
  }

  /**
   * An undo or a redo (the whole text from the host's history, and its caret) put into the document shown as an edit:
   * the top-level blocks it did not change keep their objects and their DOM, only the changed ones are drawn, the caret
   * goes where it says. As a new document, a long one was drawn anew a part at a time - the page changing under the
   * reader for most of a second, what is drawn from the text (folds, pictures) coming in part by part and the text
   * moving with them (the user: "Ctrl+Y / Ctrl+Z make the page jump"). Returns false and changes nothing when that
   * cannot be shown to give what setMarkdown would (as replaceMarkdownLocally: references changed, the assembled blocks
   * not the new text's), when no caret is given, or while a document is still being drawn or placed; the caller then
   * uses setMarkdown.
   */
  setMarkdownInPlace(markdown, cursor) {
    const { contentState } = this
    const { stateRender } = contentState
    if (stateRender.progressive || this.loadCursorPending || !stateRender.container) return false
    if (!cursor || !cursor.anchor || !cursor.focus) return false
    let marked = null
    try {
      const info = contentState.addCursorToMarkdown(markdown, cursor)
      if (info.isValid) marked = info.markdown
    } catch (err) {
      console.log(err)
    }
    if (marked === null) return false
    const oldBlocks = contentState.blocks
    const oldCursor = contentState.currentCursor
    const oldPrev = contentState.prevCursor
    // The caret's marks taken out of the new blocks' text (importCursor), and where they were.
    const newBlocks = contentState.markdownToState(marked)
    contentState.blocks = newBlocks
    contentState.blockCache = null
    contentState.importCursor(true)
    const found = contentState.currentCursor !== oldCursor ? contentState.currentCursor : null
    contentState.blocks = oldBlocks
    contentState.blockCache = null
    contentState.currentCursor = oldCursor
    contentState.prevCursor = oldPrev
    if (!found || !found.anchor || !found.focus) return false

    const { head, tail } = unchangedEnds(oldBlocks, newBlocks)
    if (head === 0 && tail === 0) return false
    const removed = oldBlocks.slice(head, oldBlocks.length - tail)
    const inserted = newBlocks.slice(head, newBlocks.length - tail)
    // The caret in a block kept: the old block at the same place (same signature, so the same shape and text).
    const pathOf = (blocks, key) => {
      for (let i = 0; i < blocks.length; i++) {
        if (blocks[i].key === key) return [i]
        const rest = blocks[i].children && blocks[i].children.length ? pathOf(blocks[i].children, key) : null
        if (rest) return [i, ...rest]
      }
      return null
    }
    const mapEnd = end => {
      const path = pathOf(newBlocks, end.key)
      if (!path) return null
      const top = path[0]
      if (top >= head && top < newBlocks.length - tail) return { key: end.key, offset: end.offset }
      let block = oldBlocks[top < head ? top : top - (newBlocks.length - oldBlocks.length)]
      for (const i of path.slice(1)) block = block && block.children ? block.children[i] : null
      return block ? { key: block.key, offset: end.offset } : null
    }
    const anchor = mapEnd(found.anchor)
    const focus = mapEnd(found.focus)
    if (!anchor || !focus) return false

    const labelsOf = blocks => {
      stateRender.collectLabels(blocks)
      return JSON.stringify([...stateRender.labels.entries()])
    }
    const oldLabels = labelsOf(oldBlocks)
    const newLabels = labelsOf(newBlocks)
    if (oldLabels !== newLabels) {
      stateRender.collectLabels(oldBlocks)
      return false
    }
    const assembled = [...oldBlocks.slice(0, head), ...inserted, ...oldBlocks.slice(oldBlocks.length - tail)]
    const link = blocks => blocks.forEach((block, i) => {
      block.preSibling = i > 0 ? blocks[i - 1].key : null
      block.nextSibling = i < blocks.length - 1 ? blocks[i + 1].key : null
    })
    const exportOf = blocks => {
      const { isGitlabCompatibilityEnabled, listIndentation } = contentState
      return new ExportMarkdown(blocks, listIndentation, isGitlabCompatibilityEnabled, { alignTableColumns: this.options.tableAlignColumns !== false, tableColumnWidths: !!this.options.tableColumnWidths }).generate()
    }
    link(assembled)
    const exported = exportOf(newBlocks)
    if (assembled.length !== newBlocks.length || exportOf(assembled) !== exported) {
      link(oldBlocks)
      stateRender.collectLabels(oldBlocks)
      return false
    }
    // What getMarkdown gives now, for the caller (taken once, right after this): the whole document written out again
    // was 30-40 ms of an undo in 300,000 characters (undo-render-check.js).
    this.inPlaceMarkdown = exported

    contentState.blocks = assembled
    contentState.blockCache = null
    stateRender.collectLabels(assembled)
    contentState.cursor = { anchor, focus }
    const { matches } = contentState.searchMatches
    stateRender.replaceBlocks(removed.map(b => b.key), inserted, tail > 0 ? assembled[assembled.length - tail].key : null,
      contentState.getActiveBlocks(), matches)
    // The kept blocks that showed the caret before, or show it now (the active block, its marks), drawn again.
    const tops = new Set()
    for (const c of [oldCursor, contentState.cursor]) {
      for (const end of c ? [c.start, c.end, c.anchor, c.focus] : []) {
        const block = end && contentState.getBlock(end.key)
        const top = block && contentState.findOutMostBlock(block)
        if (top && !inserted.includes(top)) tops.add(top)
      }
    }
    stateRender.redrawNow([...tops])
    contentState.setNextRenderRange()
    contentState.setCursor()
    contentState.postRender()
    setTimeout(() => {
      this.dispatchLoadChange()
    }, 0)
    return true
  }

  setCursor(cursor) {
    try {
      const markdown = this.getMarkdown()
      const isRenderCursor = true
      this.setMarkdown(markdown, cursor, isRenderCursor)
      return true
    } catch (err) {
      console.log(err)
      return false
    }
  }

  createTable(tableChecker) {
    return this.contentState.createTable(tableChecker)
  }

  getSelection() {
    return this.contentState.selectionChange()
  }

  setFocusMode(bool) {
    const { container } = this
    if (bool) {
      if (!container.classList.contains(CLASS_OR_ID.AG_FOCUS_MODE))
        container.classList.add(CLASS_OR_ID.AG_FOCUS_MODE)
    } else {
      container.classList.remove(CLASS_OR_ID.AG_FOCUS_MODE)
    }
    this.options.focusMode = bool
  }

  setFont({ fontSize, lineHeight }) {
    if (fontSize) {
      this.options.fontSize = parseInt(fontSize, 10)
    }
    if (lineHeight) {
      this.options.lineHeight = lineHeight
    }
    this.renderStyle()
  }

  setTextDirection(textDirection) {
    this.options.textDirection = textDirection === 'ltr' || textDirection === 'rtl' ? textDirection : 'auto'
    this.renderStyle()
  }

  /**
   * The redraw after a style setting (font, line height, direction). render(false) blurs the editor, which is right
   * when nobody is typing into it and wrong when the reader is: the caret stayed on screen and the keys went nowhere
   * until a click (a setting changed from another window or through the automation API). A focused editor is redrawn
   * with its cursor put back instead.
   */
  renderStyle() {
    this.contentState.render(document.activeElement === this.container)
  }

  setTabSize(tabSize) {
    if (!tabSize || typeof tabSize !== 'number') {
      tabSize = 4
    } else if (tabSize < 1) {
      tabSize = 1
    } else if (tabSize > 4) {
      tabSize = 4
    }
    this.contentState.tabSize = tabSize
  }

  setListIndentation(listIndentation) {
    if (typeof listIndentation === 'number') {
      if (listIndentation < 1 || listIndentation > 4) {
        listIndentation = 1
      }
    } else if (listIndentation !== 'dfm') {
      listIndentation = 1
    }
    this.contentState.listIndentation = listIndentation
  }

  updateParagraph(type) {
    this.contentState.updateParagraph(type)
  }

  duplicate() {
    this.contentState.duplicate()
  }

  deleteParagraph() {
    this.contentState.deleteParagraph()
  }

  insertParagraph(location/* before or after */, text = '', outMost = false) {
    this.contentState.insertParagraph(location, text, outMost)
  }

  editTable(data) {
    this.contentState.editTable(data)
  }

  hasFocus() {
    return document.activeElement === this.container
  }

  // options: as HTMLElement.focus's ({ preventScroll }).
  focus(options) {
    this.contentState.setCursor()
    this.container.focus(options)
  }

  blur(isRemoveAllRange = false, unSelect = false) {
    if (isRemoveAllRange) {
      const selection = document.getSelection()
      selection.removeAllRanges()
    }

    if (unSelect) {
      this.contentState.selectedImage = null
      this.contentState.selectedTableCells = null
    }

    this.hideAllFloatTools()
    this.container.blur()
  }

  // 'pending' when the press only kept the format for the text typed next (the caret alone): the text is unchanged,
  // only the buttons' state is told.
  format(type) {
    const done = this.contentState.format(type)
    if (done === 'pending') {
      this.dispatchSelectionFormats()
      return done
    }
    // Told as an edit typed is: a format comes from the host (a menu, a shortcut) with no input event, and the host
    // kept the text from before it - a save at once lost the bold.
    this.dispatchChange()
    return done
  }

  insertImage(imageInfo) {
    this.contentState.insertImage(imageInfo)
  }

  insertImages(images, afterKey) {
    this.contentState.insertImages(images, afterKey)
  }

  /**
   * onDrawn: called once a match chosen that was not drawn yet is drawn (a moment after the typing stops, see
   * ContentState.renderSearch).
   * @param {string} value
   * @param {any} opt
   * @param {(() => void) | null} [onDrawn]
   */
  search(value, opt, onDrawn = null) {
    const { selectHighlight } = opt
    const before = this.contentState.searchKeys()
    this.contentState.search(value, opt)
    // Only the blocks whose marks or caret changed are drawn again (ContentState.renderSearch).
    this.contentState.renderSearch(before, !!selectHighlight, onDrawn)
    return this.contentState.searchMatches
  }

  replace(value, opt) {
    const { contentState } = this
    const single = !opt || opt.isSingle !== false
    if (!single) {
      contentState.replace(value, opt)
      contentState.render(false)
      this.dispatchChange()
      return contentState.searchMatches
    }
    // Replace one: only the blocks whose text or marks changed are drawn again - the one replaced in, and those of the
    // match chosen before and after - not the whole document (100k characters: about half a second for one replace, the
    // performance review's P4; find-code-check.js).
    const marks = () => {
      const { matches, index } = contentState.searchMatches
      const byKey = new Map()
      matches.forEach((m, i) => byKey.set(m.key, (byKey.get(m.key) || '') + `${m.start}-${m.end}${i === index ? '*' : ''},`))
      return byKey
    }
    const { matches, index } = contentState.searchMatches
    const replaced = matches[index]
    const before = marks()
    const was = contentState.searchKeys()
    contentState.replace(value, opt)
    const after = marks()
    const changed = new Set(was.urgent)
    if (replaced) changed.add(replaced.key)
    for (const [key, sig] of before) if (after.get(key) !== sig) changed.add(key)
    for (const [key, sig] of after) if (before.get(key) !== sig) changed.add(key)
    // A reference definition may be what changed (the labels links and pictures anywhere are drawn with): then the whole
    // document is drawn again, as before.
    const { stateRender } = contentState
    const labelsOf = () => JSON.stringify([...stateRender.labels])
    const labels = labelsOf()
    stateRender.collectLabels(contentState.blocks)
    if (labelsOf() !== labels) contentState.render(false)
    else contentState.renderSearch({ keys: new Set(), urgent: [...changed] }, false, null, true, true)
    this.dispatchChange()
    return contentState.searchMatches
  }

  find(action/* pre or next */) {
    const before = this.contentState.searchKeys()
    this.contentState.find(action)
    this.contentState.renderSearch(before, false, null, true, true)
    return this.contentState.searchMatches
  }

  /**
   * Match `index` of the last search chosen (the find bar's results list), as a step to it (find) goes there - its block
   * drawn first where a long document is not drawn there yet (ContentState.renderSearch) - and, with `select`, its text
   * selected (not in reading mode, which has no caret).
   */
  selectMatch(index, select = true) {
    const { contentState } = this
    const { matches } = contentState.searchMatches
    if (!(index >= 0 && index < matches.length)) return contentState.searchMatches
    const before = contentState.searchKeys()
    contentState.searchMatches.index = index
    contentState.setCursorToHighlight()
    contentState.renderSearch(before, select, null, true, true)
    return contentState.searchMatches
  }

  /**
   * The last search's matches found again after an edit (ContentState.refreshSearch), the caret left where it is; only
   * the blocks whose marks changed are drawn again. False when there is no search.
   */
  refreshSearch() {
    const { contentState } = this
    const changed = contentState.refreshSearch()
    if (!changed) return false
    if (!changed.size) return true
    let caretTop = null
    try {
      const { start } = contentState.cursor || {}
      caretTop = start ? contentState.findOutMostBlock(contentState.getBlock(start.key)) : null
    } catch (err) {
      caretTop = null
    }
    const tops = new Set()
    for (const key of changed) {
      const block = contentState.getBlock(key)
      if (block) tops.add(contentState.findOutMostBlock(block))
    }
    const { matches, index } = contentState.searchMatches
    matches.forEach((m, i) => { m.active = i === index })
    contentState.stateRender.redrawBlocks([...tops])
    // The caret's block drawn again loses the selection on the page: put back where the model has it.
    if (caretTop && tops.has(caretTop) && !this.options.readOnly && this.container.contains(document.activeElement)) contentState.setCursor()
    contentState.postRender()
    return true
  }

  /** The leaf blocks with their text, in document order: what review mode finds in the Markdown (services/reviewMap.ts). */
  reviewLeaves() {
    const leaves = []
    // With the blocks it is in, outermost first (where a deleted block is drawn: among the blocks of its own kind).
    const walk = (blocks, path) => {
      for (const block of blocks) {
        if (block.children && block.children.length) walk(block.children, [...path, { key: block.key, type: block.type, functionType: block.functionType }])
        else if (typeof block.text === 'string') leaves.push({ key: block.key, text: block.text, path })
      }
    }
    walk(this.contentState.blocks, [])
    return leaves
  }

  /**
   * Review mode's marks by leaf key (parser/render/review.js; null: none): the top-level blocks whose marks changed are
   * drawn again, as refreshSearch does for a search's, with the caret put back where the model has it.
   */
  setReviewMarks(marks) {
    const { contentState } = this
    const { stateRender } = contentState
    const before = stateRender.reviewMarks || new Map()
    const after = marks || new Map()
    stateRender.reviewMarks = marks && marks.size ? marks : null
    const changed = new Set()
    for (const [key, value] of after) if (JSON.stringify(value) !== JSON.stringify(before.get(key))) changed.add(key)
    for (const key of before.keys()) if (!after.has(key)) changed.add(key)
    if (!changed.size) return
    // Only the lines whose marks changed are drawn again, not the top-level blocks they are in: a key typed in an item of a
    // long list drew the whole list again, and put the caret back in it - the page laid out whole at each key (the user,
    // 2026-11-24, hp88: typing lagged with the marks shown; 75 ms a key against 34 with them off on their document).
    let caretLine = null
    try {
      const { start } = contentState.cursor || {}
      caretLine = start ? contentState.getBlock(start.key) : null
    } catch (err) {
      caretLine = null
    }
    const lines = new Set()
    for (const key of changed) {
      const block = contentState.getBlock(key)
      if (block) lines.add(block)
    }
    if (!lines.size) return
    stateRender.redrawBlocks([...lines], caretLine && lines.has(caretLine) ? [caretLine] : [])
    if (caretLine && lines.has(caretLine) && !this.options.readOnly && this.container.contains(document.activeElement)) contentState.setCursor()
  }

  /**
   * The caret's leaf and place in it (the start of a selection), or null: from the page's selection where it is in the
   * editor - the model's caret is brought up to date only by Muya's own handlers, a moment later, and the buttons and
   * keys of a revision acted on the one the caret was in before (the user, 2026-11-06).
   */
  reviewCaret() {
    try {
      const sel = document.getSelection()
      if (sel && sel.rangeCount && this.container.contains(sel.anchorNode)) {
        // Read, never written: called at every selection change in review mode, it put a drag's selection right while its
        // end was between a table's cells - the selection collapsed under the mouse, as if the button had been let go.
        const { start } = selection.getCursorRange({ fix: false }) || {}
        if (start && start.key) return { key: start.key, offset: start.offset }
      }
    } catch (err) {
      console.log(err)
    }
    const { start } = this.contentState.cursor || {}
    return start && start.key ? { key: start.key, offset: start.offset } : null
  }

  /**
   * The page's selection in the editor as two leaf places (start and end), or null when there is none or it is only a
   * caret: review mode's accept and reject in a selection (the user's 90, 2026-12-24). Read, never written (reviewCaret).
   */
  reviewSelection() {
    try {
      const sel = document.getSelection()
      if (!sel || !sel.rangeCount || sel.isCollapsed || !this.container.contains(sel.anchorNode)) return null
      const { start, end } = selection.getCursorRange({ fix: false }) || {}
      if (!start || !end || !start.key || !end.key) return null
      if (start.key === end.key && start.offset === end.offset) return null
      return { start: { key: start.key, offset: start.offset }, end: { key: end.key, offset: end.offset } }
    } catch (err) {
      console.log(err)
      return null
    }
  }

  /** The caret put at a place in a leaf, and its block brought into view (review mode's next and previous). */
  setReviewCaret(key, offset) {
    const { contentState } = this
    const block = contentState.getBlock(key)
    if (!block) return
    const top = contentState.findOutMostBlock(block)
    const state = contentState.stateRender.progressive
    const index = contentState.blocks.indexOf(top)
    if (state && index >= 0 && (index < state.lo || index >= state.hi)) contentState.stateRender.jumpProgressive(index)
    if (!this.options.readOnly) {
      contentState.cursor = { start: { key, offset }, end: { key, offset } }
      contentState.setCursor()
    }
    const element = document.getElementById(key)
    if (element) {
      const rect = element.getBoundingClientRect()
      if (rect.top < 0 || rect.bottom > window.innerHeight) window.scrollBy(0, rect.top - window.innerHeight / 3)
    }
    // (Reading mode has no caret to report: it threw "expected cursor but cursor is null".)
    if (!this.options.readOnly) this.dispatchSelectionChange()
  }

  /**
   * Ctrl+End or Ctrl+Home (`end` false) while a document is drawn a part at a time and that end of it is not drawn yet:
   * the caret goes there and the drawing starts again from there (StateRender.jumpProgressive), rather than the whole
   * document being drawn first (LT01, a 1.5 MB document of raw HTML: 7 s on w10). False where the browser can do it as
   * usual (all drawn, or that end drawn already).
   */
  goToEdge(end) {
    const { contentState } = this
    const { stateRender, blocks } = contentState
    const state = stateRender.progressive
    if (!state || !blocks.length) return false
    const index = end ? blocks.length - 1 : 0
    if (index >= state.lo && index < state.hi) return false
    const leaf = end ? contentState.lastInDescendant(blocks[index]) : contentState.firstInDescendant(blocks[index])
    const readOnly = !!this.options.readOnly
    if (!readOnly && leaf) {
      const offset = end ? (leaf.text || '').length : 0
      contentState.cursor = { start: { key: leaf.key, offset }, end: { key: leaf.key, offset } }
    }
    stateRender.jumpProgressive(index)
    if (!readOnly && leaf) contentState.setCursor()
    const scroller = document.scrollingElement || document.documentElement
    window.scrollTo(0, end ? scroller.scrollHeight : 0)
    return true
  }

  // The caret to the first or last place of the document, and that end in view (the "document start/end" shortcuts; the
  // browser's own Ctrl+Home/End is not used, so the keys can be changed).
  moveToEdge(end) {
    const { contentState } = this
    const { blocks } = contentState
    if (!blocks.length) return
    if (this.goToEdge(end)) return
    const leaf = end ? contentState.lastInDescendant(blocks[blocks.length - 1]) : contentState.firstInDescendant(blocks[0])
    if (!this.options.readOnly && leaf) {
      const offset = end ? (leaf.text || '').length : 0
      contentState.cursor = { start: { key: leaf.key, offset }, end: { key: leaf.key, offset } }
      contentState.setCursor()
    }
    const scroller = document.scrollingElement || document.documentElement
    window.scrollTo(0, end ? scroller.scrollHeight : 0)
  }

  on(event, listener) {
    this.eventCenter.subscribe(event, listener)
    return () => this.off(event, listener)
  }

  off(event, listener) {
    this.eventCenter.unsubscribe(event, listener)
  }

  once(event, listener) {
    this.eventCenter.subscribeOnce(event, listener)
  }

  /**
   * The pictures drawn failed on the page tried again in the background (a document loaded with the same text is not
   * drawn again, nor is anything when the window gets the focus back): only when one loads now - its file has come
   * since - are the blocks with a picture drawn failed drawn again, which draws it. Nothing on the page changes otherwise
   * (a long document being read and drawn: JT03). At most once a second for each address (StateRender.retryFailedImages).
   */
  retryFailedImages() {
    const { contentState } = this
    const { stateRender } = contentState
    return stateRender.retryFailedImages(() => {
      // The document's own element (#ag-editor-id), whose children are the top-level blocks.
      const root = stateRender.container
      if (!root) return
      const tops = new Set()
      for (const element of root.querySelectorAll('.ag-image-fail')) {
        let top = element
        while (top && top.parentElement !== root) top = top.parentElement
        const block = top && top.id ? contentState.getBlock(top.id) : null
        if (block) tops.add(block)
      }
      if (!tops.size) return
      let caretTop = null
      try {
        caretTop = contentState.cursor && contentState.findOutMostBlock(contentState.getBlock(contentState.cursor.start.key))
      } catch (err) {
        caretTop = null
      }
      stateRender.redrawNow([...tops])
      if (caretTop && tops.has(caretTop) && root.contains(document.activeElement)) contentState.setCursor()
    })
  }

  invalidateImageCache() {
    // Pictures are to be loaded again: a document kept out of the editor still shows the old ones.
    this.imageEpoch = (this.imageEpoch || 0) + 1
    this.contentState.stateRender.invalidateImageCache()
    this.contentState.render(true)
  }

  // inSteps: Settings > Editor > Select all in steps (the paragraph, then each block around it, then the document).
  selectAll(inSteps = false) {
    if (!this.hasFocus() && !this.contentState.selectedTableCells) {
      return
    }
    this.contentState.selectAll(inSteps)
    // A table selected as cells has no text selection (selectTable blurs): reported as one, the change threw.
    if (this.contentState.selectedTableCells) return
    this.dispatchSelectionChange()
    this.dispatchSelectionFormats()
  }

  delete() {
    this.contentState.cutHandler()
  }

  /**
   * Get all images' src from the given markdown.
   * @param {string} markdown you want to extract images from this markdown.
   */
  extractImages(markdown = this.markdown) {
    return this.contentState.extractImages(markdown)
  }

  setOptions(options, needRender = false) {
    Object.assign(this.options, options)
    if (needRender) {
      this.contentState.render(false, true)
    }

    // Set quick insert hint visibility
    const hideQuickInsertHint = options.hideQuickInsertHint
    if (typeof hideQuickInsertHint !== 'undefined') {
      const hasClass = this.container.classList.contains('ag-show-quick-insert-hint')
      if (hideQuickInsertHint && hasClass) {
        this.container.classList.remove('ag-show-quick-insert-hint')
      } else if (!hideQuickInsertHint && !hasClass) {
        this.container.classList.add('ag-show-quick-insert-hint')
      }
    }

    // Set spellcheck container attribute
    const spellcheckEnabled = options.spellcheckEnabled
    if (typeof spellcheckEnabled !== 'undefined') {
      this.container.setAttribute('spellcheck', !!spellcheckEnabled)
    }

    if (options.bulletListMarker) {
      this.contentState.turndownConfig.bulletListMarker = options.bulletListMarker
    }
  }

  hideAllFloatTools() {
    return this.keyboard.hideAllFloatTools()
  }

  /**
   * Replace the word range with the given replacement.
   *
   * @param {*} line A line block reference of the line that contains the word to
   *                 replace - must be a valid reference!
   * @param {*} wordCursor The range of the word to replace (line: "abc >foo< abc"
   *                       whereas `>`/`<` is start and end of `wordCursor`). This
   *                       range is replaced by `replacement`.
   * @param {string} replacement The replacement.
   * @param {boolean} setCursor Shoud we update the editor cursor?
   */
  replaceWordInline(line, wordCursor, replacement, setCursor = false) {
    this.contentState.replaceWordInline(line, wordCursor, replacement, setCursor)
  }

  destroy() {
    clearTimeout(this.wordCountTimer)
    this.cancelLoadCursor()
    // this.quickInsert.destroy()
    // this.tablePicker.destroy()
    this.contentState.clear()
    // The height predictor's page watchers and font listener (the audit of 2026-11-24, P05).
    this.contentState.stateRender?.heights?.destroy()
    this.codePicker.destroy()
    this.emojiPicker.destroy()
    this.eventCenter.detachAllDomEvents()
    this.listDrag.destroy()
    this.frontMenu.destroy()
    this.imageSelector.destroy()
    this.imageToolbar.destroy()
    this.tableBarTools.destroy()
    // Every other floating tool a plugin made: the footnote tool was left, one more each switch to source mode and back
    // with the editor's state held by it (160,000 characters, five switches: 16.6 MB to 35.5 MB - the audit's P04).
    // quickInsert and tablePicker stay as they were (their destroy is not called above either).
    const done = new Set(['codePicker', 'emojiPicker', 'listDrag', 'frontMenu', 'imageSelector', 'imageToolbar', 'tableBarTools', 'quickInsert', 'tablePicker'])
    for (const { plugin } of Muya.plugins) {
      const name = plugin.pluginName
      if (done.has(name) || typeof this[name]?.destroy !== 'function') continue
      try {
        this[name].destroy()
      } catch (e) {
        console.warn(`muya: destroying ${name}`, e)
      }
    }
    this.isDestroyed = true
  }
}

/**
  * [ensureContainerDiv ensure container element is div]
  */
function getContainer(originContainer, options) {
  const { hideQuickInsertHint, spellcheckEnabled } = options
  const container = document.createElement('div')
  const rootDom = document.createElement('div')
  const attrs = originContainer.attributes
  // copy attrs from origin container to new div element
  Array.from(attrs).forEach(attr => {
    container.setAttribute(attr.name, attr.value)
  })

  if (!hideQuickInsertHint) {
    container.classList.add('ag-show-quick-insert-hint')
  }

  container.setAttribute('contenteditable', true)
  container.setAttribute('autocorrect', false)
  container.setAttribute('autocomplete', 'off')
  // NOTE: The browser is not able to correct misspelled words words without
  // a custom implementation like in MarkText.
  container.setAttribute('spellcheck', !!spellcheckEnabled)
  container.appendChild(rootDom)
  originContainer.replaceWith(container)
  return container
}

export default Muya

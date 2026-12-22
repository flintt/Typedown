// Alt+Up / Alt+Down in the visual editor (the user, 2026-12-22), as source mode's Alt+Up/Down moves lines (F12): the block
// the caret is in goes one place up or down, past its neighbour. Shift+Alt+Up/Down copies it above or below, as source
// mode copies lines. What a block is here:
// - in a list, the item the caret is in (the innermost), with what is nested in it, among the items of its own list - it
//   never leaves the list: at the first or last item nothing happens;
// - anywhere else the top-level block: a paragraph, a heading, a table, a code block (its text too: the whole block, not
//   a line of it), a math or HTML block, a quotation (with what is in it, a list item in it apart), a rule. The front
//   matter never moves, and nothing moves above it;
// - with a selection over several blocks of one parent (or, failing that, several top-level blocks), all of them.
// The blocks themselves move (their keys stay, so the caret stays where it was in the text); the blocks around them are
// drawn again, not the document, and the host told once - one change, one undo. A done item hidden (Hide Done Items) is
// gone past, as the arrows go past it.

const isFrontMatter = block => !!block && block.type === 'pre' && block.functionType === 'frontmatter'

const blockMoveCtrl = ContentState => {
  // The unit a text block moves with: its innermost list item, else its top-level block.
  ContentState.prototype.blockMoveUnit = function (block) {
    for (let b = block; b; b = this.getParent(b)) {
      if (b.type === 'li') return b
    }
    return this.findOutMostBlock(block)
  }

  // The blocks the caret or the selection is in, in order, siblings of one parent; none when there is no caret.
  ContentState.prototype.blockMoveRun = function () {
    const { start, end } = this.cursor || {}
    const a = start && this.getBlock(start.key)
    const b = end && this.getBlock(end.key)
    if (!a || !b) return []
    let first = this.blockMoveUnit(a)
    let last = this.blockMoveUnit(b)
    if (first.parent !== last.parent) {
      first = this.findOutMostBlock(a)
      last = this.findOutMostBlock(b)
    }
    const siblings = first.parent ? this.getParent(first).children : this.blocks
    let i = siblings.indexOf(first)
    let j = siblings.indexOf(last)
    if (i < 0 || j < 0) return []
    if (i > j) [i, j] = [j, i]
    return siblings.slice(i, j + 1)
  }

  // The blank lines read with the document (utils/blankLines.js) are for where the blocks were: written with one blank
  // line between once they move (as moveSection does).
  const plain = block => {
    if (block) {
      delete block.blankLinesBefore
      delete block.blankLinesAfter
    }
  }

  // The caret kept in the window after the page was drawn, the page scrolled no more than that takes: the moved block goes
  // one place up or down on the screen, as the reader's eye follows it. Measured once Hide Done Items has folded its runs
  // again (services/hideDone.ts, a MutationObserver: its turn comes in a microtask queued as the blocks were drawn, before
  // this one): the list drawn again had every done item in it showing till then, the caret thousands of pixels further
  // down, and the page was scrolled there - Alt+Up in a long list with done items folded jumped 3,300 px and the moved
  // item went off the screen (the user's PC, trial 1.4.6.11). And only as far as the window's edge (less a margin),
  // not to a third of the window, which moved the page under a block that had stayed in view.
  ContentState.prototype.blockMoveShow = function () {
    const key = this.cursor && this.cursor.start && this.cursor.start.key
    queueMicrotask(() => {
      const sel = window.getSelection()
      const rect = sel && sel.rangeCount ? sel.getRangeAt(0).getBoundingClientRect() : null
      if (!rect || (rect.top === 0 && rect.bottom === 0)) {
        const element = key && document.getElementById(key)
        element && element.scrollIntoView({ block: 'nearest' })
        return
      }
      const margin = Math.min(48, window.innerHeight / 6)
      if (rect.top < margin) window.scrollBy(0, rect.top - margin)
      else if (rect.bottom > window.innerHeight - margin) window.scrollBy(0, rect.bottom - window.innerHeight + margin)
    })
  }

  /**
   * The caret's block (or the selected ones) one place up or down. True when it moved; false with nothing changed (read
   * only, no caret, the first or last of its list or the document, the front matter in the way).
   */
  ContentState.prototype.moveBlocks = function (down) {
    if (this.muya.options.readOnly) return false
    const run = this.blockMoveRun()
    if (!run.length || run.some(isFrontMatter)) return false
    let target = down ? this.getNextSibling(run[run.length - 1]) : this.getPreSibling(run[0])
    while (target && this.isHiddenDone(target)) target = down ? this.getNextSibling(target) : this.getPreSibling(target)
    if (!target || isFrontMatter(target)) return false
    const scope = this.editScope(...run, target)
    plain(this.getPreSibling(run[0]))
    plain(this.getNextSibling(run[run.length - 1]))
    plain(target)
    for (const block of run) {
      this.removeBlock(block)
      block.preSibling = block.nextSibling = null
      plain(block)
    }
    if (down) {
      let previous = target
      for (const block of run) {
        this.insertAfter(block, previous)
        previous = block
      }
    } else {
      for (const block of run) this.insertBefore(block, target)
    }
    plain(this.getPreSibling(run[0]))
    plain(this.getNextSibling(run[run.length - 1]))
    this.scopedRender(scope)
    this.blockMoveShow()
    this.muya.dispatchChange()
    return true
  }

  /**
   * A copy of the caret's block (or the selected ones) put after it; the caret on the lower one going down (in the
   * copy, at the same place), on the upper one going up (where it was), as source mode's Shift+Alt+Up/Down.
   */
  ContentState.prototype.copyBlocks = function (down) {
    if (this.muya.options.readOnly) return false
    const run = this.blockMoveRun()
    if (!run.length || run.some(isFrontMatter)) return false
    const scope = this.editScope(...run)
    const copies = run.map(block => this.copyBlock(block))
    // A point in the run, the same point in the copies: the same child at each step down.
    const pathOf = key => {
      const path = []
      for (let b = this.getBlock(key); b; b = this.getParent(b)) {
        const i = run.indexOf(b)
        if (i >= 0) return [i, ...path.reverse()]
        const parent = this.getParent(b)
        if (!parent) return null
        path.push(parent.children.indexOf(b))
      }
      return null
    }
    const cursor = this.cursor
    const moved = down
      ? [cursor.start, cursor.end, cursor.anchor, cursor.focus].map(point => {
          const path = point && pathOf(point.key)
          if (!path) return point
          let b = copies[path[0]]
          for (const i of path.slice(1)) b = b && b.children[i]
          return b ? { key: b.key, offset: point.offset } : point
        })
      : null
    let previous = run[run.length - 1]
    plain(this.getNextSibling(previous))
    for (const copy of copies) {
      plain(copy)
      this.insertAfter(copy, previous)
      previous = copy
    }
    if (moved) {
      const [start, end, anchor, focus] = moved
      this.cursor = { start, end, anchor: anchor || start, focus: focus || end }
    }
    this.scopedRender(scope)
    this.blockMoveShow()
    this.muya.dispatchChange()
    return true
  }
}

export default blockMoveCtrl

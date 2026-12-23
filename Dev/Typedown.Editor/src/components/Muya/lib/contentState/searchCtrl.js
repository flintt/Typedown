import { defaultSearchOption } from '../config'
import { matchString, trySearch } from '../../../../services/common'

const searchCtrl = ContentState => {
  ContentState.prototype.buildRegexValue = function (match, value) {
    const groups = value.match(/(?<!\\)\$\d/g)

    if (Array.isArray(groups) && groups.length) {
      for (const group of groups) {
        const index = parseInt(group.replace(/^\$/, ''))
        if (index === 0) {
          value = value.replace(group, match.match)
        } else if (index > 0 && index <= match.subMatches.length) {
          value = value.replace(group, match.subMatches[index - 1])
        }
      }
    }

    return value
  }

  ContentState.prototype.replaceOne = function (matchs, index, value) {
    const { start, end, key } = matchs[index]
    const block = this.getBlock(key)
    const { text } = block
    block.text = text.substring(0, start) + value + text.substring(end)
    const offset = value.length - (end - start);
    for (let i = index + 1; i < matchs.length; i++) {
      const tmpBlock = this.getBlock(matchs[i].key)
      if (tmpBlock == block) {
        matchs[i].start += offset;
        matchs[i].end += offset;
      } else {
        break;
      }
    }
  }

  // Every match replaced: what replaceOne for each match in turn gives, a block's text built once. replaceOne put the
  // whole text together again for each match and moved every match after it in the block: a block with m matches cost
  // m times its length and m squared (a 1 MB code block with 50,000 matches about 38 s; the audit's P23, 2026-12-23).
  // Taken a run at a time - the matches one after another in one block, as replaceOne moves them (a later run of the
  // same block, which it does not move, is built from the text the run before left, as it was). Each match's start and
  // end end up where replaceOne leaves them. A run whose matches overlap or go back goes through replaceOne as before.
  ContentState.prototype.replaceAll = function (matches, valueFor) {
    let i = 0
    while (i < matches.length) {
      const block = this.getBlock(matches[i].key)
      let j = i + 1
      while (j < matches.length && this.getBlock(matches[j].key) === block) j++
      let ordered = true
      for (let k = i + 1; k < j && ordered; k++) ordered = matches[k].start >= matches[k - 1].end && matches[k].end >= matches[k].start
      if (!ordered || matches[i].start > matches[i].end) {
        for (let k = i; k < j; k++) this.replaceOne(matches, k, valueFor(matches[k]))
      } else {
        const { text } = block
        const parts = []
        let at = 0
        let moved = 0
        for (let k = i; k < j; k++) {
          const match = matches[k]
          const value = valueFor(match)
          parts.push(text.substring(at, match.start), value)
          at = match.end
          const { start, end } = match
          match.start += moved
          match.end += moved
          moved += value.length - (end - start)
        }
        parts.push(text.substring(at))
        block.text = parts.join('')
      }
      i = j
    }
  }

  ContentState.prototype.replace = function (replaceValue, opt = { isSingle: true }) {
    // The host and Muya's own options call it searchIsRegexp: read as isRegexp it was never set, and $1, $2 went in as
    // they are (the audit's E06). Each match takes its own groups - Replace All gave every match the current one's.
    const { isSingle } = opt
    const isRegexp = opt.searchIsRegexp ?? opt.isRegexp
    delete opt.isSingle
    const searchOptions = Object.assign({}, defaultSearchOption, opt)
    const { matches, value, index } = this.searchMatches
    if (matches.length) {
      const valueFor = match => isRegexp ? this.buildRegexValue(match, replaceValue) : replaceValue
      if (isSingle) {
        // replace single
        this.replaceOne(matches, index, valueFor(matches[index]))
      } else {
        // replace all
        this.replaceAll(matches, valueFor)
      }
      const highlightIndex = index < matches.length - 1 ? index : index - 1
      this.search(value, { ...searchOptions, highlightIndex: isSingle ? highlightIndex : -1 })
    }
  }

  /**
   * The find bar's "In selection only" (FloatViewModel.SearchInSelection): the range searched in, from a place in one
   * leaf block's text to a place in another's (`{ start: { key, offset }, end: { key, offset } }`, in document order), or
   * null. Block keys and offsets, as the matches and the caret are: the range may run over several blocks (paragraphs,
   * list items, table cells), and each match is found in one block's text. Each end keeps its block's text as it was, so
   * that an edit there since (a replace, the reader typing) moves the end with the text (adjustFindScope).
   */
  ContentState.prototype.setFindScope = function (range) {
    if (!range || !this.getBlock(range.start.key) || !this.getBlock(range.end.key)) {
      this.findScope = null
      return false
    }
    const textOf = key => {
      const block = this.getBlock(key)
      return typeof block.text === 'string' ? block.text : ''
    }
    this.findScope = {
      start: { key: range.start.key, offset: range.start.offset },
      end: { key: range.end.key, offset: range.end.offset },
      startText: textOf(range.start.key),
      endText: textOf(range.end.key)
    }
    return true
  }

  /**
   * The range's ends moved with the edits made in their blocks since (the text before the edit and after compared: an end
   * before what changed stays, one after it moves by as much as the text grew or shrank, one inside it goes to the end of
   * what came in). A block of an end gone (joined with another, the document replaced): the range is let go, and
   * 'find-scope-lost' told. Returns the range, or null.
   */
  ContentState.prototype.adjustFindScope = function () {
    const scope = this.findScope
    if (!scope) return null
    const startBlock = this.getBlock(scope.start.key)
    const endBlock = this.getBlock(scope.end.key)
    if (!startBlock || !endBlock || typeof startBlock.text !== 'string' || typeof endBlock.text !== 'string') {
      this.findScope = null
      this.muya.eventCenter.dispatch('find-scope-lost')
      return null
    }
    const move = (offset, before, after) => {
      if (before === after) return offset
      let p = 0
      const most = Math.min(before.length, after.length)
      while (p < most && before.charCodeAt(p) === after.charCodeAt(p)) p++
      let q = 0
      while (q < most - p && before.charCodeAt(before.length - 1 - q) === after.charCodeAt(after.length - 1 - q)) q++
      if (offset <= p) return offset
      if (offset >= before.length - q) return offset + after.length - before.length
      return after.length - q
    }
    scope.start.offset = move(scope.start.offset, scope.startText, startBlock.text)
    scope.end.offset = move(scope.end.offset, scope.endText, endBlock.text)
    scope.startText = startBlock.text
    scope.endText = endBlock.text
    if (scope.start.key === scope.end.key && scope.end.offset <= scope.start.offset) {
      this.findScope = null
      this.muya.eventCenter.dispatch('find-scope-lost')
      return null
    }
    return scope
  }

  ContentState.prototype.setCursorToHighlight = function () {
    const { matches, index } = this.searchMatches
    const match = matches[index]

    if (!match) return
    const { key, start, end } = match

    this.cursor = {
      noHistory: true,
      start: {
        key,
        offset: start
      },
      end: {
        key,
        offset: end
      }
    }
  }

  ContentState.prototype.find = function (action/* prev next */) {
    let { matches, index } = this.searchMatches
    const len = matches.length
    if (!len) return
    index = action === 'next' ? index + 1 : index - 1
    if (index < 0) index = len - 1
    if (index >= len) index = 0
    this.searchMatches.index = index
    this.setCursorToHighlight()
  }

  /**
   * The matches of `value` in the document's text (its model, drawn or not), in order, and the first at or after
   * `selection`'s start (null without one).
   */
  ContentState.prototype.collectMatches = function (value, options) {
    const matches = []
    const { selection } = options
    // In selection only: the blocks before the range's first and after its last are passed over, and in those two only
    // the matches inside it are taken.
    const scope = this.adjustFindScope()
    let phase = scope ? 0 : 1
    let overCursor = false
    let firstMatchAfterCursor = null
    // A regular expression on texts not tried yet (edited since the search: a replace, the results list found again)
    // is tried in the worker first and finds nothing until then; the matches are found again once it came through
    // (services/common trySearch).
    trySearch(value, options, () => {
      const texts = []
      const gather = blocks => blocks.forEach(b => { if (typeof b.text === 'string' && b.text) texts.push(b.text); if (b.children?.length) gather(b.children) })
      gather(this.blocks)
      return texts
    }, () => { if (this.searchMatches?.value === value) this.muya.refreshSearch() })

    const travel = blocks => {
      for (const block of blocks) {
        const { text, key } = block
        // A caller with no selection (the search bar drawn by the page, for instance) means "from the top":
        // reading through it must not throw, or the whole search — and a replace that ends with one — is lost.
        if (selection?.start?.key == key)
          overCursor = true
        const first = scope && key === scope.start.key
        const last = scope && key === scope.end.key
        if (first) phase = 1
        if (text && typeof text === 'string' && phase === 1) {
          let strMatches = matchString(text, value, options)
          if (first) strMatches = strMatches.filter(({ index }) => index >= scope.start.offset)
          if (last) strMatches = strMatches.filter(({ index, match }) => index + match.length <= scope.end.offset)
          if (overCursor == true && !firstMatchAfterCursor) {
            firstMatchAfterCursor = strMatches
              .filter(({ index }) => index >= (selection?.start?.offset ?? 0) || key != selection?.start?.key)
              .map(({ index }) => ({ key, start: index }))[0]
          }
          matches.push(...strMatches.map(({ index, match, subMatches }) => {
            return {
              key,
              start: index,
              end: index + match.length,
              match,
              subMatches
            }
          }))
        }
        if (last) phase = 2
        if (block.children.length) {
          travel(block.children)
        }
      }
    }
    if (value) travel(this.blocks)
    return { matches, firstMatchAfterCursor }
  }

  ContentState.prototype.search = function (value, opt = {}) {
    const options = Object.assign({}, defaultSearchOption, opt)
    const { highlightIndex } = options
    const { matches, firstMatchAfterCursor } = this.collectMatches(value, options)
    let index = -1
    if (highlightIndex !== -1) {
      index = highlightIndex // If set the highlight index, then highlight the highlighIndex
    } else if (matches.length) {
      index = 0 // highlight the first word that matches.
      if (firstMatchAfterCursor) {
        const { key, start } = firstMatchAfterCursor
        const match = matches.filter(e => e.key == key && e.start == start)[0] ?? matches[0];
        index = matches.indexOf(match)
      }
    }

    // The options too: the matches are found again with them after an edit (refreshSearch).
    Object.assign(this.searchMatches, { value, matches, index, options })
    if (value) {
      this.setCursorToHighlight()
    }
    return matches
  }

  /**
   * The last search's matches found again in the text as it is now (an edit while the find bar's results list is open),
   * with the options it was made with. The caret stays where it is; the match chosen stays chosen if it is still there
   * (the same block and place), else the first one at or after the caret is. Returns the keys of the blocks whose marks
   * changed, or null when there is no search.
   */
  ContentState.prototype.refreshSearch = function () {
    const { value, options, matches: old, index: oldIndex } = this.searchMatches
    if (!value || !options) return null
    const { start } = this.cursor || {}
    const { matches, firstMatchAfterCursor } = this.collectMatches(value, { ...options, selection: start ? { start } : null })
    const chosen = old[oldIndex]
    let index = chosen ? matches.findIndex(m => m.key === chosen.key && m.start === chosen.start && m.end === chosen.end) : -1
    if (index < 0 && matches.length) {
      index = firstMatchAfterCursor ? matches.findIndex(m => m.key === firstMatchAfterCursor.key && m.start === firstMatchAfterCursor.start) : 0
      if (index < 0) index = 0
    }
    const marks = (list, at) => {
      const byKey = new Map()
      list.forEach((m, i) => byKey.set(m.key, (byKey.get(m.key) || '') + `${m.start}-${m.end}${i === at ? '*' : ''},`))
      return byKey
    }
    const before = marks(old, oldIndex)
    const after = marks(matches, index)
    const changed = new Set()
    for (const [key, sig] of before) if (after.get(key) !== sig) changed.add(key)
    for (const [key, sig] of after) if (before.get(key) !== sig) changed.add(key)
    Object.assign(this.searchMatches, { matches, index })
    return changed
  }
}

export default searchCtrl

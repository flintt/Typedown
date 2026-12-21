// Comparing two parses of a document block by block (an undo, a redo or an automation edit put into the document shown).

// What is not a block's content: its identity (key, links to its neighbours) and the parent a blank-line count was read in.
const IDENTITY = new Set(['key', 'parent', 'preSibling', 'nextSibling', 'blankLinesParent'])

/** A top-level block's content without its identity, as a string (equal strings: the same content). */
export const blockSignature = block => JSON.stringify(block, (name, value) => IDENTITY.has(name) ? undefined : value)

// Two values the same as JSON.stringify would write them (keys left out as blockSignature does): equal objects write
// out equal, and what JSON leaves out (undefined, functions) counts as not there.
const omitted = value => value === undefined || typeof value === 'function' || typeof value === 'symbol'
function same(a, b) {
  if (a === b) return true
  if (a === null || b === null || typeof a !== 'object' || typeof b !== 'object') {
    // NaN and the infinities are written null.
    if (typeof a === 'number' && typeof b === 'number') return !isFinite(a) && !isFinite(b)
    if (typeof a === 'number' && !isFinite(a)) return b === null
    if (typeof b === 'number' && !isFinite(b)) return a === null
    return false
  }
  if (typeof a.toJSON === 'function' || typeof b.toJSON === 'function') return JSON.stringify(a) === JSON.stringify(b)
  const arrays = Array.isArray(a)
  if (arrays !== Array.isArray(b)) return false
  if (arrays) {
    if (a.length !== b.length) return false
    for (let i = 0; i < a.length; i++) {
      // In an array what JSON leaves out is written null.
      const x = omitted(a[i]) ? null : a[i]
      const y = omitted(b[i]) ? null : b[i]
      if (!same(x, y)) return false
    }
    return true
  }
  let count = 0
  for (const name in a) {
    if (!Object.prototype.hasOwnProperty.call(a, name) || IDENTITY.has(name) || omitted(a[name])) continue
    if (!Object.prototype.hasOwnProperty.call(b, name) || omitted(b[name]) || !same(a[name], b[name])) return false
    count++
  }
  for (const name in b) {
    if (!Object.prototype.hasOwnProperty.call(b, name) || IDENTITY.has(name) || omitted(b[name])) continue
    count--
  }
  return count === 0
}

/**
 * Two top-level blocks with the same content (blockSignature's, compared in place: writing both out was 70 ms of an
 * undo in 300,000 characters, undo-render-check.js). The order of keys does not count (two parses give them in the
 * same order anyway).
 */
export const sameBlock = (a, b) => same(a, b)

/** How many top-level blocks at the start (head) and at the end (tail) two block lists share. */
export function unchangedEnds(oldBlocks, newBlocks) {
  let head = 0
  while (head < oldBlocks.length && head < newBlocks.length && sameBlock(oldBlocks[head], newBlocks[head])) head++
  let tail = 0
  while (tail < oldBlocks.length - head && tail < newBlocks.length - head &&
    sameBlock(oldBlocks[oldBlocks.length - 1 - tail], newBlocks[newBlocks.length - 1 - tail])) tail++
  return { head, tail }
}

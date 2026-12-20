import { CLASS_OR_ID } from '../../../config'

// Its backticks show as bold's markers do (getClassName's edgesOnly): with the caret at one of them, not anywhere in the
// code - a click in the middle of `code` showed them and the text jumped (the user, 2026-12-20, 76).
export default function inlineCode (h, cursor, block, token, outerClass) {
  const className = this.getClassName(outerClass, block, token, cursor, true)
  const { marker } = token
  const { start, end } = token.range

  const startMarker = this.highlight(h, block, start, start + marker.length, token)
  const endMarker = this.highlight(h, block, end - marker.length, end, token)
  const from = start + marker.length
  const to = end - marker.length
  let content
  if (block.functionType === 'cellContent') {
    // In a table cell \| is a pipe that does not end the cell, code or not (GFM): its backslash is shown as a backslash
    // escape is - hidden, grey with the code's backticks or with the caret at it (between a hidden \ and its | a letter
    // typed would end the cell) - not as part of the code.
    const escapeClass = i => className !== CLASS_OR_ID.AG_HIDE ? className
      : this.checkConflicted(block, { range: { start: i, end: i + 1 } }, cursor) ? CLASS_OR_ID.AG_GRAY : CLASS_OR_ID.AG_HIDE
    content = []
    let at = from
    for (let i = from; i < to - 1; i++) {
      if (block.text[i] === '\\' && block.text[i + 1] === '|') {
        if (i > at) content.push(...this.highlight(h, block, at, i, token))
        content.push(h(`span.${escapeClass(i)}.${CLASS_OR_ID.AG_REMOVE}`, this.highlight(h, block, i, i + 1, token)))
        at = i + 1
      }
    }
    content.push(...this.highlight(h, block, at, to, token))
  } else {
    content = this.highlight(h, block, from, to, token)
  }

  return [
    h(`span.${className}.${CLASS_OR_ID.AG_REMOVE}`, startMarker),
    h(`code.${CLASS_OR_ID.AG_INLINE_RULE}`, {
      attrs: {
        spellcheck: 'false'
      }
    }, content),
    h(`span.${className}.${CLASS_OR_ID.AG_REMOVE}`, endMarker)
  ]
}

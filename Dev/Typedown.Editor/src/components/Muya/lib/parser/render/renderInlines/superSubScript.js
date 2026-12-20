import { CLASS_OR_ID } from '../../../config'

// Its ^ or ~ show as bold's markers do (getClassName's edgesOnly): with the caret at one of them (the user, 2026-12-20, 76).
export default function superSubScript (h, cursor, block, token, outerClass) {
  const className = this.getClassName(outerClass, block, token, cursor, true)
  const { marker } = token
  const { start, end } = token.range

  const startMarker = this.highlight(h, block, start, start + marker.length, token)
  const endMarker = this.highlight(h, block, end - marker.length, end, token)
  const content = this.highlight(h, block, start + marker.length, end - marker.length, token)
  const tagName = marker === '^' ? 'sup' : 'sub'

  return [
    h(`span.${className}.${CLASS_OR_ID.AG_REMOVE}`, startMarker),
    h(`${tagName}.${CLASS_OR_ID.AG_INLINE_RULE}`, {
      attrs: {
        spellcheck: 'false'
      }
    }, content),
    h(`span.${className}.${CLASS_OR_ID.AG_REMOVE}`, endMarker)
  ]
}

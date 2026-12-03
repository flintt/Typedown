import { tokenizer } from '../Muya/lib/parser'
import { Lexer } from '../Muya/lib/parser/marked'
import { isLocalLink, sanitizeHyperlink } from '../Muya/lib/utils/url'
import { followLink } from 'services/linkActions'

// CodeMirror colors Markdown links, but draws them as text spans. Resolve the clicked
// address with the same inline parser as the visual editor.
function linkAt(tokens, column, labels) {
  const token = tokens.find(({ range }) => column >= range.start && column < range.end)
  if (!token) return null
  if (token.type === 'link') return token.href
  if (token.type === 'reference_link') return labels.get(token.label.toLowerCase())?.href
  if (token.type === 'auto_link' && token.isLink) return token.href
  if (token.type === 'html_tag' && token.tag.toLowerCase() === 'a') return token.attrs.href
  return Array.isArray(token.children) ? linkAt(token.children, column, labels) : null
}

export function sourceLocalLinkAt(line, column, getMarkdown) {
  const options = { labels: new Map() }
  let href = linkAt(tokenizer(line, options), column, options.labels)
  // Only scan the whole document when the clicked link needs a reference definition.
  if (href == null && line.includes('[')) {
    options.labels = new Map(Object.entries(new Lexer().lex(getMarkdown()).links))
    href = linkAt(tokenizer(line, options), column, options.labels)
  }
  return isLocalLink(href) ? sanitizeHyperlink(href) : null
}

export function bindLocalLinks(editor) {
  const wrapper = editor.getWrapperElement()
  const onMouseDown = event => {
    if (event.button !== 0) return
    const target = event.target
    const anchor = target.closest('a[href]')
    let href = anchor?.getAttribute('href')
    if (!anchor && target.closest('.cm-link, .cm-url')) {
      const pos = editor.coordsChar({ left: event.clientX, top: event.clientY }, 'window')
      const column = pos.xRel < 0 ? Math.max(0, pos.ch - 1) : pos.ch
      href = sourceLocalLinkAt(editor.getLine(pos.line), column, () => editor.getValue())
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

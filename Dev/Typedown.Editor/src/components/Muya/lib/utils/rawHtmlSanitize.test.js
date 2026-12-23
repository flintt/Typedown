import { PREVIEW_DOMPURIFY_CONFIG, RAW_HTML_PREVIEW_DOMPURIFY_CONFIG } from '../config'
import { sanitize } from './index'
import { withoutAppClasses } from './dompurify'

const parse = html => {
  const div = document.createElement('div')
  div.innerHTML = html
  return div
}

// Audit 2026-12-23 L21: a document's raw HTML named globals of the page (window.<id>) and borrowed the editor's classes.
describe('raw HTML: ids, names and the editor\'s class names', () => {
  it('prefixes id and name, so they do not become window properties or stand for the editor\'s elements', () => {
    const html = sanitize('<div><a id="__typedownProgressiveOff"></a><div id="mermaid">x</div><p id="ag-editor-id">y</p><input name="editor"></div>', RAW_HTML_PREVIEW_DOMPURIFY_CONFIG, false)
    const root = parse(html)
    expect([...root.querySelectorAll('[id]')].map(e => e.id)).toEqual(['user-content-__typedownProgressiveOff', 'user-content-mermaid', 'user-content-ag-editor-id'])
    expect(root.querySelector('input')?.getAttribute('name')).toBe('user-content-editor')
  })

  it('takes out the editor\'s own class names and keeps the document\'s', () => {
    const root = parse(sanitize('<span class="ag-code-copy note">a</span><li class="td-done big">b</li><pre class="line-numbers"></pre><code class="language-js">c</code>', RAW_HTML_PREVIEW_DOMPURIFY_CONFIG, false))
    expect(root.querySelector('span').className).toBe('note')
    expect(root.querySelector('li').className).toBe('big')
    expect(root.querySelector('pre').className).toBe('')
    expect(root.querySelector('code').className).toBe('language-js')
  })

  it('leaves the other uses of the sanitizer as they were (pasted HTML keeps its ids and classes)', () => {
    const root = parse(sanitize('<a id="here" class="ag-x keep">a</a>', PREVIEW_DOMPURIFY_CONFIG, false))
    expect(root.querySelector('a').id).toBe('here')
    expect(root.querySelector('a').className).toBe('ag-x keep')
  })

  it('withoutAppClasses', () => {
    expect(withoutAppClasses('  ag-hide  AG-Active foo td-done td-done-not line-numbers-rows bar ')).toBe('foo td-done-not bar')
  })
})

import { PREVIEW_DOMPURIFY_CONFIG } from '../config' // first: utils and config import each other
import { sanitize } from './index'

// Audit 2026-12-23 M7: a raw html block's <style> must not become a stylesheet of the editor page, whatever its
// case and whether or not it is closed. The style attribute stays allowed (config/index.js).
describe('sanitize: <style> in an html block', () => {
  const live = html => {
    const div = document.createElement('div')
    div.innerHTML = sanitize(html, PREVIEW_DOMPURIFY_CONFIG, false)
    return div.querySelectorAll('style').length
  }

  it('shows a closed <style> of any case as text, not as a stylesheet', () => {
    for (const tag of ['style', 'STYLE', 'Style']) {
      const html = `<div><${tag}>body{display:none}</${tag}></div>`
      expect(live(html)).toBe(0)
      expect(sanitize(html, PREVIEW_DOMPURIFY_CONFIG, false)).toContain('body{display:none}')
    }
    expect(live('<STYLE >body{}</style>')).toBe(0)
  })

  it('drops an unclosed <style>', () => {
    expect(live('<div>a</div><style>body{display:none}')).toBe(0)
    expect(live('<div>a<STYLE>body{display:none}</div>')).toBe(0)
  })

  it('keeps the style attribute and ordinary html', () => {
    const out = sanitize('<div style="color:red">x</div>', PREVIEW_DOMPURIFY_CONFIG, false)
    expect(out).toBe('<div style="color:red">x</div>')
  })
})

import { styleText } from './styleText'

// Audit 2026-12-23 L22: a theme's CSS went into the exported page's <style> as it was.
describe('styleText', () => {
  const read = css => new DOMParser().parseFromString(`<!DOCTYPE html><html><head><style>${styleText(css)}</style></head><body></body></html>`, 'text/html')

  it.each([
    'p { color: red } </style><script>alert(1)</script><style>',
    'p{}</STYLE ><img src=x onerror=alert(1)>',
    '/* </style><script>alert(1)</script> */'
  ])('keeps %s inside its style element', css => {
    const doc = read(css)
    expect(doc.querySelectorAll('script, img').length).toBe(0)
    expect(doc.querySelectorAll('style').length).toBe(1)
  })

  it('leaves ordinary CSS as it is', () => {
    const css = '.markdown-body h1 > a[href^="#"]::before { content: "<"; color: #333 }'
    expect(styleText(css)).toBe(css)
    expect(read(css).querySelector('style').textContent).toBe(css)
  })
})

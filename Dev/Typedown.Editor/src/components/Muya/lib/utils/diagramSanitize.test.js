import '../config' // first: utils and config import each other
import { sanitizeDiagrams, sanitizeDiagramMarkup, dropScriptLinks } from './diagramSanitize'

// Audit 2026-12-23 M8 / L18: what the diagram renderers drew goes through DOMPurify, and the drawing stays whole.
describe('sanitizeDiagrams', () => {
  const draw = (cls, inner, source) => {
    const root = document.createElement('div')
    const node = document.createElement('div')
    node.className = cls
    if (source) node.dataset.diagramSource = source
    node.innerHTML = inner
    root.appendChild(node)
    sanitizeDiagrams(root)
    return node
  }

  it('drops the javascript: link flowchart.js puts around a node, and keeps the node', () => {
    const node = draw('flowchart',
      '<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="100" height="50">' +
      '<defs style="-webkit-tap-highlight-color: rgba(0, 0, 0, 0);"></defs>' +
      '<marker id="m"><use xlink:href="#raphael-marker-block" fill="black"></use></marker>' +
      '<use href="https://example.com/x.svg#a"></use><use xlink:href="data:image/svg+xml,x#a"></use>' +
      '<a xlink:href="javascript:alert(1)" xlink:show="new"><rect x="0" y="0" width="80" height="30"></rect></a>' +
      '<a xlink:href="https://example.com/a"><text>Start</text></a></svg>', 'Flowchart: st=>start')
    const hrefs = [...node.querySelectorAll('a')].map(a => a.getAttribute('xlink:href'))
    expect(hrefs).toEqual([null, 'https://example.com/a'])
    expect(node.querySelector('rect')).not.toBeNull()
    // Raphael's arrowhead, a <use> of a path in the drawing, stays; one that points elsewhere goes.
    expect([...node.querySelectorAll('use')].map(u => u.getAttribute('xlink:href') || u.getAttribute('href'))).toEqual(['#raphael-marker-block'])
    expect(node.textContent).toBe('Start')
    // The container, with the source a picture of it names, stays as it was.
    expect(node.dataset.diagramSource).toBe('Flowchart: st=>start')
    // exportHtml finds Raphael's <defs> by this text to add the arrow markers.
    expect(node.innerHTML).toContain('<defs style="-webkit-tap-highlight-color: rgba(0, 0, 0, 0);">')
  })

  it('keeps Mermaid\'s own stylesheet, markers and HTML labels', () => {
    const node = draw('mermaid',
      '<svg id="mermaid-1" xmlns="http://www.w3.org/2000/svg"><style>#mermaid-1{fill:#333;}</style>' +
      '<marker id="m-end"><path d="M0,0L10,5L0,10z"></path></marker><path d="M0,0L50,0" marker-end="url(#m-end)"></path>' +
      '<g class="node" data-id="A"><foreignObject width="80" height="24"><div xmlns="http://www.w3.org/1999/xhtml" ' +
      'style="display: table-cell;"><span class="nodeLabel"><p>Start <b>bold</b></p></span></div></foreignObject></g></svg>')
    expect(node.querySelector('svg > style').textContent).toBe('#mermaid-1{fill:#333;}')
    expect(node.querySelector('path[marker-end]').getAttribute('marker-end')).toBe('url(#m-end)')
    expect(node.querySelector('foreignObject span.nodeLabel b').textContent).toBe('bold')
    expect(node.querySelector('g.node').getAttribute('data-id')).toBe('A')
  })

  it('drops handlers and scripts a renderer let through', () => {
    const out = sanitizeDiagramMarkup('<svg onload="alert(1)"><script>alert(2)</script><image href="x" onerror="alert(3)"></image>' +
      '<foreignObject><img src="x" onerror="alert(4)"><iframe src="javascript:alert(5)"></iframe></foreignObject></svg>')
    expect(out).not.toMatch(/onload|onerror|script|iframe|javascript/i)
    expect(out).toContain('<image href="x">')
  })
})

describe('dropScriptLinks', () => {
  it('takes javascript: links off a drawing in place and keeps the rest', () => {
    const root = document.createElement('div')
    root.innerHTML = '<svg xmlns:xlink="http://www.w3.org/1999/xlink"><a xlink:href=" JavaScript:alert(1)"><rect></rect></a>' +
      '<a href="vbscript:x"><text>v</text></a><a xlink:href="https://example.com/a"><text>ok</text></a><use xlink:href="#m"></use></svg>'
    const rect = root.querySelector('rect')
    dropScriptLinks(root)
    expect([...root.querySelectorAll('a')].map(a => a.getAttribute('xlink:href') || a.getAttribute('href'))).toEqual([null, null, 'https://example.com/a'])
    expect(root.querySelector('use').getAttribute('xlink:href')).toBe('#m')
    expect(root.querySelector('rect')).toBe(rect)
  })
})

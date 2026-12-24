import { PREVIEW_DOMPURIFY_CONFIG, RAW_HTML_PREVIEW_DOMPURIFY_CONFIG } from '../config'
import { sanitize } from './index'
import { withoutAppClasses } from './dompurify'
import htmlTag from '../parser/render/renderInlines/htmlTag'
import { h, toHTML, patch, htmlToVNode } from '../parser/render/snabbdom'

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

// Audit review 2026-12-23 4.2: the ids got their prefix and the references to them did not - an inline SVG's gradient,
// clip, marker, filter and mask drew as if they were not there, <label for>, an image map, a table's headers and
// aria-labelledby pointed at nothing, while the export (no prefix on either side) drew them.
describe('raw HTML: references to its ids get the same prefix', () => {
  const raw = html => parse(sanitize(html, RAW_HTML_PREVIEW_DOMPURIFY_CONFIG, false))
  const ids = root => new Set([...root.querySelectorAll('[id]')].map(e => e.id))

  it('url(#x) in SVG paint, clip, mask, filter and marker attributes, and in style', () => {
    const root = raw('<svg><defs><linearGradient id="g"><stop offset="0"/></linearGradient><clipPath id="c"><rect/></clipPath>' +
      '<mask id="m"><rect/></mask><filter id="f"><feGaussianBlur/></filter><marker id="k"><path/></marker></defs>' +
      '<rect fill="url(#g)" stroke="url( \'#g\' )" clip-path="url(#c)" mask="url(&quot;#m&quot;)" filter="url(#f)"/>' +
      '<path marker-start="url(#k)" marker-mid="url(#k)" marker-end="url(#k)" style="fill: url(#g); stroke:url(&quot;#g&quot;) red"/></svg>')
    const rect = root.querySelector('rect[fill]')
    expect(rect.getAttribute('fill')).toBe('url(#user-content-g)')
    expect(rect.getAttribute('stroke')).toBe("url( '#user-content-g' )")
    expect(rect.getAttribute('clip-path')).toBe('url(#user-content-c)')
    expect(rect.getAttribute('mask')).toBe('url("#user-content-m")')
    expect(rect.getAttribute('filter')).toBe('url(#user-content-f)')
    const path = root.querySelector('path[marker-start]')
    for (const a of ['marker-start', 'marker-mid', 'marker-end']) expect(path.getAttribute(a)).toBe('url(#user-content-k)')
    expect(path.getAttribute('style')).toBe('fill: url(#user-content-g); stroke:url("#user-content-g") red')
    const known = ids(root)
    for (const id of ['g', 'c', 'm', 'f', 'k']) expect(known.has('user-content-' + id)).toBe(true)
  })

  it('an SVG element\'s href and xlink:href to #x (a gradient\'s template, a text path), not a link\'s', () => {
    const root = raw('<svg><defs><path id="p"/><linearGradient id="base"/><linearGradient id="g2" href="#base"/>' +
      '<radialGradient id="g3" xlink:href="#base"/></defs><text><textPath href="#p">t</textPath></text>' +
      '<a href="#top"><rect/></a></svg><a href="#top">top</a><area href="#top">')
    expect(root.querySelector('#user-content-g2').getAttribute('href')).toBe('#user-content-base')
    expect(root.querySelector('#user-content-g3').getAttributeNS('http://www.w3.org/1999/xlink', 'href')).toBe('#user-content-base')
    expect(root.querySelector('textPath, textpath').getAttribute('href')).toBe('#user-content-p')
    // A link to a place in the document is followed by the editor's own click handling (scrollToAnchor), which finds
    // the prefixed id; its address stays as written.
    expect([...root.querySelectorAll('a')].map(a => a.getAttribute('href'))).toEqual(['#top', '#top'])
  })

  it('for, headers, usemap, list and the aria id lists', () => {
    const root = raw('<label for="x">a</label><input id="x" list="opts"><datalist id="opts"></datalist>' +
      '<img src="a.png" usemap="#map"><map name="map"><area href="https://example.com/"></map>' +
      '<table><tr><th id="h1">A</th><th id="h2">B</th></tr><tr><td headers="h1  h2">1</td></tr></table>' +
      '<div aria-labelledby="h1 h2" aria-describedby="x" aria-controls="opts" aria-owns="h1" aria-activedescendant="h2" aria-label="h1">z</div>')
    expect(root.querySelector('label').getAttribute('for')).toBe('user-content-x')
    expect(root.querySelector('input').getAttribute('list')).toBe('user-content-opts')
    expect(root.querySelector('img').getAttribute('usemap')).toBe('#user-content-map')
    expect(root.querySelector('map').getAttribute('name')).toBe('user-content-map')
    expect(root.querySelector('td').getAttribute('headers')).toBe('user-content-h1  user-content-h2')
    const div = root.querySelector('div')
    expect(div.getAttribute('aria-labelledby')).toBe('user-content-h1 user-content-h2')
    expect(div.getAttribute('aria-describedby')).toBe('user-content-x')
    expect(div.getAttribute('aria-controls')).toBe('user-content-opts')
    expect(div.getAttribute('aria-owns')).toBe('user-content-h1')
    expect(div.getAttribute('aria-activedescendant')).toBe('user-content-h2')
    expect(div.getAttribute('aria-label')).toBe('h1') // text, not a reference
    // Every reference finds its element on the page.
    document.body.appendChild(root)
    expect(root.querySelector('label').control).toBe(root.querySelector('input'))
    expect(root.querySelector('input').list).toBe(root.querySelector('datalist'))
    root.remove()
  })

  it('leaves outside addresses alone and does not prefix twice', () => {
    const root = raw('<svg><linearGradient id="user-content-g"/><rect fill="url(#user-content-g)" stroke="url(https://example.com/a.svg#g)"' +
      ' style="background: url(a.png#x)"/><image href="pic.svg#frag"/></svg><label for="user-content-x">a</label><input id="user-content-x">')
    expect(root.querySelector('linearGradient, lineargradient').id).toBe('user-content-g')
    const rect = root.querySelector('rect')
    expect(rect.getAttribute('fill')).toBe('url(#user-content-g)')
    expect(rect.getAttribute('stroke')).toBe('url(https://example.com/a.svg#g)')
    expect(rect.getAttribute('style')).toBe('background: url(a.png#x)')
    expect(root.querySelector('image').getAttribute('href')).toBe('pic.svg#frag')
    expect(root.querySelector('label').getAttribute('for')).toBe('user-content-x')
  })

  it('pasted HTML and exports keep references as written (their ids are not prefixed either)', () => {
    const root = parse(sanitize('<svg><linearGradient id="g"/><rect fill="url(#g)"/></svg><label for="x">a</label><input id="x">', PREVIEW_DOMPURIFY_CONFIG, false))
    expect(root.querySelector('rect').getAttribute('fill')).toBe('url(#g)')
    expect(root.querySelector('label').getAttribute('for')).toBe('x')
  })

  it('an inline tag in a paragraph: its references prefixed as its id is', () => {
    const ctx = {
      getClassName: () => 'ag-gray',
      innerClass: c => c,
      highlight: () => ''
    }
    const render = (raw, tag, attrs) => {
      const token = { tag, openTag: raw.slice(0, raw.indexOf('>') + 1), closeTag: `</${tag}>`, children: [], attrs, raw, range: { start: 0, end: raw.length } }
      const vnodes = htmlTag.call(ctx, h, { start: {}, end: {} }, { key: 'b' }, token, '')
      return parse(vnodes.map(v => typeof v === 'string' ? v : toHTML(v)).join(''))
    }
    const label = render('<label for="x" aria-describedby="d e">a</label>', 'label', { for: 'x', 'aria-describedby': 'd e' }).querySelector('label')
    expect(label.getAttribute('for')).toBe('user-content-x')
    expect(label.getAttribute('aria-describedby')).toBe('user-content-d user-content-e')
    const span = render('<span id="user-content-s" style="background: url(#g)">s</span>', 'span', { id: 'user-content-s', style: 'background: url(#g)' }).querySelector('span[style]')
    expect(span.id).toBe('user-content-s')
    expect(span.getAttribute('style')).toBe('background: url(#user-content-g)')
  })
})

// Found with the references: the editor's vnode serializer wrote an SVG element outside its short list of containers as
// <x />, children left out (a gradient's stops, a clip path's shapes, a text span's text), and an element patched in
// from a vnode was named in lower case (<lineargradient>, unknown to SVG). In the editor, not in the export.
describe('raw HTML: an inline SVG drawn into the editor keeps its elements', () => {
  const svg = '<svg xmlns="http://www.w3.org/2000/svg"><defs><linearGradient id="g"><stop offset="0" stop-color="#0c0"/>' +
    '<stop offset="1" stop-color="#0c0"/></linearGradient><clipPath id="c"><rect width="5" height="5"/></clipPath>' +
    '<filter id="f"><feGaussianBlur stdDeviation="1"/></filter></defs><circle r="3" fill="url(#g)"><title>tip</title></circle>' +
    '<text><tspan>span text</tspan></text></svg>'
  const check = root => {
    const gradient = root.querySelector('linearGradient')
    expect(gradient && gradient.localName).toBe('linearGradient')
    expect(gradient.id).toBe('user-content-g')
    expect(gradient.querySelectorAll('stop')).toHaveLength(2)
    expect(root.querySelector('clipPath').localName).toBe('clipPath')
    expect(root.querySelectorAll('clipPath rect')).toHaveLength(1)
    expect(root.querySelectorAll('filter feGaussianBlur')).toHaveLength(1)
    expect(root.querySelector('circle title').textContent).toBe('tip')
    expect(root.querySelector('tspan').textContent).toBe('span text')
    expect(root.querySelector('circle').getAttribute('fill')).toBe('url(#user-content-g)')
  }

  it('written as HTML (a document opened, a block edited)', () => {
    check(parse(toHTML(h('div', htmlToVNode(svg)))))
  })

  it('made as elements (patch)', () => {
    const host = document.createElement('div')
    document.body.appendChild(host)
    const target = document.createElement('div')
    host.appendChild(target)
    patch(target, h('div', htmlToVNode(svg)))
    check(host)
    host.remove()
  })
})

// The second audit review 2026-12-24: 5.1 (a quadratic url(#id) rule) and 5.2 (an id or class with # or . split again
// by snabbdom's selector, past the id prefix and the class filter). Through the whole chain: sanitizer, then vnodes,
// then elements (patch) and HTML (toHTML), as an HTML block is rendered.
describe('raw HTML: ids and classes through the vnodes', () => {
  const raw = html => runRaw(html)
  const runRaw = html => sanitize(html, RAW_HTML_PREVIEW_DOMPURIFY_CONFIG, false)
  const rendered = html => {
    const target = document.createElement('div')
    document.body.appendChild(target)
    patch(target, h('div', htmlToVNode(raw(html))))
    const out = document.body.lastElementChild
    out.remove()
    return out
  }
  test('a # in an id gives no id of the page\'s own, as elements and as HTML', () => {
    const el = rendered('<div><a id="z#__typedownProgressiveOff"></a><div id="q#ag-editor-id"></div></div>')
    expect(el.querySelector('[id="__typedownProgressiveOff"]')).toBeNull()
    expect(el.querySelector('[id="ag-editor-id"]')).toBeNull()
    expect(el.querySelector('a').getAttribute('id')).toBe('user-content-z#__typedownProgressiveOff')
    const html = toHTML(h('div', htmlToVNode(raw('<a id="z#__typedownProgressiveOff"></a>'))))
    expect(html).not.toMatch(/id="__typedownProgressiveOff"/)
  })
  test('a . in an id or class puts no editor class on', () => {
    const el = rendered('<div id="y.ag-hide">a</div><span class="a.ag-code-copy">b</span>')
    expect(el.querySelector('.ag-hide')).toBeNull()
    expect(el.querySelector('.ag-code-copy')).toBeNull()
    expect(el.querySelector('div').getAttribute('id')).toBe('user-content-y.ag-hide')
  })
  test('a legitimate id with a dot stays whole, its classes kept', () => {
    const el = rendered('<div id="g.5" class="note wide">x</div>')
    const div = el.querySelector('div')
    expect(div.getAttribute('id')).toBe('user-content-g.5')
    expect(div.classList.contains('note') && div.classList.contains('wide')).toBe(true)
  })
})

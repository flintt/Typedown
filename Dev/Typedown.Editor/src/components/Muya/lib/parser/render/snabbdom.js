import {
  init,
  classModule,
  attributesModule,
  datasetModule,
  propsModule,
  styleModule,
  eventListenersModule,
  h as sh,
  toVNode as sToVNode
} from 'snabbdom'
import runSanitize from '../../utils/dompurify'
import { RAW_HTML_PREVIEW_DOMPURIFY_CONFIG } from '../../config'

export const patch = init([
  classModule,
  attributesModule,
  styleModule,
  propsModule,
  datasetModule,
  eventListenersModule
])

export const h = sh

// An inline SVG in a document's raw HTML lost what its gradients, clip paths, filters and text spans held (audit review
// 2026-12-23 4.2, found with the id references): snabbdom-to-html writes an SVG element that is not in its short list
// of containers as <x />, its children left out - a <linearGradient>'s <stop>s, a <clipPath>'s shapes, a <filter>'s
// primitives, a <tspan>'s text, a shape's <title> - and toVNode names every element in lower case, so an element
// made from it (patch) was <lineargradient>, which SVG does not know. Any SVG element may hold children: all of them
// are written with their children and a closing tag (an SVG element may be closed either way), and an SVG element's
// vnode keeps its name's case.
const SVG_ELEMENTS = [
  'a', 'altGlyph', 'altGlyphDef', 'altGlyphItem', 'animate', 'animateColor', 'animateMotion', 'animateTransform',
  'circle', 'clipPath', 'cursor', 'defs', 'desc', 'ellipse', 'feBlend', 'feColorMatrix', 'feComponentTransfer',
  'feComposite', 'feConvolveMatrix', 'feDiffuseLighting', 'feDisplacementMap', 'feDistantLight', 'feDropShadow',
  'feFlood', 'feFuncA', 'feFuncB', 'feFuncG', 'feFuncR', 'feGaussianBlur', 'feImage', 'feMerge', 'feMergeNode',
  'feMorphology', 'feOffset', 'fePointLight', 'feSpecularLighting', 'feSpotLight', 'feTile', 'feTurbulence', 'filter',
  'font', 'foreignObject', 'g', 'glyph', 'glyphRef', 'hkern', 'image', 'line', 'linearGradient', 'marker', 'mask',
  'metadata', 'mpath', 'path', 'pattern', 'polygon', 'polyline', 'radialGradient', 'rect', 'set', 'stop', 'switch',
  'symbol', 'text', 'textPath', 'title', 'tref', 'tspan', 'use', 'view', 'vkern'
]
const svgContainers = require('snabbdom-to-html/elements').CONTAINER
for (const name of SVG_ELEMENTS) {
  svgContainers[name] = true
  svgContainers[name.toLowerCase()] = true
}
const SVG_NS = 'http://www.w3.org/2000/svg'
const keepSvgCase = vnode => {
  const elm = vnode && vnode.elm
  if (vnode && vnode.sel && elm && elm.namespaceURI === SVG_NS) {
    const name = elm.tagName
    if (name !== name.toLowerCase() && vnode.sel.startsWith(name.toLowerCase())) vnode.sel = name + vnode.sel.slice(name.length)
  }
  if (vnode && vnode.children) vnode.children.forEach(keepSvgCase)
  return vnode
}
export const toVNode = (node, domApi) => keepSvgCase(sToVNode(node, domApi))

export const toHTML = require('snabbdom-to-html') // helper function for convert vnode to HTML string
// HTML is read in a document of its own, which runs and loads nothing: put into an element of the page, even one not
// in it, an <img onerror> ran as it was read.
let inertDocument = null
const parseInert = html => {
  if (!inertDocument) inertDocument = document.implementation.createHTMLDocument('')
  const wrapper = inertDocument.createElement('div')
  wrapper.innerHTML = html
  return wrapper
}

/**
 * HTML as vnodes. The HTML is sanitized here, as raw HTML in a document is everywhere else: the vnodes become elements
 * of the page with every attribute they have, so whatever the document's author wrote (an event handler, a script, a
 * javascript: address) must be gone before. `<ruby>` came through unsanitized and ran its script as the document
 * opened (the 2026-12-07 audit's A2). Its ids are prefixed and the editor's class names taken out, as in an HTML block
 * (RAW_HTML_PREVIEW_DOMPURIFY_CONFIG, audit 2026-12-23 L21).
 */
export const htmlToVNode = html => toVNode(parseInert(runSanitize(html, RAW_HTML_PREVIEW_DOMPURIFY_CONFIG))).children

/**
 * The same for HTML the page made itself, which must not be sanitized (KaTeX's output has MathML the sanitizer takes
 * out): a renderer's own output, text escaped here, or HTML already sanitized. Never anything a document wrote.
 */
export const trustedHtmlToVNode = html => toVNode(parseInert(html)).children

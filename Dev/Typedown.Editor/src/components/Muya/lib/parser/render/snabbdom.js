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
export const toVNode = sToVNode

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

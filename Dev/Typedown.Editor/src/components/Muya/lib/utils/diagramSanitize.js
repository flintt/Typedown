import runSanitize from './dompurify'
import { DIAGRAM_DOMPURIFY_CONFIG } from '../config'
import { sanitizeHyperlink } from './url'

/** A diagram renderer's markup (an SVG, or Mermaid's SVG with HTML labels) with nothing in it that runs or links to
 *  script. Not `sanitize` from utils: that shows a <style> as text, and Mermaid's drawing carries its own. */
export const sanitizeDiagramMarkup = markup => {
  const clean = runSanitize(markup, DIAGRAM_DOMPURIFY_CONFIG)
  if (!/<use\b/i.test(clean)) return clean
  // A <use> may point into the drawing (Raphael's arrowheads: #raphael-marker-block) and nowhere else: DOMPurify leaves
  // <use> out by default because one can bring in another document.
  const template = document.createElement('template')
  template.innerHTML = clean
  for (const use of template.content.querySelectorAll('use')) {
    const refs = ['href', 'xlink:href'].map(name => use.getAttribute(name)).filter(ref => ref != null)
    if (!refs.length || refs.some(ref => !ref.trim().startsWith('#'))) use.remove()
  }
  return template.innerHTML
}

/** Every diagram drawn in `container` (exportHtml's containers: div.mermaid, div.flowchart, ...) sanitized in place;
 *  the containers themselves, with their data-diagram-source, are kept. */
export const sanitizeDiagrams = container => {
  for (const node of container.querySelectorAll('div.mermaid, div.flowchart, div.sequence, div.plantuml, div.vega-lite')) {
    node.innerHTML = sanitizeDiagramMarkup(node.innerHTML)
  }
}

/** The links in a drawing on the editor's page that would run script taken off, in place (the drawing stays the
 *  renderer's, with whatever it holds on to): flowchart.js made a node's javascript: link an <a> the editor's click
 *  sent to the host to open (audit 2026-12-23 M8, found by xss-open-check). */
export const dropScriptLinks = root => {
  for (const el of root.querySelectorAll('[href], [*|href]')) {
    for (const attr of [...el.attributes]) {
      if (attr.localName === 'href' && !sanitizeHyperlink(attr.value)) el.removeAttributeNode(attr)
    }
  }
}

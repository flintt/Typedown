import runSanitize from './dompurify'
import { DIAGRAM_DOMPURIFY_CONFIG } from '../config'

/** A diagram renderer's markup (an SVG, or Mermaid's SVG with HTML labels) with nothing in it that runs or links to
 *  script. Not `sanitize` from utils: that shows a <style> as text, and Mermaid's drawing carries its own. */
export const sanitizeDiagramMarkup = markup => runSanitize(markup, DIAGRAM_DOMPURIFY_CONFIG)

/** Every diagram drawn in `container` (exportHtml's containers: div.mermaid, div.flowchart, ...) sanitized in place;
 *  the containers themselves, with their data-diagram-source, are kept. */
export const sanitizeDiagrams = container => {
  for (const node of container.querySelectorAll('div.mermaid, div.flowchart, div.sequence, div.plantuml, div.vega-lite')) {
    node.innerHTML = sanitizeDiagramMarkup(node.innerHTML)
  }
}

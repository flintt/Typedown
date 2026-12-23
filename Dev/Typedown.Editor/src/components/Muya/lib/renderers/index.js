import { sanitizeDiagramMarkup } from '../utils/diagramSanitize'

// public/lazy-mermaid.js sanitizes Pele's drawing with this before it goes into the page (audit 2026-12-23 L18): Pele's
// own escaping is not audited, and that script is not part of the bundle.
window.__typedownSanitizeDiagram = sanitizeDiagramMarkup

const rendererCache = new Map()

// Wait for a global injected by a <script> tag to become available.
const waitForGlobal = (prop, timeout = 15000) => new Promise((resolve, reject) => {
  if (window[prop]) {
    resolve(window[prop])
    return
  }
  const start = Date.now()
  const timer = setInterval(() => {
    if (window[prop]) {
      clearInterval(timer)
      resolve(window[prop])
    } else if (Date.now() - start > timeout) {
      clearInterval(timer)
      reject(new Error(`Global "${prop}" was not loaded`))
    }
  }, 50)
})

/**
 *
 * @param {string} name the renderer name: katex, sequence, plantuml, flowchart, mermaid, vega-lite
 */
const loadRenderer = async (name) => {
  if (!rendererCache.has(name)) {
    let m
    switch (name) {
      case 'sequence':
        m = await import('../parser/render/sequence')
        rendererCache.set(name, m.default)
        break
      case 'plantuml':
        m = await import('../parser/render/plantuml')
        rendererCache.set(name, m.default)
        break
      case 'flowchart':
        m = await import('flowchart.js')
        rendererCache.set(name, m.default)
        break
      case 'mermaid':
        // Mermaid v11 is loaded as a global UMD script because bundling its UMD build through webpack fails to
        // evaluate over file://. The first look-up of window.mermaid is what loads it (public/lazy-mermaid.js).
        rendererCache.set(name, await waitForGlobal('mermaid'))
        break
      case 'vega-lite': {
        m = await import('vega-embed')
        const vega = await import('vega')
        // Delimited data read without new Function (vegaFormats.js): the page's Content-Security-Policy.
        // Loaded here with Vega, not at the top: d3-dsv is an ES module the unit tests' loader does not read.
        ;(await import('./vegaFormats')).useSafeDelimitedFormats(vega.formats)
        // The chart's own data only, nothing fetched from a URL (vegaLoader.js, audit 2026-12-23 L20).
        rendererCache.set(name, (await import('./vegaLoader')).inlineDataEmbed(m.default, vega.loader))
        break
      }
      default:
        throw new Error(`Unknown diagram name ${name}`)
    }
  }

  return rendererCache.get(name)
}

export default loadRenderer

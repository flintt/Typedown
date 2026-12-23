import DOMPurify from 'dompurify'

export const isValidAttribute = (...args) => DOMPurify.isValidAttribute(...args)

// The editor's own class names, which its handlers and rules go by (a click on .ag-code-copy copies, .ag-hide hides,
// .td-done folds a done task): a document's raw HTML does not get them (audit 2026-12-23 L21) - a <span class="ag-...">
// was handled as the editor's own element. Its other classes stay (a document's own CSS, a theme's rules for them).
const APP_CLASS = /^(?:ag-|td-done$|line-numbers)/i
export const withoutAppClasses = value => String(value).split(/\s+/).filter(name => name && !APP_CLASS.test(name)).join(' ')

// Raw HTML is sanitized by an instance of its own, the class names filtered by its hook: the other uses of the sanitizer
// (pasted HTML, exports, diagrams) keep the classes they are given.
let rawHtmlPurify = null
const rawHtml = () => {
  if (!rawHtmlPurify) {
    rawHtmlPurify = DOMPurify(window)
    rawHtmlPurify.addHook('uponSanitizeAttribute', (_node, data) => {
      if (data.attrName === 'class') data.attrValue = withoutAppClasses(data.attrValue)
    })
  }
  return rawHtmlPurify
}

/** A config with RAW_HTML set (config/index.js RAW_HTML_PREVIEW_DOMPURIFY_CONFIG) goes to the raw HTML instance. */
export default (html, config, ...rest) => (config && config.RAW_HTML ? rawHtml() : DOMPurify).sanitize(html, config, ...rest)

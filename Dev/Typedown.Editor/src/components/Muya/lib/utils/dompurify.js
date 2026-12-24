import DOMPurify from 'dompurify'

export const isValidAttribute = (...args) => DOMPurify.isValidAttribute(...args)

// The editor's own class names, which its handlers and rules go by (a click on .ag-code-copy copies, .ag-hide hides,
// .td-done folds a done task): a document's raw HTML does not get them (audit 2026-12-23 L21) - a <span class="ag-...">
// was handled as the editor's own element. Its other classes stay (a document's own CSS, a theme's rules for them).
const APP_CLASS = /^(?:ag-|td-done$|line-numbers)/i
export const withoutAppClasses = value => String(value).split(/\s+/).filter(name => name && !APP_CLASS.test(name)).join(' ')

// The prefix DOMPurify's SANITIZE_NAMED_PROPS puts on a raw HTML element's id and name (fixed in DOMPurify; it does
// not prefix a value that already starts with it). config/index.js RAW_HTML_ID_PREFIX.
export const RAW_HTML_ID_PREFIX = 'user-content-'
const prefixed = id => id.startsWith(RAW_HTML_ID_PREFIX) ? id : RAW_HTML_ID_PREFIX + id

// The attributes that name other elements of the document by id, and so take the prefix their ids took (audit review
// 2026-12-23 4.2: with the ids alone prefixed, an inline SVG's gradient, clip path, marker, filter and mask drew as if
// absent, a <label for>, an image map, a table cell's headers, aria-labelledby pointed at nothing - and the export, which
// prefixes neither, drew them). A list of ids:
const ID_LIST_ATTRS = new Set([
  'for', 'headers', 'list', 'form', 'itemref', 'popovertarget', 'commandfor', 'anchor',
  'aria-activedescendant', 'aria-controls', 'aria-describedby', 'aria-details', 'aria-errormessage', 'aria-flowto',
  'aria-labelledby', 'aria-owns'
])
// A CSS value with url(#id) in it: SVG's paint, clipping, masking, filter and marker properties as attributes, and the
// style attribute (fill: url(#g)). Text attributes (title, alt, aria-label) are not touched.
const URL_REF_ATTRS = new Set([
  'style', 'fill', 'stroke', 'clip-path', 'mask', 'filter', 'marker', 'marker-start', 'marker-mid', 'marker-end', 'cursor'
])
// One character class between url( and #, not two \s* around an optional quote: those tried every way of splitting a
// long run of spaces (url( and 60,000 spaces took 5.9 s to open, the second audit review 2026-12-24, 5.1).
const URL_REF = /(url\([\s'"]*#)([^'")\s]*)/gi

/**
 * An attribute's value with its references to the document's ids prefixed as the ids are: only a reference to an id
 * in this document (#x, url(#x), an id list), never an outside address (url(pic.svg#x)), never twice. A link's href
 * (<a>, <area>, SVG's <a>) stays as written: the editor's click handling finds the prefixed id
 * (eventHandler/clickEvent.js scrollToAnchor), and the export's link works as written.
 */
export const prefixIdReferences = (tag, attrName, value) => {
  if (typeof value !== 'string' || !value) return value
  const name = attrName.toLowerCase()
  if (ID_LIST_ATTRS.has(name)) return value.replace(/\S+/g, prefixed)
  if (name === 'usemap') return value.replace(/^(\s*#)(.+)$/s, (_, hash, id) => hash + prefixed(id))
  if (name === 'href' || name === 'xlink:href') {
    const element = String(tag).toLowerCase()
    if (element === 'a' || element === 'area') return value
    return value.replace(/^(\s*#)(.+)$/s, (_, hash, id) => hash + prefixed(id))
  }
  if (URL_REF_ATTRS.has(name)) return value.replace(URL_REF, (_, head, id) => head + (id ? prefixed(id) : id))
  return value
}

// Raw HTML is sanitized by an instance of its own, the class names filtered by its hook: the other uses of the sanitizer
// (pasted HTML, exports, diagrams) keep the classes they are given. The same hook prefixes the references to ids
// (prefixIdReferences) as SANITIZE_NAMED_PROPS prefixes the ids.
let rawHtmlPurify = null
const rawHtml = () => {
  if (!rawHtmlPurify) {
    rawHtmlPurify = DOMPurify(window)
    rawHtmlPurify.addHook('uponSanitizeAttribute', (node, data) => {
      if (data.attrName === 'class') data.attrValue = withoutAppClasses(data.attrValue)
      else data.attrValue = prefixIdReferences(node.nodeName, data.attrName, data.attrValue)
    })
  }
  return rawHtmlPurify
}

/** A config with RAW_HTML set (config/index.js RAW_HTML_PREVIEW_DOMPURIFY_CONFIG) goes to the raw HTML instance. */
export default (html, config, ...rest) => (config && config.RAW_HTML ? rawHtml() : DOMPurify).sanitize(html, config, ...rest)

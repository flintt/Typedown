import { CLASS_OR_ID, BLOCK_TYPE6, RAW_HTML_ID_PREFIX } from '../../../config'
import { snakeToCamel } from '../../../utils'
import sanitize, { isValidAttribute, withoutAppClasses, prefixIdReferences } from '../../../utils/dompurify'

export default function htmlTag (h, cursor, block, token, outerClass) {
  const { tag, openTag, closeTag, children, attrs } = token
  // Even an empty inline element (an anchor target like <a id="x"></a>) hides its source in reading mode,
  // like every other marker. It used to be forced always-visible when it had no children, so the raw HTML
  // of an anchor showed in the reader (a Store review).
  // A tag with a closing tag (<u>…</u>, <mark>, <kbd>, <sub>, <sup>, <a>) shows them as bold shows its markers
  // (getClassName's edgesOnly): with the caret at one of them, not anywhere in its text - a click in the middle of an
  // underlined word showed <u></u> and the line jumped (the user, 2026-12-21, 76's other cases). <br>, void tags and
  // ruby as before.
  const paired = closeTag && tag.toLowerCase() !== 'ruby' && tag.toLowerCase() !== 'img'
  const className = this.getClassName(outerClass, block, token, cursor, paired ? { open: openTag.length, close: closeTag.length } : false)
  const childClass = this.innerClass(className, outerClass)
  const tagClassName = className === CLASS_OR_ID.AG_HIDE ? className : CLASS_OR_ID.AG_HTML_TAG
  const { start, end } = token.range
  const openContent = this.highlight(h, block, start, start + openTag.length, token)
  const closeContent = closeTag
    ? this.highlight(h, block, end - closeTag.length, end, token)
    : ''

  const anchor = Array.isArray(children) && tag !== 'ruby' // important
    ? children.reduce((acc, to) => {
      const chunk = this[snakeToCamel(to.type)](h, cursor, block, to, childClass)
      return Array.isArray(chunk) ? [...acc, ...chunk] : [...acc, chunk]
    }, [])
    : ''

  switch (tag.toLowerCase()) {
    // Handle html img.
    case 'img': {
      return this.image(h, cursor, block, token, outerClass)
    }
    case 'br': {
      // The <br> renders as an actual line break either way. Its source text goes in a marker span that is
      // shown, greyed, only while the caret is in it, and hidden otherwise — so a reader sees the break,
      // not the literal "<br>". Same rule as every other inline marker (getClassName).
      const brMarker = this.getClassName(outerClass, block, token, cursor)
      return [h(`span.${CLASS_OR_ID.AG_HTML_TAG}.${brMarker}`, openContent), h(tag)]
    }
    default:
      // handle void html tag
      if (!closeTag) {
        return [h(`span.${CLASS_OR_ID.AG_HTML_TAG}`, openContent)]
      } else if (tag === 'ruby') {
        return this.htmlRuby(h, cursor, block, token, outerClass)
      } else {
        // if  tag is a block level element, use a inline element `span` to instead.
        // Because we can not nest a block level element in span element(line is span element)
        // we also recommand user not use block level element in paragraph. use block element in html block.
        // Use code !sanitize(`<${tag}>`) to filter some malicious tags. for example: <embed>.
        let selector = BLOCK_TYPE6.includes(tag) || !sanitize(`<${tag}>`) ? 'span' : tag
        selector += `.${CLASS_OR_ID.AG_INLINE_RULE}.${CLASS_OR_ID.AG_RAW_HTML}`
        const data = {
          attrs: {},
          dataset: {
            start,
            end,
            raw: token.raw
          }
        }

        // Disable spell checking for these tags
        if (tag === 'code' || tag === 'kbd') {
          Object.assign(data.attrs, { spellcheck: 'false' })
        }

        // The id and name prefixed, the editor's own class names left out, as in an HTML block (audit 2026-12-23 L21:
        // config RAW_HTML_PREVIEW_DOMPURIFY_CONFIG), and the references to ids (for, aria-describedby, url(#x) in a style)
        // prefixed with them (utils/dompurify.js prefixIdReferences). The id goes in as an attribute, not into the selector, where a
        // "." or "#" in it was read as more class names.
        if (attrs.id) {
          data.attrs.id = attrs.id.startsWith(RAW_HTML_ID_PREFIX) ? attrs.id : RAW_HTML_ID_PREFIX + attrs.id
        }
        if (attrs.class && /\S/.test(attrs.class)) {
          for (const className of withoutAppClasses(attrs.class).split(' ')) {
            if (/^[A-Za-z_-][\w-]*$/.test(className)) selector += `.${className}`
          }
        }

        for (const attr of Object.keys(attrs)) {
          if (attr !== 'id' && attr !== 'class') {
            const attrData = attrs[attr]
            if (isValidAttribute(tag, attr, attrData)) {
              data.attrs[attr] = attr.toLowerCase() === 'name'
                ? (String(attrData).startsWith(RAW_HTML_ID_PREFIX) ? attrData : RAW_HTML_ID_PREFIX + attrData)
                : prefixIdReferences(tag, attr, attrData)
            }
          }
        }

        return [
          h(`span.${tagClassName}.${CLASS_OR_ID.AG_OUTPUT_REMOVE}`, {
            attrs: {
              spellcheck: 'false'
            }
          }, openContent),
          h(`${selector}`, data, anchor),
          h(`span.${tagClassName}.${CLASS_OR_ID.AG_OUTPUT_REMOVE}`, {
            attrs: {
              spellcheck: 'false'
            }
          }, closeContent)
        ]
      }
  }
}

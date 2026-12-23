import katex from 'katex'
import prism, { loadedLanguages, transformAliasToOrigin } from '../../../prism/'
// mhchem's \ce, added to the KaTeX imported above: the package's ES module build of the extension extends the
// ES module KaTeX (its UMD file in dist/ extends the CommonJS copy, which nothing here renders with).
import 'katex/contrib/mhchem'
import { texColors } from '../texColors'
import { CLASS_OR_ID, DEVICE_MEMORY, PREVIEW_DOMPURIFY_CONFIG, RAW_HTML_PREVIEW_DOMPURIFY_CONFIG, HAS_TEXT_BLOCK_REG } from '../../../config'
import { tokenizer } from '../../'
import { snakeToCamel, sanitize, escapeHTML, getLongUniqueId, getImageInfo } from '../../../utils'
import { h, trustedHtmlToVNode } from '../snabbdom'
import { reviewBlockMarks, reviewStrips, withReviewLights } from '../review'
import { foldDataUrisInHtml } from 'services/dataUriFold'
import { codeMarks } from '../codeMarks'

// todo@jocs any better solutions?
const MARKER_HASK = {
  '<': `%${getLongUniqueId()}%`,
  '>': `%${getLongUniqueId()}%`,
  '"': `%${getLongUniqueId()}%`,
  "'": `%${getLongUniqueId()}%`
}

const getHighlightHtml = (text, highlights, escape = false, handleLineEnding = false) => {
  let code = ''
  let pos = 0
  const getEscapeHTML = (className, content) => {
    return `${MARKER_HASK['<']}span class=${MARKER_HASK['"']}${className}${MARKER_HASK['"']}${MARKER_HASK['>']}${content}${MARKER_HASK['<']}/span${MARKER_HASK['>']}`
  }

  for (const highlight of highlights) {
    const { start, end, active } = highlight
    code += text.substring(pos, start)
    const className = active ? 'ag-highlight' : 'ag-selection'
    let highlightContent = text.substring(start, end)
    if (handleLineEnding && text.endsWith('\n') && end === text.length) {
      highlightContent = highlightContent.substring(start, end - 1) +
      (escape
        ? getEscapeHTML('ag-line-end', '\n')
        : '<span class="ag-line-end">\n</span>')
    }
    code += escape
      ? getEscapeHTML(className, highlightContent)
      : `<span class="${className}">${highlightContent}</span>`
    pos = end
  }
  if (pos !== text.length) {
    if (handleLineEnding && text.endsWith('\n')) {
      code += text.substring(pos, text.length - 1) +
      (escape
        ? getEscapeHTML('ag-line-end', '\n')
        : '<span class="ag-line-end">\n</span>')
    } else {
      code += text.substring(pos)
    }
  }
  return escapeHTML(code)
}

// A search's matches by the block they are in, made once per search: looked for block by block, a search for one letter
// in a long document (100,000 matches and more) cost every block drawn a pass over all of them.
let indexedMatches = null
let indexedLength = -1
let matchesByKey = null
const highlightsOf = (matches, key) => {
  if (!matches.length) return matches
  if (matches !== indexedMatches || matches.length !== indexedLength) {
    matchesByKey = new Map()
    for (const m of matches) {
      const list = matchesByKey.get(m.key)
      if (list) list.push(m)
      else matchesByKey.set(m.key, [m])
    }
    indexedMatches = matches
    indexedLength = matches.length
  }
  return matchesByKey.get(key) || []
}

const hasReferenceToken = tokens => {
  let result = false
  const travel = tokens => {
    for (const token of tokens) {
      if (/reference_image|reference_link/.test(token.type)) {
        result = true
        break
      }
      if (Array.isArray(token.children) && token.children.length) {
        travel(token.children)
      }
    }
  }
  travel(tokens)
  return result
}

export default function renderLeafBlock (parent, block, activeBlocks, matches, useCache = false) {
  const { cursor } = this.muya.contentState
  let selector = this.getSelector(block, activeBlocks)
  // highlight search key in block
  const searchLights = highlightsOf(matches, block.key)
  const {
    text,
    type,
    checked,
    key,
    lang,
    functionType,
    editable
  } = block
  // Review mode's marks of this leaf (StateRender.reviewMarks): its inserted runs go with the search's highlights.
  const isCode = functionType === 'codeContent' || functionType === 'languageInput'
  const ownMarks = this.reviewMarks ? this.reviewMarks.get(key) : null
  // A code block's text (services/reviewMap.ts marks it `code`): its runs put in Prism's markup (codeMarks), word by word
  // like a paragraph's (the user, 2026-12-23), not one bar beside the block.
  const inlineCode = functionType === 'codeContent' && !!ownMarks && !!ownMarks.code
  // Nothing of review in a block drawn whole (a formula, a diagram, HTML): a mark in its source broke the drawing (the
  // user, 2026-11-07); its bar is drawn beside the block (assets/styles/index.css).
  const drawnWhole = isCode && !inlineCode && /^(?:latex|mermaid|flowchart|sequence|plantuml|vega-lite|html)$/.test(lang || '')
  const reviewMarks = ownMarks && drawnWhole ? (ownMarks.whole || ownMarks.segments.length ? { segments: [], sources: [], whole: ownMarks.whole || (ownMarks.segments[0] && ownMarks.segments[0].rid) } : null) : ownMarks
  const highlights = reviewMarks && reviewMarks.segments.length && !isCode ? withReviewLights(searchLights, reviewMarks.segments) : searchLights
  // (Runs past the text's end left out: the marks are a moment behind the text as it is typed.)
  const codeLights = inlineCode && reviewMarks.segments.length
    ? withReviewLights(searchLights, reviewMarks.segments.filter(s => s.end <= (text || '').length))
    : searchLights

  const data = {
    props: {},
    attrs: {},
    dataset: {},
    style: {}
  }

  let children = ''

  if (text) {
    let tokens = []
    if (highlights.length === 0 && this.tokenCache.has(text)) {
      tokens = this.tokenCache.get(text)
    } else if (
      HAS_TEXT_BLOCK_REG.test(type) &&
      functionType !== 'codeContent' &&
      functionType !== 'languageInput'
    ) {
      const hasBeginRules = /paragraphContent|atxLine/.test(functionType)

      tokens = tokenizer(text, {
        highlights,
        hasBeginRules,
        labels: this.labels,
        options: this.muya.options
      })
      const hasReferenceTokens = hasReferenceToken(tokens)
      if (highlights.length === 0 && useCache && DEVICE_MEMORY >= 4 && !hasReferenceTokens) {
        this.tokenCache.set(text, tokens)
      }
    }

    children = tokens.reduce((acc, token) => [...acc, ...this[snakeToCamel(token.type)](h, cursor, block, token)], [])
  }

  if (editable === false) {
    Object.assign(data.attrs, {
      spellcheck: 'false',
      contenteditable: 'false'
    })
  }

  if (type === 'div') {
    const code = this.codeCache.get(block.preSibling)
    switch (functionType) {
      case 'html': {
        selector += `.${CLASS_OR_ID.AG_HTML_PREVIEW}`
        Object.assign(data.attrs, { spellcheck: 'false' })

        const { disableHtml } = this.muya.options
        // Ids prefixed, the editor's class names taken out (config RAW_HTML_PREVIEW_DOMPURIFY_CONFIG, audit L21).
        const htmlContent = sanitize(code, RAW_HTML_PREVIEW_DOMPURIFY_CONFIG, disableHtml)

        // handle empty html bock
        if (/^<([a-z][a-z\d]*)[^>]*?>(\s*)<\/\1>$/.test(htmlContent.trim())) {
          children = trustedHtmlToVNode('<div class="ag-empty">&lt;Empty HTML Block&gt;</div>')
        } else {
          const parser = new DOMParser()
          const doc = parser.parseFromString(htmlContent, 'text/html')
          const imgs = doc.documentElement.querySelectorAll('img')
          for (const img of imgs) {
            const src = img.getAttribute('src')
            // DOMPurify removes unsafe/invalid image URLs. The remaining img is still valid HTML, but there is
            // no path for getImageInfo to resolve; leave it without a source instead of crashing the editor.
            if (!src) continue
            const imageInfo = getImageInfo(src)
            if ((window.localImageEndpoint && imageInfo.src.startsWith(window.localImageEndpoint + '?')) ||
                (window.httpImageEndpoint && imageInfo.src.startsWith(window.httpImageEndpoint + '?'))) img.setAttribute('crossorigin', 'anonymous')
            img.setAttribute('src', imageInfo.src)
          }

          children = trustedHtmlToVNode(doc.documentElement.querySelector('body').innerHTML)
        }
        break
      }
      case 'multiplemath': {
        const key = `${code}_display_math`
        selector += `.${CLASS_OR_ID.AG_CONTAINER_PREVIEW}`
        Object.assign(data.attrs, { spellcheck: 'false' })
        if (code === '') {
          children = '< Empty Mathematical Formula >'
          selector += `.${CLASS_OR_ID.AG_EMPTY}`
        } else {
          try {
            children = this.mathFor(key, () => trustedHtmlToVNode(katex.renderToString(texColors(code), {
              displayMode: true
            })))
          } catch (err) {
            children = '< Invalid Mathematical Formula >'
            selector += `.${CLASS_OR_ID.AG_MATH_ERROR}`
          }
        }
        break
      }
      case 'mermaid': {
        selector += `.${CLASS_OR_ID.AG_CONTAINER_PREVIEW}`
        Object.assign(data.attrs, { spellcheck: 'false' })
        if (code === '') {
          children = '< Empty Mermaid Block >'
          selector += `.${CLASS_OR_ID.AG_EMPTY}`
        } else {
          children = 'Loading...'
          this.mermaidCache.set(`#${block.key}`, {
            code,
            functionType
          })
        }
        break
      }
      case 'flowchart':
      case 'sequence':
      case 'plantuml':
      case 'vega-lite': {
        selector += `.${CLASS_OR_ID.AG_CONTAINER_PREVIEW}`
        Object.assign(data.attrs, { spellcheck: 'false' })
        if (code === '') {
          children = '< Empty Diagram Block >'
          selector += `.${CLASS_OR_ID.AG_EMPTY}`
        } else {
          children = 'Loading...'
          this.diagramCache.set(`#${block.key}`, {
            code,
            functionType
          })
        }
        break
      }
    }
  } else if (type === 'input') {
    const { fontSize, lineHeight } = this.muya.options

    Object.assign(data.attrs, {
      type: 'checkbox',
      style: `top: ${(fontSize * lineHeight / 2 - 8).toFixed(2)}px`
    })

    selector = `${type}#${key}.${CLASS_OR_ID.AG_TASK_LIST_ITEM_CHECKBOX}`
    if (checked) {
      Object.assign(data.attrs, {
        checked: true
      })
      selector += `.${CLASS_OR_ID.AG_CHECKBOX_CHECKED}`
    }
    children = ''
  } else if (type === 'span' && functionType === 'codeContent') {
    const code = getHighlightHtml(text, searchLights, true, true)
      .replace(new RegExp(MARKER_HASK['<'], 'g'), '<')
      .replace(new RegExp(MARKER_HASK['>'], 'g'), '>')
      .replace(new RegExp(MARKER_HASK['"'], 'g'), '"')
      .replace(new RegExp(MARKER_HASK["'"], 'g'), "'")

    // transform alias to original language
    const transformedLang = transformAliasToOrigin([lang])[0]
    // A raw HTML block's source while the caret is not in it: hidden, so not highlighted (renderContainerBlock).
    const grammar = transformedLang && prism.languages[transformedLang]
    if (!this.plainHtmlSource && grammar && /\S/.test(text) && loadedLanguages.has(transformedLang)) {
      // Prism's markup of the text, the search's marks and the line end put in after it in one pass (codeMarks). Put
      // back by Prism's keep-markup plugin they cost a walk of the whole block from its top each: 1000 matches in one
      // code block took 11 s to draw, 3000 did not finish in two minutes (the review's P27, find-code-check.js).
      selector += `.language-${transformedLang}`
      // A picture's base64 in a code line (an <img src="data:..."> in a raw HTML block) as a short label.
      children = trustedHtmlToVNode(foldDataUrisInHtml(codeMarks(prism.highlight(text, grammar, transformedLang), text, codeLights)))
    } else if (codeLights !== searchLights) {
      // Plain code (```text) with review's runs: its escaped text, the runs put in the same way.
      children = trustedHtmlToVNode(foldDataUrisInHtml(codeMarks(escapeHTML(text), text, codeLights)))
    } else {
      children = trustedHtmlToVNode(foldDataUrisInHtml(code))
    }
  } else if (type === 'span' && functionType === 'languageInput') {
    const escapedText = sanitize(text, PREVIEW_DOMPURIFY_CONFIG, true)
    const html = getHighlightHtml(escapedText, searchLights, true)
    children = trustedHtmlToVNode(html)
  } else if (type === 'span' && functionType === 'footnoteInput') {
    Object.assign(data.attrs, { spellcheck: 'false' })
  }

  if (reviewMarks) {
    selector = reviewBlockMarks(selector, data, reviewMarks, isCode, inlineCode)
    const above = reviewStrips(reviewMarks, 'above', isCode), below = reviewStrips(reviewMarks, 'below', isCode)
    // (A leaf's children may be its text alone, a string: kept one child, not spread into its characters.)
    const own = Array.isArray(children) ? children : children === '' ? [] : [children]
    if (above.length || below.length) children = [...above, ...own, ...below]
  }

  if (!block.parent) {
    return h(selector, data, [this.renderIcon(block), ...children])
  } else {
    return h(selector, data, children)
  }
}

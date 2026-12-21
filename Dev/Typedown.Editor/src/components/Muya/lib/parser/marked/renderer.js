import defaultOptions from './options'
import { cleanUrl, escape } from './utils'

/**
 * Renderer
 */

function Renderer (options = {}) {
  this.options = options || defaultOptions
}

Renderer.prototype.frontmatter = function (text) {
  return `<pre class="front-matter">\n${text}</pre>\n`
}

Renderer.prototype.multiplemath = function (text) {
  let output = ''
  if (this.options.mathRenderer) {
    const displayMode = true
    output = this.options.mathRenderer(text, displayMode)
  }
  return output || `<pre class="multiple-math">\n${text}</pre>\n`
}

Renderer.prototype.inlineMath = function (math) {
  let output = ''
  if (this.options.mathRenderer) {
    const displayMode = false
    output = this.options.mathRenderer(math, displayMode)
  }
  return output || math
}

Renderer.prototype.emoji = function (text, emoji) {
  if (this.options.emojiRenderer) {
    return this.options.emojiRenderer(emoji)
  } else {
    return text
  }
}

Renderer.prototype.script = function (content, marker) {
  const tagName = marker === '^' ? 'sup' : 'sub'
  // As text, as the editor shows it (^<b>^ is "<b>" raised, not a tag).
  return `<${tagName}>${escape(content)}</${tagName}>`
}

Renderer.prototype.footnoteIdentifier = function (identifier, { footnoteId, footnoteIdentifierId, order }) {
  return `<a href="#${footnoteId ? `fn${footnoteId}` : ''}" class="footnote-ref" id="fnref${footnoteIdentifierId}" role="doc-noteref"><sup>${order || identifier}</sup></a>`
}

Renderer.prototype.footnote = function (footnote) {
  return '<section class="footnotes" role="doc-endnotes">\n<hr />\n<ol>\n' + footnote + '</ol>\n</section>\n'
}

Renderer.prototype.footnoteItem = function (content, { footnoteId, footnoteIdentifierId }) {
  return `<li id="fn${footnoteId}" role="doc-endnote">${content}<a href="#${footnoteIdentifierId ? `fnref${footnoteIdentifierId}` : ''}" class="footnote-back" role="doc-backlink">↩︎</a></li>`
}

Renderer.prototype.code = function (code, infostring, escaped, codeBlockStyle) {
  const lang = (infostring || '').match(/\S*/)[0]
  if (this.options.highlight) {
    const out = this.options.highlight(code, lang)
    if (out !== null && out !== code) {
      escaped = true
      code = out
    }
  }

  let className = codeBlockStyle === 'fenced' ? 'fenced-code-block' : 'indented-code-block'
  className = lang ? `${className} ${this.options.langPrefix}${escape(lang, true)}` : className

  return '<pre><code class="' +
    className +
    '">' +
    (escaped ? code : escape(code, true)) +
    '</code></pre>\n'
}

// A <details> block (detailsBlock.js): as GitHub shows one, its summary as written.
Renderer.prototype.details = function (summary, open, body) {
  return `<details${open ? ' open' : ''}>\n${summary === null ? '' : `<summary>${summary}</summary>\n`}${body}</details>\n`
}

Renderer.prototype.blockquote = function (quote) {
  return '<blockquote>\n' + quote + '</blockquote>\n'
}

Renderer.prototype.html = function (html) {
  return html
}

Renderer.prototype.heading = function (text, level, raw, slugger, headingStyle) {
  if (this.options.headerIds) {
    return '<h' +
      level +
      ' id="' +
      this.options.headerPrefix +
      slugger.slug(raw) +
      '" class="' +
      headingStyle +
      '">' +
      text +
      '</h' +
      level +
      '>\n'
  }
  // ignore IDs
  return '<h' + level + '>' + text + '</h' + level + '>\n'
}

Renderer.prototype.hr = function () {
  return this.options.xhtml ? '<hr/>\n' : '<hr>\n'
}

Renderer.prototype.list = function (body, ordered, start, taskList, delimiter) {
  const type = ordered ? 'ol' : 'ul'
  const startatt = (ordered && start !== 1) ? (' start="' + start + '"') : ''
  // Numbered 1) 2): HTML has no such list type, the styles (and the Word export) read the attribute.
  const delimiteratt = (ordered && delimiter === ')') ? ' data-delimiter=")"' : ''
  return '<' + type + startatt + delimiteratt + '>\n' + body + '</' + type + '>\n'
}

Renderer.prototype.listitem = function (text, checked) {
  // normal list
  if (checked === undefined) {
    return '<li>' + text + '</li>\n'
  }

  // task list
  return '<li class="task-list-item"><input type="checkbox"' +
    (checked ? ' checked=""' : '') +
    ' disabled=""' +
    (this.options.xhtml ? ' /' : '') +
    '> ' +
    text +
    '</li>\n'
}

Renderer.prototype.paragraph = function (text) {
  // An empty paragraph is an extra blank line of the source (or an empty line the reader made with Enter). With the
  // "show extra blank lines" setting it keeps a line's height, as it has in the editor; otherwise it collapses.
  if (text === '' && this.options.showBlankLines) return '<p><br></p>\n'
  return '<p>' + text + '</p>\n'
}

Renderer.prototype.table = function (header, body) {
  if (body) body = '<tbody>' + body + '</tbody>'

  return '<table>\n' +
    '<thead>\n' +
    header +
    '</thead>\n' +
    body +
    '</table>\n'
}

Renderer.prototype.tablerow = function (content) {
  return '<tr>\n' + content + '</tr>\n'
}

Renderer.prototype.tablecell = function (content, flags) {
  const type = flags.header ? 'th' : 'td'
  const align = flags.align ? ' align="' + flags.align + '"' : ''
  const width = typeof flags.width === 'number' ? ' style="width:' + flags.width + '%"' : ''
  return '<' + type + align + width + '>' + content + '</' + type + '>\n'
}

// span level renderer
Renderer.prototype.strong = function (text) {
  return '<strong>' + text + '</strong>'
}

Renderer.prototype.em = function (text) {
  return '<em>' + text + '</em>'
}

Renderer.prototype.codespan = function (text) {
  return '<code>' + text + '</code>'
}

Renderer.prototype.br = function () {
  return this.options.xhtml ? '<br/>' : '<br>'
}

Renderer.prototype.del = function (text) {
  return '<del>' + text + '</del>'
}

Renderer.prototype.mark = function (text) {
  return '<mark>' + text + '</mark>'
}

Renderer.prototype.link = function (href, title, text) {
  href = cleanUrl(this.options.sanitize, this.options.baseUrl, href)
  if (href === null) {
    return text
  }
  let out = '<a href="' + escape(href) + '"'
  if (title) {
    out += ' title="' + title + '"'
  }
  out += '>' + text + '</a>'
  return out
}

Renderer.prototype.image = function (href, title, text) {
  if (!href) {
    return text
  }

  // Fix ASCII and UNC paths on Windows (#1997).
  if (/^(?:[a-zA-Z]:\\|[a-zA-Z]:\/).+/.test(href)) {
    href = 'file:///' + href.replace(/\\/g, '/')
  } else if (/^\\\?\\.+/.test(href)) {
    // NOTE: Only check for "\?\" instead of "\\?\" because URL escaping removes the first "\".
    href = 'file:///' + href.substring(3).replace(/\\/g, '/')
  } else if (/^\/.+/.test(href)) {
    // Be consistent but it's not needed.
    href = 'file://' + href
  }

  href = cleanUrl(this.options.sanitize, this.options.baseUrl, href)
  if (href === null) {
    return text
  }

  let out = '<img src="' + href + '" alt="' + text.replace(/\*/g, '') + '"'
  if (title) {
    out += ' title="' + title + '"'
  }
  out += this.options.xhtml ? '/>' : '>'
  return out
}

Renderer.prototype.text = function (text) {
  return text
}

Renderer.prototype.toc = function () {
  if (this.options.tocRenderer) {
    return this.options.tocRenderer()
  }
  return ''
}

export default Renderer

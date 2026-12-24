import { escapeCharacters } from './escapeCharacter'

/* eslint-disable no-useless-escape */
export const beginRules = {
  hr: /^(\*{3,}$|^\-{3,}$|^\_{3,}$)/,
  code_fense: /^(`{3,})([^`]*)$/,
  header: /(^ {0,3}#{1,6}(\s{1,}|$))/,
  // The same matches and groups as /^( {0,3}\[)([^\]]+?)(\\*)(\]: *)(<?)([^\s>]+)(>?)(?:( +)(["'(]?)([^\n"'\(\)]+)\9)?( *)$/,
  // with the backtracking that could never succeed cut off (audit 2026-12-23, H4): the label's end tried only where a
  // run of backslashes starts, the spaces before a title all taken (all but one when nothing follows them), the title
  // taken whole. Before, "[" and 4000 backslashes took 21 ms and "[a]: u", 4000 spaces and a '"' 22 seconds, and
  // collectLabels runs it on every leaf block at every key. Checked against the old one in catastrophicRegex.test.js.
  reference_definition: /^( {0,3}\[)([^\]]+?)(?:(?<!\\)|(?<=^ {0,3}\[\\))(\\*)(\]: *)(<?)([^\s>]+)(>?)(?:( +)(?=[^ ]| $)(["'(]?)([^\n"'\(\)]+)(?![^\n"'\(\)])\9)?( *)$/,

  // extra syntax (not belogs to GFM)
  multiple_math: /^(\$\$)$/
}

export const inlineRules = {
  strong: /^(\*\*|__)(?=\S)([\s\S]*?[^\s\\])(\\*)\1(?!(\*|_))/, // can nest
  // A * italic's text may not end in "*"; a _ one's may: _**x**_ is italic around bold. The "*" was refused for _ too,
  // and _**x**_ was drawn as its marks, with no format to show or take off (2026-11-14).
  em: /^(\*|_)(?=\S)([\s\S]*?(?:(?!\1)[^\s\\]|_))(\\*)\1(?!\1)/, // can nest
  // CommonMark: the run of backticks it opens with, up to the next run of exactly as many (backticks of other lengths
  // inside it are its text). `.{2,}` took everything up to the line's last matching run: `` a`b `` and ``` a``b ``` in
  // one sentence came out as one code span.
  inline_code: /^(`+)([^`]|[^`][\s\S]*?[^`])\1(?!`)/,
  // The text's backslashes before "]" tried from where their run starts only (a later start can only succeed where the
  // earlier one did), and the address's "(\\*)" before ")" made "()": after the greedy (.*) it could only ever be
  // empty. The same matches and groups; "[" or "![" and n backslashes are linear, not quadratic (H4).
  image: /^(\!\[)(.*?)(?<!\\)(\\*)\]\((.*)()\)/,
  link: /^(\[)((?:\[[^\]]*\]|[^\[\]]|\](?=[^\[]*\]))*?)(?<!\\)(\\*)\]\((.*)()\)/, // can nest
  emoji: /^(:)([a-z_\d+-]+?)\1/,
  del: /^(~{2})(?=\S)([\s\S]*?\S)(\\*)\1/, // can nest
  mark: /^(={2})(?=\S)([\s\S]*?\S)(\\*)\1/, // ==highlight==, can nest; asked for in the Store reviews three times
  auto_link: /^<(?:([a-zA-Z]{1}[a-zA-Z\d\+\.\-]{1,31}:[^ <>]*)|([a-zA-Z0-9.!#$%&'*+/=?^_`{|}~-]+@[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?(?:\.[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)*))>/,
  // (extended www autolink|extended url autolink|extended email autolink) the email regexp is the same as auto_link.
  auto_link_extension: /^(?:(www\.[a-z_-]+\.[a-z]{2,}(?::[0-9]{1,5})?(?:\/[\S]*)?)|(http(?:s)?:\/\/(?:[a-z0-9\-._~]+\.[a-z]{2,}|[0-9.]+|localhost|\[[a-f0-9.:]+\])(?::[0-9]{1,5})?(?:\/[\S]*)?)|([a-zA-Z0-9.!#$%&'*+/=?^_`{|}~-]+@[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?(?:\.[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)*))(?=\s|$)/,
  // As in image and link: the label's trailing backslashes tried from their run's start (or from the label's only
  // character, which may itself be a backslash).
  reference_link: /^\[([^\]]+?)(?:(?<!\\)|(?<=^\[\\))(\\*)\](?:\[([^\]]*?)(?<!\\)(\\*)\])?/,
  reference_image: /^\!\[([^\]]+?)(?:(?<!\\)|(?<=^!\[\\))(\\*)\](?:\[([^\]]*?)(?<!\\)(\\*)\])?/,
  tail_header: /^(\s{1,}#{1,})(\s*)$/,
  // Raw html. The open tag was "<name *[^\n<>]* *(?:\/)?>": every part of it after the name can take a space, so "<a"
  // and 4000 spaces with no ">" took 27 seconds to fail (cubic; audit 2026-12-23, H4). It matched exactly a name and
  // then anything up to the first ">" before a "<" or a line break, the name the longest it could be, which is what
  // this says: the same matches and groups ($3 the name, $2 the open tag) in linear time.
  html_tag: /^(<!--[\s\S]*?-->|(<([a-zA-Z][a-zA-Z\d-]*)(?![a-zA-Z\d-])[^\n<>]*>)(?:([\s\S]*?)(<\/\3 *>))?)/,
  html_escape: new RegExp(`^(${escapeCharacters.join('|')})`, 'i'),
  soft_line_break: /^(\n)(?!\n)/,
  hard_line_break: /^( {2,})(\n)(?!\n)/,

  // patched math marker `$`
  backlash: /^(\\)([\\`*{}\[\]()#+\-.!_>~:\|\<\>$]{1})/,

  // Markdown extensions (not belongs to GFM and Commonmark)
  inline_math: /^(\$)(?!\s)([^\$]*?[^\s\$\\])(\\*)\1(?![\d$])/,
  // LaTeX's \( ... \), with the bracketMath option (Settings > Editor).
  bracket_inline_math: /^(\\\()([\s\S]+?)(\\\))/
}

// Markdown extensions (not belongs to GFM and Commonmark)
export const inlineExtensionRules = {
  // This is not the best regexp, because it not support `2^2\\^`.
  superscript: /^(\^)((?:[^\^\s]|(?<=\\)\1|(?<=\\) )+?)(?<!\\)\1(?!\1)/,
  subscript: /^(~)((?:[^~\s]|(?<=\\)\1|(?<=\\) )+?)(?<!\\)\1(?!\1)/,
  footnote_identifier: /^(\[\^)([^\^\[\]\s]+?)(?<!\\)\]/
}
/* eslint-enable no-useless-escape */

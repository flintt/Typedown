import '../config' // first: config and utils import each other, and config needs utils done
import { tokenizer } from './index'
import marked from './marked/index'

// Settings > Editor > Superscript and subscript (todo F07): ^text^ and ~text~ with the option, in the editor's tokens
// and in the HTML the exports and copies make (the marked fork). ~~text~~ is strikethrough either way, and without the
// option ^ and ~ are text.
const shape = tokens => tokens.map(t => t.children ? `${t.type}(${shape(t.children)})` : t.type === 'text' ? `text:${t.content}` : `${t.type}:${t.marker ?? ''}${t.content ?? t.raw}`).join(' ')
const editor = (text, on) => shape(tokenizer(text, { options: { superSubScript: on } }))
const exported = (text, on) => marked(text, { superSubScript: on, footnote: true })

describe('the editor (Muya tokens)', () => {
  test.each([
    ['superscript', 'x^2^ y', 'text:x super_sub_script:^2 text: y'],
    ['subscript', 'H~2~O', 'text:H super_sub_script:~2 text:O'],
    ['both, next to each other', 'x^2^~i~', 'text:x super_sub_script:^2 super_sub_script:~i'],
    ['strikethrough stays', '~~gone~~ and H~2~O', 'del(text:gone) text: and H super_sub_script:~2 text:O'],
    ['a space inside is not one', 'a ~b c~ d', 'text:a ~b c~ d']
  ])('%s, on', (_, text, tokens) => expect(editor(text, true)).toBe(tokens))

  test.each([
    ['superscript', 'x^2^ y', 'text:x^2^ y'],
    ['subscript', 'H~2~O', 'text:H~2~O'],
    ['strikethrough', '~~gone~~', 'del(text:gone)']
  ])('%s, off', (_, text, tokens) => expect(editor(text, false)).toBe(tokens))
})

describe('the exports (marked)', () => {
  test.each([
    ['superscript', 'x^2^ y\n', '<p>x<sup>2</sup> y</p>\n'],
    ['subscript', 'H~2~O\n', '<p>H<sub>2</sub>O</p>\n'],
    ['both, next to each other', 'x^2^~i~\n', '<p>x<sup>2</sup><sub>i</sub></p>\n'],
    ['strikethrough stays', '~~gone~~ and H~2~O\n', '<p><del>gone</del> and H<sub>2</sub>O</p>\n'],
    ['the content is text', 'a^<b>^\n', '<p>a<sup>&lt;b&gt;</sup></p>\n']
  ])('%s, on', (_, text, html) => expect(exported(text, true)).toBe(html))

  test.each([
    ['superscript', 'x^2^ y\n', '<p>x^2^ y</p>\n'],
    ['subscript', 'H~2~O\n', '<p>H~2~O</p>\n'],
    ['strikethrough', '~~gone~~\n', '<p><del>gone</del></p>\n']
  ])('%s, off', (_, text, html) => expect(exported(text, false)).toBe(html))
})

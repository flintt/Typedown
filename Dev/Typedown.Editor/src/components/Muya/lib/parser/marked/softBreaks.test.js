import marked from './index'

// A paragraph's single line endings in the exports (services/exportHtml.js, Copy as HTML) after Settings > Editor > Join
// the lines of a paragraph: off (the default), each a line break, as the editor and reading mode show the lines; on,
// joined as CommonMark has it, and with nothing between two CJK characters, as reading mode joins them.
const off = markdown => marked(markdown, { footnote: true, softBreaks: 'br' })
const on = markdown => marked(markdown, { footnote: true, softBreaks: 'join' })

describe('soft line breaks in the exports, the setting off', () => {
  test.each([
    ['a paragraph', 'Line one\nLine two\nLine three\n', '<p>Line one<br>Line two<br>Line three</p>\n'],
    ['Chinese lines', '第一行文字\n第二行文字\n', '<p>第一行文字<br>第二行文字</p>\n'],
    ['a quote', '> Line one\n> Line two\n', '<blockquote>\n<p>Line one<br>Line two</p>\n</blockquote>\n'],
    ['a list item', '- Line one\n  Line two\n- next\n', /<li>Line one<br>Line two<\/li>/],
    ['inside emphasis', '*one\ntwo*\n', '<p><em>one<br>two</em></p>\n'],
    ['after emphasis', '**one**\ntwo\n', '<p><strong>one</strong><br>two</p>\n'],
    ['a link\'s text', '[one\ntwo](u)\n', '<p><a href="u">one<br>two</a></p>\n'],
    ['a space at a line end', 'one \ntwo\n', '<p>one<br>two</p>\n'],
    ['spaces about several breaks', 'one \n two \nthree\nfour\n', '<p>one<br>two<br>three<br>four</p>\n'],
    ['an escaped backslash at a line end', 'one\\\\\ntwo\n', '<p>one\\<br>two</p>\n']
  ])('%s', (what, markdown, expected) => {
    if (typeof expected === 'string') expect(off(markdown)).toBe(expected)
    else expect(off(markdown)).toMatch(expected)
  })

  test('XHTML asked for: <br/>', () => {
    expect(marked('one\ntwo\n', { softBreaks: 'br', xhtml: true })).toBe('<p>one<br/>two</p>\n')
  })

  test('hard breaks stay one break each', () => {
    expect(off('one  \ntwo\\\nthree\n')).toBe('<p>one<br>two<br>three</p>\n')
  })

  test('code, math, front matter and HTML blocks are untouched', () => {
    expect(off('```\na\nb\n```\n')).toMatch(/<code[^>]*>a\nb<\/code>/)
    expect(off('    a\n    b\n')).toMatch(/<code[^>]*>a\nb\n?<\/code>/)
    expect(off('`a\nb`\n')).toBe('<p><code>a b</code></p>\n')
    expect(off('$$\na\nb\n$$\n')).not.toMatch(/<br>/)
    expect(off('---\ntitle: x\nauthor: y\n---\n\ntext\n')).not.toMatch(/<br>/)
    expect(off('<div>\na\nb\n</div>\n')).toBe('<div>\na\nb\n</div>\n')
  })

  test('the line ending a block is no break', () => {
    expect(off('one\n\ntwo\n')).toBe('<p>one</p>\n<p>two</p>\n')
    expect(off('# head\none\n')).toMatch(/<\/h1>\n<p>one<\/p>\n$/)
  })
})

describe('soft line breaks in the exports, the setting on', () => {
  test.each([
    ['a paragraph', 'Line one\nLine two\n', '<p>Line one\nLine two</p>\n'],
    ['Chinese lines', '第一行文字\n第二行文字\n', '<p>第一行文字第二行文字</p>\n'],
    ['Chinese then English', '中文一行\nEnglish line\n', '<p>中文一行\nEnglish line</p>\n'],
    ['Korean lines', '첫째 줄\n둘째 줄\n', '<p>첫째 줄\n둘째 줄</p>\n'],
    // As reading mode: the source's characters either side, so a mark before the break leaves the space.
    ['a mark before the break', '**中**\n文\n', '<p><strong>中</strong>\n文</p>\n'],
    ['Chinese after a trimmed line', '第一 \n第二\n第三\n第四\n', '<p>第一 \n第二第三第四</p>\n'],
    ['a quote in Chinese', '> 第一行\n> 第二行\n', '<blockquote>\n<p>第一行第二行</p>\n</blockquote>\n']
  ])('%s', (what, markdown, expected) => {
    expect(on(markdown)).toBe(expected)
  })

  test('hard breaks stay breaks', () => {
    expect(on('中文  \n第二行\n')).toBe('<p>中文<br>第二行</p>\n')
  })

  test('code blocks are untouched', () => {
    expect(on('```\n中\n文\n```\n')).toMatch(/<code[^>]*>中\n文<\/code>/)
  })
})

describe('soft line breaks without the option', () => {
  // Paste, the code-block preview and the other callers that do not pass it: CommonMark's output, as before.
  test('a line ending', () => {
    expect(marked('第一行\n第二行\n')).toBe('<p>第一行\n第二行</p>\n')
  })
})

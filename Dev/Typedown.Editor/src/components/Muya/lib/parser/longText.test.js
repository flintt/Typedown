import '../config' // first: config and utils import each other, and config needs utils done
import { tokenizer, tokenizeShared } from './index'

// A long paragraph's tokens (a reader's PC: a list item of 3000 letters, every key 70 ms): the plain letters taken in runs,
// the auto link extension's address part tried only with an "@" ahead, the tokens kept for the callers that read.
const shape = tokens => tokens.map(t => t.children ? `${t.type}(${shape(t.children)})` : t.type === 'text' ? `text:${t.content}` : `${t.type}:${t.content ?? t.raw}`).join(' ')

test('links and addresses after a space, a bracket or a mark are still found among plain letters', () => {
  expect(shape(tokenizer('abc www.example.com def'))).toBe('text:abc  auto_link_extension:www.example.com text: def')
  expect(shape(tokenizer('abc https://example.com/x def'))).toBe('text:abc  auto_link_extension:https://example.com/x text: def')
  expect(shape(tokenizer('mail me a.b@example.org now'))).toBe('text:mail me  auto_link_extension:a.b@example.org text: now')
  expect(shape(tokenizer('(www.example.com and _www.example.com_'))).toBe('text:( auto_link_extension:www.example.com text: and  em(text:www.example.com)')
  expect(shape(tokenizer('www.example.com'))).toBe('auto_link_extension:www.example.com')
  expect(shape(tokenizer('abcwww.example.com x@y'))).toBe('text:abcwww.example.com  auto_link_extension:x@y')
  expect(shape(tokenizer('中文www.example.com 中文 x@y.cn'))).toBe('text:中文www.example.com 中文  auto_link_extension:x@y.cn')
})

test('marks among long runs of letters', () => {
  const s = 's'.repeat(500)
  expect(shape(tokenizer(`${s}**b**${s}`))).toBe(`text:${s} strong(text:b) text:${s}`)
  expect(shape(tokenizer(`绑定${s} \`c\` ${s}&amp;`))).toBe(`text:绑定${s}  inline_code:c text: ${s} html_escape:&amp;`)
})

test('a line of 3000 letters, with and without an "@" at its end, tokenizes in linear time', () => {
  for (const tail of ['', '@', ' a@b.c']) {
    const s = '绑定 Alt+↑/↓ 移动行 ' + 's'.repeat(3000) + tail
    tokenizer(s)
    const t0 = Date.now()
    for (let i = 0; i < 20; i++) tokenizer(s + i)
    expect(Date.now() - t0).toBeLessThan(200) // before: about 50 ms each
  }
})

test('tokenizeShared keeps the tokens of a text, apart by the options and the labels that change them', () => {
  const text = 'a ^b^ [x][r] c'
  const a = tokenizeShared(text, { options: {} })
  expect(tokenizeShared(text, { options: {} })).toBe(a)
  expect(shape(a)).toBe(shape(tokenizer(text)))
  const sup = tokenizeShared(text, { options: { superSubScript: true } })
  expect(sup).not.toBe(a)
  expect(shape(sup)).toBe(shape(tokenizer(text, { options: { superSubScript: true } })))
  const labels = new Map([['r', {}]])
  const ref = tokenizeShared(text, { labels, options: {} })
  expect(shape(ref)).toBe(shape(tokenizer(text, { labels })))
  expect(shape(ref)).not.toBe(shape(a))
  expect(tokenizeShared(text, { hasBeginRules: false, options: {} })).not.toBe(a)
})

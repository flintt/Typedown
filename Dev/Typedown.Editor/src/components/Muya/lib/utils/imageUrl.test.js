import { encodeImageUrl } from './imageUrl'

describe('an inserted web picture\'s address', () => {
  test.each([
    ['already encoded, as an uploader returns it', 'https://img.test/a/iu07%20pic-fd69fb1c.png', 'https://img.test/a/iu07%20pic-fd69fb1c.png'],
    ['encoded non-ASCII kept', 'https://img.test/%E6%88%AA%E5%9B%BE-1.png', 'https://img.test/%E6%88%AA%E5%9B%BE-1.png'],
    ['a space encoded once', 'https://img.test/a b.png', 'https://img.test/a%20b.png'],
    ['non-ASCII encoded once', 'https://img.test/截图.png', 'https://img.test/%E6%88%AA%E5%9B%BE.png'],
    ['a lone % encoded', 'https://img.test/100%.png', 'https://img.test/100%25.png'],
    ['an encoded slash left as it is', 'https://img.test/a%2Fb.png?x=1&y=2', 'https://img.test/a%2Fb.png?x=1&y=2'],
  ])('%s', (_, src, expected) => {
    expect(encodeImageUrl(src)).toBe(expected)
  })
})

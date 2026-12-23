/**
 * @jest-environment node
 */
import TokenCache from './tokenCache'

test('keeps the texts used last up to its characters, the one just set always', () => {
  const cache = new TokenCache(10)
  cache.set('aaaa', 1)
  cache.set('bbbb', 2)
  expect(cache.get('aaaa')).toBe(1) // used now: bbbb is the oldest
  cache.set('cccc', 3)
  expect(cache.has('bbbb')).toBe(false)
  expect(cache.has('aaaa') && cache.has('cccc')).toBe(true)
  expect(cache.chars).toBe(8)
  cache.set('cccc', 4) // set again: counted once
  expect(cache.chars).toBe(8)
  cache.set('x'.repeat(50), 5) // longer than all: kept alone
  expect(cache.size).toBe(1)
  expect(cache.get('x'.repeat(50))).toBe(5)
  cache.delete('x'.repeat(50))
  expect(cache.chars).toBe(0)
  cache.set('dd', 6)
  cache.clear()
  expect(cache.size + cache.chars).toBe(0)
  expect(cache.get('dd')).toBe(undefined)
})

test('typing at the end of a long paragraph keeps at most its characters', () => {
  const cache = new TokenCache(2000000)
  let text = 'p'.repeat(50000)
  for (let key = 0; key < 1000; key++) {
    text += 'k'
    cache.set(text, [])
  }
  expect(cache.chars).toBeLessThanOrEqual(2000000)
  expect(cache.size).toBe(39)
})

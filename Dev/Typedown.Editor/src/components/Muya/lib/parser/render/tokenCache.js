// The tokens of leaf texts drawn (StateRender.tokenCache), by text: a Map that keeps the texts used last up to a number
// of characters in all. It kept every text of every document opened in the window (the audit's P4, 2026-12-23: 20
// documents of 186,000 characters left 3.7 million characters in it; the formulas beside it are bounded since the memory
// audit). The audit also had typing at a paragraph's end add the whole paragraph at each key: measured, it does not. Not emptied for a new document: a document shown again (a tab come back to, a mode switch) draws
// from it. 2,000,000 characters keep the tokens of the longest document seen in use (demo1.md, 1.49 million).
export const TOKEN_CACHE_CHARS = 2000000

export default class TokenCache {
  constructor (maxChars = TOKEN_CACHE_CHARS) {
    this.maxChars = maxChars
    this.map = new Map()
    this.chars = 0
  }

  get size () { return this.map.size }

  has (text) { return this.map.has(text) }

  // Used now: kept the longest.
  get (text) {
    const tokens = this.map.get(text)
    if (tokens !== undefined) {
      this.map.delete(text)
      this.map.set(text, tokens)
    }
    return tokens
  }

  set (text, tokens) {
    if (this.map.has(text)) this.map.delete(text)
    else this.chars += text.length
    this.map.set(text, tokens)
    // The texts used longest ago go first; the one just set stays (a text longer than all is kept alone).
    while (this.chars > this.maxChars && this.map.size > 1) {
      const oldest = this.map.keys().next().value
      this.map.delete(oldest)
      this.chars -= oldest.length
    }
    return this
  }

  delete (text) {
    if (!this.map.has(text)) return false
    this.map.delete(text)
    this.chars -= text.length
    return true
  }

  clear () {
    this.map.clear()
    this.chars = 0
  }
}

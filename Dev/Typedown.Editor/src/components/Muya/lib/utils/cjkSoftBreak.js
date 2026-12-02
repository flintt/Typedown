// Han, kana and the CJK punctuation and full-width forms: a line ending between two of them joins without a space (as
// the CSS segment break rules have it; Chromium puts a space there). Hangul is not in it: Korean spaces its words.
// Reading mode (softLineBreak.js) and the exports (the marked inline lexer) both join by it, so they agree.
export const CJK = /[⺀-⿿　-〿぀-ヿㇰ-ㇿ㐀-䶿一-鿿豈-﫿＀-｠￠-￦\u{20000}-\u{3FFFF}]/u

/** Whether a line ending between these two characters joins with nothing rather than a space. */
export const joinsWithoutSpace = (before, after) => !!before && !!after && CJK.test(before) && CJK.test(after)

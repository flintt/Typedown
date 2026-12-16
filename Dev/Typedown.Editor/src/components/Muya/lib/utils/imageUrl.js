/**
 * A web picture's address as an inserted image writes it: what a URL may not hold encoded (spaces, non-ASCII), the
 * escapes it already has kept. encodeURI alone encoded them again: an uploaded "iu07 pic.png" came back from the
 * uploader as ".../iu07%20pic-hash.png" and was written ".../iu07%2520pic-hash.png", a link to nothing (E2E IU07,
 * 2026-12-04); a Chinese file name the same.
 */
export const encodeImageUrl = src =>
  String(src)
    .split(/(%[0-9A-Fa-f]{2})/)
    .map((part, i) => (i % 2 ? part : encodeURI(part)))
    .join('')

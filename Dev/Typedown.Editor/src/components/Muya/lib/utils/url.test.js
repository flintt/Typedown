import { sanitizeHyperlink } from './url'

// A link's href as drawn: files on this computer kept (relative, a drive's path, file:///), scripts dropped.
describe('sanitizeHyperlink', () => {
  it('keeps relative paths, encoded or not, with their fragment', () => {
    expect(sanitizeHyperlink('my%20notes.md')).toBe('my%20notes.md')
    expect(sanitizeHyperlink('%E4%B8%AD.md')).toBe('%E4%B8%AD.md')
    expect(sanitizeHyperlink('notes.md#part')).toBe('notes.md#part')
    expect(sanitizeHyperlink('sub/a.pdf')).toBe('sub/a.pdf')
  })
  it('keeps a drive\'s path and a file:/// address', () => {
    expect(sanitizeHyperlink('C:\\Docs\\a.pdf')).toBe('C:\\Docs\\a.pdf')
    expect(sanitizeHyperlink('c:/Docs/my%20file.pdf')).toBe('c:/Docs/my%20file.pdf')
    expect(sanitizeHyperlink('file:///C:/Docs/a.pdf')).toBe('file:///C:/Docs/a.pdf')
    expect(sanitizeHyperlink('FILE://server/share/a.pdf')).toBe('FILE://server/share/a.pdf')
  })
  it('keeps web addresses and drops scripts', () => {
    expect(sanitizeHyperlink('https://example.com/a?b=1')).toBe('https://example.com/a?b=1')
    expect(sanitizeHyperlink('javascript:alert(1)')).toBe('')
    expect(sanitizeHyperlink(' javascript:alert(1)')).toBe('')
    expect(sanitizeHyperlink('vbscript:x')).toBe('')
    expect(sanitizeHyperlink('data:text/html,<b>x</b>')).toBe('')
    expect(sanitizeHyperlink('')).toBe('')
    expect(sanitizeHyperlink(null)).toBe('')
  })
})

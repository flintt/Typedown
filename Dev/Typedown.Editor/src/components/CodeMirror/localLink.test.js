jest.mock('services/remote/common', () => ({ __esModule: true, default: { openNewWindow: jest.fn() } }))

// eslint-disable-next-line import/first
import { sourceLocalLinkAt } from './localLink'
// eslint-disable-next-line import/first
import { tokenizer, normalizeReferenceLabel } from '../Muya/lib/parser'
// eslint-disable-next-line import/first
import marked from '../Muya/lib/parser/marked'

describe('reference label normalization', () => {
  test('collapses runs of whitespace, trims outer spaces, and lowercases', () => {
    expect(normalizeReferenceLabel('  Two   Spaces\nHere  ')).toBe('two spaces here')
  })

  test('resolves [Open][two  spaces] against [two  spaces]: report.pdf in source mode', () => {
    const md = '[Open][two  spaces]\n\n[two  spaces]: report.pdf\n'
    expect(sourceLocalLinkAt(md, 0, 1)).toBe('report.pdf')
    expect(sourceLocalLinkAt(md, 0, 10)).toBe('report.pdf')
  })

  test('matches collapsed, shortcut, and multi-line reference labels regardless of whitespace runs', () => {
    const md = [
      '[two  spaces][] and [TWO   SPACES] and [Open][two',
      '  spaces]',
      '',
      '[  two   spaces  ]: ./docs/report%201.pdf'
    ].join('\n')

    // Collapsed [two  spaces][]
    expect(sourceLocalLinkAt(md, 0, 2)).toBe('./docs/report%201.pdf')
    // Shortcut [TWO   SPACES]
    expect(sourceLocalLinkAt(md, 0, 22)).toBe('./docs/report%201.pdf')
    // Multi-line reference label [Open][two\n  spaces] on both lines
    expect(sourceLocalLinkAt(md, 0, 41)).toBe('./docs/report%201.pdf')
    expect(sourceLocalLinkAt(md, 1, 3)).toBe('./docs/report%201.pdf')

    // Inline tokenizer & marked export agree on normalized labels
    const labels = new Map([[normalizeReferenceLabel('  two   spaces  '), { href: 'report.pdf', title: '' }]])
    const tokens = tokenizer('[Open][two  spaces]', { labels })
    expect(tokens[0].type).toBe('reference_link')
    expect(marked(md)).toContain('href="./docs/report%201.pdf"')
  })
})

describe('multi-line links and block mapping in source mode', () => {
  test('opens an inline link whose label spans physical lines from either line', () => {
    const md = 'Before [Open on one line\nand file](report.pdf) after'
    expect(sourceLocalLinkAt(md, 0, 2)).toBeNull()
    expect(sourceLocalLinkAt(md, 0, 8)).toBe('report.pdf')
    expect(sourceLocalLinkAt(md, 0, 23)).toBe('report.pdf')
    expect(sourceLocalLinkAt(md, 1, 0)).toBe('report.pdf')
    expect(sourceLocalLinkAt(md, 1, 12)).toBe('report.pdf')
    expect(sourceLocalLinkAt(md, 1, 20)).toBe('report.pdf')
    expect(sourceLocalLinkAt(md, 1, 22)).toBeNull()
  })

  test('handles multi-line links inside blockquotes, lazy continuations, and tabbed prefixes', () => {
    const md = [
      '> Prefix [Open on one line',
      '> and quoted](docs/a.pdf) tail',
      '',
      '>\t[Tabbed on one line',
      'and lazy](docs/b.pdf)'
    ].join('\n')

    expect(sourceLocalLinkAt(md, 0, 0)).toBeNull()
    expect(sourceLocalLinkAt(md, 0, 3)).toBeNull()
    expect(sourceLocalLinkAt(md, 0, 12)).toBe('docs/a.pdf')
    expect(sourceLocalLinkAt(md, 1, 0)).toBeNull()
    expect(sourceLocalLinkAt(md, 1, 4)).toBe('docs/a.pdf')
    expect(sourceLocalLinkAt(md, 1, 26)).toBeNull()

    expect(sourceLocalLinkAt(md, 3, 2)).toBe('docs/b.pdf')
    expect(sourceLocalLinkAt(md, 4, 5)).toBe('docs/b.pdf')
  })

  test('handles multi-line links inside bullet, ordered, and task list items', () => {
    const md = [
      '- [x] [Task link on line one',
      '  and line two](tasks/todo.md)',
      '1. **[Nested bold',
      '   reference][ref  key]**',
      '',
      '[ref key]: notes/item.txt'
    ].join('\n')

    expect(sourceLocalLinkAt(md, 0, 2)).toBeNull()
    expect(sourceLocalLinkAt(md, 0, 8)).toBe('tasks/todo.md')
    expect(sourceLocalLinkAt(md, 1, 5)).toBe('tasks/todo.md')
    expect(sourceLocalLinkAt(md, 2, 6)).toBe('notes/item.txt')
    expect(sourceLocalLinkAt(md, 3, 6)).toBe('notes/item.txt')
  })

  test('handles setext headings, ATX headings, footnotes, details, and GFM table cells', () => {
    const md = [
      '[Heading line one',
      'and line two](head.pdf)',
      '---',
      '',
      '## [ATX](atx.pdf) ##',
      '',
      '| [Pipe \\| one](cell1.pdf) | [Two](cell2.pdf) |',
      '| --- | --- |',
      '',
      '<details>',
      '<summary>[Summary](sum.pdf)</summary>',
      '',
      '[Details line one',
      'and two](body.pdf)',
      '</details>',
      '',
      '[^1]: [Footnote line one',
      '    and two](foot.pdf)'
    ].join('\n')

    expect(sourceLocalLinkAt(md, 0, 2)).toBe('head.pdf')
    expect(sourceLocalLinkAt(md, 1, 15)).toBe('head.pdf')
    expect(sourceLocalLinkAt(md, 2, 1)).toBeNull()
    expect(sourceLocalLinkAt(md, 4, 4)).toBe('atx.pdf')
    expect(sourceLocalLinkAt(md, 6, 16)).toBe('cell1.pdf')
    expect(sourceLocalLinkAt(md, 6, 30)).toBe('cell2.pdf')
    expect(sourceLocalLinkAt(md, 10, 12)).toBe('sum.pdf')
    expect(sourceLocalLinkAt(md, 12, 2)).toBe('body.pdf')
    expect(sourceLocalLinkAt(md, 13, 10)).toBe('body.pdf')
    expect(sourceLocalLinkAt(md, 16, 8)).toBe('foot.pdf')
    expect(sourceLocalLinkAt(md, 17, 14)).toBe('foot.pdf')
  })

  test('ignores links inside fenced/indented code, front matter, web URLs, and multi-line images', () => {
    const md = [
      '---',
      'doc: [front](a.pdf)',
      '---',
      '',
      '```markdown',
      '[code](b.pdf)',
      '```',
      '',
      '    [indented](c.pdf)',
      '',
      '![Image on one line',
      'and next](pic.png)',
      '',
      '\\![Escaped bang',
      'link](real.pdf)',
      '',
      '[Web](https://example.com/report.pdf)'
    ].join('\n')

    expect(sourceLocalLinkAt(md, 1, 8)).toBeNull()
    expect(sourceLocalLinkAt(md, 5, 2)).toBeNull()
    expect(sourceLocalLinkAt(md, 8, 6)).toBeNull()
    expect(sourceLocalLinkAt(md, 10, 3)).toBeNull()
    expect(sourceLocalLinkAt(md, 11, 5)).toBeNull()
    expect(sourceLocalLinkAt(md, 13, 4)).toBe('real.pdf')
    expect(sourceLocalLinkAt(md, 14, 6)).toBe('real.pdf')
    expect(sourceLocalLinkAt(md, 16, 2)).toBeNull()
  })
})

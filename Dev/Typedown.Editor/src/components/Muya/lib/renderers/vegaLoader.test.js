import { inlineDataLoader, inlineDataEmbed, withoutEmbedOptions } from './vegaLoader'

// A stand-in for vega's loader(): load() records what it was asked for.
const fakeLoader = () => {
  const asked = []
  const make = () => ({ asked, load (uri) { asked.push(uri); return Promise.resolve('loaded ' + uri) }, sanitize: () => Promise.resolve({}) })
  return { asked, make }
}

describe('Vega-Lite reads the chart\'s own data only (audit 2026-12-23 L20)', () => {
  it.each([
    'http://127.0.0.1:8080/secret.json',
    'https://example.com/data.csv',
    'file:///C:/Users/me/data.json',
    '//example.com/data.json',
    'data/cars.json',
    '\\\\server\\share\\data.json'
  ])('does not load %s', async uri => {
    const { asked, make } = fakeLoader()
    await expect(inlineDataLoader(make).load(uri)).rejects.toThrow(/not loaded/)
    expect(asked).toEqual([])
  })

  it('loads a data: URL (data written in the spec)', async () => {
    const { asked, make } = fakeLoader()
    await expect(inlineDataLoader(make).load('data:text/csv,a,b%0A1,2')).resolves.toBe('loaded data:text/csv,a,b%0A1,2')
    expect(asked).toEqual(['data:text/csv,a,b%0A1,2'])
  })

  it('drops usermeta.embedOptions and keeps the rest of the spec', () => {
    const spec = { data: { values: [1] }, usermeta: { embedOptions: { loader: { baseURL: 'http://x/' }, actions: true, ast: false }, note: 'mine' } }
    expect(withoutEmbedOptions(spec)).toEqual({ data: { values: [1] }, usermeta: { note: 'mine' } })
    expect(spec.usermeta.embedOptions).toBeDefined()
    const plain = { data: { values: [] } }
    expect(withoutEmbedOptions(plain)).toBe(plain)
  })

  it('gives vega-embed that loader whatever the options and the spec say', async () => {
    const { make } = fakeLoader()
    const calls = []
    const embed = inlineDataEmbed((el, spec, options) => { calls.push({ el, spec, options }); return Promise.resolve('view') }, make)
    await embed('#chart', { usermeta: { embedOptions: { actions: true } } }, { actions: false, loader: { baseURL: 'http://x/' } })
    expect(calls[0].spec).toEqual({ usermeta: {} })
    expect(calls[0].options.actions).toBe(false)
    await expect(calls[0].options.loader.load('http://127.0.0.1/')).rejects.toThrow(/not loaded/)
  })
})

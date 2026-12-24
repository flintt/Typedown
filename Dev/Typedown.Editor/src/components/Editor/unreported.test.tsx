// A report of the editor's text dropped while text from the host's history came in (pendingSetRef), then no more
// typing: the host's flush before a save must still get the text on screen (the review of 2026-12-24, its section two).
// The editor component is a stand-in that holds a text and reports it as Muya does: at once, or when flushed.
// Each test has a page of its own (its modules loaded afresh: transport's copies of what it sent), React with it: one
// copy of React for the page and the test.
export {}

let act: (fn: () => any) => any
let unmount: (() => void) | null = null
afterEach(() => { unmount?.(); unmount = null })

const fake: {
    text: string
    due: boolean
    props: any
    applyNow: boolean
    pendingApplied: (() => void) | null
    flushes: any[]
} = { text: '', due: false, props: null, applyNow: true, pendingApplied: null, flushes: [] }

jest.mock('components/Muya', () => {
    const React = require('react')
    const FakeMuya = (props: any) => {
        fake.props = props
        React.useEffect(() => {
            props.flushRef.current = (opts?: any) => {
                fake.flushes.push(opts ?? null)
                const onlyDue = (opts?.ifPending || opts?.keepSource) && !opts?.whole
                if (onlyDue && !fake.due) return
                fake.due = false
                props.onMarkdownChange(fake.text)
            }
        }, [props.flushRef, props.onMarkdownChange])
        React.useEffect(() => {
            fake.text = props.markdown
            fake.due = false
            if (fake.applyNow) props.onContentApplied?.()
            else fake.pendingApplied = () => props.onContentApplied?.()
            // eslint-disable-next-line react-hooks/exhaustive-deps
        }, [props.contentVersion])
        return null
    }
    return { __esModule: true, default: FakeMuya }
})
jest.mock('components/CodeMirror', () => ({ __esModule: true, default: () => null }))
// The export's renderer (its style sheets come through webpack's raw-loader): not used here.
jest.mock('services/exportHtml', () => ({ __esModule: true, default: class {}, readOnlyPage: () => '' }))
jest.mock('services/importHtml', () => ({ __esModule: true, htmlToMarkdown: () => '' }))
jest.mock('components/Muya/lib/config', () => ({ __esModule: true, DEFAULT_TURNDOWN_CONFIG: {} }))

const send = jest.fn()
let fromHost: ((e: { data: string }) => void) | null = null

beforeAll(() => {
    // What the page's services take from the browser and jsdom lacks.
    ;(window as any).ResizeObserver = class { observe() {} unobserve() {} disconnect() {} }
    Object.defineProperty(window, 'chrome', {
        configurable: true,
        value: {
            webview: {
                postMessage: send,
                addEventListener: (name: string, handler: any) => { if (name === 'message') fromHost = handler },
            },
        },
    })
})

const sent = () => send.mock.calls.map(([m]) => JSON.parse(m))
const hostSends = (name: string, args: unknown) => act(() => { fromHost!({ data: JSON.stringify({ name, args }) }) })

/** The host's copy of each diffed message, as Transport.cs builds it. */
const hostCopy = (name: string): any => {
    let state: string | undefined
    for (const m of sent()) {
        if (m.type !== 'diffmsg' || m.name !== name) continue
        state = m.diff ? state!.slice(0, m.start) + m.args + state!.slice(m.end) : m.args
    }
    return state === undefined ? undefined : JSON.parse(state)
}
const flushed = (token: number) => sent().filter(m => m.name === 'ContentFlushed').map(m => JSON.parse(m.args)).find(a => a.token === token)
const tick = () => act(() => new Promise<void>(resolve => setTimeout(resolve, 0)))

/** The editor up with `text` loaded and reported (FileLoaded sent), typed into once so the host holds a MarkdownChange. */
async function startWith(text: string) {
    jest.resetModules()
    send.mockReset()
    fake.applyNow = true
    fake.pendingApplied = null
    fake.flushes = []
    const React = require('react')
    const ReactDOM = require('react-dom')
    act = require('react-dom/test-utils').act
    const Editor = require('./index').default
    const root = document.createElement('div')
    document.body.appendChild(root)
    act(() => { ReactDOM.render(React.createElement(Editor), root) })
    unmount = () => { act(() => { ReactDOM.unmountComponentAtNode(root) }); root.remove() }
    const ask = sent().find(m => m.type === 'invoke' && m.name === 'GetSettings')
    expect(ask).toBeTruthy()
    hostSends(ask.id, { code: 0, data: { markdown: text, loadId: 1, basePath: '' } })
    await tick()
    // The load's own report completes the handshake.
    act(() => fake.props.onMarkdownChange(text))
    expect(sent().some(m => m.name === 'FileLoaded')).toBe(true)
    act(() => { fake.text = text + '!'; fake.props.onMarkdownChange(fake.text) })
    expect(hostCopy('MarkdownChange').text).toBe(text + '!')
}

test('text typed while an undo comes in reaches the host at the flush before a save', async () => {
    await startWith('one')
    // An undo: the host's text on its way; the editor holds it, and the reader types before it says it is in.
    fake.applyNow = false
    hostSends('SetMarkdown', { text: 'one', cursor: null, basePath: '', loadId: 1 })
    await tick()
    act(() => { fake.text = 'one typed'; fake.props.onMarkdownChange(fake.text) })
    // The report was dropped (the history's text not yet in): the host still has the text before.
    expect(hostCopy('MarkdownChange').text).toBe('one!')
    // In now, and the host flushes for a save at once (before any timer of the page's).
    act(() => fake.pendingApplied!())
    hostSends('FlushContent', { token: 7, keepSource: true })
    await tick()
    expect(hostCopy('MarkdownChange').text).toBe('one typed')
    expect(flushed(7).text).toBe('one typed')
})

test('a report dropped while the history text comes in is sent once the text is in, with no flush', async () => {
    await startWith('two')
    fake.applyNow = false
    hostSends('SetMarkdown', { text: 'two', cursor: null, basePath: '', loadId: 1 })
    await tick()
    act(() => { fake.text = 'two typed'; fake.props.onMarkdownChange(fake.text) })
    act(() => fake.pendingApplied!())
    await tick()
    expect(hostCopy('MarkdownChange').text).toBe('two typed')
})

test('a flush with nothing dropped stays a flush of what is due only', async () => {
    await startWith('three')
    fake.flushes = []
    hostSends('FlushContent', { token: 3 })
    await tick()
    expect(fake.flushes).toHaveLength(1)
    expect(fake.flushes[0].ifPending).toBe(true)
    expect(fake.flushes[0].whole).toBeFalsy()
    expect(flushed(3).text).toBe('three!')
})

test('an undo whose text comes in with no typing sends nothing more', async () => {
    await startWith('four')
    const before = sent().filter(m => m.name === 'MarkdownChange').length
    fake.applyNow = false
    hostSends('SetMarkdown', { text: 'four', cursor: null, basePath: '', loadId: 1 })
    await tick()
    // The editor reporting the text it was given while it goes in: no text lost.
    act(() => fake.props.onMarkdownChange('four'))
    act(() => fake.pendingApplied!())
    await tick()
    fake.flushes = []
    hostSends('FlushContent', { token: 4 })
    await tick()
    expect(fake.flushes).toHaveLength(1)
    expect(fake.flushes[0].ifPending).toBe(true)
    expect(fake.flushes[0].whole).toBeFalsy()
    expect(sent().filter(m => m.name === 'MarkdownChange').length).toBe(before)
    expect(flushed(4).text).toBe('four')
})

test('a late report of the text before an undo is not sent once the undo is in', async () => {
    await startWith('five')
    const before = sent().filter(m => m.name === 'MarkdownChange').length
    fake.applyNow = false
    hostSends('SetMarkdown', { text: 'five', cursor: null, basePath: '', loadId: 1 })
    await tick()
    // A report of the text the undo replaced, late: dropped, as before.
    act(() => fake.props.onMarkdownChange('five!'))
    act(() => fake.pendingApplied!())
    await tick()
    hostSends('FlushContent', { token: 5 })
    await tick()
    expect(sent().filter(m => m.name === 'MarkdownChange').length).toBe(before)
    expect(flushed(5).text).toBe('five')
})

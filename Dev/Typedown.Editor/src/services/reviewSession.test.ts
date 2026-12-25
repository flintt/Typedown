const mockPosted: { name: string, args: any }[] = []
jest.mock('./transport', () => ({ __esModule: true, default: { postMessage: (name: string, args: any) => { mockPosted.push({ name, args }) }, addListener: () => () => undefined } }))
import { command, connectReviewHost, refresh, registerReviewView, reportNow, revisionTime, setReview, __reviewForTests } from './reviewSession'

test('a revision\'s time: today hours and minutes, this year with the day, older with the year', () => {
    const now = new Date(2026, 10, 6, 15, 30)
    expect(revisionTime(new Date(2026, 10, 6, 9, 5).getTime(), 'en-GB', now)).toBe('09:05')
    const thisYear = revisionTime(new Date(2026, 2, 4, 9, 5).getTime(), 'en-GB', now)
    expect(thisYear).toMatch(/0?4\/0?3.*09:05/)
    expect(thisYear).not.toMatch(/2026/)
    expect(revisionTime(new Date(2025, 2, 4, 9, 5).getTime(), 'en-GB', now)).toMatch(/2025/)
    expect(revisionTime(new Date(2026, 10, 6, 9, 5).getTime(), 'zh-CN', now)).toBe('09:05')
})

// A read-only comparison of two texts (ReviewPayload.compare): the differences marked as review marks them, gone through
// in reading mode, nothing accepted or rejected, nothing reported back as revisions; where next and previous went and how
// many there are told to the host (ReviewPosition), once each time either changes.
describe('a comparison', () => {
    const baseline = 'One three.\n\nFour five six.\n\nSeven.\n'
    let text = 'One two three.\n\nFour five.\n\nSeven.\n'
    let caret = -1
    const drawn: number[] = []
    const positions = () => mockPosted.filter(m => m.name === 'ReviewPosition').map(m => m.args)
    beforeAll(() => {
        jest.useFakeTimers()
        connectReviewHost({ text: () => text, loadId: () => 7, replaceText: () => { throw new Error('a comparison is never written to') } })
        registerReviewView({
            draw: revisions => { drawn.push(revisions.length) }, clear: () => undefined, caretOffset: () => null,
            setCaret: offset => { caret = offset }, rectOf: () => null, revisionOf: () => null, readOnly: () => true,
        })
        jest.advanceTimersByTime(10)
        mockPosted.length = 0
        setReview({ on: true, baseline, revisions: [], compare: true, labels: { original: 'Older' } }, true)
        refresh()
        jest.advanceTimersByTime(1000)
    })
    afterAll(() => {
        setReview({ on: false }, true)
        jest.useRealTimers()
    })

    test('its differences are marked, counted and told, none reported as revisions', () => {
        const state = __reviewForTests()
        expect(state.revisions.map(r => [r.kind, r.oldText, r.newText])).toEqual([['insert', '', 'two '], ['delete', ' six', '']])
        expect(drawn[drawn.length - 1]).toBe(2)
        expect(positions()).toEqual([{ loadId: 7, at: 0, count: 2 }])
        reportNow()
        expect(mockPosted.some(m => m.name === 'ReviewState')).toBe(false)
    })

    test('next and previous go round them, each place told once', () => {
        const first = __reviewForTests().revisions[0].curStart, second = __reviewForTests().revisions[1].curStart
        command('next')
        expect(caret).toBe(first)
        command('next')
        expect(caret).toBe(second)
        command('next')
        expect(caret).toBe(first)
        command('previous')
        expect(caret).toBe(second)
        expect(positions().slice(1).map(p => p.at)).toEqual([1, 2, 1, 2])
        // The same place again (drawn again: the view changed back and forth) is not told again.
        refresh()
        expect(positions().length).toBe(5)
    })

    test('nothing is accepted or rejected, and the text is never written', () => {
        for (const name of ['accept', 'reject', 'acceptAll', 'rejectAll']) command(name)
        const state = __reviewForTests()
        expect(state.baseline).toBe(baseline)
        expect(state.revisions.length).toBe(2)
        jest.advanceTimersByTime(1000)
        expect(mockPosted.some(m => m.name === 'ReviewState')).toBe(false)
    })

    test('a new text against the same baseline: counted again', () => {
        text = baseline
        refresh()
        expect(positions()[positions().length - 1]).toEqual({ loadId: 7, at: 0, count: 0 })
    })
})

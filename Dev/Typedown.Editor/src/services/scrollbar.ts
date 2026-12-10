import { readScrollAnchor } from './loadPreview'
import transport from "./transport"
import { noteScroll } from "./scrollWriters"

// The load the page is showing. A report without one comes from a page that has not been given a document
// yet — a freshly navigated page reports its empty body's first layout as "scrolled to 0", and the host
// took that for the reader's position and handed it back on the very next load: leaving the settings, which
// navigates the page again, always came back at the top.
let loadId: number | undefined
export const setScrollLoadId = (id: number | undefined) => { loadId = id }
/** The load the page is showing (or about to). */
export const currentLoadId = () => loadId

// What scrolls: the page, or an element that scrolls itself in its place - the source editor, which draws only the
// lines on screen (components/CodeMirror). The host's scroll bar shows and moves that one; its own bars are hidden.
let scroller: HTMLElement | null = null
// Something shown over the editor that scrolls itself (review mode's original view, services/reviewOriginal): while it
// is there the host's bar is its - the page has one bar, the host's, and the element draws none of its own.
let over: HTMLElement | null = null
const active = () => over ?? scroller
/** An element that scrolls in the page's place (null: the page again). */
export const setScroller = (element: HTMLElement | null) => {
    if (scroller === element) return
    scroller?.removeEventListener('scroll', scheduleScrollState)
    scroller = element
    scroller?.addEventListener('scroll', scheduleScrollState, { passive: true })
    scheduleScrollState()
}
/** The editor's own scroller (the source editor's), null for the page: what an element shown over it hands back to. */
export const editorScroller = () => scroller
/** An element over the editor that the host's bar shows and moves while it is there (null: the editor's again). */
export const setScrollerOver = (element: HTMLElement | null) => {
    if (over === element) return
    over?.removeEventListener('scroll', scheduleScrollState)
    over = element
    over?.addEventListener('scroll', scheduleScrollState, { passive: true })
    scheduleScrollState()
}

const postScrollState = () => {
    const s = active()
    transport.postMessage('OnScroll', {
        loadId,
        viewportWidth: s ? s.clientWidth : window.innerWidth,
        viewportHeight: s ? s.clientHeight : window.innerHeight,
        maximumX: s ? s.scrollWidth - s.clientWidth : document.body.scrollWidth - window.innerWidth,
        maximumY: s ? s.scrollHeight - s.clientHeight : document.body.scrollHeight - window.innerHeight,
        scrollX: s ? s.scrollLeft : window.scrollX,
        scrollY: s ? s.scrollTop : window.scrollY,
        // The block at the top of the window, kept with the offset: what the next load puts back (services/loadPreview).
        anchor: readScrollAnchor()
    })
}

let pendingFrame: number | undefined
let pendingTimer: number | undefined
// While a long document is drawn a part at a time the page grows (and is kept in place) every frame: a report each time
// found the block at the top of the window and laid the page out for it - seconds over a 1.5 MB document. Then at most
// one every quarter of a second; the last one comes when the drawing ends (the page's height changes with it).
const DRAWING_REPORT_MS = 250
const scheduleScrollState = () => {
    if (pendingFrame !== undefined || pendingTimer !== undefined) return
    if ((window as any).__typedownMuya?.contentState?.stateRender?.progressive) {
        pendingTimer = window.setTimeout(() => {
            pendingTimer = undefined
            postScrollState()
        }, DRAWING_REPORT_MS)
        return
    }
    pendingFrame = requestAnimationFrame(() => {
        pendingFrame = undefined
        postScrollState()
    })
}

const resizeObserver = new ResizeObserver(scheduleScrollState)
resizeObserver.observe(document.body)
addEventListener('scroll', scheduleScrollState, { passive: true })
addEventListener('resize', scheduleScrollState)

transport.addListener<{ scrollX: number, scrollY: number }>('OnScroll', ({ scrollX, scrollY }) => {
    const equals = (a: number, b: number) => Math.abs(a - b) < 1
    const s = active()
    if (s) {
        if (!equals(scrollX, s.scrollLeft) || !equals(scrollY, s.scrollTop)) s.scrollTo(scrollX, scrollY)
        return
    }
    if (!equals(scrollX, window.scrollX) || !equals(scrollY, window.scrollY)) {
        const from = window.scrollY
        window.scrollTo(scrollX, scrollY)
        noteScroll('host scroll bar', from)
    }
})

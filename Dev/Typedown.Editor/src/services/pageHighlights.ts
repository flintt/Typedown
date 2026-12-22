// Places in the visual editor's text drawn with a background of their own, without touching the blocks' elements: the
// find bar's "In selection only" range (tl-find-scope) and the places Ctrl+D selected besides the one the caret is in
// (tl-multi-select). Each is a span from a place in one leaf block's text to a place in another's, as the model counts
// them (a block's key and an offset, as the matches and the caret are), drawn through the CSS Custom Highlight API: the
// page's ranges for them, worked out again whenever the editor's elements change (a block drawn again as it is typed
// in, a long document drawn a part at a time). A span whose block is not on the page yet is drawn once it is.
import selection from 'components/Muya/lib/selection'

export type Point = { key: string, offset: number }
export type Span = { start: Point, end: Point }

type Source = () => Span[] | null

const sources = new Map<string, Source>()
let observer: MutationObserver | null = null
let frame = 0

const highlights = (): any => (window as any).CSS?.highlights
const supported = () => typeof (window as any).Highlight === 'function' && !!highlights()

/** A place in the page for a place in a block's text (null: the block is not on the page). */
const pagePoint = (point: Point): { node: Node, offset: number } | null => {
    const block = document.getElementById(point.key)
    if (!block) return null
    const { node, offset } = selection.nodeAndOffset(block, point.offset) as { node: Node, offset: number }
    const most = node.nodeType === Node.TEXT_NODE ? (node.textContent ?? '').length : node.childNodes.length
    return { node, offset: Math.max(0, Math.min(offset, most)) }
}

const draw = (name: string) => {
    const source = sources.get(name)
    const spans = source ? source() : null
    const ranges: Range[] = []
    for (const span of spans ?? []) {
        try {
            const a = pagePoint(span.start), b = pagePoint(span.end)
            if (!a || !b) continue
            const range = document.createRange()
            range.setStart(a.node, a.offset)
            range.setEnd(b.node, b.offset)
            if (!range.collapsed) ranges.push(range)
        } catch (e) {
            // A place the page cannot show (a picture's, a formula's): that span is left out.
        }
    }
    if (ranges.length) highlights().set(name, new (window as any).Highlight(...ranges))
    else highlights().delete(name)
}

const drawAll = () => {
    frame = 0
    for (const name of sources.keys()) draw(name)
}

/** Draws them all again in the next frame (the editor's elements changed). */
export const redrawHighlights = () => {
    if (!frame && sources.size) frame = requestAnimationFrame(drawAll)
}

/**
 * `name`'s spans, read from `source` now and whenever the editor's elements change; null takes it off the page. The
 * editor's elements are watched only while there is something to draw.
 */
export const setHighlight = (name: string, source: Source | null) => {
    if (!supported()) return
    if (source) sources.set(name, source)
    else {
        sources.delete(name)
        highlights().delete(name)
    }
    if (sources.size && !observer) {
        observer = new MutationObserver(redrawHighlights)
        observer.observe(document.body, { childList: true, subtree: true, characterData: true })
    } else if (!sources.size && observer) {
        observer.disconnect()
        observer = null
    }
    if (source) draw(name)
}

/** How many ranges `name` has on the page now (the checks). */
export const highlightCount = (name: string) => supported() ? (highlights().get(name)?.size ?? 0) : 0
;(window as any).__typedownHighlightCount = highlightCount

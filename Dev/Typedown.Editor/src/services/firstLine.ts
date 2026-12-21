/**
 * The first of the editor's lines (in document order) whose box passes `test`, found by halving: `test` is false for
 * the lines above some point and true from there on (as "its bottom is below the window's top"). Lines with no box (a
 * folded done item, anything hidden) are passed over. -1 when none passes.
 *
 * Going through the lines from the top asked each for its box, and a long document's lines off the screen are not laid
 * out (content-visibility): every one asked was laid out on the spot. On an undo in the 300,000-character document with
 * the caret 460 sections down that was 9 seconds (the 2026-11-17 review's P11, undo-render-check.js); halving asks
 * about twenty.
 */
export function firstLine(lines: ArrayLike<Element>, test: (box: DOMRect) => boolean): number {
    let lo = 0, hi = lines.length, found = -1
    while (lo < hi) {
        const mid = (lo + hi) >> 1
        // The first line from mid with a box; none before hi: what is looked for is before mid, or nowhere.
        let at = mid, box: DOMRect | null = null
        for (; at < hi; at++) {
            const b = lines[at].getBoundingClientRect()
            if (b.height > 0) { box = b; break }
        }
        if (!box) { hi = mid; continue }
        if (test(box)) { found = at; hi = mid }
        else lo = at + 1
    }
    return found
}

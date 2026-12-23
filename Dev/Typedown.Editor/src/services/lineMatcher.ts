// matchLines (sourceMerge.ts) kept up to date as one stretch of lines changes, at a cost of the stretch and not of the
// document, giving exactly the pairs matchLines of the whole would give - or saying it cannot, and the caller matches the
// whole again (the user, 2026-12-23: keeping the reader's own text compared only a small region, keptSource.ts).
//
// matchLines takes the lines equal at both ends, then, in what is left between them (the middle), the lines found once
// on each side as anchors (the longest sequence of them increasing on both sides), and matches the stretches between
// anchors on their own (the same again within each). Two ways it is known what the whole would give when only a stretch
// changed:
//
//   A. Everything not equal on both sides, before the change and after it, lies within a range of the same lines on
//      both sides before which (and after which) the two sides are equal line for line: the whole takes those equal
//      lines at its ends and is left with what the range is left with, so matchLines of the range is the whole's. Unless
//      the range's own ends ran out on one side only (an insertion of lines equal to the ones after it): the whole would
//      have gone on taking equal lines past it.
//   B. The change lies inside the middle and does not reach its first or last line (those still differ, so the whole's
//      middle is the same stretch), and every line unique to both sides was an anchor (no two of them in another order
//      on the two sides): the anchors are then all such lines. Between the nearest of them before and after the change
//      the whole matches the lines as matchRange does for that stretch, with the anchors in it that the lines' counts
//      over the whole middle give. Refused when a line the change adds or takes away makes a line outside that stretch
//      unique or not (an anchor would come or go elsewhere), when an anchor in it pairs with a line outside it, when
//      they are not in the same order on both sides, or when no line is unique to both any more (the whole then falls
//      back to the longest common subsequence, or to nothing).
//
// Anything else: not known; the caller matches the whole (LineMatcher.of).

import { matchRange, TopLevel } from './sourceMerge'

/** What changes on one side: lines [from, to) replaced by `lines`. */
export interface Change { from: number, to: number, lines: string[] }

/** A match brought up to date, not yet taken (commit), or why it could not be. */
export type Update = { ok: true, xToY: Int32Array, yToX: Int32Array, range: { x0: number, x1: number, y0: number, y1: number }, commit: () => void }
    | { ok: false, why: string }

const count = (map: Map<string, number>, key: string) => map.get(key) ?? 0

export class LineMatcher {
    x: string[] = []
    y: string[] = []
    /** x's line -> y's line matched (-1: none), and back. */
    xToY = new Int32Array(0)
    yToX = new Int32Array(0)
    /** The outermost step: lines [0, pfx) equal on both sides, the last sfx lines equal too, the middle between. */
    pfx = 0
    sfx = 0
    /** Each line's count in the middle of each side. */
    cntX = new Map<string, number>()
    cntY = new Map<string, number>()
    /** Lines unique to both middles; whether the outermost step took anchors, and whether it took all of them. */
    candidates = 0
    anchored = false
    compatible = false

    /** The match of x and y, as matchLines gives it. */
    static of(x: string[], y: string[]): LineMatcher {
        const top = {} as TopLevel
        const pairs: Array<[number, number]> = []
        matchRange(x, y, 0, x.length, 0, y.length, pairs, top)
        const m = new LineMatcher()
        m.x = x
        m.y = y
        m.xToY = new Int32Array(x.length).fill(-1)
        m.yToX = new Int32Array(y.length).fill(-1)
        for (const [i, j] of pairs) { m.xToY[i] = j; m.yToX[j] = i }
        m.setTop(top)
        return m
    }

    /** The match of x and y given as it was found (xToY from matchLines with its outermost step `top`). */
    static from(x: string[], y: string[], xToY: Int32Array, top: TopLevel): LineMatcher {
        const m = new LineMatcher()
        m.x = x
        m.y = y
        m.xToY = xToY
        m.yToX = new Int32Array(y.length).fill(-1)
        for (let i = 0; i < x.length; i++) if (xToY[i] >= 0) m.yToX[xToY[i]] = i
        m.setTop(top)
        return m
    }

    private setTop(top: TopLevel) {
        this.pfx = top.a0
        this.sfx = this.x.length - top.a1
        this.cntX = new Map()
        this.cntY = new Map()
        for (let i = top.a0; i < top.a1; i++) this.cntX.set(this.x[i], count(this.cntX, this.x[i]) + 1)
        for (let i = top.b0; i < top.b1; i++) this.cntY.set(this.y[i], count(this.cntY, this.y[i]) + 1)
        this.candidates = top.candidates
        this.anchored = !!top.anchors
        this.compatible = !!top.anchors && top.anchors.length === top.candidates
    }

    /** The pairs, increasing on both sides (as matchLines gives them, in that order). */
    pairs(): Array<[number, number]> {
        const pairs: Array<[number, number]> = []
        for (let i = 0; i < this.x.length; i++) if (this.xToY[i] >= 0) pairs.push([i, this.xToY[i]])
        return pairs
    }

    /**
     * The match with x changed by `cx` (null: x as it is) and y by `cy`, both in the coordinates before the change.
     * Nothing is changed until `commit` of what it gives.
     */
    update(cx: Change | null, cy: Change): Update {
        const nX = this.x.length, nY = this.y.length
        const dX = cx ? cx.lines.length - (cx.to - cx.from) : 0
        const dY = cy.lines.length - (cy.to - cy.from)
        const X = cx ? this.x.slice(0, cx.from).concat(cx.lines, this.x.slice(cx.to)) : this.x
        const Y = this.y.slice(0, cy.from).concat(cy.lines, this.y.slice(cy.to))
        const middleX = nX - this.sfx, middleY = nY - this.sfx
        const insideX = !cx || (cx.from > this.pfx && cx.to < middleX)
        const insideY = cy.from > this.pfx && cy.to < middleY
        if (this.anchored && this.compatible && insideX && insideY) return this.inside(cx, cy, X, Y, dX, dY)
        return this.around(cx, cy, X, Y, dX, dY)
    }

    // B: the change inside the middle, the stretch between the anchors around it matched again.
    private inside(cx: Change | null, cy: Change, X: string[], Y: string[], dX: number, dY: number): Update {
        const nX = this.x.length, nY = this.y.length
        // Each line's count in the middles as the change leaves them.
        const delta = new Map<string, { x: number, y: number }>()
        const add = (key: string, side: 'x' | 'y', n: number) => {
            const e = delta.get(key) ?? { x: 0, y: 0 }
            e[side] += n
            delta.set(key, e)
        }
        if (cx) {
            for (let i = cx.from; i < cx.to; i++) add(this.x[i], 'x', -1)
            for (const line of cx.lines) add(line, 'x', 1)
        }
        for (let i = cy.from; i < cy.to; i++) add(this.y[i], 'y', -1)
        for (const line of cy.lines) add(line, 'y', 1)
        const newX = (key: string) => count(this.cntX, key) + (delta.get(key)?.x ?? 0)
        const newY = (key: string) => count(this.cntY, key) + (delta.get(key)?.y ?? 0)
        const wasCandidate = (key: string) => count(this.cntX, key) === 1 && count(this.cntY, key) === 1
        const isCandidate = (key: string) => newX(key) === 1 && newY(key) === 1

        // The anchors around the change (before it: coordinates the same before and after; after it: before the change).
        let bx = this.pfx - 1, by = this.pfx - 1
        for (let j = cy.from - 1; j >= this.pfx; j--) {
            const i = this.yToX[j]
            if (i < 0 || !wasCandidate(this.y[j])) continue
            if (cx && i >= cx.from) continue
            bx = i; by = j
            break
        }
        let ax = nX - this.sfx, ay = nY - this.sfx
        for (let j = cy.to; j < nY - this.sfx; j++) {
            const i = this.yToX[j]
            if (i < 0 || !wasCandidate(this.y[j])) continue
            if (cx && i < cx.to) continue
            ax = i; ay = j
            break
        }
        const x0 = bx + 1, x1 = ax + dX, y0 = by + 1, y1 = ay + dY
        if (x1 < x0 || y1 < y0) return { ok: false, why: 'match: no stretch' }

        // The lines of the stretch, counted, with where each is on the x side.
        const inX = new Map<string, { n: number, at: number }>()
        for (let i = x0; i < x1; i++) {
            const e = inX.get(X[i])
            if (e) e.n++
            else inX.set(X[i], { n: 1, at: i })
        }
        const inY = new Map<string, number>()
        for (let j = y0; j < y1; j++) inY.set(Y[j], count(inY, Y[j]) + 1)
        // A line the change makes unique to both or no longer: every place it is must be in the stretch.
        let candidates = this.candidates
        for (const key of Array.from(delta.keys())) {
            const was = wasCandidate(key), is = isCandidate(key)
            if (was === is) continue
            candidates += is ? 1 : -1
            if ((inX.get(key)?.n ?? 0) !== newX(key) || count(inY, key) !== newY(key)) return { ok: false, why: 'match: an anchor elsewhere' }
        }
        if (candidates <= 0) return { ok: false, why: 'match: no anchors' }
        // The anchors in the stretch: in the same order on both sides, none paired with a line outside it.
        const anchors: Array<[number, number]> = []
        for (let j = y0; j < y1; j++) {
            if (!isCandidate(Y[j])) continue
            const e = inX.get(Y[j])
            if (!e) return { ok: false, why: 'match: an anchor across' }
            if (anchors.length && anchors[anchors.length - 1][0] >= e.at) return { ok: false, why: 'match: anchors crossed' }
            anchors.push([e.at, j])
        }
        let onX = 0
        inX.forEach((e, key) => { if (e.n === 1 && isCandidate(key)) onX++ })
        if (onX !== anchors.length) return { ok: false, why: 'match: an anchor across' }

        const pairs: Array<[number, number]> = []
        let pa = x0, pb = y0
        for (const [ia, ib] of anchors) {
            matchRange(X, Y, pa, ia, pb, ib, pairs)
            pairs.push([ia, ib])
            pa = ia + 1
            pb = ib + 1
        }
        matchRange(X, Y, pa, x1, pb, y1, pairs)
        const { xToY, yToX } = this.spliced(X, Y, x0, x1, y0, y1, dX, dY, pairs)
        return {
            ok: true, xToY, yToX, range: { x0, x1, y0, y1 },
            commit: () => {
                delta.forEach((d, key) => {
                    if (d.x) this.cntX.set(key, count(this.cntX, key) + d.x)
                    if (d.y) this.cntY.set(key, count(this.cntY, key) + d.y)
                })
                this.candidates = candidates
                this.x = X
                this.y = Y
                this.xToY = xToY
                this.yToX = yToX
            }
        }
    }

    // A: the change and the middle as it was within a range with the same lines on both sides before and after it.
    private around(cx: Change | null, cy: Change, X: string[], Y: string[], dX: number, dY: number): Update {
        const nX = this.x.length, nY = this.y.length
        const start = Math.min(this.pfx, cy.from, cx ? cx.from : Infinity)
        const tail = Math.min(this.sfx, nY - cy.to, cx ? nX - cx.to : Infinity)
        const x0 = start, y0 = start, x1 = X.length - tail, y1 = Y.length - tail
        if (x1 < x0 || y1 < y0) return { ok: false, why: 'match: no range' }
        const top = {} as TopLevel
        const pairs: Array<[number, number]> = []
        matchRange(X, Y, x0, x1, y0, y1, pairs, top)
        const allEqual = top.a0 === x1 && top.b0 === y1
        if (!allEqual && (top.a0 === x1 || top.b0 === y1)) return { ok: false, why: 'match: ran out on one side' }
        const { xToY, yToX } = this.spliced(X, Y, x0, x1, y0, y1, dX, dY, pairs)
        return {
            ok: true, xToY, yToX, range: { x0, x1, y0, y1 },
            commit: () => {
                this.x = X
                this.y = Y
                this.xToY = xToY
                this.yToX = yToX
                if (allEqual) {
                    // The two sides the same: the whole takes every line as equal at the start.
                    this.setTop({ a0: X.length, a1: X.length, b0: Y.length, b1: Y.length, candidates: 0, anchors: null })
                } else this.setTop(top)
            }
        }
    }

    // The pairs with those of [x0, x1) x [y0, y1) as given (new coordinates), the ones after them moved by the change.
    private spliced(X: string[], Y: string[], x0: number, x1: number, y0: number, y1: number, dX: number, dY: number, pairs: Array<[number, number]>) {
        const xToY = new Int32Array(X.length)
        xToY.set(this.xToY.subarray(0, x0), 0)
        xToY.fill(-1, x0, x1)
        for (let i = x1; i < X.length; i++) {
            const j = this.xToY[i - dX]
            xToY[i] = j < 0 ? -1 : j + dY
        }
        for (const [i, j] of pairs) xToY[i] = j
        const yToX = new Int32Array(Y.length)
        yToX.set(this.yToX.subarray(0, y0), 0)
        yToX.fill(-1, y0, y1)
        for (let j = y1; j < Y.length; j++) {
            const i = this.yToX[j - dY]
            yToX[j] = i < 0 ? -1 : i + dX
        }
        for (const [i, j] of pairs) yToX[j] = i
        return { xToY, yToX }
    }
}

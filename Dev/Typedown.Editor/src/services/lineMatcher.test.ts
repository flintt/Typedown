import { LineMatcher } from './lineMatcher'
import { matchLines } from './sourceMerge'

// A random stream that gives the same lines every run.
const random = (seed: number) => () => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return seed / 0x7fffffff }

describe('LineMatcher: brought up to date by a stretch, the pairs matchLines of the whole gives', () => {
    test('one side changing (base and export): random edits on random documents', () => {
        const rnd = random(1)
        const vocabulary = ['', '', '- one', '- two', 'x', '```', '| a |']
        const line = () => rnd() < 0.6 ? 'L' + Math.floor(rnd() * 300) : vocabulary[Math.floor(rnd() * vocabulary.length)]
        let local = 0, checked = 0
        for (let doc = 0; doc < 40; doc++) {
            const base = Array.from({ length: 40 + Math.floor(rnd() * 200) }, line)
            let current = base.slice()
            let m = LineMatcher.of(base, current)
            for (let step = 0; step < 40; step++) {
                const from = Math.floor(rnd() * (current.length + 1))
                const to = Math.min(current.length, from + Math.floor(rnd() * 4))
                const lines = Array.from({ length: Math.floor(rnd() * 4) }, line)
                const next = current.slice(0, from).concat(lines, current.slice(to))
                const update = m.update(null, { from, to, lines })
                checked++
                if (update.ok) {
                    update.commit()
                    local++
                    expect(m.pairs()).toEqual(matchLines(base, next))
                } else m = LineMatcher.of(base, next)
                current = next
            }
        }
        // Most edits are worked out by the stretch (the rest refused, never wrong).
        expect(local).toBeGreaterThan(checked * 0.8)
    })

    test('both sides changing (the caret: export and the text given)', () => {
        const rnd = random(5)
        const line = () => rnd() < 0.7 ? 'L' + Math.floor(rnd() * 300) : ['', '- a', 'x'][Math.floor(rnd() * 3)]
        const variant = (l: string) => rnd() < 0.3 ? l + '*' : l
        for (let doc = 0; doc < 30; doc++) {
            let x = Array.from({ length: 40 + Math.floor(rnd() * 200) }, line)
            let y = x.map(variant)
            let m = LineMatcher.of(x, y)
            for (let step = 0; step < 40; step++) {
                const from = Math.floor(rnd() * (x.length + 1))
                const to = Math.min(x.length, from + Math.floor(rnd() * 3))
                const lines = Array.from({ length: Math.floor(rnd() * 3) }, line)
                let yFrom = from
                while (yFrom < x.length && m.xToY[yFrom] < 0) yFrom++
                yFrom = yFrom < x.length ? m.xToY[yFrom] : y.length
                const yTo = Math.min(y.length, yFrom + (to - from))
                const yLines = lines.map(variant)
                const nx = x.slice(0, from).concat(lines, x.slice(to)), ny = y.slice(0, yFrom).concat(yLines, y.slice(yTo))
                const update = m.update({ from, to, lines }, { from: yFrom, to: yTo, lines: yLines })
                if (update.ok) {
                    update.commit()
                    expect(m.pairs()).toEqual(matchLines(nx, ny))
                } else m = LineMatcher.of(nx, ny)
                x = nx
                y = ny
            }
        }
    })

    test('a line typed that is the same as an anchor elsewhere is refused (the anchor would go)', () => {
        const base = ['a', 'b', 'c', 'd', 'e', 'f', 'g']
        const current = ['a', 'B', 'c', 'd', 'e', 'F', 'g']
        const m = LineMatcher.of(base, current)
        // "e" is unique to both and an anchor; a second "e" typed makes it no longer unique.
        const update = m.update(null, { from: 2, to: 3, lines: ['e'] })
        expect(update.ok).toBe(false)
    })
})

import { firstLine } from './firstLine'

// Lines as boxes: [top, height]; height 0 is a line with no box (folded, hidden), its top 0 as the browser gives it.
const lines = (boxes: [number, number][]) => {
    const asked: number[] = []
    const list = boxes.map(([top, height], i) => ({
        getBoundingClientRect: () => { asked.push(i); return { top: height ? top : 0, bottom: height ? top + height : 0, height } as DOMRect },
    })) as unknown as Element[]
    return { list, asked }
}
const below = (y: number) => (box: DOMRect) => box.bottom > y

test('the first line whose box passes, as going through them all from the top would find it', () => {
    const tops: [number, number][] = Array.from({ length: 1000 }, (_, i) => [i * 20 - 9000, 20])
    // Hidden lines here and there, and in a run of 30.
    for (const i of [3, 449, 450, 451, 700]) tops[i] = [0, 0]
    for (let i = 600; i < 630; i++) tops[i] = [0, 0]
    for (const y of [-20000, -9000, -8990, 0, 1, 19, 2000, 3000, 11000]) {
        const { list } = lines(tops)
        const expected = tops.findIndex(([top, h]) => h > 0 && top + h > y)
        expect(firstLine(list, below(y))).toBe(expected)
    }
})

test('table cells of a row share their top: the first of the row', () => {
    const { list } = lines([[-40, 20], [-20, 20], [-20, 20], [-20, 20], [0, 20], [0, 20], [20, 20]])
    expect(firstLine(list, box => box.top >= -20)).toBe(1)
    expect(firstLine(list, box => box.top >= 0)).toBe(4)
})

test('none passes, all hidden, none at all', () => {
    expect(firstLine(lines([[-40, 20], [-20, 20]]).list, below(0))).toBe(-1)
    expect(firstLine(lines([[0, 0], [0, 0], [0, 0]]).list, below(-1))).toBe(-1)
    expect(firstLine([], below(0))).toBe(-1)
})

test('asks about a few lines, not all', () => {
    const { list, asked } = lines(Array.from({ length: 10000 }, (_, i) => [i * 20 - 100000, 20] as [number, number]))
    expect(firstLine(list, below(0))).toBe(5000)
    expect(asked.length).toBeLessThan(20)
})

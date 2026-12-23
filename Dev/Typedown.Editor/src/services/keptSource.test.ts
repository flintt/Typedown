import { cursorInKept, keptSource, keptSourceLocal, sourceKept, BlockStart } from './keptSource'
import { cursorIn } from './sourceMerge'

// A stand-in for Muya's reading back (normalizeMarkdown), as far as these documents go: "* " bullets written "- ",
// "~~~" fences "```", runs of blank lines one (not in code), one line break at the end; each block's first line given.
function normalize(text: string, starts?: BlockStart[]): string {
    const out: string[] = []
    let fence = false
    let blankBefore = true
    for (const raw of text.split('\n')) {
        let line = raw
        if (/^(```|~~~)/.test(line)) {
            line = line.replace(/^~~~/, '```')
            if (!fence && blankBefore) starts?.push({ line: out.length, type: 'code' })
            fence = !fence
            out.push(line)
            blankBefore = false
            continue
        }
        if (fence) { out.push(line); continue }
        if (!line.trim()) { if (!blankBefore) out.push(''); blankBefore = true; continue }
        if (blankBefore) starts?.push({ line: out.length, type: /^- /.test(line.replace(/^\* /, '- ')) ? 'list' : 'paragraph' })
        out.push(line.replace(/^\* /, '- '))
        blankBefore = false
    }
    while (out.length && out[out.length - 1] === '') out.pop()
    return out.length ? out.join('\n') + '\n' : ''
}

const random = (seed: number) => () => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return seed / 0x7fffffff }

function documentOf(rnd: () => number, blocks: number): string {
    const parts: string[] = []
    for (let i = 0; i < blocks; i++) {
        const r = rnd()
        if (r < 0.5) parts.push(`Paragraph ${i} with words ${Math.floor(rnd() * 1000)}.`)
        else if (r < 0.75) parts.push(`* item ${i}\n* item ${i} b`)
        else if (r < 0.9) parts.push(`~~~\ncode ${i}\n\nmore ${i}\n~~~`)
        else parts.push(`# Heading ${i}`)
    }
    return parts.join(rnd() < 0.5 ? '\n\n' : '\n\n\n') + '\n'
}

describe('keptSource: worked out for the part changed, exactly what the whole way gives', () => {
    test('random typing, lines and blocks in generated documents', () => {
        const rnd = random(3)
        const before = sourceKept.local
        let compared = 0
        for (let doc = 0; doc < 25; doc++) {
            const source = documentOf(rnd, 30 + Math.floor(rnd() * 60))
            const normalized = normalize(source)
            const local = { source, normalized }, whole = { source, normalized }
            let current = normalized
            for (let step = 0; step < 40; step++) {
                const r = rnd()
                let edited: string
                if (r < 0.7) {
                    const at = Math.floor(rnd() * current.length)
                    edited = current.slice(0, at) + ['x', ' ', 'word', '\n\n', 'y'][Math.floor(rnd() * 5)] + current.slice(at)
                } else if (r < 0.85) {
                    const at = Math.floor(rnd() * current.length)
                    edited = current.slice(0, at) + current.slice(at + 1 + Math.floor(rnd() * 5))
                } else {
                    const lines = current.split('\n')
                    lines.splice(Math.floor(rnd() * lines.length), rnd() < 0.5 ? 1 : 0, ['* new item', 'new text', '', '# New'][Math.floor(rnd() * 4)])
                    edited = lines.join('\n')
                }
                const next = normalize(edited)
                if (next === current || next === normalized) continue
                current = next
                const a = keptSource(normalize, local, current, true)
                const b = keptSource(normalize, whole, current, false)
                expect(a).toBe(b)
                compared++
                const lines = current.split('\n')
                const line = Math.floor(rnd() * lines.length)
                const cursor = { anchor: { line, ch: 2 }, focus: { line, ch: 2 } }
                expect(cursorInKept(local, current, a, cursor)).toEqual(cursorIn(current, a, cursor))
            }
        }
        expect(compared).toBeGreaterThan(500)
        // A good part of them the local way (this stand-in for Muya's reading back often does not read the whole merge
        // back as the export, and then there is nothing to start from; the page check counts Muya's own).
        expect(sourceKept.local - before).toBeGreaterThan(compared / 5)
    })

    test('a change in a table is worked out the whole way', () => {
        const source = '* a\n\npara one\n\n|a|b|\n|-|-|\n|1|2|\n\npara two\n'
        const normalized = '- a\n\npara one\n\n|a|b|\n|-|-|\n|1|2|\n\npara two\n'
        const fake = (text: string, starts?: BlockStart[]) => normalize(text, starts)
        const imported = { source, normalized }
        // The first change: the whole way (nothing to start from).
        keptSource(fake, imported, normalized.replace('para two', 'para twox'))
        const why = sourceKept.why.table ?? 0
        expect(keptSourceLocal(fake, imported, normalized.replace('para two', 'para twox').replace('|1|2|', '|1|3|'))).toBeNull()
        expect(sourceKept.why.table).toBe(why + 1)
        // A paragraph next to it, the table a block around the change: the local way.
        expect(keptSourceLocal(fake, imported, normalized.replace('para two', 'para twoxy'))).toBe(source.replace('para two', 'para twoxy'))
    })
})

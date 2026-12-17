// The marks of a document (services/marks.ts) beside their blocks in the visual editor: a small ribbon in the page's
// left margin, in one column left of where the text starts (left of Muya's paragraph icons), at the block's first line.
// Elements of their own beside the editor, not in Muya's blocks (which it draws again at will), placed again whenever
// the page's blocks move - as review mode's tags are (services/reviewGhosts.ts, tagLayer).

export function marksLayer(root: HTMLElement, elementOf: (key: string) => HTMLElement | null, clicked?: (key: string) => void) {
    const host = root.parentElement ?? root
    if (getComputedStyle(host).position === 'static') host.style.position = 'relative'
    const layer = document.createElement('div')
    layer.className = 'td-marks'
    layer.setAttribute('aria-hidden', 'true')
    host.append(layer)
    // A ribbon clicked: its mark taken off (the ribbons alone take the pointer; the layer lets it through elsewhere).
    layer.addEventListener('mousedown', e => {
        const key = (e.target as Element | null)?.closest?.('.td-mark')?.getAttribute('data-mark-key')
        if (!key || e.button !== 0) return
        e.preventDefault()
        e.stopPropagation()
        clicked?.(key)
    })
    let keys: string[] = []
    let frame = 0
    // Where the text starts, measured when the marks are drawn and when the page's width changes (not at every key).
    let textLeft: number | null = null
    const measure = () => {
        const lefts = Array.from(root.querySelectorAll<HTMLElement>('.ag-paragraph-content, .ag-atx-line'))
            .filter(e => !e.closest('li, blockquote, td, th')).slice(0, 20).map(e => e.getBoundingClientRect().left).filter(x => x > 0)
        textLeft = lefts.length ? Math.min(...lefts) : root.getBoundingClientRect().left + parseFloat(getComputedStyle(root).paddingLeft || '0')
    }
    const place = () => {
        frame = 0
        layer.textContent = ''
        if (!keys.length) return
        if (textLeft === null) measure()
        const base = host.getBoundingClientRect()
        const x = Math.max(2, Math.round((textLeft ?? 0) - base.left - 46))
        let lastTop = -Infinity
        for (const key of keys) {
            const el = elementOf(key)
            if (!el) continue
            const r = el.getBoundingClientRect()
            // Not drawn (a folded run of done items, a closed <details>).
            if (!r.height) continue
            const line = parseFloat(getComputedStyle(el).lineHeight) || 24
            const top = Math.round(r.top - base.top + Math.max(0, (Math.min(line, r.height) - 14) / 2))
            if (Math.abs(top - lastTop) < 4) continue
            lastTop = top
            const mark = document.createElement('div')
            mark.className = 'td-mark'
            mark.setAttribute('data-mark-key', key)
            mark.style.left = `${x}px`
            mark.style.top = `${top}px`
            layer.append(mark)
        }
    }
    const later = () => { if (keys.length && !frame) frame = requestAnimationFrame(place) }
    const observer = new MutationObserver(later)
    observer.observe(root, { childList: true, subtree: true, attributes: true, attributeFilter: ['class', 'style'] })
    const resized = () => { textLeft = null; later() }
    const resize = new ResizeObserver(resized)
    resize.observe(root)
    window.addEventListener('resize', resized)
    return {
        draw(next: string[]) {
            keys = next
            textLeft = null
            if (!keys.length) { cancelAnimationFrame(frame); frame = 0; layer.textContent = ''; return }
            later()
        },
        dispose() { observer.disconnect(); resize.disconnect(); window.removeEventListener('resize', resized); cancelAnimationFrame(frame); layer.remove() },
    }
}

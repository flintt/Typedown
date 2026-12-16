// A press inside the selection there is, in the visual editor, starts a new selection from that point (the user's 70,
// 2026-12-16: "左键拖动选择区域文本进行复制时候，拖动老是丢失，好像左键松开了，其实并没有"). The browser takes a press on
// selected text for the start of a drag of that text - and the editor drops dragged text nowhere (Muya's drop handler
// takes pictures and links only): the mouse moved, nothing was selected, the page did not scroll at the window's edge,
// and at the release nothing had happened, as if the button had been let go. Selecting again from inside the last
// selection (to change it after copying) did that every time. The selection is put down at the press first, so the
// browser's own press starts a selection there, as anywhere else. Dragging selected text out to another program is given
// up while editing for it (it still works in reading mode).

const insideSelection = (x: number, y: number) => {
    const selection = window.getSelection()
    if (!selection || selection.isCollapsed || !selection.rangeCount) return false
    const rects = selection.getRangeAt(0).getClientRects()
    for (let i = 0; i < rects.length; i++) {
        const r = rects[i]
        if (x >= r.left && x <= r.right && y >= r.top && y <= r.bottom) return true
    }
    return false
}

let installed = false

/** Once for the page. */
export function installSelectionPress() {
    if (installed) return
    installed = true
    document.addEventListener('mousedown', e => {
        if (!e.isTrusted || e.button !== 0 || e.detail !== 1 || e.shiftKey || e.ctrlKey || e.altKey || e.metaKey) return
        const target = e.target instanceof Element ? e.target : null
        const editor = document.getElementById('ag-editor-id')
        // (Reading mode keeps the browser's way: its text can still be dragged out to another program.)
        if (!target || !editor || !editor.contains(target) || document.getElementById('editor')?.getAttribute('contenteditable') !== 'true') return
        // A picture, a diagram's or a formula's drawing, the tools beside a block: theirs.
        if (target.closest('img, svg, .ag-front-icon, .ag-container-preview, .ag-html-preview, .ag-image-container, [contenteditable="false"]')) return
        if (!insideSelection(e.clientX, e.clientY)) return
        const at = document.caretRangeFromPoint?.(e.clientX, e.clientY)
        if (!at || !editor.contains(at.startContainer)) return
        window.getSelection()?.collapse(at.startContainer, at.startOffset)
    }, true)
}

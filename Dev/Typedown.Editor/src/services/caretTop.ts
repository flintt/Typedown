/** The visual editor's caret's height in the window; null with no caret in it. */
export function visualCaretTop(): number | null {
    const root = document.getElementById('ag-editor-id')
    const selection = window.getSelection()
    if (!root || !selection || !selection.rangeCount || !root.contains(selection.anchorNode)) return null
    const range = selection.getRangeAt(0).cloneRange()
    range.collapse(true)
    let box = range.getBoundingClientRect()
    // A caret in an empty paragraph has no box of its own: its paragraph's.
    if (!box.height) {
        const node = range.startContainer
        box = (node.nodeType === Node.ELEMENT_NODE ? node as Element : node.parentElement!).getBoundingClientRect()
    }
    return box.top
}

// A drag to select watched for its end coming without the button going up (the user's 70, 2026-12-16: "左键拖动选择区域
// 文本进行复制时候，拖动老是丢失，好像左键松开了，其实并没有"). One case was found and mended (review mode put the selection
// back under the mouse in a table: Muya's reviewCaret); for any other, the host's log says what the page saw, once a
// drag, so that a reader's log shows it: "drag select: <what> after <ms> ms, the selection <n> characters at most, <now>
// now[, after <event> at <ms> ms]".
//   collapsed      - the selection went back to nothing while the button was held (something set it)
//   no button      - a move came with no button down and no button-up before it (the release was not seen)
// with what came first, if anything did: the page losing the keyboard (blur), the pointer taken away (lostpointercapture,
// pointercancel). Those alone are not told: Chrome gives a lostpointercapture at a press now and then, the drag going on.

import transport from './transport'

interface Drag { t0: number, longest: number, told: boolean, review: boolean, before?: string }

let drag: Drag | null = null

function tell(what: string) {
    if (!drag || drag.told) return
    drag.told = true
    const now = window.getSelection()?.toString().length ?? 0
    try {
        transport.postMessage('DragSelectLog', { what, ms: Math.round(performance.now() - drag.t0), longest: drag.longest, now, review: drag.review, before: drag.before ?? null })
    } catch (err) {
        console.log(err)
    }
}

const inEditor = (target: EventTarget | null) => target instanceof Element && !!target.closest('#ag-editor-id, .CodeMirror')

let installed = false

/** Once for the page. */
export function installDragWatch() {
    if (installed) return
    installed = true
    document.addEventListener('mousedown', e => {
        drag = e.isTrusted && e.button === 0 && e.detail < 2 && inEditor(e.target)
            ? { t0: performance.now(), longest: 0, told: false, review: !!document.querySelector('#ag-editor-id [data-rid]') }
            : null
    }, true)
    document.addEventListener('mouseup', () => { drag = null }, true)
    document.addEventListener('selectionchange', () => {
        if (!drag) return
        const length = window.getSelection()?.toString().length ?? 0
        if (length > drag.longest) drag.longest = length
        // (A few characters: the press itself moving the caret about, not a selection lost.)
        else if (length === 0 && drag.longest >= 8) tell('collapsed')
    })
    const first = (e: Event) => { if (drag && !drag.before) drag.before = `${e.type} at ${Math.round(performance.now() - drag.t0)} ms` }
    window.addEventListener('blur', first, true)
    document.addEventListener('lostpointercapture', first, true)
    document.addEventListener('pointercancel', first, true)
    document.addEventListener('mousemove', e => {
        if (drag && e.isTrusted && (e.buttons & 1) === 0) {
            tell('no button')
            drag = null
        }
    }, true)
}

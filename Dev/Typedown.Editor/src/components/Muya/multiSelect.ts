// Ctrl+D in the visual editor (the user, 2026-12-22: "several places edited at once ... in the visual mode too?"), as
// source mode's (CodeMirror's selectNextOccurrence): the word at the caret selected, then each time the next place with
// the same text added (Ctrl+Shift+D: the one added last let go and the next taken instead); what is typed then goes into
// every place. The page can hold one selection only, so the place added last is the selection (typing goes there, as
// it always does) and the others are drawn as selected (services/pageHighlights); each change in that place - a letter,
// a deletion, a word an input method put in once it is done - is copied into the others before the change is reported,
// so the host gets one text with every place changed, and its undo steps are those of typing over a selection: one
// Ctrl+Z takes a word typed back from all of them. Each place is its block's text between two offsets (Markdown as the
// model holds it): the marks around a place (a bold word's **) are not in it and stay - a bold word stays bold.
//
// Not a cursor in each place: every place gets the same text; the caret moved out of the place, a click, Enter, Tab or
// Esc ends it. With the find bar's "In selection only" on (ContentState.findScope) only places inside the range are added.
import selection from './lib/selection'
import { setHighlight, Span } from 'services/pageHighlights'

type Place = { key: string, start: number, end: number }

const WORD_CHAR = /[\p{L}\p{N}_]/u
const NAVIGATION = new Set(['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', 'Home', 'End', 'PageUp', 'PageDown', 'Enter', 'Tab'])

/** The blocks with text, in the document's order (as the find bar's search goes through them). */
const textBlocks = (contentState: any): any[] => {
    const out: any[] = []
    const walk = (blocks: any[]) => {
        for (const block of blocks) {
            if (typeof block.text === 'string' && block.text) out.push(block)
            if (block.children?.length) walk(block.children)
        }
    }
    walk(contentState.blocks)
    return out
}

export interface MultiSelect {
    /** Ends what is selected (the document replaced: a load, an undo). */
    end: () => void
    dispose: () => void
}

export function installMultiSelect(muya: any, readOnly: () => boolean): MultiSelect {
    const contentState = muya.contentState
    // The places, the one added last the page's selection; the text they all hold; whether a word was asked for at the
    // caret (whole words only, as CodeMirror's); the blocks' text as last seen, to tell what changed in the last place.
    let places: Place[] = []
    let text = ''
    let wholeWord = false
    let typed = false
    const seen = new Map<string, string>()

    const primary = () => places[places.length - 1]
    const draw = () => setHighlight('tl-multi-select', places.length > 1
        ? () => places.slice(0, -1).map(p => ({ start: { key: p.key, offset: p.start }, end: { key: p.key, offset: p.end } }) as Span)
        : null)
    const end = () => {
        if (!places.length) return
        places = []
        seen.clear()
        typed = false
        draw()
    }

    const isWordAt = (s: string, i: number) => i >= 0 && i < s.length && WORD_CHAR.test(s[i])
    // The places inside the find bar's range, when it has one.
    const scopeTest = (blocks: any[]) => {
        const scope = contentState.adjustFindScope?.()
        if (!scope) return () => true
        const order = new Map(blocks.map((b, i) => [b.key, i]))
        const first = order.get(scope.start.key) ?? -1, last = order.get(scope.end.key) ?? -1
        return (p: Place) => {
            const i = order.get(p.key) ?? -1
            return (i > first || (i === first && p.start >= scope.start.offset)) && (i < last || (i === last && p.end <= scope.end.offset))
        }
    }
    // The next place after `after` with the text, going round to the top; none: null.
    const findNext = (after: Place): Place | null => {
        const blocks = textBlocks(contentState)
        if (!blocks.length || !text) return null
        const inScope = scopeTest(blocks)
        const taken = (p: Place) => places.some(q => q.key === p.key && q.start < p.end && p.start < q.end)
        const at = Math.max(0, blocks.findIndex(b => b.key === after.key))
        for (let step = 0; step <= blocks.length; step++) {
            const block = blocks[(at + step) % blocks.length]
            const s: string = block.text
            let from = step === 0 && block.key === after.key ? after.end : 0
            for (; ;) {
                const i = s.indexOf(text, from)
                if (i < 0) break
                // Round to the block it started in: up to the place it started from.
                if (step === blocks.length && block.key === after.key && i >= after.start) break
                from = i + 1
                const place = { key: block.key, start: i, end: i + text.length }
                if (wholeWord && (isWordAt(s, i - 1) || isWordAt(s, i + text.length))) continue
                if (taken(place) || !inScope(place)) continue
                return place
            }
        }
        return null
    }

    // The place made the page's selection, the host told (it hears of a selection from here only), put in the window.
    const select = (place: Place) => {
        const before = contentState.cursor
        const start = { key: place.key, offset: place.start }, end = { key: place.key, offset: place.end }
        contentState.cursor = { start, end, anchor: start, focus: end }
        contentState.cursorRender(before, true)
        try { muya.dispatchSelectionChange() } catch (e) { console.log(e) }
        // The host's caret too (the visual editor tells it only with a change): it heard last of the caret where Ctrl+D
        // began, and the first letter typed, its caret on another line, was a step of its own - one Ctrl+Z took back all
        // but that letter (MV01, job 1365 on the Windows test PC). Told the selection, the typing over it is one step, as in source mode.
        try { muya.eventCenter.dispatch('multi-select-caret') } catch (e) { console.log(e) }
        const element = document.getElementById(place.key)
        const rect = window.getSelection()?.rangeCount ? window.getSelection()!.getRangeAt(0).getBoundingClientRect() : element?.getBoundingClientRect()
        if (rect && (rect.top < 0 || rect.bottom > window.innerHeight)) window.scrollBy(0, rect.top - window.innerHeight / 3)
        for (const p of places) seen.set(p.key, contentState.getBlock(p.key)?.text ?? '')
        draw()
    }

    // Ctrl+D: the word at the caret (or the text selected, in one block) to begin with, then the next place each time.
    const addNext = () => {
        const { start, end: last } = contentState.cursor || {}
        if (!start || !last) return
        const p = primary()
        const onPrimary = !!p && !typed && start.key === p.key && last.key === p.key && start.offset === p.start && last.offset === p.end
        if (!onPrimary) {
            end()
            if (start.key !== last.key) return
            const block = contentState.getBlock(start.key)
            const s: string = typeof block?.text === 'string' ? block.text : ''
            if (start.offset === last.offset) {
                let a = start.offset, b = start.offset
                while (isWordAt(s, a - 1)) a--
                while (isWordAt(s, b)) b++
                if (a === b) return
                text = s.slice(a, b)
                wholeWord = true
                places = [{ key: start.key, start: a, end: b }]
                select(places[0])
                return
            }
            text = s.slice(start.offset, last.offset)
            wholeWord = false
            places = [{ key: start.key, start: start.offset, end: last.offset }]
        }
        const next = findNext(primary())
        if (!next) return
        places.push(next)
        select(next)
    }

    // Ctrl+Shift+D: the place added last let go, the next one after it taken instead.
    const skip = () => {
        const p = primary()
        if (!p || typed) return addNext()
        places.pop()
        const next = findNext(p)
        places.push(next ?? p)
        select(next ?? p)
    }

    // A change in the last place copied into the others, before it is reported. A change anywhere else ends it.
    const sync = () => {
        const p = primary()
        if (!p) return
        const block = contentState.getBlock(p.key)
        const was = seen.get(p.key)
        const now: string | undefined = typeof block?.text === 'string' ? block.text : undefined
        if (now === was) return
        if (now === undefined || was === undefined || places.length < 2) return end()
        const tail = was.length - p.end
        if (!now.startsWith(was.slice(0, p.start)) || !now.endsWith(was.slice(p.end)) || now.length - tail < p.start) return end()
        const value = now.slice(p.start, now.length - tail)
        const grown = value.length - (p.end - p.start)
        for (const q of places) if (q !== p && q.key === p.key && q.start >= p.end) { q.start += grown; q.end += grown }
        p.end = p.start + value.length
        seen.set(p.key, now)
        const old = text
        text = value
        typed = true
        // Each block's places from its start, the text before each moved by what the ones before it grew.
        const byKey = new Map<string, Place[]>()
        for (const q of places) byKey.set(q.key, [...(byKey.get(q.key) ?? []), q])
        const changed: any[] = []
        let caretShift = 0
        for (const [key, list] of byKey) {
            if (key === p.key && list.length === 1) continue
            const b = contentState.getBlock(key)
            if (!b || typeof b.text !== 'string') return end()
            let s: string = b.text
            let shift = 0
            for (const q of list.sort((x, y) => x.start - y.start)) {
                q.start += shift
                q.end += shift
                if (q === p) { caretShift = shift; continue }
                if (s.slice(q.start, q.end) !== old) return end()
                s = s.slice(0, q.start) + value + s.slice(q.end)
                shift += value.length - (q.end - q.start)
                q.end = q.start + value.length
            }
            b.text = s
            seen.set(key, s)
            changed.push(b)
        }
        if (!changed.length) return draw()
        const cursor = contentState.cursor
        // Each point once: a cursor's start and anchor (end and focus) are often the same object - moved twice, the caret
        // went back by twice the places before it (Backspace in the third of three places in one paragraph).
        if (caretShift && cursor) for (const point of new Set([cursor.start, cursor.end, cursor.anchor, cursor.focus])) if (point?.key === p.key) point.offset += caretShift
        const tops = new Set(changed.map((b: any) => contentState.findOutMostBlock(b)))
        contentState.stateRender.redrawNow([...tops])
        const caretBlock = contentState.getBlock(p.key)
        if (caretBlock && tops.has(contentState.findOutMostBlock(caretBlock))) contentState.setCursor()
        contentState.postRender?.()
        draw()
    }

    // The input handler (letters, deletions, an input method's word once done) and the report made after a key the editor
    // handles itself (Backspace, Delete): the change copied into the others first.
    const inputHandler = contentState.inputHandler
    contentState.inputHandler = function (...args: any[]) {
        const result = inputHandler.apply(this, args)
        if (places.length) try { sync() } catch (e) { console.log(e); end() }
        return result
    }
    const dispatchChange = muya.dispatchChange
    muya.dispatchChange = (...args: any[]) => {
        if (places.length) try { sync() } catch (e) { console.log(e); end() }
        return dispatchChange(...args)
    }

    const inEditor = (target: EventTarget | null) => !!muya.container && target instanceof Node && muya.container.contains(target)
    const composing = () => !!muya.keyboard?.isComposed
    const onKeyDown = (e: KeyboardEvent) => {
        if (readOnly() || !inEditor(e.target)) return
        // The letter D as typed (as CodeMirror reads Ctrl-D), not the key where D is on a US keyboard.
        if ((e.key === 'd' || e.key === 'D') && e.ctrlKey && !e.altKey && !e.metaKey) {
            if (e.isComposing) return
            e.preventDefault()
            e.stopPropagation()
            if (e.shiftKey) skip()
            else addNext()
            return
        }
        if (!places.length || e.isComposing || composing()) return
        if (e.key === 'Escape') {
            // Back to one selection: the place the selection is in.
            end()
            return
        }
        if (NAVIGATION.has(e.key)) end()
    }
    // The selection moved out of the place added last (a key, the mouse): it ends. Not while an input method puts its word
    // together (the place's text is the model's, and the model has the word only once it is done).
    const onSelectionChange = () => {
        const p = primary()
        if (!p || composing()) return
        const sel = window.getSelection()
        if (!sel || !sel.rangeCount || !inEditor(sel.anchorNode)) return
        let range: any
        try { range = selection.getCursorRange({ fix: false }) } catch (e) { return }
        const { start, end: last } = range || {}
        if (!start || !last) return
        if (start.key !== p.key || last.key !== p.key || start.offset < p.start || last.offset > p.end) end()
    }
    const onPointerDown = (e: PointerEvent) => { if (places.length && inEditor(e.target)) end() }
    // The keyboard gone elsewhere in the page (a box of its own): it ends. The window losing it (the find bar) does not.
    const onBlur = (e: FocusEvent) => { if (places.length && inEditor(e.target) && e.relatedTarget && !inEditor(e.relatedTarget)) end() }
    document.addEventListener('keydown', onKeyDown, true)
    document.addEventListener('selectionchange', onSelectionChange)
    document.addEventListener('pointerdown', onPointerDown, true)
    document.addEventListener('focusout', onBlur, true)
    ;(window as any).__typedownMulti = { places: () => places.map(p => ({ ...p })), text: () => text }

    return {
        end,
        dispose: () => {
            end()
            contentState.inputHandler = inputHandler
            muya.dispatchChange = dispatchChange
            document.removeEventListener('keydown', onKeyDown, true)
            document.removeEventListener('selectionchange', onSelectionChange)
            document.removeEventListener('pointerdown', onPointerDown, true)
            document.removeEventListener('focusout', onBlur, true)
        },
    }
}

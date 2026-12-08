// Review mode's original view (services/reviewSession.ts, as Word's "Original"): the text before the revisions - the
// baseline - shown over the editor, read-only. The editor under it keeps the document's own text: nothing here is ever
// the document (not saved, not sent, not exported, not copied as its text), and the reader cannot type into it; the
// editor is held read-only meanwhile (the editor shell, reviewHoldsText).
//
// The visual editor's original is the baseline rendered as the exports render a document (services/exportHtml: the
// same Markdown, its formulas and diagrams), in the page's own styles; source mode's is the baseline's Markdown as it
// is written.

import ExportHtml from './exportHtml'
import { absoluteImageUrls } from './localPaths'

export const ORIGINAL_ID = 'td-review-original'
export const ORIGINAL_SHOWN = 'td-review-original-shown'

let generation = 0

const escape = (s: string) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')

export interface OriginalOptions {
    /** Source mode (or a plain text file): the Markdown as written, not rendered. */
    source: boolean
    /** The words of the banner over it. */
    banner: string
    /** The editor's options, for the rendering (math delimiters, details blocks...). */
    options?: Record<string, unknown>
}

/** The original shown (`baseline` a string), drawn again, or gone (null). */
export async function showOriginal(baseline: string | null, how: OriginalOptions) {
    const run = ++generation
    let host = document.getElementById(ORIGINAL_ID)
    if (baseline === null) {
        host?.remove()
        document.body.classList.remove(ORIGINAL_SHOWN)
        return
    }
    let body = ''
    if (how.source) body = `<pre class="td-review-original-source">${escape(baseline)}</pre>`
    else {
        try {
            body = absoluteImageUrls(await new ExportHtml(baseline, { ...(how.options ?? {}), diagramsAsPictures: false }).renderHtml(''))
        } catch (e) {
            // Not rendered (a renderer that failed): its Markdown, still the original.
            console.log('review: the original could not be rendered', e)
            body = `<pre class="td-review-original-source">${escape(baseline)}</pre>`
        }
    }
    if (run !== generation) return
    const fresh = !host
    if (!host) {
        host = document.createElement('div')
        host.id = ORIGINAL_ID
        // Only to look at: the keys and the mouse's edits go nowhere (the editor under it is read-only too); a
        // right-click opens nothing of the page's own.
        host.tabIndex = -1
        for (const type of ['drop', 'dragover', 'paste', 'cut']) host.addEventListener(type, e => {
            if (e instanceof DragEvent && e.dataTransfer) e.dataTransfer.dropEffect = 'none'
            e.preventDefault()
            e.stopPropagation()
        })
        document.body.appendChild(host)
    }
    const scroll = fresh ? 0 : host.scrollTop
    host.innerHTML = `<div class="td-review-original-banner" role="note">${escape(how.banner)}</div>` +
        `<div class="td-review-original-page${how.source ? ' td-review-original-page-source' : ''}">${body}</div>`
    // The editor's own measures and font, as the reader had them.
    const page = host.lastElementChild as HTMLElement
    const editor = document.getElementById('ag-editor-id') ?? document.querySelector('.CodeMirror')
    if (editor) {
        const style = getComputedStyle(editor)
        page.style.fontSize = style.fontSize
        page.style.lineHeight = style.lineHeight
        if (!how.source) page.style.fontFamily = style.fontFamily
    }
    host.setAttribute('aria-label', how.banner)
    document.body.classList.add(ORIGINAL_SHOWN)
    host.scrollTop = scroll
}

export const originalShown = () => !!document.getElementById(ORIGINAL_ID)

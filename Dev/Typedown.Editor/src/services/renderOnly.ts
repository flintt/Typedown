import transport from 'services/transport'
import ExportHtml from 'services/exportHtml'
import { errorText } from 'services/errorText'

/**
 * The page opened to render documents and nothing else (its address ends in #render): the host keeps one off screen
 * and has it render documents that are not the one shown - several sent to the phone one after another - so the
 * editor's own page, where the reader types, does none of that work. No editor is mounted here: only the listener.
 */
export const isRenderOnly = () => window.location.hash === '#render'

type RenderRequest = { token: number, source?: string, options?: Record<string, unknown>, mathAsTex?: boolean }

/** A source text rendered as the exports render it, serialized as XHTML (the body element): as the editor's RenderXhtml. */
export const renderSourceXhtml = async (source: string, options: Record<string, unknown>) => {
    const html = await new ExportHtml(source, options).renderHtml('<div class="table-of-contents"></div>')
    const body = new DOMParser().parseFromString(`<!DOCTYPE html><html><body>${html}</body></html>`, 'text/html').body
    return new XMLSerializer().serializeToString(body)
}

export const startRenderOnly = () => {
    // One at a time: the renderers draw in the page's body, and two documents' diagrams there at once would mix.
    let last: Promise<void> = Promise.resolve()
    transport.addListener<RenderRequest>('RenderXhtml', ({ token, source, options, mathAsTex }) => {
        last = last.then(async () => {
            try {
                // Diagrams drawn by the renderer the settings name (Mermaid or Pele), as the editor's own page draws them.
                const setRenderer = (window as any).__typedownSetMermaidRenderer
                if (typeof setRenderer === 'function') setRenderer(options?.mermaidRenderer)
                const xhtml = await renderSourceXhtml(source ?? '', { ...(options ?? {}), diagramsAsPictures: false, mathAsTex: !!mathAsTex })
                transport.postMessageNoDiff('RenderedXhtml', { token, xhtml })
            } catch (e) {
                transport.postMessageNoDiff('RenderedXhtml', { token, error: errorText(e) })
            }
        })
    })
    transport.postMessageNoDiff('RenderReady', {})
}

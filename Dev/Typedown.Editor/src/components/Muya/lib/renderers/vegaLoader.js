// A Vega-Lite chart draws the data written in it, and nothing it would have to fetch (audit 2026-12-23 L20). Vega's
// default loader fetched any `"data": {"url": ...}` as the document opened - a server on this computer or the local
// network (http://127.0.0.1:...) asked by a file the reader only opened, and what came back drawn on the page. Only the
// spec's own data is read now: "values", and a data: URL (the data written into the spec all the same). The chart with
// a URL is not drawn (the block says the code is invalid) - the same as a chart whose server cannot be reached.
// usermeta.embedOptions are dropped as well: a spec choosing its own loader, a config or patch to fetch, the actions
// menu, or turning the expression interpreter off.

const DATA_URL = /^\s*data:/i

/** A Vega loader (`makeLoader`: vega's loader function) that reads data: URLs only. */
export const inlineDataLoader = makeLoader => {
  const loader = makeLoader()
  const load = loader.load
  loader.load = function (uri, options) {
    if (typeof uri === 'string' && DATA_URL.test(uri)) return load.call(this, uri, options)
    return Promise.reject(new Error(`Vega-Lite: data is read from the chart itself, not loaded from ${String(uri).slice(0, 200)}`))
  }
  return loader
}

/** The spec without its usermeta.embedOptions (vega-embed reads them as options that win over the page's). */
export const withoutEmbedOptions = spec => {
  if (!spec || typeof spec !== 'object' || !spec.usermeta || typeof spec.usermeta !== 'object' || !('embedOptions' in spec.usermeta)) return spec
  const { embedOptions, ...usermeta } = spec.usermeta
  return { ...spec, usermeta }
}

/** vega-embed (`embed`) with that loader, whatever the spec says. */
export const inlineDataEmbed = (embed, makeLoader) => {
  const loader = inlineDataLoader(makeLoader)
  return (el, spec, options) => embed(el, withoutEmbedOptions(spec), { ...(options || {}), loader })
}

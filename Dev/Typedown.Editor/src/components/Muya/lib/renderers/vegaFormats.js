// Vega's readers of delimited text (csv, tsv, dsv), without the function d3-dsv's parse() makes for each file from its
// header row (new Function): the page's Content-Security-Policy allows no script made from text (public/index.html),
// and a Vega-Lite chart whose data is CSV was not drawn under it. Same rows as vega-loader's own readers give: one
// object per line keyed by the header's names, a missing value "", the names in `columns`.
import { dsvFormat } from 'd3-dsv'

const read = (data, format) => {
  // A header given in the format: the text has none, every line is a row.
  let columns = format.header ? format.header.map(String) : null
  const rows = dsvFormat(format.delimiter).parseRows(data + '', row => {
    if (!columns) {
      columns = row
      return null
    }
    const object = {}
    for (let i = 0; i < columns.length; i++) object[columns[i]] = row[i] || ''
    return object
  })
  rows.columns = columns || []
  return rows
}

/** Puts the readers in Vega's own table of formats (`formats`: vega's formats function). */
export const useSafeDelimitedFormats = formats => {
  const dsv = (data, format) => read(data, format)
  dsv.responseType = 'text'
  const delimited = delimiter => {
    const parse = (data, format) => read(data, { ...(format || {}), delimiter })
    parse.responseType = 'text'
    return parse
  }
  formats('dsv', dsv)
  formats('csv', delimited(','))
  formats('tsv', delimited('\t'))
}

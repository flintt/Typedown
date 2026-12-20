// A link's address as its tooltip gives it: decoded where it can be, and shortened in the middle when long (the
// tooltip is a few hundred pixels wide). Empty for none.
export const tooltipAddress = (href, max = 60) => {
  let text = href || ''
  try { text = decodeURI(text) } catch { }
  if (text.length <= max) return text
  const head = Math.ceil((max - 1) * 2 / 3)
  return text.slice(0, head) + '\u2026' + text.slice(text.length - (max - 1 - head))
}

class LinkTools {
  static pluginName = 'linkTools'

  constructor(muya) {
    const { eventCenter } = muya
    eventCenter.subscribe('muya-link-tools', ({ reference }) => {
      if (!reference) return
      // "Ctrl+click to open the link" and, on a line of its own, where it goes: with the caret in its text the link's
      // address is hidden (only its edges show the source - the user, 2026-12-21). Not for an address that is the link's
      // text already (<https://…>). Set at each hover: the address may have been edited since.
      const address = tooltipAddress(reference.getAttribute('href'))
      if (address && address !== reference.textContent.trim()) reference.setAttribute('data-tooltip-detail', address)
      else reference.removeAttribute('data-tooltip-detail')
      if (!reference.getAttribute('data-tooltip')) {
        reference.setAttribute('data-tooltip', "CtrlAndClickOpenLink")
        muya.tooltip.mouseOver({
          target: {
            closest: () => reference
          }
        })
      }
    })
  }

}

export default LinkTools

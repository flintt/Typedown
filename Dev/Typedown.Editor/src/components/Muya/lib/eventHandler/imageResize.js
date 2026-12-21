import { getImageInfo } from '../utils/getImageInfo'
import { resizedZoomPercent, styleWithZoom, screenPixelRatio } from 'services/imageZoom'

// A selected picture resized by dragging the handle at its lower right corner (B22: the image toolbar only had steps,
// 25% ... 200%). While dragging, the picture is drawn at the new size (its zoom on the page; the height follows, so its
// shape stays); let go, the size goes into the document as the toolbar's steps write it (`style="zoom:N%"`,
// services/imageZoom) - one change, so one undo step at the host. The handle is drawn by image.js on the selected
// picture only.
//
// Between MIN_WIDTH CSS pixels (or the picture's width, if smaller) and the width of the block it is in.

const MIN_WIDTH = 24
const HANDLE = 'ag-image-resize-handle'

/** The width a picture may take: the content box of the nearest block around it (a paragraph, a table cell). */
const availableWidth = wrapper => {
  let el = wrapper.parentElement
  while (el && el !== document.body) {
    const cs = getComputedStyle(el)
    if (!/^inline/.test(cs.display)) {
      return el.clientWidth - (parseFloat(cs.paddingLeft) || 0) - (parseFloat(cs.paddingRight) || 0)
    }
    el = el.parentElement
  }
  return Infinity
}

class ImageResize {
  constructor(muya) {
    this.muya = muya
    this.drag = null
    const { container, eventCenter } = muya
    eventCenter.attachDOMEvent(container, 'pointerdown', event => this.down(event))
    eventCenter.attachDOMEvent(window, 'pointermove', event => this.move(event))
    eventCenter.attachDOMEvent(window, 'pointerup', event => this.up(event, true))
    eventCenter.attachDOMEvent(window, 'pointercancel', event => this.up(event, false))
  }

  down(event) {
    const handle = event.target && event.target.classList && event.target.classList.contains(HANDLE) ? event.target : null
    if (!handle || event.button !== 0 || this.muya.options.readOnly) return
    const wrapper = handle.closest('.ag-inline-image')
    const img = wrapper && wrapper.querySelector('.ag-image-container img')
    // Not the caret moved nor a selection begun (the mouse events that would follow are not sent), not the click
    // that selects a picture.
    event.preventDefault()
    event.stopPropagation()
    if (!img || !img.naturalWidth) return
    const attrWidth = parseFloat(img.getAttribute('width'))
    const baseWidth = attrWidth > 0 ? attrWidth : img.naturalWidth
    const startWidth = img.getBoundingClientRect().width
    const maxWidth = Math.max(MIN_WIDTH, availableWidth(wrapper))
    this.drag = {
      wrapper,
      img,
      handle,
      pointerId: event.pointerId,
      startX: event.clientX,
      startWidth,
      baseWidth,
      minWidth: Math.min(MIN_WIDTH, startWidth),
      maxWidth,
      // Centred, the picture grows on both sides: the corner keeps up with the pointer at twice the distance.
      factor: wrapper.classList.contains('center') ? 2 : 1,
      oldZoom: img.style.zoom,
      percent: null
    }
    try { handle.setPointerCapture(event.pointerId) } catch { /* the pointer gone already */ }
    document.body.classList.add('ag-image-resizing')
  }

  move(event) {
    const { drag } = this
    if (!drag || event.pointerId !== drag.pointerId) return
    event.preventDefault()
    const ratio = screenPixelRatio()
    const wanted = drag.startWidth + (event.clientX - drag.startX) * drag.factor
    const width = Math.min(drag.maxWidth, Math.max(drag.minWidth, wanted))
    // Whole percent of the file, as it will be written; drawn as image.js draws it (services/imageZoom).
    drag.percent = resizedZoomPercent(width, drag.baseWidth, ratio)
    drag.img.style.zoom = String(Math.round(drag.percent / 100 / ratio * 10000) / 10000)
  }

  up(event, commit) {
    const { drag } = this
    if (!drag || event.pointerId !== drag.pointerId) return
    this.drag = null
    document.body.classList.remove('ag-image-resizing')
    try { drag.handle.releasePointerCapture(drag.pointerId) } catch { /* released already */ }
    // The click that ends the drag selects nothing and moves no caret. (Not the one updateImage gives the picture
    // drawn anew, to select it again: that is no user's.)
    const swallow = e => {
      if (!e.isTrusted) return
      e.preventDefault()
      e.stopPropagation()
      window.removeEventListener('click', swallow, true)
    }
    window.addEventListener('click', swallow, true)
    setTimeout(() => window.removeEventListener('click', swallow, true), 0)
    if (!commit || drag.percent === null) {
      drag.img.style.zoom = drag.oldZoom
      return
    }
    const imageInfo = getImageInfo(drag.wrapper)
    const style = imageInfo.token.attrs && imageInfo.token.attrs.style
    const next = styleWithZoom(style, drag.percent)
    if (style && style.replace(/\s/g, '').replace(/;?$/, ';') === next) {
      // The same zoom as before: nothing to write.
      drag.img.style.zoom = drag.oldZoom
      return
    }
    this.muya.contentState.updateImage(imageInfo, 'style', next)
  }
}

export default ImageResize

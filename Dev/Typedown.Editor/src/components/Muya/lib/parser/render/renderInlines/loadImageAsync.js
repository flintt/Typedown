import { getUniqueId, loadImage } from '../../../utils'
import { insertAfter, operateClassName } from '../../../utils/domManipulate'
import { CLASS_OR_ID } from '../../../config'
import { hostedImageSource } from 'services/localPaths'
import { screenZoomStyle, screenPixelRatio } from 'services/imageZoom'

// A picture that failed is tried again when drawn again, but not sooner than this after it failed.
const RETRY_FAILED_AFTER_MS = 1000

export default function loadImageAsync (imageInfo, attrs, className, imageClass) {
  const { src } = imageInfo
  let id
  let isSuccess
  let w
  let h
  let domsrc

  let reload = false
  let retry = false
  if (this.loadImageMap.has(src)) {
    const imageInfo = this.loadImageMap.get(src)
    if (imageInfo.dispMsec !== imageInfo.touchMsec) {
      // We have a cached image, but force it to load.
      reload = true
    } else if (imageInfo.isSuccess === false && !imageInfo.retrying && Date.now() - (imageInfo.failedAt || 0) >= RETRY_FAILED_AFTER_MS) {
      // A picture that failed is tried again when drawn again (the document opened again, its paragraph edited): its
      // file may have come since - a picture saved beside the document after it was shown, a share back. The failure was
      // kept for good, and the picture drawn failed until the page itself was loaded again (image-retry-check.js). Drawn
      // failed meanwhile; not again before RETRY_FAILED_AFTER_MS (typing in its paragraph draws it at every key).
      reload = true
      retry = true
    }
  } else {
    reload = true
  }
  if (reload) {
    id = getUniqueId()
    if (retry) {
      const failedAt = this.loadImageMap.get(src).failedAt
      this.loadImageMap.set(src, { id, isSuccess: false, failedAt, retrying: true })
      isSuccess = false
    }
    // The picture itself is the test of whether an address is one, also when it has no picture extension: a HEAD
    // request asked first refused shields.io badges ("image/svg+xml;charset=utf-8"), servers that answer HEAD with
    // 403 (signed storage links), BMPs and pictures sent as application/octet-stream - all drawn fine by the browser
    // (todo #18, remote-image-check.js). A page or a missing file still fails to load as a picture.
    loadImage(src)
      .then(({ url, width, height }) => {
        const imageText = document.querySelector(`#${id}`)
        const img = document.createElement('img')
        if (hostedImageSource(src)) img.crossOrigin = 'anonymous'
        let dispMsec = Date.now()
        let touchMsec = dispMsec
        if (/^file:\/\//.test(src) || hostedImageSource(src)) {
          domsrc = url + (url.includes('?') ? '&' : '?') + 'msec=' + dispMsec
        } else {
          domsrc = url
        }
        img.src = domsrc
        if (attrs.alt) img.alt = attrs.alt.replace(/[`*{}[\]()#+\-.!_>~:|<>$]/g, '')
        if (attrs.title) img.setAttribute('title', attrs.title)
        // Its zoom as drawn on this screen, as image.js draws it (services/imageZoom): with the file's zoom as it is, a
        // screenshot at 100% came back large from source mode at 150% display scaling, until re-rendered (the user,
        // 2026-11-13).
        if (attrs.style) img.setAttribute('style', screenZoomStyle(attrs.style, screenPixelRatio()))
        if (attrs.width && typeof attrs.width === 'number') {
          img.setAttribute('width', attrs.width)
        }
        if (attrs.height && typeof attrs.height === 'number') {
          img.setAttribute('height', attrs.height)
        }
        if (imageClass) {
          img.classList.add(imageClass)
        }

        // The picture loaded: that is recorded first. Putting it on the page comes after and cannot undo it - an
        // exception there (a picture inside a link had no image container) used to land in the catch below, which
        // cached the file as failed, and every other picture of that file was then drawn failed when re-rendered (the
        // showcase's checkerboard, clicked after source mode and back, IM01).
        if (this.urlMap.has(src)) {
          this.urlMap.delete(src)
        }
        this.loadImageMap.set(src, {
          id,
          isSuccess: true,
          width,
          height,
          dispMsec,
          touchMsec,
          domsrc
        })
        try {
          if (imageText) {
            if (imageText.classList.contains('ag-inline-image')) {
              // A picture inside a link has no container of its own here: its state changes, nothing is added.
              const imageContainer = imageText.querySelector('.ag-image-container')
              if (imageContainer) {
                const oldImage = imageContainer.querySelector('img')
                if (oldImage) {
                  oldImage.remove()
                }
                imageContainer.appendChild(img)
              }
              imageText.classList.remove('ag-image-loading')
              // Drawn failed while it was tried again (a retry, above).
              imageText.classList.remove(CLASS_OR_ID.AG_IMAGE_FAIL)
              imageText.classList.add('ag-image-success')
            } else {
              insertAfter(img, imageText)
              operateClassName(imageText, 'remove', CLASS_OR_ID.AG_IMAGE_FAIL)
              operateClassName(imageText, 'add', className)
            }
          }
        } catch (err) {
          console.log('image: the picture loaded but could not be put on the page', err)
        }
      })
      .catch(() => {
        const imageText = document.querySelector(`#${id}`)
        if (imageText) {
          operateClassName(imageText, 'remove', CLASS_OR_ID.AG_IMAGE_LOADING)
          operateClassName(imageText, 'add', CLASS_OR_ID.AG_IMAGE_FAIL)
          const image = imageText.querySelector('img')
          if (image) {
            image.remove()
          }
        }
        if (this.urlMap.has(src)) {
          this.urlMap.delete(src)
        }
        this.loadImageMap.set(src, {
          id,
          isSuccess: false,
          failedAt: Date.now()
        })
      })
  } else {
    const imageInfo = this.loadImageMap.get(src)

    id = imageInfo.id
    isSuccess = imageInfo.isSuccess
    w = imageInfo.width
    h = imageInfo.height
    domsrc = imageInfo.domsrc
  }

  return { id, isSuccess, domsrc, width: w, height: h }
}

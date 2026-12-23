import { getUniqueId, loadImage } from '../../../utils'
import { insertAfter, operateClassName } from '../../../utils/domManipulate'
import { CLASS_OR_ID } from '../../../config'
import { hostedImageSource } from 'services/localPaths'
import { screenZoomStyle, screenPixelRatio } from 'services/imageZoom'

export default function loadImageAsync (imageInfo, attrs, className, imageClass) {
  const { src } = imageInfo
  let id
  let isSuccess
  let w
  let h
  let domsrc

  let reload = false
  if (this.loadImageMap.has(src)) {
    const imageInfo = this.loadImageMap.get(src)
    if (imageInfo.dispMsec !== imageInfo.touchMsec) {
      // We have a cached image, but force it to load.
      reload = true
    }
  } else {
    reload = true
  }
  if (reload) {
    id = getUniqueId()
    // The picture itself is the test of whether an address is one, also when it has no picture extension: a HEAD
    // request asked first refused shields.io badges ("image/svg+xml;charset=utf-8"), servers that answer HEAD with
    // 403 (signed storage links), BMPs and pictures sent as application/octet-stream - all drawn fine by the browser
    // (todo #18, remote-image-check.js). A page or a missing file still fails to load as a picture.
    // A local picture (and one the host fetches) with a ?msec= key, so that one loaded again after invalidateImageCache
    // is its file as it is now. The picture loaded is the one put on the page: a second <img> with the key was asked of
    // the host (no-store) and decoded again, every picture twice (the audit's P16, 2026-12-23).
    const dispMsec = Date.now()
    const touchMsec = dispMsec
    const fresh = /^file:\/\//.test(src) || hostedImageSource(src)
    loadImage(fresh ? src + (src.includes('?') ? '&' : '?') + 'msec=' + dispMsec : src)
      .then(({ url, width, height, image }) => {
        const imageText = document.querySelector(`#${id}`)
        const img = image
        domsrc = url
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
              // Drawn failed before (StateRender.retryFailedImages draws it again once it loads).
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

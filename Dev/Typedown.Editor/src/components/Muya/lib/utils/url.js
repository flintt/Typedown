import { isValidAttribute } from '../utils/dompurify'

const fileUrl = /^file:\/\//i
const drivePath = /^[a-z]:[\\/]/i
const scheme = /^[a-z][a-z0-9+.-]*:/i

export const isLocalLink = href => {
  const address = href?.trim()
  return !!address && (fileUrl.test(address) || drivePath.test(address) ||
    (!scheme.test(address) && !/^[?#]/.test(address)))
}

export const sanitizeHyperlink = rawLink => {
  if (rawLink && typeof rawLink === 'string' &&
    (fileUrl.test(rawLink) || drivePath.test(rawLink) || isValidAttribute('a', 'href', rawLink))) {
    return rawLink
  }
  return ''
}

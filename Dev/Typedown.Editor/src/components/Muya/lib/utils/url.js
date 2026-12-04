import { isValidAttribute } from '../utils/dompurify'

// A file on this computer by a file:/// address or a drive's path (C:\…, C:/…). DOMPurify's list of safe addresses has
// neither, and a link written so had no href: a click on it did nothing (from flintt/Typedown#8). The host resolves the
// path and asks before a program or a script runs.
const fileUrl = /^file:\/\//i
const drivePath = /^[a-z]:[\\/]/i

export const sanitizeHyperlink = rawLink => {
  if (rawLink && typeof rawLink === 'string' &&
    (fileUrl.test(rawLink) || drivePath.test(rawLink) || isValidAttribute('a', 'href', rawLink))) {
    return rawLink
  }
  return ''
}

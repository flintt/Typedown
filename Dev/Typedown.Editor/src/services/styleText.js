/**
 * CSS for a <style> element of the exported page: a theme's or the user's own (audit 2026-12-23 L22). "</style" in it
 * ended the element there and the rest was read as HTML - a theme's `</style><script>...` became a script of the
 * exported file. Written "<\/style" it is the same CSS (a backslash before "/" is "/" in CSS), and no end tag.
 */
export const styleText = css => String(css).replace(/<\/(style)/gi, '<\\/$1')

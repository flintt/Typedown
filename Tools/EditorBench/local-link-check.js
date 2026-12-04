// Links to files on this computer, in the four ways a document writes them: a relative path written as an address
// (my%20notes.md), a drive's path, a file:/// address, and a reference link ([text][ref] with "[ref]: path"). Each must
// be drawn with its href, and go to the host as written (OpenNewWindow; the host resolves it): with Ctrl+click in the
// visual editor - a plain click there places the caret and opens nothing - and with a plain click in reading mode.
// A drive's path and a file:/// address had no href (DOMPurify's list of safe addresses has neither): a click did
// nothing (from flintt/Typedown#8).
//
//   node local-link-check.js
const { openEditor } = require('./harness');

const links = [
  { text: 'Relative file', href: 'lk%20notes%20%231.md' },
  { text: 'Drive path', href: 'C:/Docs/lk%20file.pdf' },
  { text: 'File address', href: 'file:///C:/Docs/lk%20file.pdf' },
  { text: 'Reference file', href: 'sub/lk%20ref.pdf' },
];
const doc = '# Local links\n\n' +
  '[Relative file](lk%20notes%20%231.md)\n\n' +
  '[Drive path](C:/Docs/lk%20file.pdf)\n\n' +
  '[File address](file:///C:/Docs/lk%20file.pdf)\n\n' +
  '[Reference file][target]\n\n' +
  '[target]: sub/lk%20ref.pdf\n';

(async () => {
  const { page, mode, load, pause, close } = await openEditor();
  let ok = true;
  const check = (c, label) => { console.log((c ? 'PASS' : 'FAIL') + ' ' + label); ok = ok && c; };
  try {
    await page.evaluate(() => {
      window.__opened = [];
      const orig = window.chrome.webview.postMessage;
      window.chrome.webview.postMessage = raw => {
        const m = JSON.parse(raw);
        if (m.type === 'invoke' && m.name === 'OpenNewWindow') window.__opened.push(m.args);
        return orig(raw);
      };
    });
    const at = text => page.evaluate(text => {
      const a = [...document.querySelectorAll('#ag-editor-id a')].find(x => x.textContent === text);
      if (!a) return null;
      const r = a.getBoundingClientRect();
      return { x: r.left + Math.min(6, r.width / 2), y: r.top + r.height / 2, href: a.getAttribute('href') };
    }, text);
    const click = async (box, ctrl) => {
      await page.evaluate(() => { window.__opened = [] });
      if (ctrl) await page.keyboard.down('Control');
      await page.mouse.click(box.x, box.y);
      if (ctrl) await page.keyboard.up('Control');
      await pause(300);
      return page.evaluate(() => window.__opened);
    };

    for (const [name, readOnly] of [['visual', false], ['reading', true]]) {
      await mode(false, readOnly);
      await load(doc);
      await pause(300);
      for (const link of links) {
        // The caret away from the links first: a caret in the link's paragraph shows its Markdown.
        await page.evaluate(() => window.scrollTo(0, 0));
        let box = await at(link.text);
        check(!!box && box.href === link.href, `${name}: "${link.text}" drawn with href ${link.href} (${box && box.href})`);
        if (!box || !box.href) continue;
        if (!readOnly) {
          const plain = await click(box, false);
          check(plain.length === 0, `${name}: a plain click on "${link.text}" opens nothing (${JSON.stringify(plain)})`);
          await load(doc);
          await pause(300);
          box = await at(link.text);
        }
        const opened = await click(box, !readOnly);
        check(opened.length === 1 && opened[0] === link.href,
          `${name}: ${readOnly ? 'a click' : 'Ctrl+click'} on "${link.text}" hands ${link.href} to the host (${JSON.stringify(opened)})`);
      }
    }
  } finally {
    await close();
  }
  console.log(ok ? '\nPASS' : '\nFAIL');
  process.exit(ok ? 0 : 1);
})().catch(e => { console.error(e); process.exit(2) });

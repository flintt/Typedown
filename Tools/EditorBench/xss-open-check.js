// Opening a document must never run what it holds: every payload of xss-corpus.js is loaded into the editor - editing,
// reading, through source mode and back, and with each diagram renderer - and nothing may run, nor may the page hold an
// event handler, a script, a frame or a javascript: address afterwards; a click on a link asks the host to open nothing
// that runs. The page's Content-Security-Policy is left out (harness bypassCSP), so this is the sanitizing alone.
// Harmless HTML (ruby, kbd, a coloured span, a sized picture...) has to keep showing.
//
// The 2026-12-07 audit's A2: "<ruby>x<img src=x onerror=...></ruby>" ran as the document opened.
//
//   node xss-open-check.js
const { openEditor } = require('./harness');
const { documents, benign, scanPage, EDITOR_SCRIPTS } = require('./xss-corpus');

(async () => {
  const { page, errors, mode, load, pause, close } = await openEditor({ bypassCSP: true });
  const failures = [];
  const fail = what => { console.log(`FAIL ${what}`); failures.push(what); };
  const pass = what => console.log(`PASS ${what}`);
  const ran = () => page.evaluate(() => (window.__xss || []).slice());
  const cases = documents();
  try {
    // What the page asks the host to open.
    await page.evaluate(() => {
      window.__opened = [];
      const post = window.chrome.webview.postMessage;
      window.chrome.webview.postMessage = raw => {
        const m = JSON.parse(raw);
        if (m.name === 'OpenNewWindow' || m.name === 'OpenURI') window.__opened.push(JSON.stringify(m.args));
        return post(raw);
      };
    });
    const look = async (where, id) => {
      const found = await page.evaluate(scanPage, EDITOR_SCRIPTS);
      if (found.length) fail(`${where}: ${id}: ${found.length} thing(s) that could run are on the page\n      ${found.slice(0, 4).join('\n      ')}`);
      return found.length === 0;
    };
    // A press on every link, as a reader's click (reading) and Ctrl+click (editing) make it.
    const pressLinks = () => page.evaluate(() => {
      for (const a of document.querySelectorAll('#ag-editor-id a')) {
        for (const ctrlKey of [false, true]) a.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, button: 0, ctrlKey }));
      }
    });
    const waitDrawn = async c => {
      if (c.diagram) await page.waitForFunction(() => { const p = document.querySelector('.ag-container-preview'); return p && (p.querySelector('svg') || p.classList.contains('ag-math-error')); }, { timeout: 30000 }).catch(() => {});
      else if (c.wait) await page.waitForSelector(c.wait, { timeout: 10000 }).catch(() => {});
      await pause(c.diagram ? 300 : 80);
    };

    for (const [name, readOnly] of [['editing', false], ['reading', true]]) {
      await mode(false, readOnly);
      let clean = 0;
      for (const c of cases) {
        await load(c.markdown);
        await waitDrawn(c);
        if (await look(name, c.id)) clean++;
        await pressLinks();
      }
      // What loads late (a picture that fails, a frame) has had its time.
      await pause(1500);
      const executed = await ran();
      if (executed.length) fail(`${name}: script from the document ran: ${[...new Set(executed)].join(', ')}`);
      else pass(`${name}: none of ${cases.length} documents ran script`);
      if (clean === cases.length) pass(`${name}: no handler, script, frame or javascript: address is on the page after any of them`);
      await page.evaluate(() => { window.__xss = []; });
    }

    // Through source mode and back, all of them in one document.
    await mode(false, false);
    const all = cases.filter(c => !c.diagram).map(c => c.markdown).join('\n\n');
    await load(all);
    await pause(500);
    await mode(true, false);
    await pause(500);
    await look('source mode', 'all documents');
    await mode(false, false);
    await pause(1500);
    await look('back from source mode', 'all documents');
    await mode(false, true);
    await pause(2500);
    let executed = await ran();
    if (executed.length) fail(`source mode and back: script from the document ran: ${[...new Set(executed)].join(', ')}`);
    else pass('source mode and back: nothing ran');
    await page.evaluate(() => { window.__xss = []; });

    // The other diagram renderer (Pele, the host's default) draws the Mermaid ones.
    await mode(false, false);
    await page.evaluate(() => window.__typedownSetMermaidRenderer('pele'));
    for (const c of cases.filter(c => c.diagram)) {
      await load(c.markdown);
      await waitDrawn(c);
      await look('Pele', c.id);
    }
    await pause(1500);
    executed = await ran();
    if (executed.length) fail(`Pele: script from a diagram ran: ${[...new Set(executed)].join(', ')}`);
    else pass('Pele: no diagram ran script');
    await page.evaluate(() => window.__typedownSetMermaidRenderer('mermaid'));

    // Nothing that runs was handed to the host to open.
    const opened = await page.evaluate(() => window.__opened);
    const dangerous = opened.filter(o => /javascript:|vbscript:|data:text\/html/i.test(o.replace(/\\[tnr]|\s/g, '')));
    if (dangerous.length) fail(`a link asked the host to open ${dangerous.slice(0, 3).join(', ')}`);
    else pass(`links pressed: the host was asked to open ${opened.length} address(es), none that runs`);

    // Harmless HTML still shows, editing and reading.
    for (const [name, readOnly] of [['editing', false], ['reading', true]]) {
      await mode(false, readOnly);
      for (const [what, markdown, exported, text, inEditor] of benign) {
        const selector = inEditor || exported;
        await load(markdown + '\nlast paragraph\n');
        await page.waitForSelector(`#ag-editor-id ${selector}`, { timeout: 3000 }).catch(() => {});
        const shown = await page.evaluate((selector, text) => [...document.querySelectorAll(`#ag-editor-id ${selector}`)].some(e => !text || e.textContent.includes(text)), selector, text || '');
        if (shown) pass(`${name}: ${what} shows`); else fail(`${name}: ${what} no longer shows (${selector})`);
      }
    }

    if (errors.length) fail(`the page threw: ${[...new Set(errors)].slice(0, 3).join(' | ')}`);
  } catch (e) {
    fail(`the check itself failed: ${e.stack || e}`);
  } finally {
    await close();
  }
  console.log(failures.length ? `\n${failures.length} FAILED` : '\nPASS: opening a document runs nothing in it');
  process.exit(failures.length ? 1 : 0);
})();

// What the page hands the host for an export must not carry what the document held: every payload of xss-corpus.js is
// exported as HTML (Export: the file the host writes for HTML, and prints from for PDF) and rendered for the other
// formats (RenderXhtml), and the result, opened as a page of its own with scripts allowed, may run nothing and hold no
// handler, script, frame or javascript: address. Harmless HTML has to be in the export still.
//
//   node xss-export-check.js
const { openEditor } = require('./harness');
const { documents, benign, scanPage } = require('./xss-corpus');

(async () => {
  const { page, errors, mode, load, pause, close } = await openEditor({ bypassCSP: true });
  const failures = [];
  const fail = what => { console.log(`FAIL ${what}`); failures.push(what); };
  const pass = what => console.log(`PASS ${what}`);
  const cases = documents();
  try {
    await mode(false, false);
    await page.evaluate(() => {
      const post = window.chrome.webview.postMessage;
      window.chrome.webview.postMessage = raw => {
        const m = JSON.parse(raw);
        if (m.type === 'invoke' && m.name === 'ExportCallback') window.__export = m.args;
        return post(raw);
      };
    });
    const exportHtml = async () => {
      await page.evaluate(() => { window.__export = null; window.__deliver('Export', { type: 'html', context: 1, basePath: '/tmp', title: 'Document <img src=x onerror=top.__xss=[\'export-title\']>', options: {} }); });
      await page.waitForFunction(() => window.__export, { timeout: 60000 });
      const result = await page.evaluate(() => window.__export);
      if (result.error) throw new Error(`export failed: ${result.error}`);
      return result.html;
    };
    const renderXhtml = async () => {
      await page.evaluate(() => { delete window.__last.RenderedXhtml; window.__deliver('RenderXhtml', { token: 7 }); });
      await page.waitForFunction(() => window.__last.RenderedXhtml, { timeout: 60000 });
      const result = await page.evaluate(() => window.__last.RenderedXhtml);
      if (result.error) throw new Error(`render failed: ${result.error}`);
      return result.xhtml;
    };
    // The exported file as whoever opens it sees it: a page of its own, scripts allowed.
    const reader = await page.browser().newPage();
    // The editor's page stays the one in front: behind another it draws no frame, and a load waits for one.
    await page.bringToFront();
    const open = async (what, html) => {
      await reader.setContent(html, { waitUntil: 'domcontentloaded' });
      await pause(60);
      const found = await reader.evaluate(scanPage, null);
      if (found.length) fail(`${what}: ${found.length} thing(s) that could run are in it\n      ${found.slice(0, 4).join('\n      ')}`);
      return found.length === 0;
    };
    const executed = [];
    const collect = async () => { executed.push(...await reader.evaluate(() => (window.__xss || []).slice())); };

    let clean = 0;
    for (const c of cases) {
      if (process.env.VERBOSE) console.log(`.. ${c.id}`);
      await load(c.markdown);
      await pause(c.diagram ? 300 : 40);
      const html = await exportHtml();
      const okHtml = await open(`export: ${c.id}`, html);
      await pause(c.diagram ? 200 : 40);
      await collect();
      const xhtml = await renderXhtml();
      const okXhtml = await open(`rendered for other formats: ${c.id}`, xhtml);
      await collect();
      if (okHtml && okXhtml) clean++;
    }
    // Once more, all in one document, left open long enough for what loads late.
    await load(cases.filter(c => !c.diagram).map(c => c.markdown).join('\n\n'));
    await pause(500);
    await open('export: all documents', await exportHtml());
    await pause(2000);
    await collect();
    if (executed.length) fail(`export: script from the document ran in the exported page: ${[...new Set(executed)].join(', ')}`);
    else pass(`export: none of ${cases.length} exported documents runs script`);
    if (clean === cases.length) pass('export: no handler, script, frame or javascript: address is in any of them');
    const inEditor = await page.evaluate(() => (window.__xss || []).slice());
    if (inEditor.length) fail(`export: script from the document ran in the editor while exporting: ${[...new Set(inEditor)].join(', ')}`);
    else pass('export: nothing ran in the editor while exporting');

    // The exported page says it runs no script (audit 2026-12-23 M8), unless the user's extra head brings one.
    await load('text\n');
    // And no <base>, form submission or plugin (audit review 2026-12-23 4.3).
    const policy = (/<meta http-equiv="Content-Security-Policy" content="([^"]*)">/.exec(await exportHtml()) || [])[1] || '';
    const directives = policy.split(';').map(d => d.trim());
    if (directives.includes("script-src 'none'")) pass('export: the page forbids scripts');
    else fail(`export: the page has no script-src 'none' policy (${policy})`);
    const others = ["object-src 'none'", "base-uri 'none'", "form-action 'none'"].filter(d => !directives.includes(d));
    if (!others.length) pass('export: the page takes no <base>, sends no form, loads no plugin');
    else fail(`export: the page's policy lacks ${others.join(', ')} (${policy})`);

    // Harmless HTML is in the export.
    for (const [what, markdown, selector, text] of benign) {
      await load(markdown + '\nlast paragraph\n');
      await pause(40);
      await reader.setContent(await exportHtml(), { waitUntil: 'domcontentloaded' });
      const shown = await reader.evaluate((selector, text) => [...document.querySelectorAll(selector)].some(e => !text || e.textContent.includes(text)), selector, text || '');
      if (shown) pass(`export: ${what} is in it`); else fail(`export: ${what} is no longer in it (${selector})`);
    }

    if (errors.length) fail(`the page threw: ${[...new Set(errors)].slice(0, 3).join(' | ')}`);
  } catch (e) {
    fail(`the check itself failed: ${e.stack || e}`);
  } finally {
    await close();
  }
  console.log(failures.length ? `\n${failures.length} FAILED` : '\nPASS: an export carries nothing that runs');
  process.exit(failures.length ? 1 : 0);
})();

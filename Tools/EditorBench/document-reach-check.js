// What a document opened in the editor can reach beyond itself (audit 2026-12-23 L20, L21):
// - a Vega-Lite chart's "data": {"url": ...} was fetched as the document opened (a server on this computer asked by a
//   file the reader only opened); the chart's own data (values, a data: URL) is still drawn, a spec's
//   usermeta.embedOptions do not turn the actions menu on;
// - raw HTML's id and name became properties of window (<a id="__typedownProgressiveNoPause"> set a test switch the
//   page reads) and its class names were the editor's own (<span class="ag-code-copy">); a link to a raw HTML
//   anchor (#target, <a name="legacy">) still lands on it. The references to those ids took the prefix too (audit review
//   2026-12-23 4.2): an inline SVG's gradient and clip path, a <label for> are drawn and work in the editor as in the
//   export (before, the editor drew the gradient's fallback and no clip; the export, unprefixed, drew both).
// STATICS=<dir> or the built editor; CHROME=<chrome>.
const assert = require('assert/strict');
const puppeteer = require('puppeteer-core');
const http = require('http');
const fs = require('fs');
const path = require('path');

const statics = path.resolve(process.env.STATICS || '../../Dev/Typedown/Resources/Statics');
let probes = [];
const server = http.createServer((req, res) => {
  if (req.url.startsWith('/probe')) {
    probes.push(req.url);
    res.setHeader('Access-Control-Allow-Origin', '*');
    res.setHeader('Content-Type', 'application/json');
    return res.end('[{"a":"P","b":4}]');
  }
  let requestPath = decodeURIComponent(req.url.split('?')[0]);
  if (requestPath === '/') requestPath = '/index.html';
  const file = path.join(statics, requestPath);
  if (!fs.existsSync(file) || fs.statSync(file).isDirectory()) { res.statusCode = 404; return res.end(); }
  fs.createReadStream(file).pipe(res);
});

async function openEditor(browser, markdown, readOnly) {
  const page = await browser.newPage();
  await page.setViewport({ width: 1000, height: 600 });
  const settings = { fontSize: 16, lineHeight: 1.6, editorAreaWidth: '900px', tabSize: 4, textDirection: 'auto', preferLooseListItem: true, listIndentation: '1', tableAlignColumns: false, readOnly, markdown, basePath: '/tmp', loadId: 1 };
  await page.evaluateOnNewDocument(settings => {
    window.__marks = {};
    window.__opened = [];
    const listeners = [];
    const deliver = (eventName, args) => listeners.forEach(listener => listener({ data: JSON.stringify({ name: eventName, args }) }));
    const replies = { GetSettings: settings, GetCurrentTheme: { theme: 'Light', accentColor: { r: 0, g: 120, b: 212, a: 1 }, background: { R: 249, G: 249, B: 249, A: 1 } }, ContentLoaded: '', GetStringResources: {} };
    window.chrome = { webview: { addEventListener: (_type, listener) => listeners.push(listener), postMessage: raw => {
      const message = JSON.parse(raw);
      window.__marks[message.name] = true;
      if (message.name === 'OpenNewWindow') window.__opened.push(message.args);
      if (message.name === 'ExportCallback') window.__export = message.args;
      if (message.name === 'UnhandledException') window.__unhandled = message.args;
      if (message.type === 'invoke') setTimeout(() => deliver(message.id, { code: 0, data: message.name in replies ? replies[message.name] : null }), 0);
    } } };
    window.__deliver = deliver;
  }, settings);
  await page.goto(`http://127.0.0.1:${server.address().port}/`, { waitUntil: 'load' });
  await page.waitForFunction(() => window.__marks.FileLoaded, { timeout: 30000 });
  return page;
}

const chart = data => '```vega-lite\n' + JSON.stringify({ data, mark: 'bar', encoding: { x: { field: 'a', type: 'nominal' }, y: { field: 'b', type: 'quantitative' } } }) + '\n```\n';

// The colour on screen at a point of the page, read from a screenshot drawn into a canvas of the page.
async function colourAt(page, x, y) {
  const png = await page.screenshot({ clip: { x, y, width: 1, height: 1 }, encoding: 'base64' });
  return page.evaluate(async data => {
    const image = new Image();
    image.src = 'data:image/png;base64,' + data;
    await image.decode();
    const canvas = document.createElement('canvas');
    canvas.width = canvas.height = 1;
    const context = canvas.getContext('2d');
    context.drawImage(image, 0, 0);
    const [r, g, b] = context.getImageData(0, 0, 1, 1).data;
    return { r, g, b };
  }, png);
}

// An inline SVG whose rectangle is painted by a gradient (green; red is the fallback drawn when the gradient is not
// found) and clipped to its left half, and a label for a field: where each is, what is drawn and what is hit.
const ID_REFERENCES = 'Before the references.\n\n<div><svg width="200" height="60" xmlns="http://www.w3.org/2000/svg"><defs><linearGradient id="gg">' +
  '<stop offset="0" stop-color="#00c000"/><stop offset="1" stop-color="#00c000"/></linearGradient>' +
  '<clipPath id="cc"><rect width="100" height="60"/></clipPath></defs>' +
  '<rect class="idref-paint" width="200" height="60" fill="url(#gg) #ff0000" clip-path="url(#cc)"/></svg></div>\n\n' +
  '<div><label class="idref-label" for="field">Field</label> <input class="idref-field" id="field"></div>\n\nAfter the references.\n';
async function idReferences(page, scope) {
  const at = await page.evaluate(scope => {
    const rect = document.querySelector(`${scope} .idref-paint`);
    if (!rect) return null;
    rect.scrollIntoView({ block: 'center' });
    const box = rect.getBoundingClientRect();
    const label = document.querySelector(`${scope} .idref-label`);
    const field = document.querySelector(`${scope} .idref-field`);
    return { left: Math.round(box.left + 50), right: Math.round(box.left + 150), y: Math.round(box.top + 30), labelled: !!label && label.control === field && !!field };
  }, scope);
  if (!at) return null;
  await new Promise(resolve => setTimeout(resolve, 150));
  const paint = await colourAt(page, at.left, at.y);
  // Hit where it is drawn (the clip path holds its shape) and not beyond the clip.
  const clipped = await page.evaluate((left, right, y) => !!document.elementFromPoint(left, y)?.classList.contains('idref-paint') &&
    !document.elementFromPoint(right, y)?.classList.contains('idref-paint'), at.left, at.right, at.y);
  return { green: paint.g > 150 && paint.r < 80, paint, clipped, labelled: at.labelled };
}

let failures = 0;
const check = (ok, message) => { console.log(`${ok ? 'PASS' : 'FAIL'} ${message}`); if (!ok) failures++; };

(async () => {
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  const port = server.address().port;
  const browser = await puppeteer.launch({ executablePath: process.env.CHROME || '/opt/google/chrome/chrome', headless: 'new', args: ['--no-sandbox'] });
  try {
    // L20: three charts drawn from their own data, three that name a URL.
    probes = [];
    const vega = [
      chart({ values: [{ a: 'A', b: 3 }, { a: 'B', b: 5 }] }),
      chart({ url: 'data:text/csv,a%2Cb%0AC%2C2%0AD%2C6', format: { type: 'csv' } }),
      '```vega-lite\n' + JSON.stringify({ usermeta: { embedOptions: { actions: true } }, data: { values: [{ a: 'E', b: 1 }] }, mark: 'bar', encoding: { x: { field: 'a', type: 'nominal' }, y: { field: 'b', type: 'quantitative' } } }) + '\n```\n',
      chart({ url: `http://127.0.0.1:${port}/probe-url.json` }),
      chart({ url: `/probe-relative.json` }),
      '```vega-lite\n' + JSON.stringify({ usermeta: { embedOptions: { config: `http://127.0.0.1:${port}/probe-config.json` } }, data: { values: [{ a: 'F', b: 1 }] }, mark: 'bar', encoding: { x: { field: 'a', type: 'nominal' } } }) + '\n```\n'
    ].join('\n');
    const page = await openEditor(browser, vega, true);
    await page.waitForFunction(() => document.querySelectorAll('#ag-editor-id .ag-container-preview svg').length >= 3, { timeout: 30000 }).catch(() => {});
    await new Promise(resolve => setTimeout(resolve, 2500));
    const state = await page.evaluate(() => ({
      drawn: [...document.querySelectorAll('#ag-editor-id .ag-container-preview')].map(preview => preview.querySelectorAll('svg .mark-rect path').length),
      actions: document.querySelectorAll('#ag-editor-id .vega-actions, #ag-editor-id details[title]').length,
      unhandled: window.__unhandled
    }));
    check(probes.length === 0, `L20: nothing fetched for the charts' URLs (requests: ${JSON.stringify(probes)})`);
    check(state.drawn[0] === 2 && state.drawn[1] === 2 && state.drawn[2] === 1, `L20: the charts with their own data are drawn (bars ${JSON.stringify(state.drawn)})`);
    check(state.actions === 0, `L20: a spec's embedOptions do not add the actions menu (${state.actions})`);
    check(state.unhandled === undefined, 'L20: no unhandled exception');
    await page.close();

    // L21: raw HTML's names and classes.
    const filler = Array.from({ length: 14 }, (_, i) => `Paragraph ${i} of filler text so that the document scrolls.`).join('\n\n');
    const raw = [
      '[to target](#target) · [to legacy](#legacy) · [to block](#blockanchor)',
      '<div><a id="__typedownProgressiveNoPause"></a><span class="ag-code-copy keep-me">block</span><p id="ag-editor-id">x</p></div>',
      'Inline <span id="__typedownPretextLog" class="ag-code-copy mine">inline</span> text.',
      filler,
      'Here <a id="target"></a>is the target.',
      filler,
      '<div><a name="legacy"></a>Legacy anchor</div>',
      filler,
      '<div id="blockanchor">Block anchor</div>',
      filler
    ].join('\n\n') + '\n';
    for (const readOnly of [true, false]) {
      const mode = readOnly ? 'reading' : 'editing';
      const page = await openEditor(browser, raw, readOnly);
      await new Promise(resolve => setTimeout(resolve, 800));
      const names = await page.evaluate(() => ({
        globals: ['__typedownProgressiveNoPause', '__typedownPretextLog', 'target', 'blockanchor'].filter(name => window[name] !== undefined),
        editorStill: document.getElementById('ag-editor-id')?.tagName,
        appClasses: [...document.querySelectorAll('#ag-editor-id .ag-html-preview [class], #ag-editor-id .ag-raw-html')]
          .flatMap(element => [...element.classList]).filter(name => name === 'ag-code-copy'),
        ownClasses: ['keep-me', 'mine'].filter(name => document.querySelector(`#ag-editor-id .${name}`))
      }));
      check(names.globals.length === 0, `L21 ${mode}: raw HTML ids are not properties of window (${JSON.stringify(names.globals)})`);
      check(names.editorStill === 'DIV', `L21 ${mode}: the editor's element is still the one with its id (${names.editorStill})`);
      check(names.appClasses.length === 0, `L21 ${mode}: raw HTML does not carry the editor's class names (${JSON.stringify(names.appClasses)})`);
      check(names.ownClasses.length === 2, `L21 ${mode}: the document's own class names stay (${JSON.stringify(names.ownClasses)})`);
      for (const [text, selector] of [['to target', '#ag-editor-id p'], ['to legacy', null], ['to block', null]]) {
        await page.evaluate(() => window.scrollTo(0, 0));
        const box = await page.evaluate(t => {
          const a = [...document.querySelectorAll('#ag-editor-id a')].find(link => link.textContent.trim() === t);
          const r = a.getBoundingClientRect();
          return { x: r.left + r.width / 2, y: r.top + r.height / 2 };
        }, text);
        if (!readOnly) await page.keyboard.down('Control');
        await page.mouse.click(box.x, box.y);
        if (!readOnly) await page.keyboard.up('Control');
        await new Promise(resolve => setTimeout(resolve, 400));
        const where = await page.evaluate(t => {
          const words = { 'to target': 'is the target', 'to legacy': 'Legacy anchor', 'to block': 'Block anchor' }[t];
          const element = [...document.querySelectorAll('#ag-editor-id p, #ag-editor-id .ag-html-preview div')].find(e => e.textContent.includes(words) && !e.querySelector('p'));
          return { top: element ? Math.round(element.getBoundingClientRect().top) : null, y: Math.round(window.scrollY) };
        }, text);
        check(where.top !== null && where.top >= -10 && where.top <= 60 && where.y > 0, `L21 ${mode}: "${text}" lands on its raw HTML anchor (at ${where.top}px, page at ${where.y})`);
      }
      const opened = await page.evaluate(() => window.__opened.length);
      check(opened === 0, `L21 ${mode}: no anchor sent to the host to open (${opened})`);
      await page.close();
    }

    // The references to raw HTML's ids, in the editor and in the export.
    for (const readOnly of [true, false]) {
      const mode = readOnly ? 'reading' : 'editing';
      const page = await openEditor(browser, ID_REFERENCES, readOnly);
      await new Promise(resolve => setTimeout(resolve, 800));
      const seen = await idReferences(page, '#ag-editor-id');
      check(seen && seen.green, `L21 ${mode}: the inline SVG's gradient paints its rectangle (${JSON.stringify(seen && seen.paint)})`);
      check(seen && seen.clipped, `L21 ${mode}: its clip path cuts the rectangle's right half away and keeps its left`);
      check(seen && seen.labelled, `L21 ${mode}: the label is its field's label`);
      if (readOnly) {
        await page.evaluate(() => { window.__export = null; window.__deliver('Export', { type: 'html', context: 1, basePath: '/tmp', title: 'refs', options: {} }); });
        await page.waitForFunction(() => window.__export, { timeout: 60000 });
        const exported = await page.evaluate(() => window.__export);
        const reader = await browser.newPage();
        await reader.setViewport({ width: 1000, height: 600 });
        await reader.setContent(exported.html || '', { waitUntil: 'load' });
        const there = await idReferences(reader, 'body');
        check(there && there.green && there.clipped && there.labelled, `L21 export: the same gradient, clip path and label work in the exported page (${JSON.stringify(there)})`);
        const policy = await reader.evaluate(() => document.querySelector('meta[http-equiv="Content-Security-Policy" i]')?.content || '');
        for (const directive of ["script-src 'none'", "object-src 'none'", "base-uri 'none'", "form-action 'none'"]) {
          check(policy.split(';').some(d => d.trim() === directive), `M8 export: the page's policy has ${directive} (${policy})`);
        }
        await reader.close();
      }
      await page.close();
    }
  } finally {
    await browser.close();
    server.close();
  }
  console.log(failures ? `FAIL: ${failures} check(s)` : 'OK: a document reaches nothing beyond itself');
  process.exit(failures ? 1 : 0);
})().catch(error => { console.error(error); server.close(); process.exit(1); });

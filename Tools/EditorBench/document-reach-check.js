// What a document opened in the editor can reach beyond itself (audit 2026-12-23 L20, L21):
// - a Vega-Lite chart's "data": {"url": ...} was fetched as the document opened (a server on this computer asked by a
//   file the reader only opened); the chart's own data (values, a data: URL) is still drawn, a spec's
//   usermeta.embedOptions do not turn the actions menu on;
// - raw HTML's id and name became properties of window (<a id="__typedownProgressiveNoPause"> set a test switch the
//   page reads) and its class names were the editor's own (<span class="ag-code-copy">); a link to a raw HTML
//   anchor (#target, <a name="legacy">) still lands on it.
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
      if (message.name === 'UnhandledException') window.__unhandled = message.args;
      if (message.type === 'invoke') setTimeout(() => deliver(message.id, { code: 0, data: message.name in replies ? replies[message.name] : null }), 0);
    } } };
  }, settings);
  await page.goto(`http://127.0.0.1:${server.address().port}/`, { waitUntil: 'load' });
  await page.waitForFunction(() => window.__marks.FileLoaded, { timeout: 30000 });
  return page;
}

const chart = data => '```vega-lite\n' + JSON.stringify({ data, mark: 'bar', encoding: { x: { field: 'a', type: 'nominal' }, y: { field: 'b', type: 'quantitative' } } }) + '\n```\n';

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
  } finally {
    await browser.close();
    server.close();
  }
  console.log(failures ? `FAIL: ${failures} check(s)` : 'OK: a document reaches nothing beyond itself');
  process.exit(failures ? 1 : 0);
})().catch(error => { console.error(error); server.close(); process.exit(1); });

// The editor page's start (the audit's P9, 2026-12-23): from navigation to the page's first FileLoaded, and the script
// time Chrome counts by then, for one or more built bundles in turn, each started RUNS times in a fresh browser (no
// code cache: a first start) and then RUNS times more in the same one (a start with the cache, as WebView2 keeps it).
// Then a document with a code block in a language not loaded yet: the time until the block is highlighted.
// First of all, the same first start with no DevTools attached (Chrome started on the page, the host stub inlined in
// index.html, the time sent back to the server): with puppeteer attached, Chrome records a JS stack for each script
// the page inserts (the Network domain's initiators), and for a split bundle that re-parses all of main.js for its
// source positions (V8.CollectSourcePositions, about 60 ms of 2.2 MB here) - a cost WebView2 without DevTools does
// not pay. The DevTools numbers below are for script and task time and the code cache; compare bundles on the first.
//
//   node startup-measure.js <statics dir> [<statics dir> ...]    RUNS=5 by default
const http = require('http');
const fs = require('fs');
const path = require('path');
const { spawn } = require('child_process');
const puppeteer = require('puppeteer-core');

const RUNS = +(process.env.RUNS || 5);
const median = a => { const s = [...a].sort((x, y) => x - y); return s[Math.floor(s.length / 2)]; };

const serve = dir => new Promise(resolve => {
  const server = http.createServer((req, res) => {
    const p = decodeURIComponent(req.url.split('?')[0]);
    const f = path.join(dir, p === '/' ? 'index.html' : p);
    if (!fs.existsSync(f) || fs.statSync(f).isDirectory()) { res.statusCode = 404; return res.end(); }
    res.setHeader('Content-Type', f.endsWith('.js') ? 'text/javascript' : f.endsWith('.css') ? 'text/css' : f.endsWith('.html') ? 'text/html' : 'application/octet-stream');
    fs.createReadStream(f).pipe(res);
  });
  server.listen(0, '127.0.0.1', () => resolve({ url: `http://127.0.0.1:${server.address().port}/`, close: () => server.close() }));
});

const stub = () => {
  const settings = { markdown: '', sourceCode: false, readOnly: false, fontSize: 16, lineHeight: 1.6, editorAreaWidth: '900px', tabSize: 4, textDirection: 'auto', preferLooseListItem: true, listIndentation: '1', tableAlignColumns: false, basePath: '/tmp', loadId: 1 };
  const listeners = [];
  window.__deliver = (name, args) => listeners.forEach(l => l({ data: JSON.stringify({ name, args }) }));
  const replies = { GetSettings: settings, GetCurrentTheme: { theme: 'Light', accentColor: { r: 0, g: 120, b: 212, a: 1 }, background: { R: 249, G: 249, B: 249, A: 1 } }, ContentLoaded: '', GetStringResources: {} };
  window.chrome = { webview: { addEventListener: (_t, l) => listeners.push(l), postMessage: raw => {
    const m = JSON.parse(raw);
    if (m.type === 'invoke') { setTimeout(() => window.__deliver(m.id, { code: 0, data: replies[m.name] ?? null }), 0); return; }
    if (m.name === 'FileLoaded' && window.__readyAt === undefined) window.__readyAt = performance.now();
  } } };
};

// One start with no DevTools: Chrome started as puppeteer starts it (its switches; without them a headless Chrome on
// a test machine took 25 s before FileLoaded), with the page's address instead of a debugging port.
const bare = async dir => {
  let done;
  const got = new Promise(res => done = res);
  const inline = `<script>(${stub})(); window.__readyAt = undefined; (function wait() { if (window.__readyAt === undefined) return setTimeout(wait, 20); fetch('/__ready?t=' + window.__readyAt); })();</script>`;
  const server = http.createServer((req, res) => {
    const p = decodeURIComponent(req.url.split('?')[0]);
    if (p === '/__ready') { done(+new URL(req.url, 'http://x').searchParams.get('t')); return res.end(); }
    const f = path.join(dir, p === '/' ? 'index.html' : p);
    if (!fs.existsSync(f) || fs.statSync(f).isDirectory()) { res.statusCode = 404; return res.end(); }
    if (f.endsWith('.html')) { res.setHeader('Content-Type', 'text/html'); return res.end(fs.readFileSync(f, 'utf8').replace('<head>', '<head>' + inline)); }
    res.setHeader('Content-Type', f.endsWith('.js') ? 'text/javascript' : f.endsWith('.css') ? 'text/css' : 'application/octet-stream');
    fs.createReadStream(f).pipe(res);
  });
  await new Promise(r => server.listen(0, '127.0.0.1', r));
  const profile = fs.mkdtempSync(path.join(require('os').tmpdir(), 'startup-measure-'));
  const chrome = spawn(process.env.CHROME || '/opt/google/chrome/chrome', [...puppeteer.defaultArgs({ headless: true, userDataDir: profile }).filter(a => a !== 'about:blank'), '--no-sandbox', `http://127.0.0.1:${server.address().port}/`], { stdio: 'ignore', detached: true });
  const t = await Promise.race([got, new Promise(r => setTimeout(() => r(NaN), 60000))]);
  const exited = new Promise(r => chrome.once('exit', r));
  process.kill(-chrome.pid, 'SIGKILL'); // the whole group: the browser and its renderers
  server.close();
  await exited;
  await new Promise(r => setTimeout(r, 200));
  fs.rmSync(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 });
  return t;
};

const once = async (browser, url) => {
  const page = await browser.newPage();
  await page.evaluateOnNewDocument(stub);
  const cdp = await page.target().createCDPSession();
  await cdp.send('Performance.enable');
  await page.goto(url, { waitUntil: 'load' });
  await page.waitForFunction(() => window.__readyAt !== undefined, { timeout: 60000 });
  const ready = await page.evaluate(() => window.__readyAt);
  const metrics = Object.fromEntries((await cdp.send('Performance.getMetrics')).metrics.map(m => [m.name, m.value]));
  return { page, ready, script: metrics.ScriptDuration * 1000, task: metrics.TaskDuration * 1000 };
};

(async () => {
  for (const dir of process.argv.slice(2)) {
    const js = fs.readdirSync(path.join(dir, 'static/js')).filter(f => /^main\..*\.js$/.test(f))[0];
    const size = fs.statSync(path.join(dir, 'static/js', js)).size;
    const plain = [];
    for (let r = 0; r < RUNS; r++) plain.push(await bare(dir));
    const served = await serve(dir);
    const cold = [], warm = [], highlight = [];
    for (let r = 0; r < RUNS; r++) {
      const browser = await puppeteer.launch({ executablePath: process.env.CHROME || '/opt/google/chrome/chrome', headless: true, args: ['--no-sandbox'] });
      try {
        const first = await once(browser, served.url);
        cold.push(first);
        // A code block in a language not loaded yet (its grammar a chunk of its own now): until Prism has drawn it.
        const t = await first.page.evaluate(async () => {
          const t0 = performance.now();
          window.__deliver('LoadFile', { text: '# Code\n\n```haskell\nmain :: IO ()\nmain = putStrLn "hi"\n```\n', loadId: 2, basePath: '/tmp' });
          for (let i = 0; i < 400; i++) {
            if (document.querySelector('#ag-editor-id pre code .token')) return performance.now() - t0;
            await new Promise(r => setTimeout(r, 5));
          }
          return -1;
        });
        highlight.push(t);
        await first.page.close();
        for (let w = 0; w < 3; w++) {
          const again = await once(browser, served.url);
          if (w === 2) warm.push(again);
          await again.page.close();
        }
      } finally {
        await browser.close();
      }
    }
    served.close();
    const show = (label, runs) => `${label} ready ${median(runs.map(r => r.ready)).toFixed(0)} ms (${runs.map(r => r.ready.toFixed(0)).join(' ')}), script ${median(runs.map(r => r.script)).toFixed(0)} ms, tasks ${median(runs.map(r => r.task)).toFixed(0)} ms`;
    console.log(`${dir}: main ${js} ${size} bytes`);
    console.log(`  first start, no DevTools: ready ${median(plain).toFixed(0)} ms (${plain.map(t => t.toFixed(0)).join(' ')})`);
    console.log('  ' + show('first start:', cold));
    console.log('  ' + show('with code cache:', warm));
    console.log(`  a haskell code block highlighted after ${median(highlight).toFixed(0)} ms (${highlight.map(t => t.toFixed(0)).join(' ')})`);
  }
})();

// Each local picture asked of the host once (the audit's P16, 2026-12-23): the page loaded a picture to test it, then put
// a second <img> on the page with a ?msec= key - another address, so the host (Cache-Control: no-store) read the file
// again and the picture was decoded twice.
//  - a document with 6 local pictures: each asked for once, each on the page once, drawn (its size known);
//  - the pictures to be loaded again (invalidateImageCache, as when their files changed): each asked for once more, with
//    a new key, and drawn;
//  - typing beside a picture does not ask for it again.
// The host's image endpoint is stubbed by request interception (no-store, as the host answers).
//
//   node image-requests-check.js
const fs = require('fs');
const path = require('path');
const { openEditor } = require('./harness');

const png = fs.readFileSync(path.join(__dirname, 'fixtures/showcase/images/landscape.png'));
const ENDPOINT = 'https://local-images.invalid/__local_image';
const NAMES = ['a', 'b', 'c', 'd', 'e', 'f'].map(n => `/pictures/${n}.png`);

(async () => {
  const { page, errors, mode, load, pause, close } = await openEditor({
    beforeLoad: p => p.evaluateOnNewDocument(endpoint => { window.localImageEndpoint = endpoint; }, ENDPOINT),
  });
  const failures = [];
  const check = (ok, what, seen) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${seen === undefined ? '' : ': ' + seen}`); if (!ok) failures.push(what); };
  const asked = {};
  const keys = {};
  try {
    await page.setViewport({ width: 1200, height: 900 });
    await page.setRequestInterception(true);
    page.on('request', req => {
      const url = new URL(req.url());
      if (url.origin + url.pathname !== ENDPOINT) return req.continue();
      const src = url.searchParams.get('src');
      asked[src] = (asked[src] || 0) + 1;
      (keys[src] = keys[src] || new Set()).add(url.searchParams.get('msec'));
      req.respond({ status: 200, contentType: 'image/png', headers: { 'cache-control': 'no-store', 'access-control-allow-origin': '*' }, body: png });
    });
    await mode(false, false);
    const text = '# Pictures\n\n' + NAMES.map((n, i) => `Picture ${i}: ![p${i}](${n})\n`).join('\n');
    await load(text);
    const drawn = async () => {
      for (let i = 0; i < 100; i++) {
        const done = await page.evaluate(n => [...document.querySelectorAll('#ag-editor-id img')].filter(img => img.complete && img.naturalWidth > 0).length >= n, NAMES.length);
        if (done) return true;
        await pause(100);
      }
      return false;
    };
    const shown = () => page.evaluate(() => [...document.querySelectorAll('#ag-editor-id img')].map(img => ({ src: img.src, w: img.naturalWidth })));
    check(await drawn(), 'all 6 pictures drawn');
    await pause(500);
    const first = { ...asked };
    const firstKeys = Object.fromEntries(NAMES.map(n => [n, (keys[n] || new Set()).size]));
    console.log(`  asked for: ${NAMES.map(n => first[n] || 0).join(' ')}`);
    check(NAMES.every(n => first[n] === 1), 'each picture asked of the host once', JSON.stringify(first));
    const imgs = await shown();
    check(imgs.length === NAMES.length && imgs.every(i => i.w > 0), 'one drawn <img> a picture', JSON.stringify(imgs.map(i => i.w)));

    // Typing beside a picture: it is not asked for again.
    await page.click('#ag-editor-id h1');
    await page.keyboard.down('Control');
    await page.keyboard.press('End');
    await page.keyboard.up('Control');
    await page.keyboard.type(' more');
    await pause(800);
    check(NAMES.every(n => asked[n] === first[n]), 'typing beside them asks for none again', JSON.stringify(asked));

    // Loaded again (their files changed): once more each, with a new key, still drawn.
    await page.evaluate(() => window.__typedownMuya.invalidateImageCache());
    await pause(300);
    check(await drawn(), 'drawn again after invalidateImageCache');
    await pause(500);
    check(NAMES.every(n => asked[n] === first[n] + 1), 'each asked for once more', JSON.stringify(asked));
    check(NAMES.every(n => keys[n].size === firstKeys[n] + 1), 'with a new key', JSON.stringify(NAMES.map(n => [...keys[n]])));
    const again = await shown();
    check(again.length === NAMES.length && again.every(i => i.w > 0), 'one drawn <img> a picture after', JSON.stringify(again.map(i => i.w)));
    if (errors.length) failures.push(`page errors: ${errors.slice(0, 3).join(' | ')}`);
  } finally {
    await close();
  }
  console.log(failures.length ? `${failures.length} FAILED` : 'all passed');
  process.exit(failures.length ? 1 : 0);
})();

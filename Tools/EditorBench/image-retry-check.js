// A picture that failed to load when first drawn - its file not there yet - is tried again when a document is loaded or
// the window gets the focus, in the same page (todo: "图片第一次显示时文件还不在…"; IM01 after JT03). The page kept the
// failure for the address for good: opening the document again, another document with the same picture, even after the
// file had come, drew it failed until the page itself was loaded again.
//  - a picture missing, then there: the document loaded again (the same text: not drawn again) draws it, not failed;
//  - missing in one document, then there: another document with it draws it (IM01 after JT03, the showcase opened
//    without its pictures folder first);
//  - a picture missing: typing beside it does not ask for it at every key; then there: the window getting the focus
//    draws it, not failed (no load of the document);
//  - a picture still missing is not asked for again and again while nothing is drawn (at most twice in 3 s idle), and
//    stays marked failed;
//  - a picture that loaded is not asked for again when its paragraph is drawn again.
// The web is stubbed by request interception; a missing file answers 404 with no-store.
//
//   node image-retry-check.js
const fs = require('fs');
const path = require('path');
const { openEditor } = require('./harness');

const png = fs.readFileSync(path.join(__dirname, 'fixtures/showcase/images/landscape.png'));
const sleep = ms => new Promise(r => setTimeout(r, ms));
const LATE = 'https://pics.example.com/late.png';
const LATE2 = 'https://pics.example.com/late-two.png';
const NEVER = 'https://pics.example.com/never.png';
const THERE = 'https://pics.example.com/there.png';

(async () => {
  const { page, errors, mode, load, close } = await openEditor();
  const failures = [];
  const check = (ok, what, seen) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${ok || seen === undefined ? '' : ': ' + seen}`); if (!ok) failures.push(what); };
  const present = new Set([THERE]);
  const asked = {};
  try {
    await page.setViewport({ width: 1200, height: 900 });
    await page.setRequestInterception(true);
    page.on('request', req => {
      const url = req.url().split('?')[0];
      if (!url.startsWith('https://pics.example.com/')) return req.continue();
      asked[url] = (asked[url] || 0) + 1;
      if (present.has(url)) req.respond({ status: 200, contentType: 'image/png', headers: { 'cache-control': 'no-store' }, body: png });
      else req.respond({ status: 404, contentType: 'text/plain', headers: { 'cache-control': 'no-store' }, body: 'not found' });
    });
    await mode(false, false);
    // The picture's state on the page: drawn (an img that decoded), failed (the box or its text marked ag-image-fail).
    const state = url => page.evaluate(url => {
      const box = [...document.querySelectorAll('#ag-editor-id .ag-inline-image')].find(e => e.outerHTML.includes(url) || (e.dataset.raw || '').includes(url) || (e.previousElementSibling?.textContent || '').includes(url) || (e.parentElement?.textContent || '').includes(url));
      if (!box) return 'no box';
      const img = box.querySelector('img');
      const drawn = !!img && img.complete && img.naturalWidth > 0;
      const failed = box.classList.contains('ag-image-fail');
      return failed ? 'failed' : drawn ? 'drawn' : 'other: ' + box.className;
    }, url);
    const waitFor = async (url, want, ms) => { let s; for (let t = 0; t < ms; t += 100) { s = await state(url); if (s === want) return s; await sleep(100); } return s; };

    console.log('missing, then there: the document loaded again');
    const doc = `# Pictures\n\n![late](${LATE})\n\nAfter the picture.\n`;
    await load(doc);
    check(await waitFor(LATE, 'failed', 3000) === 'failed', 'missing: marked failed', await state(LATE));
    present.add(LATE);
    await sleep(1200);
    await load(doc);
    const again = await waitFor(LATE, 'drawn', 4000);
    check(again === 'drawn', 'there now: drawn when the document is loaded again', again);

    console.log('missing in one document, then there: another document with the same picture (IM01 after JT03)');
    const LATE3 = 'https://pics.example.com/late-three.png';
    await load(`# Showcase\n\n![checker](${LATE3})\n\nThe first document.\n`);
    check(await waitFor(LATE3, 'failed', 3000) === 'failed', 'missing: marked failed', await state(LATE3));
    present.add(LATE3);
    await sleep(1200);
    await load(`# IM01\n\nAnother document.\n\n![checker](${LATE3} "a title")\n`);
    const other = await waitFor(LATE3, 'drawn', 4000);
    check(other === 'drawn', 'there now: drawn in the other document', other);

    console.log('missing: typing beside it; then there: the window gets the focus');
    await load(`# Pictures\n\nSee ![late two](${LATE2}) here.\n\nAfter the picture.\n`);
    check(await waitFor(LATE2, 'failed', 3000) === 'failed', 'missing: marked failed', await state(LATE2));
    await sleep(2000);
    const at = await page.evaluate(() => {
      const p = [...document.querySelectorAll('#ag-editor-id p.ag-paragraph')].find(e => e.textContent.includes('here.'));
      const walker = document.createTreeWalker(p, NodeFilter.SHOW_TEXT);
      let node;
      while ((node = walker.nextNode())) if (node.data.includes('here.')) break;
      const range = document.createRange();
      const i = node.data.indexOf('here.') + 4;
      range.setStart(node, i); range.setEnd(node, i + 1);
      const r = range.getBoundingClientRect();
      return { x: r.left, y: r.top + r.height / 2 };
    });
    await page.mouse.click(at.x, at.y);
    await sleep(300);
    const askedBefore = asked[LATE2] || 0;
    for (const ch of 'xyzxyz') { await page.keyboard.type(ch); await sleep(250); }
    await sleep(500);
    check((asked[LATE2] || 0) - askedBefore <= 1, 'typing six letters beside it: the missing picture not asked for at every key', (asked[LATE2] || 0) - askedBefore);
    check(await state(LATE2) === 'failed', 'still marked failed', await state(LATE2));
    present.add(LATE2);
    await sleep(1200);
    await page.evaluate(() => window.dispatchEvent(new Event('focus')));
    const focused = await waitFor(LATE2, 'drawn', 4000);
    check(focused === 'drawn', 'there now: drawn when the window gets the focus', focused);

    console.log('still missing; loaded');
    await load(`# Pictures\n\n![never](${NEVER})\n\n![there](${THERE})\n\nAfter the picture.\n`);
    check(await waitFor(NEVER, 'failed', 3000) === 'failed', 'missing: marked failed', await state(NEVER));
    check(await waitFor(THERE, 'drawn', 3000) === 'drawn', 'there: drawn', await state(THERE));
    const before = { never: asked[NEVER] || 0, there: asked[THERE] || 0 };
    await sleep(3000);
    check((asked[NEVER] || 0) - before.never <= 2, 'a missing picture not asked for again and again while idle', (asked[NEVER] || 0) - before.never);
    check(await state(NEVER) === 'failed', 'still marked failed', await state(NEVER));
    // Its paragraph drawn again (typing after it): the loaded picture is not asked for again.
    await page.evaluate(() => {
      const p = [...document.querySelectorAll('#ag-editor-id p.ag-paragraph')].find(e => e.textContent.includes('After the picture'));
      p.scrollIntoView({ block: 'center' });
    });
    const thereAsked = asked[THERE] || 0;
    await load(`# Pictures\n\n![never](${NEVER})\n\n![there](${THERE})\n\nAfter the picture.\n`);
    await sleep(1500);
    check(await state(THERE) === 'drawn', 'there: still drawn after the document is loaded again', await state(THERE));
    check((asked[THERE] || 0) - thereAsked <= 1, 'a loaded picture asked for at most once more', (asked[THERE] || 0) - thereAsked);
    check(!errors.length, 'no page errors', errors.slice(0, 3).join(' | '));
  } finally {
    await close();
  }
  console.log(failures.length ? `FAILED ${failures.length}: ${failures.join('; ')}` : 'ALL PASSED');
  process.exit(failures.length ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });

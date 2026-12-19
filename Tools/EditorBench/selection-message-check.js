// What the page tells the host when the caret moves (SelectionChange; the performance review's P1). The host reads the
// caret's two ends (key, offset: EditorViewModel.UpdateMuyaSelected), the picture chosen (selectedImage: the picture menu,
// ImageItem), menuState (the Paragraph menu, the typography designer) and selectionText (the status bar's count, the find
// bar's text). The message carried the blocks themselves, children and all: in a 400-row table some 700,000 characters
// for every arrow key (the host's UI thread 106 ms a key, nearly all of it parsing them), a line with a picture written
// into it as base64 its megabytes.
//  - every SelectionChange in a 400x5 table, a 1500-item list, a 3000-line code block and beside a 1.5 MB base64 picture
//    is at most BUDGET characters, and the page's work for one arrow key (keydown to two frames) is printed;
//  - what the host reads is still there and right: the ends' keys and offsets (a selection made with Shift+arrows has
//    two different ends, a caret one), menuState (isTable in a table, a list's ul, a code line's isCodeContent, a
//    heading's h2), selectionText, and a picture clicked is selectedImage with its src, alt and title.
//
//   node selection-message-check.js [--budget N]
const crypto = require('crypto');
const zlib = require('zlib');
const { openEditor } = require('./harness');

const args = process.argv.slice(2);
const BUDGET = Number(args[args.indexOf('--budget') + 1] || 0) || 4000;
const sleep = ms => new Promise(r => setTimeout(r, ms));
const median = xs => { const s = [...xs].sort((a, b) => a - b); return s.length ? s[Math.floor(s.length / 2)] : null; };

const table = (rows, cols) => 'First paragraph before the table.\n\n|' + Array.from({ length: cols }, (_, c) => ` h${c} |`).join('') + '\n|' + ' --- |'.repeat(cols) + '\n'
  + Array.from({ length: rows }, (_, r) => '|' + Array.from({ length: cols }, (_, c) => ` cell ${r}-${c} |`).join('')).join('\n') + '\n\nLast paragraph.\n';
const list = n => 'First paragraph before the list.\n\n' + Array.from({ length: n }, (_, i) => `- item ${i} with **bold** and a [link](https://example.com/${i})`).join('\n') + '\n\nLast paragraph.\n';
const code = lines => 'First paragraph.\n\n```js\n' + Array.from({ length: lines }, (_, i) => `const value${i} = compute(${i}, "text ${i}"); // line ${i}`).join('\n') + '\n```\n\nLast paragraph.\n';
// A PNG that decodes (random pixels, stored), as a data: URI of about `chars` characters.
const crcTable = Array.from({ length: 256 }, (_, n) => { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; return c >>> 0; });
const crc32 = buf => { let c = 0xffffffff; for (const b of buf) c = crcTable[(c ^ b) & 0xff] ^ (c >>> 8); return (c ^ 0xffffffff) >>> 0; };
const pngDataUri = chars => {
  const width = 256, row = 1 + width * 3, height = Math.max(1, Math.round(chars * 0.75 / row));
  const raw = crypto.randomBytes(row * height);
  for (let y = 0; y < height; y++) raw[y * row] = 0;
  const chunk = (type, data) => { const body = Buffer.concat([Buffer.from(type, 'latin1'), data]), out = Buffer.alloc(8 + data.length + 4); out.writeUInt32BE(data.length, 0); body.copy(out, 4); out.writeUInt32BE(crc32(body), 8 + data.length); return out; };
  const head = Buffer.alloc(13); head.writeUInt32BE(width, 0); head.writeUInt32BE(height, 4); head[8] = 8; head[9] = 2;
  const file = Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', head), chunk('IDAT', zlib.deflateSync(raw, { level: 0 })), chunk('IEND', Buffer.alloc(0))]);
  return 'data:image/png;base64,' + file.toString('base64');
};
const picture = pngDataUri(1500000);
const pictureDoc = '# Pictures\n\nBefore the picture ![a pixel field](' + picture + ' "Field") and the words after it.\n\nLast paragraph.\n';

(async () => {
  const { page, errors, mode, load, close } = await openEditor();
  const failures = [];
  const check = (ok, what, seen) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${ok || seen === undefined ? '' : ': ' + seen}`); if (!ok) failures.push(what); };
  try {
    await page.setViewport({ width: 1200, height: 900 });
    await mode(false, false);
    // Every SelectionChange as it goes to the host (its whole message), and the time from a keydown to two frames later.
    await page.evaluate(() => {
      const wv = window.chrome.webview, post = wv.postMessage;
      window.__sel = [];
      wv.postMessage = raw => {
        if (raw.indexOf('"name":"SelectionChange"') >= 0 && raw.indexOf('"name":"SelectionChange"') < 200) window.__sel.push(raw.length);
        return post(raw);
      };
      window.__keys = [];
      window.addEventListener('keydown', () => { const s = performance.now(); requestAnimationFrame(() => requestAnimationFrame(() => window.__keys.push(performance.now() - s))); }, true);
    });
    const reset = () => page.evaluate(() => { window.__sel.length = 0; window.__keys.length = 0; });
    const said = () => page.evaluate(() => ({ sizes: [...window.__sel], keys: [...window.__keys], last: window.__last.SelectionChange }));
    const clickIn = async (selector, n = 0, dx = 40) => {
      const box = await page.evaluate(({ selector, n, dx }) => {
        const e = document.querySelectorAll(selector)[n];
        if (!e) return null;
        e.scrollIntoView({ block: 'center' });
        const r = e.getBoundingClientRect();
        return { x: r.left + Math.min(r.width / 2, dx), y: r.top + r.height / 2 };
      }, { selector, n, dx });
      if (!box) throw new Error(`nothing matches ${selector} [${n}]`);
      await page.mouse.click(box.x, box.y);
      await sleep(300);
    };
    const press = async (key, times, shift = false) => {
      for (let i = 0; i < times; i++) {
        if (shift) await page.keyboard.down('Shift');
        await page.keyboard.press(key);
        if (shift) await page.keyboard.up('Shift');
        await sleep(60);
      }
      await sleep(400);
    };
    const drawAll = () => page.evaluate(() => { try { window.__typedownMuya?.completeRender?.(); } catch { } });

    const cases = [
      ['table 400x5', table(400, 5), '#ag-editor-id td', 7, m => m.menuState?.isTable === true, 'menuState.isTable'],
      ['list 1500 items', list(1500), '#ag-editor-id li', 5, m => m.menuState?.affiliation?.ul === true, 'menuState.affiliation.ul'],
      ['code block 3000 lines', code(3000), '#ag-editor-id pre code', 0, m => m.menuState?.isCodeContent === true, 'menuState.isCodeContent'],
      ['beside a 1.5 MB base64 picture', pictureDoc, '#ag-editor-id p.ag-paragraph', 0, m => m.menuState?.affiliation?.p === true && !m.selection?.selectedImage, 'menuState.affiliation.p, no picture chosen'],
    ];
    for (const [name, text, selector, n, menuOk, menuWhat] of cases) {
      console.log(name);
      await load(text);
      await sleep(500);
      await drawAll();
      await sleep(500);
      await clickIn(selector, n);
      await reset();
      await press('ArrowRight', 10);
      const caret = await said();
      const biggest = Math.max(0, ...caret.sizes);
      console.log(`    10 arrow keys: ${caret.sizes.length} messages, largest ${biggest} characters, a key to two frames ${Math.round(median(caret.keys))} ms (median)`);
      check(caret.sizes.length >= 5, 'the caret moving is told', caret.sizes.length);
      check(biggest <= BUDGET, `every message at most ${BUDGET} characters`, biggest);
      const m = caret.last || {};
      const s = m.selection || {};
      check(typeof s.start?.key === 'string' && s.start.key === s.end?.key && s.start.offset === s.end.offset && Number.isInteger(s.start.offset), 'a caret: both ends the same key and offset', JSON.stringify({ start: s.start && { key: s.start.key, offset: s.start.offset }, end: s.end && { key: s.end.key, offset: s.end.offset } }));
      const element = await page.evaluate(key => { const e = document.getElementById(key); return e ? e.tagName.toLowerCase() : null; }, s.start?.key);
      check(!!element, 'the key is an element on the page', s.start?.key);
      check(menuOk(m), menuWhat, JSON.stringify(m.menuState));
      check(m.selectionText === '', 'nothing selected: selectionText empty', JSON.stringify(m.selectionText));
      await press('Home', 1);
      await reset();
      await press('ArrowRight', 3, true);
      const sel = await said();
      const ms = sel.last || {};
      const ss = ms.selection || {};
      check(Math.max(0, ...sel.sizes) <= BUDGET, `a selection's messages at most ${BUDGET} characters`, Math.max(0, ...sel.sizes));
      check(ss.start?.key === ss.end?.key && ss.end?.offset - ss.start?.offset === 3, 'Shift+Right x3: the ends three apart', JSON.stringify({ start: ss.start, end: ss.end }));
      const shown = await page.evaluate(() => window.getSelection().toString());
      check(ms.selectionText === shown && shown.length === 3, 'selectionText is the text selected', JSON.stringify([ms.selectionText, shown]));
    }

    // A heading: its level for the Paragraph menu.
    console.log('heading');
    await load('# Title\n\n## Second level\n\nA paragraph.\n');
    await sleep(500);
    await clickIn('#ag-editor-id h2', 0);
    const h = (await said()).last || {};
    check(h.menuState?.affiliation?.h2 === true, 'menuState.affiliation.h2', JSON.stringify(h.menuState));

    // A picture clicked: the picture menu reads selectedImage's src, alt and title; the message may carry the picture's
    // own src (the menu needs it: Extract, Copy to), and only then.
    console.log('a picture clicked');
    await load(pictureDoc);
    await sleep(1500);
    await reset();
    const at = await page.evaluate(() => {
      const img = document.querySelector('#ag-editor-id .ag-inline-image img');
      if (!img) return null;
      img.scrollIntoView({ block: 'center' });
      const r = img.getBoundingClientRect();
      return { x: r.left + Math.min(r.width / 2, 100), y: (Math.max(r.top, 0) + Math.min(r.bottom, window.innerHeight)) / 2 };
    });
    check(!!at, 'the picture is drawn');
    if (at) {
      await page.mouse.click(at.x, at.y);
      await sleep(600);
      const p = (await said()).last || {};
      const img = p.selection?.selectedImage;
      check(!!img && typeof img.key === 'string', 'selectedImage with its block key', JSON.stringify(img && { key: img.key }));
      check(img?.token?.src === picture, 'selectedImage.token.src is the picture', img?.token?.src?.slice(0, 40));
      check(img?.token?.alt === 'a pixel field' && img?.token?.title === 'Field', 'selectedImage.token alt and title', JSON.stringify({ alt: img?.token?.alt, title: img?.token?.title }));
      // Its size: the picture's src once, and not much more.
      const size = Math.max(0, ...(await said()).sizes);
      check(size <= picture.length + BUDGET, `a picture chosen: the message at most its src and ${BUDGET} characters`, size);
      // The caret moved on: no picture chosen any more.
      await reset();
      await clickIn('#ag-editor-id p.ag-paragraph', 1);
      const q = (await said()).last || {};
      check(!q.selection?.selectedImage, 'a click elsewhere: no picture chosen', JSON.stringify(q.selection?.selectedImage)?.slice(0, 60));
    }
    check(!errors.length, 'no page errors', errors.slice(0, 3).join(' | '));
  } finally {
    await close();
  }
  console.log(failures.length ? `FAILED ${failures.length}: ${failures.join('; ')}` : 'ALL PASSED');
  process.exit(failures.length ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });

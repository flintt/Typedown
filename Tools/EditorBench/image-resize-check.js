// A selected picture resized by dragging the handle at its lower right corner (B22, eventHandler/imageResize):
// - a picture not selected has no handle showing; clicked, it does, at the picture's lower right corner;
// - dragged 60 px left: drawn 60 px narrower while dragging, its height in proportion;
// - let go: the document says `style="zoom:N%;"` (the toolbar's form), N the new width over its own width, of the
//   screen's pixels (pixel ratio 1.5 here); the picture drawn at that width, in proportion;
// - a style it had keeps its other entries;
// - dragged far right: no wider than the paragraph; far left: no narrower than 24 px;
// - reading mode: no handle.
//
//   node image-resize-check.js
const zlib = require('zlib');
const { openEditor } = require('./harness');

const crc = buf => { let c, r = 0xffffffff; for (const b of buf) { c = (r ^ b) & 0xff; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; r = (r >>> 8) ^ c; } return (r ^ 0xffffffff) >>> 0; };
const chunk = (type, data) => { const len = Buffer.alloc(4); len.writeUInt32BE(data.length); const td = Buffer.concat([Buffer.from(type), data]); const c = Buffer.alloc(4); c.writeUInt32BE(crc(td)); return Buffer.concat([len, td, c]); };
// A W x H PNG, its colour (seed) making each address different.
const png = (w, h, seed) => {
  const ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(w, 0); ihdr.writeUInt32BE(h, 4); ihdr[8] = 8; ihdr[9] = 2;
  const rows = Buffer.concat(Array.from({ length: h }, () => Buffer.concat([Buffer.from([0]), Buffer.alloc(w * 3, seed)])));
  return 'data:image/png;base64,' + Buffer.concat([Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]), chunk('IHDR', ihdr), chunk('IDAT', zlib.deflateSync(rows)), chunk('IEND', Buffer.alloc(0))]).toString('base64');
};

(async () => {
  const { page, errors, mode, flush, load, pause, close } = await openEditor();
  const failures = [];
  const report = (ok, what, detail) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${ok ? '' : ': ' + detail}`); if (!ok) failures.push(what); };
  const rect = sel => page.evaluate(sel => { const e = document.querySelector(sel); if (!e) return null; const r = e.getBoundingClientRect(); return { x: r.left, y: r.top, w: r.width, h: r.height, right: r.right, bottom: r.bottom, shown: getComputedStyle(e).display !== 'none' }; }, sel);
  const IMG = '#ag-editor-id .ag-image-container img';
  const HANDLE = '#ag-editor-id .ag-image-resize-handle';
  const select = async () => {
    const r = await rect(IMG);
    await page.mouse.click(r.x + r.w / 2, r.y + r.h / 2);
    await pause(400);
  };
  const drag = async (dx, during) => {
    const h = await rect(HANDLE);
    const x = h.x + h.w / 2, y = h.y + h.h / 2;
    await page.mouse.move(x, y);
    await page.mouse.down();
    for (let i = 1; i <= 5; i++) await page.mouse.move(x + dx * i / 5, y + 5 * i / 5);
    await pause(100);
    if (during) await during();
    await page.mouse.up();
    await pause(500);
  };
  const zoomIn = text => { const m = /zoom:(\d+)%/.exec(text); return m ? +m[1] : null; };
  try {
    const ratio = 1.5;
    await page.setViewport({ width: 1000, height: 800, deviceScaleFactor: ratio });
    await mode(false, false);

    // 1. 300 x 200 picture, zoom:100% at ratio 1.5: drawn 200 x 133.3 CSS px.
    await load(`# T\n\n![pic](${png(300, 200, 90)})\n\nNext line\n`);
    await pause(800);
    let handle = await rect(HANDLE);
    report(!handle || !handle.shown, 'no handle before the picture is selected', JSON.stringify(handle));
    await select();
    const img0 = await rect(IMG);
    handle = await rect(HANDLE);
    report(handle && handle.shown && Math.abs(handle.x + handle.w / 2 - img0.right) <= 2 && Math.abs(handle.y + handle.h / 2 - img0.bottom) <= 2,
      'selected: the handle at the picture\'s lower right corner', JSON.stringify({ handle, img0 }));

    let during = null;
    await drag(-60, async () => { during = await rect(IMG); });
    report(during && Math.abs(during.w - (img0.w - 60)) <= 1.5, `while dragging 60 px left: drawn ${Math.round(img0.w - 60)} wide`, JSON.stringify(during));
    report(during && Math.abs(during.h / during.w - 200 / 300) < 0.02, 'while dragging: height in proportion', JSON.stringify(during));
    let md = await flush();
    let z = zoomIn(md);
    const expectedZoom = Math.round((img0.w - 60) * ratio / 300 * 100);
    report(z === expectedZoom && /<img [^>]*style="zoom:\d+%;"/.test(md), `the document: style="zoom:${expectedZoom}%;"`, md.slice(0, 200).replace(/base64,[^"]+/, 'base64,…'));
    let img1 = await rect(IMG);
    report(Math.abs(img1.w - 300 * z / 100 / ratio) <= 1, 'drawn at the width it says', `${img1.w} vs ${300 * z / 100 / ratio}`);
    report(Math.abs(img1.h / img1.w - 200 / 300) < 0.02, 'drawn in proportion', JSON.stringify(img1));
    report(/Next line/.test(md) && /^# T\n/.test(md), 'the rest of the document as it was', md.slice(0, 40));

    // 2. Another drag on the same picture (selected again after the write): from the zoom it now has.
    handle = await rect(HANDLE);
    report(handle && handle.shown, 'after the write: still selected, the handle shown', JSON.stringify(handle));
    if (handle && handle.shown) {
      await drag(30);
      md = await flush();
      const z2 = zoomIn(md);
      const exp2 = Math.round((img1.w + 30) * ratio / 300 * 100);
      report(Math.abs(z2 - exp2) <= 1 && (md.match(/zoom:/g) || []).length === 1, `dragged 30 px right again: zoom:${exp2}%, one zoom`, md.slice(0, 200).replace(/base64,[^"]+/, 'base64,…'));
    }

    // 3. Other style entries kept; no wider than the paragraph.
    await load(`# T\n\n<img src="${png(200, 100, 120)}" style="border:0;zoom:100%;">\n\nNext\n`);
    await pause(800);
    await select();
    await drag(2000);
    md = await flush();
    const para = await page.evaluate(() => { const p = document.querySelector('#ag-editor-id .ag-image-container').closest('p'); const cs = getComputedStyle(p); return p.clientWidth - parseFloat(cs.paddingLeft) - parseFloat(cs.paddingRight); });
    const img2 = await rect(IMG);
    report(/style="border:0;zoom:\d+%;"/.test(md), 'the other style entries kept', md.slice(0, 200).replace(/base64,[^"]+/, 'base64,…'));
    report(img2.w <= para + 1 && img2.w >= para - 2, `dragged far right: as wide as the paragraph (${Math.round(para)}), no wider`, String(img2.w));

    // 4. No narrower than 24 px.
    await select();
    await drag(-3000);
    const img3 = await rect(IMG);
    report(img3.w >= 23 && img3.w <= 25.5, 'dragged far left: 24 px wide', String(img3.w));

    // 5. Reading mode: no handle.
    await mode(false, true);
    await pause(400);
    const r = await rect(IMG);
    await page.mouse.click(r.x + r.w / 2, r.y + r.h / 2);
    await pause(300);
    handle = await rect(HANDLE);
    report(!handle || !handle.shown, 'reading mode: no handle', JSON.stringify(handle));
    if (errors.length) failures.push(`page errors: ${errors.join(' | ')}`);
  } finally {
    await close();
  }
  console.log(failures.length ? `${failures.length} FAILED` : 'all passed');
  process.exit(failures.length ? 1 : 0);
})();

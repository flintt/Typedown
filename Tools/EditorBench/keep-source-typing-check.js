// Typing in a document not written as Muya writes it (the audit's P2, 2026-12-23). The page keeps the file's own text
// for the blocks not edited (keptSource): it merges the edit into the source and reads the whole document back, at
// 140,000 characters some 40 ms, and did that at every report (every 250 ms while typing) on the key's own time.
// Now a report that merges waits for typing to pause (Muya/index.tsx, MERGE_DEFER_COST); the host still only ever
// hears the merged text, and hears it at once when it needs it.
//
//   1. 20 letters typed 100 ms apart: the host hears the text at most 4 times meanwhile (before: about 8, a merge each),
//      and after the pause it holds the page's text with all the letters, the file's own bullets and rule kept.
//   2. Letters then Ctrl going down (the host's shortcuts, Ctrl+Z, work on the text it holds): the host has them at once.
//   3. Letters then a flush (a save, a tab change): the flushed text has them, and so does the host's.
//   4. Letters then a text from the host (an undo, a load): the report put off is not sent after it.
const fs = require('fs');
const { openEditor } = require('./harness');
const { ensureDoc300k } = require('./gen-doc300k');

(async () => {
  const { page, mode, load, pause, flush, close, errors } = await openEditor();
  let failures = 0;
  const check = (ok, what) => { console.log(`${ok ? 'PASS' : 'FAIL'} ${what}`); if (!ok) failures++; };
  try {
    await mode(false, false);
    const head = '# Kept\n\n* star one\n* star two\n\n***\n\nEDITHERE paragraph.\n\n';
    const big = fs.readFileSync(ensureDoc300k(), 'utf8');
    const text = head + big.slice(0, big.indexOf('\n\n', 140000) + 2);
    const caretInto = async () => {
      await page.evaluate(() => {
        const state = window.__typedownMuya.contentState;
        const find = bs => { for (const b of bs) { if (b.type === 'span' && b.text.includes('EDITHERE')) return b; const f = b.children && find(b.children); if (f) return f; } };
        const b = find(state.blocks);
        const p = { key: b.key, offset: b.text.indexOf('EDITHERE') };
        state.cursor = { start: p, end: p, anchor: p, focus: p };
        state.render();
      });
      await pause(300);
    };
    const host = () => page.evaluate(() => ({ count: window.__count.MarkdownChange || 0, text: window.__last.MarkdownChange?.text }));
    const fresh = async () => {
      await page.evaluate(() => { delete window.__typedownProgressiveDone; });
      await load(text);
      await page.waitForFunction(() => !!window.__typedownProgressiveDone, { timeout: 120000 }).catch(() => {});
      await pause(500);
      await caretInto();
      // The first letter merges at once (nothing is known yet of what a merge takes here).
      await page.keyboard.type('y');
      await pause(800);
    };
    const kept = t => t.includes('* star one\n* star two') && t.includes('\n***\n');

    // 1. Typing.
    await fresh();
    const before = await host();
    for (let k = 0; k < 20; k++) { await page.keyboard.type('x'); await pause(100); }
    const during = (await host()).count - before.count;
    await pause(1500);
    const after = await host();
    check(during <= 4, `20 letters 100 ms apart: the host heard the text ${during} times while they were typed (at most 4)`);
    check(!!after.text && after.text.includes('y' + 'x'.repeat(20) + 'EDITHERE'), 'after the pause the host has all the letters');
    check(!!after.text && kept(after.text), "the file's own bullets and rule are kept in the host's text");

    // 2. Ctrl down.
    await fresh();
    for (let k = 0; k < 3; k++) { await page.keyboard.type('c'); await pause(60); }
    await page.keyboard.down('Control');
    await pause(30);
    const ctrl = await host();
    await page.keyboard.up('Control');
    check(!!ctrl.text && ctrl.text.includes('ccc'), 'Ctrl going down: the host has the letters typed before it at once');

    // 3. A flush.
    await fresh();
    for (let k = 0; k < 3; k++) { await page.keyboard.type('f'); await pause(60); }
    const flushed = await flush();
    const atFlush = await host();
    check(flushed.includes('fff') && kept(flushed), 'a flush: the flushed text has the letters and the kept source');
    check(!!atFlush.text && atFlush.text.includes('fff'), "a flush: the host's text has them too");

    // 4. A text from the host.
    await fresh();
    for (let k = 0; k < 3; k++) { await page.keyboard.type('u'); await pause(60); }
    const waiting = await page.evaluate(() => window.__typedownReportDeferred?.() === true);
    const beforeUndo = (await host()).count;
    const undone = text.replace('EDITHERE', 'UNDONE');
    await load(undone);
    await pause(1500);
    const afterUndo = await host();
    check(waiting, 'letters typed: a report is waiting (MERGE_DEFER_COST)');
    check(!(afterUndo.count > beforeUndo && afterUndo.text?.includes('uuu')), 'the report put off is not sent after the host gave another text');
  } catch (e) {
    console.log('FAIL ' + e.message);
    failures++;
  }
  if (errors.length) { console.log('FAIL page errors: ' + errors.join(' | ')); failures++; }
  await close();
  console.log(failures ? `${failures} failure(s)` : 'all passed');
  process.exit(failures ? 1 : 0);
})();

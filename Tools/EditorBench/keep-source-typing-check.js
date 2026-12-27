// Typing in a document not written as Muya writes it (the audit's P2, 2026-12-23). The page keeps the file's own text
// for the blocks not edited (keptSource): it merges the edit into the source and reads it back. The whole document so,
// at 140,000 characters some 40 ms, did that at every report (every 250 ms while typing) on the key's own time; a report
// that needs the whole way now waits for typing to pause (Muya/index.tsx, MERGE_DEFER_COST), and a change the local way
// works out (services/keptSource: the part changed only, a few ms - the user's 2026-12-23 request) goes at once.
//
//   1. 20 letters typed 100 ms apart in a paragraph: worked out the local way, the host hears the text while they are
//      typed (at least 5 times - Muya reports at most every 250 ms in a long document; P2 alone: at most 4, after the
//      pause), and after the pause it holds the page's text with all the letters, the file's own bullets and rule kept.
//   Then in a table's cell (the local way leaves tables to the whole way):
//   2. Letters then Ctrl going down (the host's shortcuts, Ctrl+Z, work on the text it holds): the host has them at once
//      (once Muya has reported them: its own 250 ms between reports is not what this checks).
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
    const head = '# Kept\n\n* star one\n* star two\n\n***\n\nEDITHERE paragraph.\n\n|a|b|\n|-|-|\n|TABLEHERE|2|\n\nAfter the table.\n\n';
    const big = fs.readFileSync(ensureDoc300k(), 'utf8');
    const text = head + big.slice(0, big.indexOf('\n\n', 140000) + 2);
    const caretInto = async (mark = 'EDITHERE') => {
      await page.evaluate(mark => {
        const state = window.__typedownMuya.contentState;
        const find = bs => { for (const b of bs) { if (b.text && b.text.includes(mark) && !(b.children && b.children.length)) return b; const f = b.children && find(b.children); if (f) return f; } };
        const b = find(state.blocks);
        const p = { key: b.key, offset: b.text.indexOf(mark) };
        state.cursor = { start: p, end: p, anchor: p, focus: p };
        state.render();
      }, mark);
      await pause(300);
    };
    const host = () => page.evaluate(() => ({ count: window.__count.MarkdownChange || 0, text: window.__last.MarkdownChange?.text }));
    // A fresh load, a first letter typed in the paragraph (the whole way: nothing to start from yet - put off in a
    // document this long, it goes after the pause), the caret then where the letters go.
    const fresh = async (mark = 'EDITHERE') => {
      await page.evaluate(() => { delete window.__typedownProgressiveDone; });
      await load(text);
      await page.waitForFunction(() => !!window.__typedownProgressiveDone, { timeout: 120000 }).catch(() => {});
      await pause(500);
      await caretInto();
      await page.keyboard.type('y');
      await pause(800);
      if (mark !== 'EDITHERE') await caretInto(mark);
    };
    const kept = t => t.includes('* star one\n* star two') && t.includes('\n***\n') && t.includes('|-|-|');

    // 1. Typing in a paragraph: the local way.
    await fresh();
    const before = await host();
    const localBefore = await page.evaluate(() => window.__typedownSourceKept.local || 0);
    let heardWithLetters = 0;
    for (let k = 0; k < 20; k++) {
      await page.keyboard.type('x');
      await pause(100);
      const now = await host();
      if (now.text && now.text.includes('yx') && kept(now.text)) heardWithLetters++;
    }
    const during = (await host()).count - before.count;
    await pause(1500);
    const after = await host();
    const localAfter = await page.evaluate(() => window.__typedownSourceKept.local || 0);
    check(during >= 5, `20 letters 100 ms apart: the host heard the text ${during} times while they were typed (at least 5)`);
    check(heardWithLetters >= 10, `while typing the host's text had the letters and the file's own writing ${heardWithLetters} of 20 times (at least 10)`);
    check(localAfter - localBefore >= 5, `the local way worked out ${localAfter - localBefore} of the reports (at least 5)`);
    check(!!after.text && after.text.includes('y' + 'x'.repeat(20) + 'EDITHERE'), 'after the pause the host has all the letters');
    check(!!after.text && kept(after.text), "the file's own bullets, rule and table are kept in the host's text");

    // 2. Ctrl down. In a document this long Muya itself reports at most every 250 ms (dispatchChangeContentChangeThrottled):
    // a letter typed less than that after the last report is not reported yet, put off or not, and Ctrl does not hurry
    // it (a save or a tab switch flushes it). So Ctrl goes down once Muya has reported all three letters and the page
    // holds that report back (MERGE_DEFER_COST, at most MERGE_QUIET): a fixed 60 ms between the letters made it a race
    // with the 250 ms - passed where three keys took 340 ms to type, failed on CI's faster runners (Typedown's v1.4.7 tag
    // build, twice) and here with the letters typed at once.
    await fresh('TABLEHERE');
    for (let k = 0; k < 3; k++) { await page.keyboard.type('c'); await pause(60); }
    const held = await page.waitForFunction(() => !window.__typedownMuya.contentChangeDue && window.__typedownReportDeferred?.() === true,
      { polling: 5, timeout: 2000 }).then(() => true, () => false);
    const beforeCtrl = await host();
    await page.keyboard.down('Control');
    await pause(30);
    const ctrl = await host();
    await page.keyboard.up('Control');
    check(held && !(beforeCtrl.text && beforeCtrl.text.includes('ccc')), "Ctrl going down: before it, the letters are reported by Muya and held back by the page, not the host's yet");
    check(!!ctrl.text && ctrl.text.includes('ccc'), 'Ctrl going down: the host has the letters typed before it at once');

    // 3. A flush.
    await fresh('TABLEHERE');
    for (let k = 0; k < 3; k++) { await page.keyboard.type('f'); await pause(60); }
    const flushed = await flush();
    const atFlush = await host();
    check(flushed.includes('fff') && kept(flushed), 'a flush: the flushed text has the letters and the kept source');
    check(!!atFlush.text && atFlush.text.includes('fff'), "a flush: the host's text has them too");

    // 4. A text from the host.
    await fresh('TABLEHERE');
    for (let k = 0; k < 3; k++) { await page.keyboard.type('u'); await pause(60); }
    const waiting = await page.evaluate(() => window.__typedownReportDeferred?.() === true);
    const beforeUndo = (await host()).count;
    const undone = text.replace('TABLEHERE', 'UNDONE');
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

// Delete at the end of a block and Backspace at the start of one, where the two blocks are joined (the performance
// review's P4): only the blocks around the join are drawn again, not the whole document (100k characters of paragraphs
// on the Linux test machine: 90-100 ms a key to the frame after before, 31-38 after).
//  - paragraphs, a heading, list items, a quote, a paragraph after a code block and after a table, a thematic break, the
//    first and the last block of the document: the text as before (the caret where it was: an X typed after the key),
//    what the page shows the same as the whole document drawn anew, the text reported to the host (MarkdownChange) and
//    its outline (a heading joined away leaves it), no whole-document drawing (ContentState.render), and the blocks
//    away from the join the same elements as before;
//  - a link reference definition changed by a join: the whole document drawn (links elsewhere use it);
//  - a document of 100k characters of paragraphs: Delete and Backspace each in its middle, timed to the frame after.
//
//   node merge-render-check.js [--no-time]
const { firstDifference, openEditor } = require('./harness');

const args = process.argv.slice(2);
// ms to two frames after the key (the two frames themselves about 20), on the Linux test machine: before 90-100, after 31-38.
// On CI's shared runners only a gross slowdown fails (the structural checks above are what catch a whole redraw
// coming back); the Linux test machine and local runs keep the tight budget.
const BUDGET = process.env.CI ? 300 : 70;
const PAD_BEFORE = 'Pad one.\n\nPad two.\n\nPad three.\n\n';
const PAD_AFTER = '\n\nTail one.\n\nTail two.\n\nTail three.\n';

// [what, document (padded unless `bare`), the text block starting with, caret offset (-1: its end), key,
//  expected text after an X typed (as before the change), options]
const CASES = [
  ['Delete joins two paragraphs', 'Alpha\n\nBeta', 'Alpha', -1, 'Delete', 'AlphaXBeta'],
  ['Backspace joins two paragraphs', 'Alpha\n\nBeta', 'Beta', 0, 'Backspace', 'AlphaXBeta'],
  ['Delete at a heading\'s end takes the paragraph after in', '## Title\n\nBody', '## Title', -1, 'Delete', '## TitleXBody', { toc: ['TitleBody'] }],
  ['Backspace after a heading joins into it', '## Title\n\nBody', 'Body', 0, 'Backspace', '## TitleXBody', { toc: ['TitleBody'] }],
  ['Delete before a heading takes it into the paragraph', 'Intro\n\n## Sub\n\nText', 'Intro', -1, 'Delete', 'IntroX## Sub\n\nText', { toc: [] }],
  ['Delete joins two list items', '- one\n- two\n- three', 'one', -1, 'Delete', '- oneXtwo\n- three'],
  ['Delete at the last item takes the paragraph after in', '- one\n- two\n\nPara', 'two', -1, 'Delete', '- one\n- twoXPara'],
  ['Backspace after a list joins into its last item', '- one\n- two\n\nPara', 'Para', 0, 'Backspace', '- one\n- twoXPara'],
  ['Delete joins ordered items', '1. one\n2. two\n3. three', 'two', -1, 'Delete', '1. one\n2. twoXthree'],
  ['Backspace after a quote joins into it', '> quoted\n\nAfter', 'After', 0, 'Backspace', '> quotedXAfter'],
  ['Delete at a quote\'s end takes the paragraph after in', '> quoted\n\nAfter', 'quoted', -1, 'Delete', '> quotedXAfter'],
  ['Backspace after a code block joins into its code', '```js\nlet a = 1\n```\n\nAfter', 'After', 0, 'Backspace', '```js\nlet a = 1XAfter\n```'],
  ['Delete at a code block\'s end takes the paragraph after in', '```js\nlet a = 1\n```\n\nAfter', 'let a', -1, 'Delete', '```js\nlet a = 1XAfter\n```'],
  ['Backspace after a table joins into its last cell', '| a | b |\n| --- | --- |\n| c | d |\n\nAfter', 'After', 0, 'Backspace', '| a | b |\n| --- | --- |\n| c | dXAfter |'],
  ['Backspace after a break takes it away', 'Before\n\n---\n\nAfter', 'After', 0, 'Backspace', 'Before\n\nXAfter'],
  ['Delete before a break takes it away', 'Before\n\n---\n\nAfter', 'Before', -1, 'Delete', 'BeforeX\n\nAfter'],
  ['Backspace at the second block of the document', 'First\n\nSecond\n\nThird', 'Second', 0, 'Backspace', 'FirstXSecond\n\nThird', { bare: true }],
  ['Delete before the last block of the document', 'First\n\nSecond\n\nThird', 'Second', -1, 'Delete', 'First\n\nSecondXThird', { bare: true }],
  ['Backspace whose join makes a thematic break', 'Before\n\n_\n\n__\n\nAfter', '__', 0, 'Backspace', 'Before\n\n_X__\n\nAfter', { bare: true }],
  // The lists before and after are joined into one, the one after taken away: drawn whole, as before.
  ['Backspace whose join makes a list item between two lists', '1. a\n\n2\n\n. b\n\n3. c', '. b', 0, 'Backspace', '1. a\n\n2. Xb\n\n3. c', { bare: true, whole: true }],
  ['a join that changes a link reference: the whole document drawn', 'See [ref].\n\n[ref]: https://a.example\n\nmore', '[ref]:', -1, 'Delete', 'See [ref].\n\n[ref]: https://a.exampleXmore', { whole: true }],
];

const paragraphs = chars => { const out = []; let len = 0; for (let i = 0; len < chars; i++) { const p = `Paragraph ${i} with **bold** and a [link](https://example.com/${i}), some more words to fill the line.`; out.push(p); len += p.length + 2; } return out; };

(async () => {
  const { page, errors, mode, flush, load, pause, close } = await openEditor();
  const failures = [];
  const check = (ok, what, seen) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${ok || seen === undefined ? '' : ': ' + seen}`); if (!ok) failures.push(what); };
  try {
    await page.setViewport({ width: 1200, height: 900 });
    await mode(false, false);
    // The caret in the text block whose text starts with `starts`, at `offset` (-1: its end); whole-document drawings
    // counted from here on, the first and last top-level elements marked.
    const caretAt = async (starts, offset) => {
      const ok = await page.evaluate((starts, offset) => {
        const state = window.__typedownMuya.contentState;
        const find = blocks => {
          for (const b of blocks) {
            if (b.type === 'span' && b.text.startsWith(starts)) return b;
            const f = b.children && find(b.children);
            if (f) return f;
          }
        };
        const block = find(state.blocks);
        if (!block) return false;
        const position = { key: block.key, offset: offset < 0 ? block.text.length : offset };
        state.cursor = { start: position, end: position, anchor: position, focus: position };
        state.render();
        if (!state.render.__counted) {
          const f = state.render;
          state.render = function (...a) { window.__renders++; return f.apply(this, a); };
          state.render.__counted = true;
        }
        return true;
      }, starts, offset);
      if (!ok) throw new Error(`no block starting ${JSON.stringify(starts)}`);
      await pause(200);
      await page.evaluate(() => {
        window.__renders = 0;
        const root = window.__typedownMuya.contentState.stateRender.container;
        window.__marked = [root.firstElementChild, root.lastElementChild];
        window.__marked.forEach(el => { el.__kept = true; });
        delete window.__last.MarkdownChange;
      });
    };
    for (const [what, body, starts, offset, key, expectedBody, opt = {}] of CASES) {
      console.log(what);
      const md = opt.bare ? body + '\n' : PAD_BEFORE + body + PAD_AFTER;
      const expected = (opt.bare ? expectedBody + '\n' : PAD_BEFORE + expectedBody + PAD_AFTER);
      await mode(true, false);
      await load(md);
      await mode(false, false);
      await caretAt(starts, offset);
      await page.keyboard.press(key);
      await pause(300);
      const seen = await page.evaluate(() => {
        const state = window.__typedownMuya.contentState;
        const root = state.stateRender.container;
        // Style attributes written out one way (the patch's "a: b;", the serializer's "a: b"): both as the browser has them.
        // Not compared: where the copy and fold buttons were put (clickEvent, after drawing) and an empty title the patch
        // leaves on a link.
        const canonical = () => {
          const c = root.cloneNode(true);
          c.querySelectorAll('[style]').forEach(e => { e.style.removeProperty('right'); e.style.cssText = e.style.cssText; if (!e.style.cssText) e.removeAttribute('style'); });
          c.querySelectorAll('[title=""]').forEach(e => e.removeAttribute('title'));
          return c.innerHTML;
        };
        const shown = canonical();
        const kept = window.__marked.map(el => root.contains(el) && el.__kept === true);
        const renders = window.__renders;
        const reported = window.__last.MarkdownChange?.text ?? null;
        const toc = (window.__toc || []).map(t => t.content ?? t.text ?? t.title ?? JSON.stringify(t));
        // The whole document drawn anew, as a new document is (the same serializer an edit's blocks are drawn with).
        state.render(true, false, true);
        const anew = canonical();
        state.render(true, false, true);
        return { shown, anew, kept, renders, reported, toc };
      });
      if (opt.whole) check(seen.renders === 1, 'the whole document drawn once', seen.renders);
      else {
        check(seen.renders === 0, 'not the whole document drawn again', seen.renders);
        if (!opt.bare) check(seen.kept.every(Boolean), 'the blocks away from the join kept', JSON.stringify(seen.kept));
      }
      check(seen.shown === seen.anew, 'the page as the whole document drawn anew', firstDifference(seen.anew, seen.shown));
      if (opt.toc) check(JSON.stringify(seen.toc) === JSON.stringify(opt.toc), 'the outline', JSON.stringify(seen.toc));
      await page.keyboard.type('X');
      await pause();
      const actual = await flush();
      check(actual === expected, 'the text, the caret where it was', firstDifference(expected, actual));
      check(seen.reported === expected.replace('X', ''), 'the text reported to the host', seen.reported === null ? 'none' : firstDifference(expected.replace('X', ''), seen.reported));
    }

    if (!args.includes('--no-time')) {
      const list = paragraphs(100000);
      const doc = list.join('\n\n') + '\n';
      console.log(`a document of ${doc.length} characters, ${list.length} paragraphs`);
      await mode(true, false);
      await load(doc);
      await mode(false, false);
      await pause(1500);
      await page.evaluate(() => { try { window.__typedownMuya?.contentState?.stateRender?.completeRender?.(); } catch { } });
      await pause(800);
      const mid = Math.floor(list.length / 2);
      const times = { Delete: [], Backspace: [] };
      for (let round = 0; round < 5; round++) {
        for (const key of ['Delete', 'Backspace']) {
          // Delete at the end of paragraph mid+round*2; Backspace at the start of the one after the next.
          const n = mid + round * 4 + (key === 'Delete' ? 0 : 2);
          await caretAt(`Paragraph ${n} `, key === 'Delete' ? -1 : 0);
          await pause(300);
          const t = await page.evaluate(async key => {
            const root = window.__typedownMuya.contentState.stateRender.container;
            const s = performance.now();
            const e = new KeyboardEvent('keydown', { key, code: key, bubbles: true, cancelable: true });
            root.dispatchEvent(e);
            await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(r, 0))));
            return { ms: performance.now() - s, prevented: e.defaultPrevented, renders: window.__renders };
          }, key);
          times[key].push(t.ms);
          if (!t.prevented) check(false, `${key} handled (round ${round})`);
          if (t.renders) check(false, `${key}: not the whole document drawn (round ${round})`, t.renders);
        }
      }
      const text = await flush();
      const joined = [0, 1, 2, 3, 4].every(r => text.includes(`Paragraph ${mid + r * 4} `) && text.includes(`line.Paragraph ${mid + r * 4 + 1} `) && text.includes(`line.Paragraph ${mid + r * 4 + 2} `));
      check(joined, 'the ten joins in the text');
      const median = a => a.slice().sort((x, y) => x - y)[a.length >> 1];
      for (const key of ['Delete', 'Backspace']) {
        const m = Math.round(median(times[key]));
        console.log(`    ${key}: median ${m} ms to the frame after (${times[key].map(Math.round).join(', ')})`);
        check(m <= BUDGET, `${key} within ${BUDGET} ms`, `${m} ms`);
      }
    }
    check(!errors.length, 'no page errors', errors.slice(0, 3).join(' | '));
  } finally {
    await close();
  }
  console.log(failures.length ? `FAILED ${failures.length}: ${failures.join('; ')}` : 'ALL PASSED');
  process.exit(failures.length ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });

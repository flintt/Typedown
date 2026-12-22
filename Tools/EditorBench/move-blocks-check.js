// Visual mode: Alt+Up/Down moves the block the caret is in, Shift+Alt+Up/Down copies it (ContentState.moveBlocks,
// copyBlocks; the user, 2026-12-22, as source mode's lines, F12), with real key presses on the page:
//  - a paragraph, a heading, a table and a code block (the caret in a cell, in the code) moved whole, past one block;
//  - a list item among its list's items, what is nested in it going with it, never out of the list; a numbered list
//    numbered again; a task list alike;
//  - at the first or last block, or under the front matter, nothing moves and the host is told nothing;
//  - the caret where it was in the moved text, and in the window; the exported Markdown exact; one report to the host
//    for each move, told as the reader's edit (one undo step for the host's history; E2E MB01 does the Ctrl+Z);
//  - review mode with the revisions shown: Alt+Up/Down still go to the revisions, nothing moves;
//  - the view stays put: the moved block moves on the screen by no more than the place it goes to, in every frame, with
//    Hide Done Items' folds around it, in a long numbered list, at a long paragraph, the key held (the user's PC).
const { openEditor } = require('./harness');

const sleep = ms => new Promise(r => setTimeout(r, ms));

(async () => {
  const { page, errors, mode, load, flush, close } = await openEditor();
  const failures = [];
  const check = (ok, what, seen) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${ok || seen === undefined ? '' : ': ' + JSON.stringify(seen)}`); if (!ok) failures.push(what); };
  const chord = async (mods, key) => {
    for (const m of mods) await page.keyboard.down(m);
    await page.keyboard.press(key);
    for (const m of [...mods].reverse()) await page.keyboard.up(m);
    await sleep(200);
  };
  const leafKey = text => page.evaluate(text => {
    const out = [];
    const walk = bs => bs.forEach(b => { if (typeof b.text === 'string' && b.text.includes(text) && !b.children.length) out.push(b.key); if (b.children?.length) walk(b.children) });
    walk(window.__typedownMuya.contentState.blocks);
    return out[0] || null;
  }, text);
  const caretAt = async (text, offset) => {
    const key = await leafKey(text);
    await page.evaluate(({ key, offset }) => {
      const cs = window.__typedownMuya.contentState;
      document.querySelector('#ag-editor-id').focus();
      const p = { key, offset };
      cs.cursor = { start: p, end: p, anchor: p, focus: p };
      cs.setCursor();
    }, { key, offset });
    await sleep(200);
    return key;
  };
  const caret = () => page.evaluate(() => {
    const { start, end } = window.__typedownMuya.contentState.cursor;
    const sel = getSelection();
    const node = sel.anchorNode && (sel.anchorNode.nodeType === 1 ? sel.anchorNode : sel.anchorNode.parentElement);
    return { key: start.key, offset: start.offset, collapsed: start.key === end.key && start.offset === end.offset, on: node?.closest('[id]')?.id ?? null };
  });
  // Every MarkdownChange the page sends from now on (the harness keeps the last one only).
  const recordChanges = () => page.evaluate(() => {
    window.__changes = [];
    if (window.__changesHooked) return;
    window.__changesHooked = true;
    const post = window.chrome.webview.postMessage;
    window.chrome.webview.postMessage = raw => { post(raw); const m = JSON.parse(raw); if (m.name === 'MarkdownChange') window.__changes.push(window.__last.MarkdownChange); };
  });
  const changes = () => page.evaluate(() => window.__changes);

  // A document loaded, the caret put in the block holding `at` (at `offset`), the keys pressed: the text, the caret
  // (in the same text block, at the same offset), the reports.
  const run = async (name, doc, at, offset, presses, want, { caretSame = true } = {}) => {
    await load(doc);
    await sleep(300);
    const key = await caretAt(at, offset);
    await recordChanges();
    for (const [mods, k] of presses) await chord(mods, k);
    await sleep(150);
    const text = await flush();
    const got = await caret();
    const reports = await changes();
    const moves = text === doc ? 0 : presses.length;
    check(text === want, `${name}: the text`, text);
    if (caretSame) check(got.key === key && got.offset === offset && got.collapsed && got.on === key, `${name}: the caret where it was`, { got, key, offset });
    check(reports.length === moves && reports.every(r => r.origin === 'user' && r.edit?.kind === 'other'),
      `${name}: ${moves} report(s), told as the reader's edit`, reports.map(r => [r.origin, r.edit]));
    return { key, got, reports };
  };

  try {
    await mode(false, false);
    console.log('top-level blocks');
    const doc = 'one\n\n# Head\n\nthree\n';
    await run('paragraph Alt+Up', doc, 'three', 2, [[['Alt'], 'ArrowUp']], 'one\n\nthree\n\n# Head\n');
    await run('paragraph Alt+Up twice', doc, 'three', 2, [[['Alt'], 'ArrowUp'], [['Alt'], 'ArrowUp']], 'three\n\none\n\n# Head\n');
    await run('paragraph Alt+Down', doc, 'one', 1, [[['Alt'], 'ArrowDown']], '# Head\n\none\n\nthree\n');
    await run('heading Alt+Down', doc, 'Head', 4, [[['Alt'], 'ArrowDown']], 'one\n\nthree\n\n# Head\n');
    await run('the first block Alt+Up: nothing', doc, 'one', 2, [[['Alt'], 'ArrowUp']], doc);
    await run('the last block Alt+Down: nothing', doc, 'three', 5, [[['Alt'], 'ArrowDown']], doc);
    const fm = '---\ntitle: x\n---\n\npara\n\nnext\n';
    await run('under the front matter Alt+Up: nothing', fm, 'para', 2, [[['Alt'], 'ArrowUp']], fm);
    await run('under the front matter Alt+Down: it moves', fm, 'para', 2, [[['Alt'], 'ArrowDown']], '---\ntitle: x\n---\n\nnext\n\npara\n');
    await run('a paragraph and a quotation', 'a\n\n> q1\n>\n> q2\n\nb\n', 'b', 1, [[['Alt'], 'ArrowUp']], 'a\n\nb\n\n> q1\n>\n> q2\n');
    await run('in a quotation: the quotation moves', 'a\n\n> q1\n>\n> q2\n\nb\n', 'q2', 1, [[['Alt'], 'ArrowUp']], '> q1\n>\n> q2\n\na\n\nb\n');

    console.log('tables, code, math');
    const table = 'before\n\n| a | b |\n| --- | --- |\n| 1 | 2 |\n\nafter\n';
    await run('a table moved whole from a cell', table, '2', 0, [[['Alt'], 'ArrowUp']], '| a | b |\n| --- | --- |\n| 1 | 2 |\n\nbefore\n\nafter\n');
    await run('a table Alt+Down from a cell', table, '1', 1, [[['Alt'], 'ArrowDown']], 'before\n\nafter\n\n| a | b |\n| --- | --- |\n| 1 | 2 |\n');
    const code = 'before\n\n```js\nline one\nline two\n```\n\nafter\n';
    // The code's text is one block: offset 12 is in its second line.
    await run('a code block moved whole from its second line', code, 'line two', 12, [[['Alt'], 'ArrowDown']], 'before\n\nafter\n\n```js\nline one\nline two\n```\n');
    const math = 'before\n\n$$\nx^2\n$$\n\nafter\n';
    await run('a math block', math, 'after', 0, [[['Alt'], 'ArrowUp']], 'before\n\nafter\n\n$$\nx^2\n$$\n');

    const html = 'before\n\n<div>\nbox\n</div>\n\nafter\n';
    await run('an HTML block', html, 'after', 1, [[['Alt'], 'ArrowUp']], 'before\n\nafter\n\n<div>\nbox\n</div>\n');
    // The reader's own way of writing kept where nothing was edited (keptSource): an underlined heading, "*" items.
    const own = 'Title\n=====\n\n* x\n* y\n\nend\n';
    await run('the source kept as written around a move', own, 'end', 1, [[['Alt'], 'ArrowUp']], 'Title\n=====\n\nend\n\n* x\n* y\n');

    console.log('lists');
    const list = '- a\n- b\n  - b1\n  - b2\n- c\n\nafter\n';
    await run('a list item Alt+Up, its nested items with it', list, 'b', 1, [[['Alt'], 'ArrowUp']], '- b\n  - b1\n  - b2\n- a\n- c\n\nafter\n');
    await run('a list item Alt+Down', list, 'b', 0, [[['Alt'], 'ArrowDown']], '- a\n- c\n- b\n  - b1\n  - b2\n\nafter\n');
    await run('the first item Alt+Up: nothing (stays in the list)', list, 'a', 1, [[['Alt'], 'ArrowUp']], list);
    await run('the last item Alt+Down: nothing (stays in the list)', list, 'c', 1, [[['Alt'], 'ArrowDown']], list);
    await run('a nested item among its own', list, 'b2', 2, [[['Alt'], 'ArrowUp']], '- a\n- b\n  - b2\n  - b1\n- c\n\nafter\n');
    await run('the first nested item Alt+Up: nothing', list, 'b1', 2, [[['Alt'], 'ArrowUp']], list);
    await run('the paragraph after a list goes above the whole list', list, 'after', 2, [[['Alt'], 'ArrowUp']], 'after\n\n- a\n- b\n  - b1\n  - b2\n- c\n');
    const ol = '1. first\n2. second\n3. third\n';
    await run('a numbered list numbered again', ol, 'third', 3, [[['Alt'], 'ArrowUp']], '1. first\n2. third\n3. second\n');
    await run('a numbered list from 3', '3. x\n4. y\n', 'x', 0, [[['Alt'], 'ArrowDown']], '3. y\n4. x\n');
    const tasks = '- [ ] one\n- [x] two\n- [ ] three\n';
    await run('a task item', tasks, 'three', 1, [[['Alt'], 'ArrowUp']], '- [ ] one\n- [ ] three\n- [x] two\n');
    const loose = '- a\n\n- b\n\n- c\n';
    await run('a loose list stays loose', loose, 'c', 0, [[['Alt'], 'ArrowUp']], '- a\n\n- c\n\n- b\n');

    console.log('copies (Shift+Alt)');
    await run('Shift+Alt+Down: a copy below, the caret in it', doc, 'Head', 3, [[['Shift', 'Alt'], 'ArrowDown']], 'one\n\n# Head\n\n# Head\n\nthree\n', { caretSame: false });
    const copyCaret = await page.evaluate(() => { const cs = window.__typedownMuya.contentState; const { start } = cs.cursor; const top = cs.findOutMostBlock(cs.getBlock(start.key)); return { index: cs.blocks.indexOf(top), offset: start.offset } });
    check(copyCaret.index === 2 && copyCaret.offset === 3, 'the caret on the lower one, same place', copyCaret);
    await run('Shift+Alt+Up: a copy, the caret stays on the upper one', doc, 'Head', 3, [[['Shift', 'Alt'], 'ArrowUp']], 'one\n\n# Head\n\n# Head\n\nthree\n');
    await run('Shift+Alt+Down on a list item', '1. a\n2. b\n', 'a', 1, [[['Shift', 'Alt'], 'ArrowDown']], '1. a\n2. a\n3. b\n', { caretSame: false });

    // Several blocks selected: they move together.
    console.log('a selection');
    await load('p1\n\np2\n\np3\n\np4\n');
    await sleep(300);
    await page.evaluate(({ a, b }) => {
      const cs = window.__typedownMuya.contentState;
      document.querySelector('#ag-editor-id').focus();
      const s = { key: a, offset: 1 }, e = { key: b, offset: 1 };
      cs.cursor = { start: s, end: e, anchor: s, focus: e };
      cs.setCursor();
    }, { a: await leafKey('p2'), b: await leafKey('p3') });
    await sleep(200);
    await chord(['Alt'], 'ArrowDown');
    check(await flush() === 'p1\n\np4\n\np2\n\np3\n', 'two paragraphs selected move together', await flush());

    // A long document: the moved block stays in the window.
    console.log('in view');
    const paras = Array.from({ length: 60 }, (_, i) => `paragraph ${i + 1}`).join('\n\n') + '\n';
    await load(paras);
    await sleep(500);
    await caretAt('paragraph 3', 4);
    let inView = true;
    for (let i = 0; i < 40; i++) {
      await chord(['Alt'], 'ArrowDown');
      const r = await page.evaluate(() => { const s = getSelection(); const rect = s.rangeCount ? s.getRangeAt(0).getBoundingClientRect() : null; return rect && { top: rect.top, bottom: rect.bottom, h: innerHeight } });
      if (!r || r.top < 0 || r.bottom > r.h) { inView = false; console.log('    out of view at', i, r); break }
    }
    const longText = await flush();
    check(inView, 'the caret stays in the window over 40 moves down');
    check(longText.split('\n\n')[42] === 'paragraph 3', 'paragraph 3 now 43rd', longText.split('\n\n').slice(40, 44));

    // The view stays put (the user's PC, trial 1.4.6.11: "可视模式下 alt 上下移动会导致跳动"): with Hide Done Items on,
    // in a long numbered list with runs of done items folded, Alt+Up jumped the page 3,300 px and the item went off the
    // screen - the caret was measured while the list just drawn again had every done item showing. Each press: the moved
    // block's top moves on the screen by no more than the distance to the place it goes to (the block it passes and the
    // folds before it, as they were drawn), in every frame on the way too (no flash elsewhere), the page scrolls no more
    // than that, and the caret stays in the window.
    console.log('the view stays put');
    const settings = o => page.evaluate(o => window.__deliver('SettingsChanged', o), o);
    const items = Array.from({ length: 160 }, (_, i) => {
      const n = i + 1;
      const text = n === 120 ? 'item 120 the moved one ' + 'word '.repeat(60) : n % 7 === 3 ? `item ${n} ` + 'long '.repeat(40) : `item ${n}`;
      return `${n}. ${n % 5 >= 2 && n !== 120 && n < 150 ? `~~${text.trim()}~~` : text.trim()}`;
    });
    const longParas = Array.from({ length: 30 }, (_, i) => `para ${i + 1} ` + 'text '.repeat(i % 3 === 0 ? 90 : 12)).join('\n\n');
    const longDoc = '# Long\n\n' + items.join('\n') + '\n\n' + longParas + '\n';
    // One press measured: the moved block (the caret's unit) and where it goes as drawn before the press.
    const steady = async (label, key, presses) => {
      let worst = null;
      for (let i = 0; i < presses; i++) {
        const before = await page.evaluate(down => {
          const cs = window.__typedownMuya.contentState;
          const unit = cs.blockMoveUnit(cs.getBlock(cs.cursor.start.key));
          const sibs = unit.parent ? cs.getParent(unit).children : cs.blocks;
          let j = sibs.indexOf(unit);
          const el = document.getElementById(unit.key).getBoundingClientRect();
          let t = null;
          for (j += down ? 1 : -1; j >= 0 && j < sibs.length; j += down ? 1 : -1) {
            const e = document.getElementById(sibs[j].key);
            if (!e.closest('.td-done')) { t = e.getBoundingClientRect(); break }
          }
          const reach = t ? Math.max(Math.abs(el.top - t.top), Math.abs(el.bottom - t.bottom)) : 0;
          window.__frames = [];
          const sample = () => { const u = document.getElementById(unit.key); window.__frames.push(u ? u.getBoundingClientRect().top : null); if (window.__frames.length < 20) requestAnimationFrame(sample) };
          requestAnimationFrame(sample);
          return { key: unit.key, top: el.top, y: document.scrollingElement.scrollTop, reach };
        }, key === 'ArrowDown');
        await page.keyboard.down('Alt'); await page.keyboard.press(key); await page.keyboard.up('Alt');
        await sleep(400);
        const after = await page.evaluate(k => {
          const s = getSelection(); const r = s.rangeCount ? s.getRangeAt(0).getBoundingClientRect() : null;
          return { top: document.getElementById(k).getBoundingClientRect().top, y: document.scrollingElement.scrollTop, frames: window.__frames, caret: r && r.top >= 0 && r.bottom <= innerHeight, folds: document.querySelectorAll('.td-done-first').length };
        }, before.key);
        const limit = before.reach + 4;
        const offFrame = after.frames.find(t => t === null || Math.abs(t - before.top) > limit);
        const bad = Math.abs(after.top - before.top) > limit || Math.abs(after.y - before.y) > limit || offFrame !== undefined || !after.caret;
        if (bad && !worst) worst = { press: i + 1, before, after: { ...after, frames: after.frames.map(Math.round) }, limit };
      }
      check(!worst, label, worst);
    };
    // The caret at the end of the block holding `text`, that block in the middle of the window.
    const caretEnd = async text => {
      const key = await leafKey(text);
      await page.evaluate(key => {
        const cs = window.__typedownMuya.contentState;
        document.getElementById(key).scrollIntoView({ block: 'center' });
        document.querySelector('#ag-editor-id').focus();
        const p = { key, offset: cs.getBlock(key).text.length };
        cs.cursor = { start: p, end: p, anchor: p, focus: p };
        cs.setCursor();
      }, key);
      await sleep(300);
    };
    for (const hide of [true, false]) {
      await settings({ hideDone: hide, hideDoneLabel: '{0} hidden · Show' });
      await load(longDoc);
      await sleep(800);
      const folds = await page.evaluate(() => document.querySelectorAll('.td-done-first').length);
      if (hide) check(folds >= 20, 'hide done: the runs folded', folds);
      const on = hide ? 'hide done on' : 'hide done off';
      await caretEnd('item 120 the moved one');
      await steady(`${on}: a numbered item Alt+Up past the folds, 12 presses`, 'ArrowUp', 12);
      await steady(`${on}: and Alt+Down back, 12 presses`, 'ArrowDown', 12);
      await caretEnd('para 10 ');
      await steady(`${on}: a long paragraph Alt+Down, 8 presses`, 'ArrowDown', 8);
      await steady(`${on}: and Alt+Up, 8 presses`, 'ArrowUp', 8);
      // Held down (the key's own repeat): the presses quick, then where it stopped measured as above.
      await caretEnd('item 120 the moved one');
      const y0 = await page.evaluate(() => document.scrollingElement.scrollTop);
      await page.keyboard.down('Alt');
      for (let i = 0; i < 25; i++) { await page.keyboard.press('ArrowUp'); await sleep(30) }
      await page.keyboard.up('Alt');
      await sleep(400);
      const held = await page.evaluate(() => { const s = getSelection(); const r = s.getRangeAt(0).getBoundingClientRect(); return { top: r.top, bottom: r.bottom, h: innerHeight, y: document.scrollingElement.scrollTop } });
      check(held.top >= 0 && held.bottom <= held.h, `${on}: Alt+Up held 25 times, the caret in the window`, held);
      const heldText = await flush();
      const order = heldText.split('\n').filter(l => /^\d+\. /.test(l));
      check(order.length === 160 && heldText.includes('item 120 the moved one'), `${on}: the list whole after the held key`, order.length);
      check(Math.abs(held.y - y0) < 3000, `${on}: the page scrolled only as the item went up`, { y0, y: held.y });
      await steady(`${on}: after the held key, Alt+Down 3 presses`, 'ArrowDown', 3);
    }
    await settings({ hideDone: false });

    // Review mode with revisions shown: Alt+Down is next revision, nothing moves.
    console.log('review mode');
    const base = '# Title\n\nThe cat sat.\n\nSecond paragraph.\n\nThird paragraph.\n';
    await page.evaluate(text => {
      delete window.__last.FileLoaded;
      window.__deliver('LoadFile', { text, loadId: 50, basePath: '/tmp', review: { on: true, baseline: text, revisions: [], labels: { accept: 'Accept', reject: 'Reject' } } });
    }, base);
    await page.waitForFunction(() => window.__last.FileLoaded?.loadId === 50, { timeout: 60000 });
    await sleep(500);
    await caretAt('Third', 5);
    await page.keyboard.type(' More');
    await sleep(400);
    const typed = await flush();
    await caretAt('Title', 1);
    await chord(['Alt'], 'ArrowDown');
    await sleep(300);
    const afterReview = await flush();
    const at = await page.evaluate(() => { const cs = window.__typedownMuya.contentState; return cs.getBlock(cs.cursor.start.key)?.text });
    check(afterReview === typed, 'review mode: Alt+Down moves no block', afterReview);
    check(typeof at === 'string' && at.startsWith('Third'), 'review mode: Alt+Down went to the revision', at);
    await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'off' }));

    check(errors.length === 0, 'no page errors', errors);
  } catch (e) {
    console.log(e);
    failures.push(String(e));
  }
  await close();
  console.log(failures.length ? `move-blocks-check: ${failures.length} FAILED` : 'move-blocks-check: all passed');
  process.exit(failures.length ? 1 : 0);
})();

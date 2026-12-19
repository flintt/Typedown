// Find in a big code block (the performance review's P27) and Replace one (P4), in the visual editor. The search's marks
// in a code block were put back into Prism's highlighting one at a time, each a walk of the whole block from its top: a
// word 1000 times in one code block took 11 s to show, 3000 times did not finish in two minutes. Replace one drew the
// whole document again (100k characters: about half a second).
//  - a code block of N lines (300, 1000, 3000), the word once on each: the search shows within its budget, with N marks
//    in the block, one of them the chosen one, each holding the word, the block's text unchanged and still highlighted;
//  - Find next: the chosen mark is the second; Replace one: the word replaced there only, one mark fewer;
//  - a 100k-character document of paragraphs: Replace one replaces one match and does not draw the whole document.
//
//   node find-code-check.js [--sizes 300,1000,3000]
const { openEditor } = require('./harness');

const args = process.argv.slice(2);
const SIZES = (args.includes('--sizes') ? args[args.indexOf('--sizes') + 1] : '300,1000,3000').split(',').map(Number);
// The search's budget (ms, to two frames after the marks are in) by size; before the fix (the review): 418 ms, 11.4 s, >120 s.
const BUDGET = { 300: 1000, 1000: 1500, 3000: 3000 };
const sleep = ms => new Promise(r => setTimeout(r, ms));
const WORD = 'needle';
const codeLines = n => Array.from({ length: n }, (_, i) => `const v${i} = compute("${i}") + ${WORD}; // line ${i} <ok> & done`);
const codeDoc = n => 'First paragraph.\n\n```js\n' + codeLines(n).join('\n') + '\n```\n\nLast paragraph.\n';
const paragraphs = chars => { const out = []; let len = 0; for (let i = 0; len < chars; i++) { const p = `Paragraph ${i} with **bold** and a [link](https://example.com/${i}), ${i % 7 === 0 ? WORD + ' ' : ''}some more words to fill the line.`; out.push(p); len += p.length + 2; } return out.join('\n\n') + '\n'; };
const opt = { isCaseSensitive: false, isWholeWord: false, isRegexp: false, selectHighlight: true, highlightIndex: -1, selection: {} };

(async () => {
  const { page, errors, mode, load, flush, close } = await openEditor();
  const failures = [];
  const check = (ok, what, seen) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${ok || seen === undefined ? '' : ': ' + seen}`); if (!ok) failures.push(what); };
  // A promise given `ms`: a page that does not answer must not hold the rest up.
  const within = (promise, ms, what) => { let t; promise.catch(() => { }); return Promise.race([promise, new Promise((_, no) => { t = setTimeout(() => no(new Error(`${what}: not done in ${ms / 1000} s`)), ms); })]).finally(() => clearTimeout(t)); };
  const frames = () => page.evaluate(() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(r, 0)))));
  try {
    await page.setViewport({ width: 1200, height: 900 });
    await mode(false, false);
    // Full drawings of the document counted (ContentState.render).
    const countRenders = () => page.evaluate(() => {
      const cs = window.__typedownMuya.contentState;
      if (!cs.render.__counted) { const f = cs.render; cs.render = function (...a) { window.__renders = (window.__renders || 0) + 1; return f.apply(this, a); }; cs.render.__counted = true; }
      window.__renders = 0;
    });
    const search = async (value, limit) => {
      const t = await within(page.evaluate(async ({ value, opt }) => {
        const started = performance.now();
        window.__deliver('Search', { value, opt });
        const held = () => window.__typedownMuya.contentState.searchMatches;
        while (held()?.value !== value) await new Promise(r => setTimeout(r, 0));
        await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(r, 0))));
        return performance.now() - started;
      }, { value, opt }), limit, 'the search');
      return Math.round(t);
    };
    const marks = () => page.evaluate(() => {
      const pre = document.querySelector('#ag-editor-id pre.ag-code-block, #ag-editor-id figure pre, #ag-editor-id pre');
      const code = pre && pre.querySelector('code');
      const all = pre ? [...pre.querySelectorAll('.ag-selection, .ag-highlight')] : [];
      const chosen = all.filter(m => m.classList.contains('ag-highlight'));
      return {
        n: all.length, chosen: chosen.length, chosenAt: chosen.length ? all.indexOf(chosen[0]) : -1,
        words: [...new Set(all.map(m => m.textContent))], text: code ? code.textContent : null,
        tokens: code ? code.querySelectorAll('.token').length : 0, lineEnd: code ? code.querySelectorAll('.ag-line-end').length : 0,
      };
    });

    for (const n of SIZES) {
      console.log(`a code block of ${n} lines, "${WORD}" on each`);
      await load(codeDoc(n));
      await sleep(800);
      await page.evaluate(() => window.__deliver('SearchOpenChange', { open: 2 }));
      await sleep(300);
      let ms = null;
      try { ms = await search(WORD, 60000); } catch (e) { check(false, 'the search finishes', e.message); }
      if (ms == null) { await page.close().catch(() => { }); break; }
      console.log(`    search to the frame after: ${ms} ms`);
      check(ms <= (BUDGET[n] || 3000), `within ${BUDGET[n] || 3000} ms`, `${ms} ms`);
      const m = await marks();
      check(m.n === n, `${n} marks in the block`, m.n);
      check(m.chosen === 1 && m.chosenAt === 0, 'one chosen, the first', JSON.stringify({ chosen: m.chosen, at: m.chosenAt }));
      check(m.words.length === 1 && m.words[0] === WORD, 'each mark holds the word', JSON.stringify(m.words.slice(0, 3)));
      check(m.text != null && m.text.replace(/\n$/, '') === codeLines(n).join('\n'), 'the block\'s text unchanged', m.text && JSON.stringify(m.text.slice(-60)));
      check(m.tokens > n, 'still highlighted (Prism\'s tokens)', m.tokens);
      check(m.lineEnd === (m.text?.endsWith('\n') ? 1 : 0), 'a last line end marked, once', `${m.lineEnd}, ends with a line end: ${m.text?.endsWith('\n')}`);
      // Find next.
      const t0 = Date.now();
      await page.evaluate(() => window.__deliver('Find', { action: 'next' }));
      await frames();
      const next = await marks();
      console.log(`    Find next: ${Date.now() - t0} ms`);
      check(next.chosen === 1 && next.chosenAt === 1, 'Find next: the second chosen', JSON.stringify({ chosen: next.chosen, at: next.chosenAt }));
      // Replace one (the chosen, the second).
      await countRenders();
      const t1 = Date.now();
      await page.evaluate(() => window.__deliver('Replace', { value: 'pin', opt: { isSingle: true } }));
      await frames();
      console.log(`    Replace one: ${Date.now() - t1} ms`);
      const after = await marks();
      const text = await flush();
      const lines = text.split('\n').filter(l => l.startsWith('const v'));
      check(lines.filter(l => l.includes('pin')).length === 1 && lines[1].includes('pin') && text.split(WORD).length - 1 === n - 1, 'Replace one: the second line\'s word replaced, the rest kept', lines.slice(0, 3).join(' / '));
      check(after.n === n - 1 && after.chosen === 1, 'one mark fewer, one chosen', JSON.stringify({ n: after.n, chosen: after.chosen }));
      await page.evaluate(() => window.__deliver('SearchOpenChange', { open: 0 }));
      await sleep(300);
    }

    console.log('a 100k document of paragraphs: Replace one');
    const doc = paragraphs(100000);
    const total = doc.split(WORD).length - 1;
    await load(doc);
    await sleep(1000);
    await page.evaluate(() => { try { window.__typedownMuya?.completeRender?.(); } catch { } });
    await sleep(800);
    await page.evaluate(() => window.__deliver('SearchOpenChange', { open: 2 }));
    await search(WORD, 60000);
    await sleep(500);
    await countRenders();
    const t2 = await page.evaluate(async () => {
      const s = performance.now();
      window.__deliver('Replace', { value: 'pin', opt: { isSingle: true } });
      await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(r, 0))));
      return Math.round(performance.now() - s);
    });
    const renders = await page.evaluate(() => window.__renders);
    console.log(`    Replace one: ${t2} ms to the frame after, whole-document drawings ${renders}`);
    const text = await flush();
    check(text.split(WORD).length - 1 === total - 1 && text.split('pin').length - 1 === 1 && text.indexOf('pin') === doc.indexOf(WORD), 'the first match replaced, the rest kept', `${text.split(WORD).length - 1} of ${total} left`);
    check(renders === 0, 'not the whole document drawn again', renders);
    const shown = await page.evaluate(() => ({ marks: document.querySelectorAll('#ag-editor-id .ag-selection, #ag-editor-id .ag-highlight').length, pin: [...document.querySelectorAll('#ag-editor-id p')].filter(p => p.textContent.includes('pin')).length }));
    check(shown.pin === 1, 'the replaced paragraph shows its new text', shown.pin);
    check(shown.marks === total - 1, 'the marks of the rest shown', `${shown.marks} of ${total - 1}`);
    check(!errors.length, 'no page errors', errors.slice(0, 3).join(' | '));
  } finally {
    await close();
  }
  console.log(failures.length ? `FAILED ${failures.length}: ${failures.join('; ')}` : 'ALL PASSED');
  process.exit(failures.length ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });

// The find bar's "In selection only" (the user, 2026-12-22: several places edited at once, the range kept in hand), in
// source mode and in the visual editor. The host's messages as the bar sends them: SearchScope (the range taken from the
// selection), Search, Find, Replace. In each mode:
//  - the page says it holds a range (SearchScopeState), and draws it (source mode: a mark; visual: a page highlight);
//  - the matches counted are those inside it only, Find steps through those only;
//  - Replace All replaces inside it only, as one change to the host (one MarkdownChange: one undo step), the text outside
//    as it was, and the range then holds the text replaced (its end moved with it: the new word found there, all of it);
//  - Replace one inside it; turning it off finds every match again; with nothing selected it does not come on.
// The visual editor's range runs over a paragraph, a list and a table's cells; a bold word stays bold when replaced.
const { openEditor } = require('./harness');

const sleep = ms => new Promise(r => setTimeout(r, ms));
const opt = { searchIsCaseSensitive: false, searchIsWholeWord: false, searchIsRegexp: false };

(async () => {
  const { page, errors, mode, load, close } = await openEditor();
  const failures = [];
  const check = (ok, what, seen) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${ok || seen === undefined ? '' : ': ' + JSON.stringify(seen)}`); if (!ok) failures.push(what); };
  const deliver = (name, args) => page.evaluate((name, args) => window.__deliver(name, args), name, args);
  const changes = () => page.evaluate(() => window.__count.MarkdownChange || 0);
  const lastText = () => page.evaluate(() => window.__last.MarkdownChange?.text);
  const scopeState = () => page.evaluate(() => window.__last.SearchScopeState?.on);
  const frames = () => page.evaluate(() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(r, 0)))));
  try {
    // ---- Source mode ----
    console.log('source mode');
    const source = 'alpha foo\nfoo one\nfoo two\nfoo three\nfoo four\n';
    await mode(true, false);
    await load(source);
    await sleep(300);
    const cm = 'document.querySelector(".CodeMirror").CodeMirror';
    const cmCount = () => page.evaluate(`${cm}.getAllMarks().filter(m => m.className === 'ag-highlight' || m.className === 'ag-selection').length`);
    await deliver('SearchOpenChange', { open: 2 });
    // Lines 2 and 3 selected ("foo one", "foo two"), the bar opened on them.
    await page.evaluate(`${cm}.focus(); ${cm}.setSelection({ line: 1, ch: 0 }, { line: 2, ch: 7 })`);
    await deliver('SearchScope', { on: true, fresh: true });
    check(await scopeState() === true, 'the page holds the range');
    check(await page.evaluate(`${cm}.getAllMarks().some(m => m.className === 'tl-find-scope')`) && await page.evaluate(() => !!document.querySelector('.CodeMirror .tl-find-scope')), 'the range drawn (a mark)');
    await deliver('Search', { value: 'foo', opt: { ...opt, selection: { anchor: { line: 1, ch: 0 }, head: { line: 2, ch: 7 } } } });
    await frames();
    check(await cmCount() === 2, 'two matches inside, not five', await cmCount());
    check(await page.evaluate(() => window.__last.FindState?.total) === 2, 'the bar told 2', await page.evaluate(() => window.__last.FindState));
    await deliver('Find', { action: 'next' });
    await deliver('Find', { action: 'next' });
    const at = await page.evaluate(`${cm}.getCursor('from').line`);
    check(at === 1 || at === 2, 'Find steps only through the range', at);
    const before = await changes();
    await deliver('Replace', { searchValue: 'foo', value: 'barbaz', opt: { ...opt, isSingle: false } });
    await frames();
    const text = await page.evaluate(`${cm}.getValue()`);
    check(text === 'alpha foo\nbarbaz one\nbarbaz two\nfoo three\nfoo four\n', 'Replace All: inside the range only', text);
    await sleep(100);
    check(await changes() - before === 1, 'one change to the host', await changes() - before);
    check(await lastText() === text, 'the host has that text');
    const mark = await page.evaluate(`(() => { const m = ${cm}.getAllMarks().find(m => m.className === 'tl-find-scope'); const r = m && m.find(); return r ? ${cm}.getRange(r.from, r.to) : null })()`);
    check(mark === 'barbaz one\nbarbaz two', 'the range holds the replaced text, its end moved with it', mark);
    await deliver('Search', { value: 'barbaz', opt: { ...opt, selection: { anchor: { line: 1, ch: 0 }, head: { line: 1, ch: 0 } } } });
    await frames();
    check(await cmCount() === 2, 'the new word found twice in the range', await cmCount());
    const before1 = await changes();
    await deliver('Replace', { searchValue: 'barbaz', value: 'q', opt: { ...opt, isSingle: true } });
    await frames();
    const text1 = await page.evaluate(`${cm}.getValue()`);
    check(text1 === 'alpha foo\nq one\nbarbaz two\nfoo three\nfoo four\n', 'Replace one inside the range', text1);
    check(await changes() - before1 === 1, 'one change', await changes() - before1);
    await deliver('SearchScope', { on: false, fresh: false });
    check(await scopeState() === false, 'turned off: the page holds none');
    await deliver('Search', { value: 'foo', opt: { ...opt, selection: { anchor: { line: 0, ch: 0 }, head: { line: 0, ch: 0 } } } });
    await frames();
    check(await cmCount() === 3, 'turned off: every match again', await cmCount());
    // Nothing selected and none opened on: it does not come on.
    await deliver('SearchOpenChange', { open: 0 });
    await page.evaluate(`${cm}.setCursor({ line: 0, ch: 0 })`);
    await deliver('SearchOpenChange', { open: 2 });
    await deliver('SearchScope', { on: true, fresh: true });
    check(await scopeState() === false, 'nothing selected: it stays off');
    await deliver('SearchOpenChange', { open: 0 });

    // ---- The visual editor ----
    console.log('visual editor');
    await mode(false, false);
    const visual = 'foo para one\n\n- foo item\n- foo item2\n\n| a | b |\n| --- | --- |\n| foo | **foo** |\n\nfoo outside\n';
    await load(visual);
    await sleep(600);
    // The leaf block holding a text, and a selection set in the model and on the page.
    const leafKey = text => page.evaluate(text => {
      const out = [];
      const walk = bs => bs.forEach(b => { if (typeof b.text === 'string' && b.text.includes(text) && !b.children.length) out.push(b.key); if (b.children?.length) walk(b.children) });
      walk(window.__typedownMuya.contentState.blocks);
      return out[0] || null;
    }, text);
    const first = await leafKey('foo para one');
    const lastCell = await leafKey('**foo**');
    check(!!first && !!lastCell, 'the blocks found', { first, lastCell });
    await deliver('SearchOpenChange', { open: 2 });
    await page.evaluate(({ first, lastCell }) => {
      const cs = window.__typedownMuya.contentState;
      const start = { key: first, offset: 0 }, end = { key: lastCell, offset: 7 };
      cs.cursor = { start, end, anchor: start, focus: end };
      document.querySelector('#ag-editor-id').focus();
      cs.setCursor();
    }, { first, lastCell });
    await sleep(200);
    await deliver('SearchScope', { on: true, fresh: true });
    check(await scopeState() === true, 'the page holds the range (over a paragraph, a list and a table)');
    await frames();
    check(await page.evaluate(() => window.__typedownHighlightCount('tl-find-scope')) === 1, 'the range drawn (a page highlight)', await page.evaluate(() => window.__typedownHighlightCount('tl-find-scope')));
    const vsearch = async value => {
      await deliver('Search', { value, opt: { ...opt, selection: {} } });
      await page.waitForFunction(v => window.__typedownMuya.contentState.searchMatches.value === v, { timeout: 5000 }, value);
      await frames();
      return page.evaluate(() => window.__typedownMuya.contentState.searchMatches.matches.length);
    };
    check(await vsearch('foo') === 5, 'five matches inside, not six', await page.evaluate(() => window.__typedownMuya.contentState.searchMatches.matches.length));
    for (let i = 0; i < 5; i++) await deliver('Find', { action: 'next' });
    const keys = await page.evaluate(() => window.__typedownMuya.contentState.searchMatches.matches.map(m => m.key));
    const outside = await leafKey('foo outside');
    check(!keys.includes(outside), 'none in the paragraph after the range');
    const vbefore = await changes();
    await deliver('Replace', { searchValue: 'foo', value: 'quux', opt: { ...opt, isSingle: false } });
    await sleep(300);
    const vtext = await lastText();
    check(vtext === 'quux para one\n\n- quux item\n- quux item2\n\n| a | b |\n| --- | --- |\n| quux | **quux** |\n\nfoo outside\n', 'Replace All: inside the range only, the bold word still bold', vtext);
    check(await changes() - vbefore === 1, 'one change to the host', await changes() - vbefore);
    await frames();
    check(await page.evaluate(() => window.__typedownHighlightCount('tl-find-scope')) === 1, 'the range still drawn after the document was drawn again');
    const scope = await page.evaluate(() => { const s = window.__typedownMuya.contentState.findScope; return s && { start: s.start.offset, end: s.end.offset } });
    check(scope && scope.start === 0 && scope.end === 8, 'its end moved with the text (**quux**: 8)', scope);
    check(await vsearch('quux') === 5, 'the new word found five times in the range', await page.evaluate(() => window.__typedownMuya.contentState.searchMatches.matches.length));
    check(await vsearch('outside') === 0, 'nothing after the range');
    // The reader types before the range's end, in its last block: the end moves on with the text.
    await vsearch('quux');
    const vb1 = await changes();
    await deliver('Replace', { searchValue: 'quux', value: 'z', opt: { ...opt, isSingle: true } });
    await sleep(300);
    check(await changes() - vb1 === 1, 'Replace one: one change', await changes() - vb1);
    check((await lastText()).startsWith('z para one'), 'Replace one: the first match in the range', (await lastText()).slice(0, 20));
    await deliver('SearchScope', { on: false, fresh: false });
    check(await scopeState() === false, 'turned off: the page holds none');
    await frames();
    check(await page.evaluate(() => window.__typedownHighlightCount('tl-find-scope')) === 0, 'turned off: nothing drawn');
    await deliver('SearchOpenChange', { open: 0 });
    check(errors.length === 0, 'no page errors', errors);
  } catch (e) {
    console.log(e);
    failures.push(String(e));
  }
  await close();
  console.log(failures.length ? `find-scope-check: ${failures.length} FAILED` : 'find-scope-check: all passed');
  process.exit(failures.length ? 1 : 0);
})();

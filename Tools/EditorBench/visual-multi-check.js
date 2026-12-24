// Ctrl+D in the visual editor (components/Muya/multiSelect.ts; the user, 2026-12-22), with real key presses on the page:
//  - Ctrl+D with the caret in a word selects it; each Ctrl+D more adds the next place with the same word (whole words: not
//    "alphabet"), the others drawn as selected; Ctrl+Shift+D lets the one added last go and takes the next instead;
//  - a word typed goes into every place, a bold one stays bold; each report has every place changed, and is told as
//    letters typed after a selection (the host's undo makes those one step: one Ctrl+Z, E2E MV01); Esc ends it;
//  - an input method's word (CDP's Input.imeSetComposition, then insertText) put together in the place the caret is in,
//    the others get it once it is done;
//  - with the find bar's "In selection only" range, only the places inside it are added;
//  - source mode: Ctrl+Shift+D skips there too (CodeMirror's skipAndSelectNextOccurrence).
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
    await sleep(120);
  };
  const places = () => page.evaluate(() => window.__typedownMulti.places());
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
  // Every MarkdownChange the page sends from now on (the harness keeps the last one only).
  const recordChanges = () => page.evaluate(() => {
    window.__changes = [];
    if (window.__changesHooked) return;
    window.__changesHooked = true;
    const post = window.chrome.webview.postMessage;
    window.chrome.webview.postMessage = raw => { post(raw); const m = JSON.parse(raw); if (m.name === 'MarkdownChange') window.__changes.push(window.__last.MarkdownChange); };
  });
  try {
    await mode(false, false);
    const doc = 'alpha one **alpha** two\n\n- alpha item\n- beta alpha\n\nalphabet alpha end\n';
    await load(doc);
    await sleep(500);
    const first = await caretAt('alpha one', 2);
    await chord(['Control'], 'd');
    let ps = await places();
    check(ps.length === 1 && ps[0].key === first && ps[0].start === 0 && ps[0].end === 5, 'Ctrl+D: the word at the caret selected', ps);
    check(await page.evaluate(() => getSelection().toString()) === 'alpha', 'the page selects it', await page.evaluate(() => getSelection().toString()));
    await chord(['Control'], 'd');
    ps = await places();
    check(ps.length === 2 && ps[1].key === first && ps[1].start === 12 && ps[1].end === 17, 'Ctrl+D again: the bold one next (inside its marks)', ps);
    check(await page.evaluate(() => window.__typedownHighlightCount('tl-multi-select')) === 1, 'the other place drawn as selected');
    await chord(['Control'], 'd');
    ps = await places();
    const item = await leafKey('alpha item');
    check(ps.length === 3 && ps[2].key === item, 'a third: the list item', ps);
    await chord(['Control', 'Shift'], 'd');
    ps = await places();
    const beta = await leafKey('beta alpha');
    check(ps.length === 3 && ps[2].key === beta && ps[2].start === 5, 'Ctrl+Shift+D: the list item let go, the next one taken', ps);
    await chord(['Control'], 'd');
    ps = await places();
    const last = await leafKey('alphabet');
    check(ps.length === 4 && ps[3].key === last && ps[3].start === 9, 'Ctrl+D: not "alphabet" (a whole word), the one after it', ps);
    check(await page.evaluate(() => window.__typedownHighlightCount('tl-multi-select')) === 3, 'three others drawn as selected', await page.evaluate(() => window.__typedownHighlightCount('tl-multi-select')));
    // The host told the caret too, the last place selected (its line): told only the caret where Ctrl+D began, the host
    // made the first letter a step of its own (MV01, job 1365 on the Windows test PC).
    const told = await page.evaluate(() => window.__last.CursorChange?.cursor);
    check(told?.anchor?.line === 5 && told?.focus?.line === 5 && told.focus.ch - told.anchor.ch === 5, 'the host told the caret: the last place selected', told);
    await recordChanges();
    await page.keyboard.type('gamma', { delay: 30 });
    await sleep(300);
    const typed = await flush();
    check(typed === 'gamma one **gamma** two\n\n- alpha item\n- beta gamma\n\nalphabet gamma end\n', 'gamma typed into each place, the bold one still bold, the skipped one as it was', typed);
    const reports = await page.evaluate(() => window.__changes);
    // Each report: the four places alike (the letters typed so far), the skipped one still "alpha".
    check(reports.length === 5 && reports.every((r, i) => r.text === doc.replace(/\balpha\b/g, (w, at) => at === doc.indexOf('alpha item') ? w : 'gamma'.slice(0, i + 1))),
      'five reports, each with every place changed alike', reports.map(r => r.text.split('\n')[0]));
    // Letters typed, the caret not moved after the first (the Ctrl+D before it): the host's steps for typing over a
    // selection - a new step at the first letter, the rest in it.
    check(reports.every((r, i) => r.origin === 'user' && r.edit?.kind === 'insert' && (i === 0 || !r.edit?.moved)), 'each told as letters typed (one undo step for the host)', reports.map(r => [r.origin, r.edit]));
    check(!!await page.evaluate(() => window.__last.SelectionChange?.selectionText === 'alpha' || window.__count.SelectionChange > 0), 'the host told of the selection before (the step begins there)');
    await chord([], 'Escape');
    check((await places()).length === 0 && await page.evaluate(() => window.__typedownHighlightCount('tl-multi-select')) === 0, 'Esc: one place, nothing else drawn');
    await page.keyboard.type('X');
    await sleep(200);
    const after = await flush();
    check(after.split('gammaX').length === 2, 'typing after Esc goes into one place only', after);

    // Several places in one paragraph, the caret in the last: Backspace empties each, the word typed then goes into each,
    // the caret where it was (it went back by twice the places before it: the cursor's start and anchor are one object).
    console.log('one paragraph');
    await load('one cat two cat three cat\n');
    await sleep(400);
    await caretAt('one cat', 5);
    for (let i = 0; i < 3; i++) await chord(['Control'], 'd');
    check((await places()).length === 3, 'three places in one paragraph');
    await page.keyboard.press('Backspace');
    await sleep(150);
    check(await flush() === 'one  two  three \n', 'Backspace empties each', await flush());
    await page.keyboard.type('dog', { delay: 30 });
    await sleep(200);
    check(await flush() === 'one dog two dog three dog\n', 'a word typed after it goes into each', await flush());
    await chord([], 'Escape');

    // An input method: the word put together in the place the caret is in, every place given it once done.
    console.log('input method');
    await load(doc);
    await sleep(500);
    await caretAt('alpha one', 1);
    await chord(['Control'], 'd');
    await chord(['Control'], 'd');
    await chord(['Control'], 'd');
    check((await places()).length === 3, 'three places');
    const cdp = await page.target().createCDPSession();
    await cdp.send('Input.imeSetComposition', { text: 'zh', selectionStart: 2, selectionEnd: 2 });
    await sleep(100);
    await cdp.send('Input.imeSetComposition', { text: '中', selectionStart: 1, selectionEnd: 1 });
    await sleep(100);
    check((await places()).length === 3, 'while the word is put together the places stay');
    await cdp.send('Input.insertText', { text: '中文' });
    await sleep(300);
    const ime = await flush();
    check(ime === '中文 one **中文** two\n\n- 中文 item\n- beta alpha\n\nalphabet alpha end\n', 'the input method\'s word in all three', ime);
    await chord([], 'Escape');

    // In selection only: places outside the find bar's range are not added.
    console.log('with the find bar\'s range');
    await load(doc);
    await sleep(500);
    const scopeEnd = await leafKey('alpha item');
    await page.evaluate(({ first, scopeEnd }) => window.__typedownMuya.contentState.setFindScope({ start: { key: first, offset: 0 }, end: { key: scopeEnd, offset: 10 } }), { first: await leafKey('alpha one'), scopeEnd });
    await caretAt('alpha one', 1);
    for (let i = 0; i < 5; i++) await chord(['Control'], 'd');
    ps = await places();
    check(ps.length === 3 && ps.every(p => p.key !== beta && p.key !== last), 'only the three inside the range', ps);
    await chord([], 'Escape');
    await page.evaluate(() => window.__typedownMuya.contentState.setFindScope(null));

    // Source mode: Ctrl+Shift+D skips there too.
    console.log('source mode');
    await mode(true, false);
    await load('one\none\none\n');
    await sleep(300);
    await page.evaluate(() => { const cm = document.querySelector('.CodeMirror').CodeMirror; cm.focus(); cm.setCursor({ line: 0, ch: 1 }) });
    await chord(['Control'], 'd');
    await chord(['Control'], 'd');
    await chord(['Control', 'Shift'], 'd');
    const sels = await page.evaluate(() => document.querySelector('.CodeMirror').CodeMirror.listSelections().map(r => r.head.line));
    check(JSON.stringify(sels.sort()) === '[0,2]', 'Ctrl+Shift+D: the second let go, the third taken', sels);
    check(errors.length === 0, 'no page errors', errors);
  } catch (e) {
    console.log(e);
    failures.push(String(e));
  }
  await close();
  console.log(failures.length ? `visual-multi-check: ${failures.length} FAILED` : 'visual-multi-check: all passed');
  process.exit(failures.length ? 1 : 0);
})();

// Bold, italic, strikethrough and highlight show their markers only with the caret at one of them (the user's list,
// 2026-11-11, 9): a click in the middle of a bold word showed the ** on either side and the text moved under the
// pointer. With the caret in the middle the markers stay hidden; at the token's edge, between a marker and the text,
// or with a selection that takes in a marker they show - a selection of its text alone does not (2026-11-21).
// Inline code, superscript and subscript the same (the user, 2026-12-20, 76: a click in the middle of `code` showed
// its backticks and the text jumped); in a table cell a \| in code shows its backslash with the code's backticks, or
// with the caret at the escape itself. Typing, arrow keys, Backspace and a double click at and in a code span still do
// what they did. Each position placed by the model, then real clicks and keys.
// Links, reference links, HTML formatting tags (<u>) and autolinks the same (the user, 2026-12-21, 76's other cases: a
// click in the middle of a link's text showed its address and the line jumped 268 px): a link's opening marker is "[",
// its closing one everything from "]" to ")" - the caret before or right after "[", right before "]", anywhere in
// "](url "title")" or right after ")" shows the source, anywhere else in its text nothing. Every caret position through
// each, selections; then real clicks and keys at a link: a click in its text moves nothing, the arrow keys reach its
// address, Home/End and Shift+Home, typing in it and at its text's edges, Backspace and Delete at them, a double-clicked
// word, the menu's Edit link (the address chosen and shown), and its tooltip giving its address.
//
//   node inline-marks-edge-check.js
const { openEditor } = require('./harness');

const line = 'Start **bold word** then *italic word* and ~~struck word~~ and ==marked word== and `code word` and [link word](https://example.com/x) end.';
// Superscript and subscript are read only with the superSubScript option (off in the app; a Muya option).
const supLine = 'Start ^upperword^ and ~lowerword~ end.';
const linkDoc = 'Go [link word](https://example.com/some/path "The title") and [ref word][lbl] and <u>under word</u> and <https://example.org/auto> and [lbl] and [**in** it](https://example.com/b) and [far](https://example.com/a/very-long/path/that/goes/on/and/on/for/a/while/to/the/end.html) end.\n\n[lbl]: https://example.com/ref\n';
const keyDoc = 'Go [link word](https://example.com/some/path "The title") and <u>under word</u> end.\n';
const tipDoc = linkDoc;
const cellDoc = '| a | b |\n| --- | --- |\n| `left \\| right side` | 1 |\n';

(async () => {
  const { page, errors, mode, load, flush, pause, close } = await openEditor();
  const failures = [];
  const check = (ok, what, seen) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${seen === undefined ? '' : ': ' + seen}`); if (!ok) failures.push(what); };
  // The caret (or a selection) at offsets of the paragraph's text, drawn; then whether the markers of the token whose
  // text holds `word` are shown (not .ag-hide).
  const place = (start, end = start) => page.evaluate(({ start, end }) => {
    const state = window.__typedownMuya.contentState;
    const block = state.blocks[0].children[0];
    const a = { key: block.key, offset: start }, b = { key: block.key, offset: end };
    state.cursor = { start: a, end: b, anchor: a, focus: b };
    state.render();
  }, { start, end });
  const shown = tag => page.evaluate(tag => {
    const element = document.querySelector(`#ag-editor-id ${tag}.ag-inline-rule`) || document.querySelector(`#ag-editor-id ${tag}`);
    const markers = [element.previousElementSibling, element.nextElementSibling].filter(m => m && m.classList.contains('ag-remove'));
    return markers.length === 2 && markers.every(m => !m.classList.contains('ag-hide'));
  }, tag);
  // The markers on either side of the element `selector` (the first) shown - both, not .ag-hide; null when only one is.
  const sides = selector => page.evaluate(selector => {
    const element = document.querySelector(`#ag-editor-id ${selector}`);
    if (!element) return 'missing';
    const seen = [element.previousElementSibling, element.nextElementSibling].map(m => !!m && !m.classList.contains('ag-hide'));
    return seen[0] === seen[1] ? seen[0] : null;
  }, selector);

  const linkChecks = async () => {
    await load(linkDoc); await pause(400);
    const ln = linkDoc.split('\n')[0];
    for (const [what, selector, raw, open, close] of [
      ['link', 'a.ag-inline-rule:not(.ag-reference-link):not(.ag-auto-link)', '[link word](https://example.com/some/path "The title")', 1, '](https://example.com/some/path "The title")'.length],
      ['reference link', 'a.ag-reference-link', '[ref word][lbl]', 1, '][lbl]'.length],
      ['shortcut reference link', 'a.ag-reference-link', '[lbl]', 1, 1],
      ['<u>', 'u.ag-raw-html', '<u>under word</u>', 3, 4],
      ['autolink', 'a.ag-auto-link', '<https://example.org/auto>', 1, 1]]) {
      const s = what === 'shortcut reference link' ? ln.indexOf(' [lbl] ') + 1 : ln.indexOf(raw), e = s + raw.length;
      // The shortcut reference link is the second a.ag-reference-link: the full one placed far away, it is the only one.
      const sel = what === 'shortcut reference link' ? `${selector}[data-start="${s}"]` : selector;
      const wrong = [];
      for (let at = s - 1; at <= e + 1; at++) {
        await place(at); await pause(30);
        const want = (at >= s && at <= s + open) || (at >= e - close && at <= e);
        const got = await sides(sel);
        if (got !== want) wrong.push(`${at - s}:${got}`);
      }
      check(!wrong.length, `${what}: shown exactly with the caret before or right after its opening marker, or in or at its closing one (offsets from its start that were wrong)`, wrong.join(' '));
      const textStart = s + open, textEnd = e - close, middle = Math.floor((textStart + textEnd) / 2);
      for (const [range, want, about] of [
        [[middle - 1, middle + 1], false, 'a selection in its text leaves it hidden'],
        [[textStart, textEnd], false, 'its text selected exactly (a double click) leaves it hidden'],
        [[s, e], true, 'the whole of it selected shows it'],
        [[s, middle], true, 'a selection from before its opening marker shows it'],
        [[middle, e - close + 1], true, 'a selection into its closing marker shows it'],
        [[0, textStart + 1], true, 'a selection from the line\'s start into its text shows it (takes in its opening marker)'],
        [[0], false, 'the caret elsewhere hides it']]) {
        await place(...range); await pause(40);
        check((await sides(sel)) === want, `${what}: ${about}`);
      }
    }
    // A bold word in a link's text shows its own ** with the caret at them, the link's source still hidden.
    const b = ln.indexOf('**in**');
    await place(b + 2); await pause(40);
    check((await sides('a[data-raw^="[**in**"] strong')) === true && (await sides('a[data-raw^="[**in**"]')) === false, 'a bold word in a link\'s text: the caret at its ** shows them, not the link\'s source');
    await place(b + 3); await pause(40);
    check((await sides('a[data-raw^="[**in**"] strong')) === false, 'and the caret in the bold word\'s middle hides them');
    // Reading mode never shows it.
    await mode(false, true);
    check(await page.evaluate(() => [...document.querySelectorAll('#ag-editor-id .ag-gray')].length === 0), 'reading mode shows no source');
    await mode(false, false);
    // Real clicks and keys at a link, on a line short enough not to wrap (End and Home go to the line's ends on screen).
    const kLine = keyDoc.split('\n')[0];
    await load(keyDoc); await pause(400);
    const s = kLine.indexOf('[link word]');
    const raw = '[link word](https://example.com/some/path "The title")';
    const e = s + raw.length, closeFrom = s + '[link word'.length;
    const LINK = 'a.ag-inline-rule:not(.ag-reference-link):not(.ag-auto-link)';
    const caret = () => page.evaluate(() => { const c = window.__typedownMuya.contentState.cursor; return [c.start.offset, c.end.offset]; });
    const rectOf = sel => page.evaluate(sel => { const r = document.querySelector(`#ag-editor-id ${sel}`).getBoundingClientRect(); return { x: r.left, y: r.top, w: r.width, h: r.height }; }, sel);
    await place(0); await pause(150);
    const before = await rectOf(LINK), afterBefore = await rectOf('u.ag-raw-html');
    await page.mouse.click(before.x + before.w / 2, before.y + before.h / 2); await pause(250);
    const after = await rectOf(LINK), afterAfter = await rectOf('u.ag-raw-html');
    const clickedAt = await caret();
    check(clickedAt[0] > s + 1 && clickedAt[0] < closeFrom, 'a click in the middle of the link\'s text puts the caret there', JSON.stringify(clickedAt));
    check((await sides(LINK)) === false, 'and its source stays hidden');
    check(Math.abs(after.x - before.x) < 1 && Math.abs(after.w - before.w) < 1 && Math.abs(afterAfter.x - afterBefore.x) < 1 && Math.abs(afterAfter.y - afterBefore.y) < 1, 'and neither the link nor the text after it moves', `${before.x},${before.w},${afterBefore.x} -> ${after.x},${after.w},${afterAfter.x}`);
    // ArrowRight from before it through to after it, one place at a time, its source shown at the end of its text and in
    // its address; ArrowLeft back.
    await place(s - 1); await pause(120);
    const walked = [], shownAt = [];
    for (let i = 0; i < raw.length + 2; i++) { await page.keyboard.press('ArrowRight'); await pause(40); const at = (await caret())[0]; walked.push(at); if (await sides(LINK)) shownAt.push(at - s); }
    check(JSON.stringify(walked) === JSON.stringify(Array.from({ length: raw.length + 2 }, (_, i) => s + i)), 'ArrowRight from before the link goes through it, its address too, one place at a time', JSON.stringify(walked.map(w => w - s)));
    const wantShown = Array.from({ length: raw.length + 1 }, (_, i) => i).filter(i => i <= 1 || i >= closeFrom - s);
    check(JSON.stringify(shownAt) === JSON.stringify(wantShown), 'its source shown on the way exactly at its edges and in its address', JSON.stringify(shownAt));
    const back = [];
    for (let i = 0; i < raw.length + 1; i++) { await page.keyboard.press('ArrowLeft'); await pause(40); back.push((await caret())[0]); }
    check(back[back.length - 1] === s && back.every((at, i) => at === s + raw.length - i), 'ArrowLeft goes back through it the same way', JSON.stringify(back.map(w => w - s)));
    // Home, End and Shift+Home from the middle of its text.
    await place(s + 4); await pause(100);
    await page.keyboard.press('End'); await pause(120);
    check((await caret())[0] === kLine.length, 'End from the middle of its text goes to the line\'s end', JSON.stringify(await caret()));
    await place(s + 4); await pause(100);
    await page.keyboard.press('Home'); await pause(120);
    check((await caret())[0] === 0, 'Home goes to the line\'s start', JSON.stringify(await caret()));
    await place(s + 4); await pause(100);
    await page.keyboard.down('Shift'); await page.keyboard.press('Home'); await page.keyboard.up('Shift'); await pause(150);
    const homeSel = await page.evaluate(() => window.getSelection().toString());
    check(homeSel === kLine.slice(0, s) + '[lin' || homeSel === kLine.slice(0, s) + 'lin', 'Shift+Home selects from there to the line\'s start', JSON.stringify(homeSel));
    // Typing in the middle of its text and at both its text's edges.
    await place(s + 5); await pause(100);
    await page.keyboard.type('Z'); await pause(200);
    await place(s + 1); await pause(100);
    await page.keyboard.type('A'); await pause(200);
    await place(closeFrom + 2); await pause(100);
    await page.keyboard.type('B'); await pause(200);
    let text = await flush();
    check(text === keyDoc.replace('[link word]', '[AlinkZ wordB]'), 'typing in the middle of its text, right after "[" and right before "]" types into its text', JSON.stringify(text.slice(s, s + 20)));
    // Backspace right after "[" takes the "["; Delete right before "]" takes the "]" - as before (the source shown there).
    await load(keyDoc); await pause(400);
    await place(s + 1); await pause(120);
    await page.keyboard.press('Backspace'); await pause(250);
    text = await flush();
    check(text === keyDoc.slice(0, s) + keyDoc.slice(s + 1), 'Backspace right after its "[" takes the "["', JSON.stringify(text.slice(s - 2, s + 12)));
    await load(keyDoc); await pause(400);
    await place(closeFrom); await pause(120);
    await page.keyboard.press('Delete'); await pause(250);
    text = await flush();
    check(text === keyDoc.slice(0, closeFrom) + keyDoc.slice(closeFrom + 1), 'Delete right before its "]" takes the "]"', JSON.stringify(text.slice(s, s + 16)));
    await load(keyDoc); await pause(400);
    await place(e); await pause(120);
    await page.keyboard.press('Backspace'); await pause(250);
    text = await flush();
    check(text === keyDoc.slice(0, e - 1) + keyDoc.slice(e), 'Backspace right after its ")" takes the ")"', JSON.stringify(text.slice(e - 6, e + 4)));
    // A double click on a word in its text selects the word, its source hidden.
    await load(keyDoc); await pause(400);
    await place(0); await pause(150);
    const word = await page.evaluate(sel => { const a = document.querySelector(`#ag-editor-id ${sel}`); const t = a.firstChild.firstChild || a.firstChild; const at = t.textContent.indexOf('word'); const r = document.createRange(); r.setStart(t, at + 1); r.setEnd(t, at + 2); const b = r.getBoundingClientRect(); return { x: b.left + b.width / 2, y: b.top + b.height / 2 }; }, LINK);
    await page.mouse.click(word.x, word.y, { clickCount: 1 }); await page.mouse.click(word.x, word.y, { clickCount: 2 }); await pause(250);
    check((await page.evaluate(() => window.getSelection().toString())) === 'word', 'a double click on a word in its text selects that word', JSON.stringify(await page.evaluate(() => window.getSelection().toString())));
    check((await sides(LINK)) === false, 'and its source stays hidden');
    // The menu's Edit link (a real right-click on its text, then the host's ContextMenuAction): its address chosen and
    // shown; typing replaces the address.
    await place(0); await pause(150);
    const r = await rectOf(LINK);
    await page.mouse.click(r.x + r.w / 2, r.y + r.h / 2, { button: 'right' }); await pause(250);
    await page.evaluate(() => window.__deliver('ContextMenuAction', { action: 'editLink' })); await pause(250);
    const chosen = await caret();
    const addrFrom = s + raw.indexOf('https://'), addrTo = addrFrom + 'https://example.com/some/path'.length;
    check(chosen[0] === addrFrom && chosen[1] === addrTo, 'Edit link chooses its address', JSON.stringify(chosen.map(c => c - s)));
    check((await sides(LINK)) === true && (await page.evaluate(() => window.getSelection().toString())) === 'https://example.com/some/path', 'and its source shows, the address selected on screen', JSON.stringify(await page.evaluate(() => window.getSelection().toString())));
    await page.keyboard.type('https://example.org/new'); await pause(250);
    text = await flush();
    check(text === keyDoc.replace('https://example.com/some/path', 'https://example.org/new'), 'typing then replaces the address, the link\'s text kept', JSON.stringify(text.slice(s, s + 50)));
    // Hovering it: the tooltip says Ctrl+click opens it and where it goes; the autolink's address is its text already.
    await load(tipDoc); await pause(400);
    await place(0); await pause(150);
    const tip = async sel => {
      await page.mouse.move(5, 5); await pause(150);
      await page.evaluate(() => { delete window.__last.OpenToolTip; });
      const t = await rectOf(sel);
      await page.mouse.move(t.x + t.w / 2, t.y + t.h / 2); await pause(250);
      return page.evaluate(() => window.__last.OpenToolTip || null);
    };
    let seen = await tip(LINK);
    check(!!seen && seen.open && seen.tooltip === 'CtrlAndClickOpenLink' && seen.detail === 'https://example.com/some/path', 'hovering the link: its tooltip has its address', JSON.stringify(seen && { tooltip: seen.tooltip, detail: seen.detail }));
    seen = await tip('a.ag-reference-link');
    check(!!seen && seen.detail === 'https://example.com/ref', 'hovering the reference link: its tooltip has the label\'s address', JSON.stringify(seen && seen.detail));
    seen = await tip('a.ag-auto-link');
    check(!seen || !seen.detail, 'hovering the autolink: no address added (it is its text)', JSON.stringify(seen && seen.detail));
    seen = await tip('a[href*="very-long"]');
    check(!!seen && typeof seen.detail === 'string' && seen.detail.length === 60 && seen.detail.includes('\u2026') && seen.detail.startsWith('https://example.com/a/very-long') && seen.detail.endsWith('end.html'), 'a long address shortened in its middle', JSON.stringify(seen && seen.detail));
    await page.mouse.move(5, 5); await pause(150);
    check((await flush()) === tipDoc, 'the document is unchanged by the hovering');
    await load(line + '\n'); await pause(400);
  };

  try {
    await mode(false, false);
    await load(line + '\n');
    await pause(400);
    const kinds = [['strong', '**', 'bold word'], ['em', '*', 'italic word'], ['del', '~~', 'struck word'], ['mark', '==', 'marked word'], ['code', '`', 'code word'],
      ['sup', '^', 'upperword', supLine], ['sub', '~', 'lowerword', supLine]];
    let loaded = line;
    for (const [tag, open, word, text = line] of kinds) {
      if (text !== loaded) {
        await page.evaluate(() => { window.__typedownMuya.options.superSubScript = true; });
        await load(text + '\n'); await pause(400); loaded = text;
        check(await page.evaluate(() => !!document.querySelector('#ag-editor-id sup') && !!document.querySelector('#ag-editor-id sub')), 'superscript and subscript are drawn with the option on');
      }
      const tokenStart = text.indexOf(open + word);
      const textStart = tokenStart + open.length;
      const textEnd = textStart + word.length;
      const middle = textStart + 3;
      await place(middle); await pause(80);
      check(!(await shown(tag)), `${tag}: the caret in the middle of its text leaves the markers hidden`);
      await place(textStart); await pause(80);
      check(await shown(tag), `${tag}: the caret right after the opening marker shows them`);
      await place(textEnd); await pause(80);
      check(await shown(tag), `${tag}: the caret right before the closing marker shows them`);
      await place(tokenStart); await pause(80);
      check(await shown(tag), `${tag}: the caret right before the opening marker shows them`);
      // A selection shows them only when it takes in a marker (the user, 2026-11-21: part of a long struck paragraph
      // selected showed its markers far away, and the line moved; a double-clicked word too).
      await place(middle - 1, middle + 2); await pause(80);
      check(!(await shown(tag)), `${tag}: a selection in its text leaves them hidden`);
      await place(textStart, textEnd); await pause(80);
      check(!(await shown(tag)), `${tag}: its text selected exactly (a double click) leaves them hidden`);
      await place(tokenStart, textEnd + open.length); await pause(80);
      check(await shown(tag), `${tag}: a selection taking in the whole token, markers and all, shows them`);
      await place(tokenStart, textStart + 2); await pause(80);
      check(await shown(tag), `${tag}: a selection from before its opening marker shows them`);
      if (open.length > 1) {
        await place(tokenStart + 1, middle); await pause(80);
        check(await shown(tag), `${tag}: a selection with an end between its marker's characters shows them`);
      }
      await place(0); await pause(80);
      check(!(await shown(tag)), `${tag}: the caret elsewhere hides them`);
    }
    await page.evaluate(() => { window.__typedownMuya.options.superSubScript = false; });
    await load(line + '\n'); await pause(400);
    await linkChecks();

    // Real clicks and keys in and at a code span: a click in the middle does not move its text; typing right after the
    // opening backtick and right before the closing one types into the code; ArrowRight from before the span goes
    // through it one letter at a time; Backspace right after the span takes its closing backtick's place, not a
    // letter outside; a double click on a word in it selects that word.
    const codeRect = () => page.evaluate(() => { const r = document.querySelector('#ag-editor-id code').getBoundingClientRect(); return { x: r.left, y: r.top, w: r.width, h: r.height }; });
    const caret = () => page.evaluate(() => { const c = window.__typedownMuya.contentState.cursor; return [c.start.offset, c.end.offset]; });
    const codeStart = line.indexOf('`code word`');
    await place(0); await pause(150);
    const codeBefore = await codeRect();
    const following = () => page.evaluate(() => { const c = document.querySelector('#ag-editor-id code'); const r = document.createRange(); const t = c.nextElementSibling.nextElementSibling.firstChild; r.setStart(t, 1); r.setEnd(t, 2); return r.getBoundingClientRect().left; });
    const followingBefore = await following();
    await page.mouse.click(codeBefore.x + codeBefore.w / 2, codeBefore.y + codeBefore.h / 2);
    await pause(250);
    const codeAfter = await codeRect();
    check(!(await shown('code')), 'clicked in the middle of the code span: its backticks stay hidden', JSON.stringify(await caret()));
    check(Math.abs(codeAfter.x - codeBefore.x) < 1 && Math.abs((await following()) - followingBefore) < 1, 'and neither it nor the text after it moves', `${codeBefore.x} -> ${codeAfter.x}`);
    await place(codeStart + 1); await pause(120);
    await page.keyboard.type('X'); await pause(200);
    await place(codeStart + 1 + 'Xcode word'.length); await pause(120);
    await page.keyboard.type('Y'); await pause(200);
    const typed = await flush();
    check(typed === line.replace('`code word`', '`Xcode wordY`') + '\n', 'typing right after the opening backtick and right before the closing one types into the code', JSON.stringify(typed.slice(codeStart - 4, codeStart + 20)));
    await load(line + '\n'); await pause(400);
    await place(codeStart - 1); await pause(120);
    const walked = [];
    for (let i = 0; i < 14; i++) { await page.keyboard.press('ArrowRight'); await pause(60); walked.push((await caret())[0]); }
    const expected = Array.from({ length: 14 }, (_, i) => codeStart + i);
    check(JSON.stringify(walked) === JSON.stringify(expected), 'ArrowRight from before the code span goes through it one place at a time', JSON.stringify(walked));
    const codeEnd = codeStart + '`code word`'.length;
    await place(codeEnd); await pause(120);
    await page.keyboard.press('Backspace'); await pause(250);
    const backspaced = await flush();
    check(backspaced === line.replace('`code word`', '`code word') + '\n' || backspaced === line.replace('`code word`', '`code wor`') + '\n', 'Backspace right after the code span takes its closing backtick or its last letter, nothing outside', JSON.stringify(backspaced.slice(codeStart - 2, codeEnd + 4)));
    await load(line + '\n'); await pause(400);
    await place(0); await pause(150);
    const word = await page.evaluate(() => { const c = document.querySelector('#ag-editor-id code'); const r = document.createRange(); const t = c.firstChild.firstChild || c.firstChild; const at = t.textContent.indexOf('word'); r.setStart(t, at + 1); r.setEnd(t, at + 2); const b = r.getBoundingClientRect(); return { x: b.left + b.width / 2, y: b.top + b.height / 2 }; });
    await page.mouse.click(word.x, word.y, { clickCount: 1 }); await page.mouse.click(word.x, word.y, { clickCount: 2 }); await pause(250);
    const picked = await page.evaluate(() => window.getSelection().toString());
    check(picked === 'word', 'a double click on a word in the code span selects that word', JSON.stringify(picked));
    check(!(await shown('code')), 'and its backticks stay hidden');

    // A table cell: \| in code is the cell's pipe; its backslash shows with the code's backticks, or with the caret at
    // the escape itself (typing between a hidden \ and | would end the cell).
    await load(cellDoc); await pause(400);
    const cell = (offset, endOffset = offset, inCode = true) => page.evaluate(({ offset, endOffset, inCode }) => {
      const state = window.__typedownMuya.contentState;
      let span; (function walk(bs) { for (const b of bs) { if (b.functionType === 'cellContent' && b.text.includes('`') === inCode && b.text.trim() && !span) span = b; if (b.children) walk(b.children); } })(state.blocks);
      const a = { key: span.key, offset }, b = { key: span.key, offset: endOffset };
      state.cursor = { start: a, end: b, anchor: a, focus: b }; state.render();
    }, { offset, endOffset, inCode });
    const cellSeen = () => page.evaluate(() => {
      const c = document.querySelector('#ag-editor-id td code');
      const backticks = [c.previousElementSibling, c.nextElementSibling].every(m => m && !m.classList.contains('ag-hide'));
      const slash = c.querySelector('.ag-remove');
      return { backticks, slash: !!slash && !slash.classList.contains('ag-hide') };
    });
    const cellText = '`left \\| right side`';
    const slashAt = cellText.indexOf('\\');
    for (const [what, at, want] of [['the caret in the middle of the code, away from the escape', cellText.indexOf('side') + 1, { backticks: false, slash: false }],
      ['the caret right after the opening backtick', 1, { backticks: true, slash: true }],
      ['the caret right before the closing backtick', cellText.length - 1, { backticks: true, slash: true }],
      ['the caret right before the escape\'s backslash', slashAt, { backticks: false, slash: true }],
      ['the caret between the backslash and the pipe', slashAt + 1, { backticks: false, slash: true }],
      ['the caret elsewhere in the row', null, { backticks: false, slash: false }]]) {
      if (at === null) await cell(0, 0, false); else await cell(at);
      await pause(80);
      const seen = await cellSeen();
      check(JSON.stringify(seen) === JSON.stringify(want), `table cell code: ${what}`, JSON.stringify(seen));
    }
    check((await flush()) === cellDoc, 'the table is unchanged');
    await load(line + '\n'); await pause(400);

    // A real click in the middle of the bold word: the markers stay hidden and the word does not move.
    await place(0); await pause(150);
    const before = await page.evaluate(() => { const r = document.querySelector('#ag-editor-id strong').getBoundingClientRect(); return { x: r.left, y: r.top, w: r.width, h: r.height }; });
    await page.mouse.click(before.x + before.w / 2, before.y + before.h / 2);
    await pause(250);
    const after = await page.evaluate(() => { const r = document.querySelector('#ag-editor-id strong').getBoundingClientRect(); return { x: r.left }; });
    check(!(await shown('strong')), 'clicked in the middle of the bold word: its markers stay hidden');
    check(Math.abs(after.x - before.x) < 1, 'and the word does not move under the pointer', `${before.x} -> ${after.x}`);
    check((await flush()) === line + '\n', 'the document is unchanged');
    if (errors.length) failures.push(`page errors: ${errors.slice(0, 3).join(' | ')}`);
  } finally {
    await close();
  }
  console.log(failures.length ? `${failures.length} FAILED` : 'all passed');
  process.exit(failures.length ? 1 : 0);
})();

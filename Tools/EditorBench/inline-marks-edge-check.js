// Bold, italic, strikethrough and highlight show their markers only with the caret at one of them (the user's list,
// 2026-11-11, 9): a click in the middle of a bold word showed the ** on either side and the text moved under the
// pointer. With the caret in the middle the markers stay hidden; at the token's edge, between a marker and the text,
// or with a selection that takes in a marker they show - a selection of its text alone does not (2026-11-21).
// Inline code, superscript and subscript the same (the user, 2026-12-20, 76: a click in the middle of `code` showed
// its backticks and the text jumped); in a table cell a \| in code shows its backslash with the code's backticks, or
// with the caret at the escape itself. A link's markers are as before (shown with the caret anywhere in it). Typing,
// arrow keys, Backspace and a double click at and in a code span still do what they did. Each position placed by the
// model, then real clicks and keys.
//
//   node inline-marks-edge-check.js
const { openEditor } = require('./harness');

const line = 'Start **bold word** then *italic word* and ~~struck word~~ and ==marked word== and `code word` and [link word](https://example.com/x) end.';
// Superscript and subscript are read only with the superSubScript option (off in the app; a Muya option).
const supLine = 'Start ^upperword^ and ~lowerword~ end.';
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
    // A link: shown with the caret anywhere in it, as before (a click in its text goes to edit its hidden address).
    await place(line.indexOf('[link word]') + 4); await pause(80);
    const linkShown = await page.evaluate(() => { const a = document.querySelector('#ag-editor-id a.ag-inline-rule'); const m = a && a.previousElementSibling; return !!m && !m.classList.contains('ag-hide'); });
    check(linkShown, 'a link: the caret in its middle still shows its brackets');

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

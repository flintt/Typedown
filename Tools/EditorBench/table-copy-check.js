// Copy table as / Copy selected cells as (the user's no. 69, 2026-12-16): a table, or a part of it, as plain text, CSV
// and TSV, from the context menu - in the visual editor, reading mode and source mode. Real right-clicks; the page tells
// the host whether the click is in a table and how many cells are selected (ContextMenuTarget: table, tableCells), and
// the host's CopyTableAs puts the text on the clipboard (SetClipboard: no HTML, then the text).
//  - the whole table (nothing selected): links as their text, code as its text, an escaped pipe as a pipe, a <br> as a
//    line break (plain text, CSV) or a space (TSV), CSV quoted as RFC 4180 says;
//  - cells dragged across (visual): those cells only, as a rectangle;
//  - a text selection from one cell to another (visual and source): the rectangle the two cells span;
//  - a right-click outside a table: no table; in a code block holding a table's source (source mode): no table;
//  - the document is unchanged.
//
//   node table-copy-check.js
const { openEditor } = require('./harness');

const doc = [
  '# Tables',
  '',
  'Before the table.',
  '',
  '| Name | Note | Score |',
  '| :--- | :-: | ---: |',
  '| Ann | [site](https://a.com), "quoted" | `10` |',
  '| Bob \\| Jr | one<br>two | **7** |',
  '| 中文 | tab | 3 |',
  '',
  '```',
  '| x | y |',
  '| - | - |',
  '```',
  '',
  'After.',
  '',
].join('\n');

const WHOLE = {
  text: [
    'Name      Note            Score',
    '--------  --------------  -----',
    'Ann       site, "quoted"     10',
    'Bob | Jr       one            7',
    ' '.repeat(15) + 'two',
    '中文           tab            3',
  ].join('\n'),
  csv: 'Name,Note,Score\r\nAnn,"site, ""quoted""",10\r\nBob | Jr,"one\ntwo",7\r\n中文,tab,3',
  tsv: 'Name\tNote\tScore\nAnn\tsite, "quoted"\t10\nBob | Jr\tone two\t7\n中文\ttab\t3',
};
// The cells from Ann's Note to Bob's Score.
const PART = {
  text: 'site, "quoted"  10\n     one         7\n     two',
  csv: '"site, ""quoted""",10\r\n"one\ntwo",7',
  tsv: 'site, "quoted"\t10\none two\t7',
};

(async () => {
  const { page, errors, mode, load, flush, pause, close } = await openEditor();
  const failures = [];
  const check = (ok, what, seen) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${ok || seen === undefined ? '' : ': ' + seen}`); if (!ok) failures.push(what); };
  await page.evaluate(() => {
    window.__calls = [];
    window.__targets = [];
    const post = window.chrome.webview.postMessage;
    window.chrome.webview.postMessage = raw => {
      try {
        const m = JSON.parse(raw);
        if (m.type === 'invoke') window.__calls.push({ name: m.name, args: m.args });
        if (m.name === 'ContextMenuTarget') window.__targets.push(typeof m.args === 'string' ? JSON.parse(m.args) : m.args);
      } catch { }
      return post(raw);
    };
  });
  // The harness keeps each kind of message the page sends, put together again (window.__last).
  const lastTarget = () => page.evaluate(() => window.__last.ContextMenuTarget ?? null);
  const rightClickAt = async (x, y) => {
    await page.evaluate(() => { delete window.__last.ContextMenuTarget; });
    await page.mouse.click(x, y, { button: 'right' });
    await pause(200);
    return lastTarget();
  };
  const centre = selector => page.evaluate(s => {
    const e = document.querySelector(s);
    if (!e) return null;
    e.scrollIntoView({ block: 'center' });
    const r = e.getBoundingClientRect();
    return { x: r.left + Math.min(10, r.width / 2), y: r.top + r.height / 2 };
  }, selector);
  const rightClick = async selector => { const at = await centre(selector); return at ? rightClickAt(at.x, at.y) : null; };
  // What CopyTableAs put on the clipboard: the HTML emptied, then the text.
  const copy = async format => {
    await page.evaluate(f => { window.__calls.length = 0; window.__deliver('CopyTableAs', { format: f }); }, format);
    await pause(500);
    const calls = await page.evaluate(() => window.__calls.filter(c => c.name === 'SetClipboard' || c.name === 'CopyBlock').map(c => c.args));
    const text = calls.filter(a => a?.type === 'text/plain').map(a => a.data);
    const html = calls.filter(a => a?.type === 'text/html').map(a => a.data);
    return { text: text.length === 1 ? text[0] : JSON.stringify(text), htmlEmpty: html.every(h => !h), calls: calls.length };
  };
  const allFormats = async (label, expected) => {
    for (const format of ['text', 'csv', 'tsv']) {
      const got = await copy(format);
      check(got.text === expected[format], `${label}: ${format}`, JSON.stringify(got.text));
      check(got.htmlEmpty, `${label}: ${format} - text only, no HTML`);
    }
  };
  const cellOf = (row, column) => `#ag-editor-id figure[data-role="TABLE"] tr:nth-of-type(${row}) > :nth-child(${column})`;
  const allRows = `#ag-editor-id figure[data-role="TABLE"] table`;
  try {
    for (const reading of [false, true]) {
      const label = reading ? 'reading mode' : 'visual';
      await mode(false, reading);
      await load(doc);
      await pause(1500);
      check(!!(await page.$(allRows)), `${label}: the table is drawn`);

      const outside = await rightClick('#ag-editor-id p');
      check(outside && outside.table === false, `${label}: right-click on a paragraph - no table`, JSON.stringify(outside));
      const inCell = await rightClick(`#ag-editor-id figure[data-role="TABLE"] tbody tr:nth-of-type(1) td:nth-child(1)`);
      check(inCell && inCell.table === true && inCell.tableCells === 0, `${label}: right-click in a cell - table, no cells selected`, JSON.stringify(inCell));
      await allFormats(`${label}, whole table`, WHOLE);

      // A text selection from Ann's Note to Bob's Score: the rectangle.
      await page.evaluate(() => {
        const rows = document.querySelectorAll('#ag-editor-id figure[data-role="TABLE"] tbody tr');
        const a = rows[0].children[1].querySelector('.ag-cell-content') || rows[0].children[1];
        const b = rows[1].children[2].querySelector('.ag-cell-content') || rows[1].children[2];
        const range = document.createRange();
        range.setStart(a.firstChild || a, 0);
        range.setEnd(b, b.childNodes.length);
        const sel = window.getSelection();
        sel.removeAllRanges();
        sel.addRange(range);
        document.dispatchEvent(new Event('selectionchange'));
      });
      await pause(400);
      // Muya reads the selection on mouse and key events: a key that moves nothing makes it look.
      await page.keyboard.down('Shift'); await page.keyboard.up('Shift');
      await pause(300);
      const box = await page.evaluate(() => { const r = document.querySelectorAll('#ag-editor-id figure[data-role="TABLE"] tbody tr')[1].children[2].getBoundingClientRect(); return { x: r.left + 4, y: r.top + r.height / 2 }; });
      const selTarget = await rightClickAt(box.x, box.y);
      check(selTarget && selTarget.table === true && selTarget.tableCells === 4, `${label}: a selection from one cell to another - 4 cells selected`, JSON.stringify(selTarget));
      await allFormats(`${label}, a text selection over 2x2 cells`, PART);

      if (!reading) {
        // Cells dragged across (Muya's cell selection): Ann's Note to Bob's Score.
        await page.evaluate(() => window.getSelection().removeAllRanges());
        const from = await centre(cellOf(1, 2).replace('tr:nth-of-type(1)', 'tbody tr:nth-of-type(1)'));
        const to = await centre(cellOf(1, 3).replace('tr:nth-of-type(1)', 'tbody tr:nth-of-type(2)'));
        await page.mouse.move(from.x + 20, from.y);
        await page.mouse.down();
        await page.mouse.move((from.x + to.x) / 2, (from.y + to.y) / 2, { steps: 5 });
        await page.mouse.move(to.x + 10, to.y, { steps: 5 });
        await page.mouse.up();
        await pause(400);
        const selected = await page.evaluate(() => document.querySelectorAll('#ag-editor-id .ag-cell-selected').length);
        check(selected === 4, 'visual: four cells selected by dragging', selected);
        const highlighted = () => page.evaluate(() => [...document.querySelectorAll('#ag-editor-id .ag-cell-selected')].map(c => c.textContent.trim()).join('|'));
        const before = await highlighted();
        const dragTarget = await rightClickAt(to.x + 10, to.y);
        check(dragTarget && dragTarget.table === true && dragTarget.tableCells === 4, 'visual: right-click on the dragged cells - 4 cells selected', JSON.stringify(dragTarget));
        // The user's 69 follow-up (2026-12-17: "选择表格区域有高亮，但是单击右键后选择区域就消失"): the cells stay
        // highlighted while the menu is open - and after its item ran - so what is copied is what is seen.
        await pause(300);
        check((await highlighted()) === before, 'visual: the dragged cells still highlighted after the right-click', JSON.stringify({ before, after: await highlighted() }));
        await allFormats('visual, cells dragged across', PART);
        check((await highlighted()) === before, 'visual: the dragged cells still highlighted after copying', await highlighted());
        // A second right-click on them (the menu closed and opened again): the same cells.
        const again = await rightClickAt(from.x + 20, from.y);
        check(again && again.tableCells === 4 && (await highlighted()) === before, 'visual: a second right-click on the cells - still the 4 cells, still highlighted', JSON.stringify({ again, now: await highlighted() }));
        await allFormats('visual, cells dragged across, right-clicked again', PART);
        // A right-click on a cell outside them: the whole table, the highlight gone (as a left click there).
        const elsewhere = await centre(cellOf(1, 1).replace('tr:nth-of-type(1)', 'tbody tr:nth-of-type(3)'));
        const out = await rightClickAt(elsewhere.x, elsewhere.y);
        check(out && out.table === true && out.tableCells === 0, 'visual: a right-click on a cell outside the selected ones - the whole table', JSON.stringify(out));
        await page.mouse.click(10, 10);
        await pause(300);
      }
      check((await flush()) === doc, `${label}: the document is unchanged`);
    }

    // Source mode: the same, from the Markdown.
    await mode(true, false);
    await load(doc);
    await pause(1200);
    const lineBox = async (line, ch) => page.evaluate(({ line, ch }) => {
      const cm = document.querySelector('.CodeMirror').CodeMirror;
      cm.scrollIntoView({ line, ch }, 100);
      const c = cm.charCoords({ line, ch }, 'window');
      return { x: c.left + 1, y: (c.top + c.bottom) / 2 };
    }, { line, ch });
    let at = await lineBox(2, 3);
    let target = await rightClickAt(at.x, at.y);
    check(target && target.table === false, 'source: right-click on a paragraph - no table', JSON.stringify(target));
    at = await lineBox(11, 2);
    target = await rightClickAt(at.x, at.y);
    check(target && target.table === false, "source: right-click on a table's source in a code block - no table", JSON.stringify(target));
    at = await lineBox(6, 3);
    target = await rightClickAt(at.x, at.y);
    check(target && target.table === true && target.tableCells === 0, 'source: right-click in a table row - table, no cells selected', JSON.stringify(target));
    await allFormats('source, whole table', WHOLE);
    // A selection from Ann's Note to Bob's Score.
    await page.evaluate(() => {
      const cm = document.querySelector('.CodeMirror').CodeMirror;
      const l6 = cm.getLine(6), l7 = cm.getLine(7);
      cm.setSelection({ line: 6, ch: l6.indexOf('[site') + 1 }, { line: 7, ch: l7.indexOf('**7') + 2 });
    });
    await pause(200);
    at = await lineBox(7, (await page.evaluate(() => document.querySelector('.CodeMirror').CodeMirror.getLine(7).indexOf('**7'))) + 1);
    target = await rightClickAt(at.x, at.y);
    check(target && target.table === true && target.tableCells === 4, 'source: a selection from one cell to another - 4 cells selected', JSON.stringify(target));
    await allFormats('source, a selection over 2x2 cells', PART);
    check((await flush()) === doc, 'source: the document is unchanged');
    // A plain text file: never a table.
    await page.evaluate(() => window.__deliver('SettingsChanged', { plainTextShown: true }));
    await pause(800);
    at = await lineBox(6, 3);
    target = await rightClickAt(at.x, at.y);
    check(target && target.table === false, 'a plain text file: no table', JSON.stringify(target));
    await page.evaluate(() => window.__deliver('SettingsChanged', { plainTextShown: false }));

    check(errors.length === 0, 'no page errors', errors.join(' | '));
  } catch (e) {
    console.log('FAIL', e.stack || e);
    failures.push(String(e));
  } finally {
    await close();
  }
  console.log(failures.length ? `\n${failures.length} FAILED` : '\nall passed');
  process.exit(failures.length ? 1 : 0);
})();

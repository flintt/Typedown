// Tables through every way out of the editor (a reader's report, 2026-12-08: "many tables are not tables after the
// export" - the Word export with review mode's revisions kept; and what they copied showed two more defects). The
// document is fixtures/export-tables/current.md: nine tables - an empty first header cell, a long one (it has the fold
// button), cells with <br> and <br/>, circled digits and full-width punctuation, a table of empty rows, tables right
// after a bold line - and a table's source in a code block; baseline.md is what it was before it was revised.
// - loaded, switched to the source editor and back, and after a word typed in the heading: the source as it was, byte
//   for byte (after the typing: every other line);
// - the HTML and PDF export's page and the page rendered for Word and the phone (RenderXhtml): nine tables, every row
//   and cell, a cell's line breaks once each, no table's or heading's source in the text;
// - copied whole (Copy, Copy as Markdown), in the visual editor and in reading mode: nine tables in the Markdown and in
//   the HTML, no fold button's arrow, each <br> once;
// - in review mode against the baseline, rendered for Word with the revisions kept: the same nine tables with their
//   rows and columns (deleted rows are more rows), insertions and deletions in them, what is deleted there as deleted
//   text, nothing of the Markdown's source in the text, and with the deleted text out the page reads as the document;
//   without the revisions kept: the page as without review;
// - a table put in whole, a table deleted whole, a section written again: each alone.
const fs = require('fs');
const path = require('path');
const { openEditor, firstDifference } = require('./harness');

const fixture = name => fs.readFileSync(path.join(__dirname, 'fixtures/export-tables', name), 'utf8');
const current = fixture('current.md'), baseline = fixture('baseline.md');
const TABLES = 9;

(async () => {
  const { page, errors, mode, load, flush, pause, close } = await openEditor();
  let ok = true;
  const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${c || detail === undefined ? '' : ' - ' + (typeof detail === 'string' ? detail : JSON.stringify(detail))}`); ok = ok && !!c; };
  try {
    await page.setViewport({ width: 1200, height: 900 });
    await page.evaluate(() => {
      const post = window.chrome.webview.postMessage;
      window.chrome.webview.postMessage = raw => {
        const m = JSON.parse(raw);
        if (m.type === 'invoke' && m.name === 'ExportCallback') { window.__export = m.args; setTimeout(() => window.__deliver(m.id, { code: 0, data: true }), 0); return; }
        post(raw);
      };
    });

    // What a page (HTML) is, read in the browser: its tables' rows, its text outside code, its <br> in cells.
    const read = html => page.evaluate(html => {
      const body = new DOMParser().parseFromString(html, 'text/html').body;
      const tables = [...body.querySelectorAll('table')].map(t => [...t.querySelectorAll('tr')].map(tr => [...tr.children].map(c => c.textContent.trim())));
      const now = body.cloneNode(true);
      now.querySelectorAll('del[data-rev], [data-rev-para="del"]').forEach(e => e.remove());
      // (A table deleted whole is a table of nothing now.)
      const nowTables = [...now.querySelectorAll('table')].filter(t => t.textContent.trim()).map(t => [...t.querySelectorAll('tr')].map(tr => [...tr.children].map(c => c.textContent.trim())));
      const prose = body.cloneNode(true);
      prose.querySelectorAll('pre, code').forEach(e => e.remove());
      return {
        tables, nowTables, text: prose.textContent, words: now.textContent.replace(/\s+/g, ''), cellBreaks: body.querySelectorAll('td br, th br').length,
        ins: body.querySelectorAll('ins[data-rev]').length, del: body.querySelectorAll('del[data-rev]').length,
        insInCells: body.querySelectorAll('td ins[data-rev], th ins[data-rev]').length, delInCells: body.querySelectorAll('td del[data-rev], th del[data-rev]').length,
        deleted: [...body.querySelectorAll('del[data-rev], [data-rev-para="del"]')].map(e => e.textContent).join(' '),
      };
    }, html);
    // Nothing of the Markdown's source in a page's text: a row's pipes, a delimiter row, a heading's #, a bold's **,
    // review's marks.
    const sourceIn = text => (/\|/.exec(text) || /-{3,}/.exec(text) || /^#{1,6} /m.exec(text) || /\*\*/.exec(text) || /[\uE000-\uE005]/.exec(text) || [null])[0];
    const exported = async type => {
      await page.evaluate(type => { window.__export = null; window.__deliver('Export', { type, context: 1, basePath: 'C:\\tmp', title: 't', options: {} }); }, type);
      await page.waitForFunction(() => window.__export, { timeout: 30000 });
      return page.evaluate(() => { const a = window.__export; const o = Array.isArray(a) ? a[0] : a; return o.html || ('ERROR ' + o.error); });
    };
    const xhtml = async revisions => {
      await page.evaluate(revisions => { delete window.__last.RenderedXhtml; window.__deliver('RenderXhtml', { token: 7, diagramsAsPictures: true, mathAsTex: true, revisions }); }, revisions);
      await page.waitForFunction(() => window.__last.RenderedXhtml, { timeout: 30000 });
      return page.evaluate(() => window.__last.RenderedXhtml.xhtml || ('ERROR ' + window.__last.RenderedXhtml.error));
    };
    const inReview = async (text, base) => {
      await page.evaluate(({ text, base }) => {
        delete window.__last.FileLoaded;
        window.__loadId = (window.__loadId || 500) + 1;
        window.__deliver('LoadFile', { text, loadId: window.__loadId, basePath: '/tmp', review: { on: true, baseline: base, revisions: [], labels: { accept: 'Accept', reject: 'Reject' } } });
      }, { text, base });
      await page.waitForFunction(() => window.__last.FileLoaded?.loadId === window.__loadId, { timeout: 30000 });
      await pause(800);
      return page.evaluate(() => window.__typedownReview());
    };

    // --- The source stays as it is.
    await mode(false, false);
    const loaded = await load(current);
    check(loaded === current, 'loaded in the visual editor: the text as given', loaded === current ? '' : firstDifference(current, loaded));
    await pause(600);
    check(await page.evaluate(() => document.querySelectorAll('#ag-editor-id figure[data-role=TABLE]').length) === TABLES, `the editor shows ${TABLES} tables`);
    check(await page.evaluate(() => document.querySelectorAll('#ag-editor-id figure[data-role=TABLE] > .ag-block-fold').length) >= 1, 'the long table has its fold button');
    let text = await flush();
    check(text === current, 'flushed: the source byte for byte', text === current ? '' : firstDifference(current, text));
    await mode(true, false);
    await mode(false, false);
    text = await flush();
    check(text === current, 'to the source editor and back: the source byte for byte', text === current ? '' : firstDifference(current, text));

    // --- The exports' pages, without review.
    const plain = await read(await xhtml(false));
    const expectRows = plain.tables.map(t => t.length);
    check(plain.tables.length === TABLES, `rendered for Word and the phone: ${TABLES} tables`, plain.tables.length);
    check(JSON.stringify(expectRows) === JSON.stringify([4, 16, 3, 3, 3, 3, 4, 3, 2]), 'their rows', expectRows);
    check(plain.tables[0][0][0] === '' && plain.tables[0][0].length === 4, 'the table with the empty first header cell has its four columns', plain.tables[0][0]);
    check(plain.cellBreaks === 3, 'a cell\'s line breaks once each (three in the document)', plain.cellBreaks);
    check(sourceIn(plain.text) === null, 'nothing of the Markdown\'s source in its text', sourceIn(plain.text));
    check(plain.ins === 0 && plain.del === 0, 'no revisions in it');
    for (const type of ['html', 'pdf']) {
      const html = await exported(type);
      const got = await read(html);
      check(got.tables.length === TABLES && JSON.stringify(got.tables) === JSON.stringify(plain.tables), `the ${type.toUpperCase()} export's page: the same ${TABLES} tables, cell for cell`, got.tables.length);
      check(got.cellBreaks === 3 && !/[\u25B8\u25BE]/.test(html), `the ${type.toUpperCase()} export: a cell's line breaks once each, no fold button's arrow`, got.cellBreaks);
    }

    // --- Copied whole.
    const copied = async label => {
      const data = await page.evaluate(() => {
        const editor = document.querySelector('#ag-editor-id');
        const range = document.createRange();
        range.selectNodeContents(editor);
        const selection = getSelection();
        selection.removeAllRanges();
        selection.addRange(range);
        return window.__typedownMuya.contentState.getClipBoardData();
      });
      const md = data.text;
      const lines = md.split('\n');
      const starts = lines.filter((l, i) => l.startsWith('|') && (i === 0 || !lines[i - 1].startsWith('|'))).length;
      check(!/[\u25B8\u25BE]/.test(md) && !/[\u25B8\u25BE]/.test(data.html) && !/[\u25B8\u25BE]/.test(data.plainText || ''), `${label}: no fold button's arrow in what is copied (Markdown, HTML, plain text)`, { md: /[\u25B8\u25BE]/.test(md), html: /[\u25B8\u25BE]/.test(data.html), plain: /[\u25B8\u25BE]/.test(data.plainText || '') });
      check((md.match(/<br\s*\/?>/g) || []).length === 3 && !/<br\s*\/?>\s+<br/.test(md), `${label}: each <br> once in the Markdown`, md.match(/[^|\n]*<br[^|\n]*/g));
      // (The table's source in the code block is a tenth run of rows.)
      check(starts === TABLES + 1 && lines.filter(l => l.startsWith('|')).length === current.split('\n').filter(l => l.startsWith('|')).length, `${label}: every table's rows in the Markdown`, starts);
      const html = await read(data.html);
      check(html.tables.length === TABLES && JSON.stringify(html.tables) === JSON.stringify(plain.tables), `${label}: the HTML for Word has the ${TABLES} tables, cell for cell`, html.tables.length);
      check(html.cellBreaks === 3, `${label}: a cell's line breaks once each in the HTML`, html.cellBreaks);
    };
    await copied('copied in the visual editor');
    await mode(false, true);
    await copied('copied in reading mode');
    await mode(false, false);

    // --- A word typed in the heading: the tables' lines as they were.
    await page.click('#ag-editor-id h1');
    await page.keyboard.press('End');
    await page.keyboard.type(' typed');
    await pause(600);
    text = await flush();
    check(text.includes('# Bench record typed'), 'a word typed in the heading is in the text');
    const tableLines = t => t.split('\n').filter(l => l.startsWith('|')).join('\n');
    check(tableLines(text) === tableLines(current) && text.replace(' typed', '') === current, 'after it every other line is as it was, byte for byte', text.replace(' typed', '') === current ? '' : firstDifference(current, text.replace(' typed', '')));

    // --- Review mode against the baseline, rendered for Word.
    const review = await inReview(current, baseline);
    check(review.on && review.revisions.length > 20, 'in review against the baseline: revisions', review.revisions.length);
    const kept = await read(await xhtml(true));
    check(kept.nowTables.length === TABLES, `with the revisions kept: ${TABLES} tables`, kept.tables.length);
    check(kept.nowTables.every((t, i) => t[0].join('|') === plain.tables[i][0].join('|')), 'each with its header row as it is now', kept.nowTables.map(t => t[0].join('|')));
    check(kept.tables.every((t, i) => t.length >= plain.tables[i].length && t.every(r => r.length === plain.tables[i][0].length)), 'each with its columns, and its rows (deleted rows are more rows)', kept.tables.map(t => t.length));
    check(kept.words === plain.words, 'with the deleted text out, the page reads as the document', kept.words === plain.words ? '' : firstDifference(plain.words, kept.words));
    check(sourceIn(kept.text) === null, 'nothing of the Markdown\'s source in its text, deleted text included', sourceIn(kept.text));
    check(kept.ins > 10 && kept.del > 10 && kept.insInCells > 5 && kept.delInCells > 5, 'insertions and deletions, in the cells too', { ins: kept.ins, del: kept.del, insInCells: kept.insInCells, delInCells: kept.delInCells });
    check(['card-0002', 'old note to drop', 'Retired', 'spring', 'autumn'].every(w => kept.deleted.includes(w)), 'what was deleted (a row, a table, a section) is there as deleted text', kept.deleted.slice(0, 300));
    check(kept.cellBreaks === 3, 'a cell\'s line breaks once each', kept.cellBreaks);
    const without = await read(await xhtml(false));
    check(JSON.stringify(without.tables) === JSON.stringify(plain.tables) && without.ins === 0 && without.del === 0 && without.words === plain.words, 'without the revisions kept: the page as without review');

    // --- Each alone.
    const alone = async (label, base, now, test) => {
      await inReview(now, base);
      const before = await read(await xhtml(false));
      const got = await read(await xhtml(true));
      check(got.words === before.words && sourceIn(got.text) === null && got.nowTables.length === before.tables.length, `${label}: reads as the document, its tables tables, no source in the text`, { tables: got.tables.length, source: sourceIn(got.text) });
      check(test(got), `${label}: as told`, { tables: got.tables, ins: got.ins, del: got.del, deleted: got.deleted });
    };
    await alone('a table put in whole under a bold line', 'One.\n\nTwo.\n', 'One.\n\n**Bold line**\n\n|  | b |\n| --- | --- |\n| c<br>d | e |\n\nTwo.\n',
      got => got.tables.length === 1 && got.insInCells >= 3 && got.del === 0 && got.cellBreaks === 1);
    await alone('a table deleted whole between two', '| a | b |\n| --- | --- |\n| 1 | 2 |\n\nBetween.\n\n| gone | too |\n| --- | --- |\n| g1 | g2 |\n\n| y | z |\n| --- | --- |\n| 8 | 9 |\n', '| a | b |\n| --- | --- |\n| 1 | 2 |\n\nBetween.\n\n| y | z |\n| --- | --- |\n| 8 | 9 |\n',
      got => got.tables.length === 3 && got.delInCells === 4 && got.tables[1][1].join('|') === 'g1|g2' && got.ins === 0);
    await alone('a section written again', '# T\n\n### Old part\n\nOld words here.\n\n| Step | Tool |\n| --- | --- |\n| one | old |\n\n- old point\n\n## End\n', '# T\n\n### New part\n\n**Direction：first**\n\n| Step | Tool | Filter |\n| ---------- | ---------- | ---------- |\n| first | new | by id |\n\n1. keep the clock\n\n## End\n',
      got => got.nowTables.length === 1 && ['Old', 'words', 'one', 'old', 'point'].every(w => got.deleted.includes(w)) && got.ins > 0);
    await alone('rows deleted at a table\'s end and a column added', '| a | b |\n| --- | --- |\n| 1 | 2 |\n| 3 | 4 |\n| 5 | 6 |\n\nEnd.\n', '| a | b | c |\n| --- | --- | --- |\n| 1 | 2 | x |\n\nEnd.\n',
      got => got.tables.length === 1 && got.tables[0][0].length === 3 && got.deleted.includes('3') && got.deleted.includes('6'));

    check(errors.length === 0, 'no page errors', errors);
  } finally { await close(); }
  console.log(ok ? 'export-tables-check: PASS' : 'export-tables-check: FAIL');
  process.exit(ok ? 0 : 1);
})().catch(e => { console.error(e); process.exit(1); });

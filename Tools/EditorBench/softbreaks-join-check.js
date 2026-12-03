// The "join the lines of a paragraph" setting (Settings > Editor, `joinSoftBreaks`; markdown-linewrap's samples): with
// it, a single line ending inside a paragraph shows as a space in reading mode and in every export, as Markdown has it,
// and as nothing between two CJK characters; a hard break (two spaces, a backslash) and a list stay lines. Off, the
// default, the lines show as they are in the file - while editing, in reading mode and in the exports, where each is a
// <br> (a bare line ending would show as a space: the reader's lines were gone in every export, 2026-12-02). While
// editing the lines show either way. The text the editor hands back is the file's.
//
//   node softbreaks-join-check.js
const { openEditor } = require('./harness');

// [what, document, the first block's text in reading mode without the setting, and with it]
const samples = [
  ['a paragraph of three lines', 'Line one\nLine two\nLine three\n', 'Line one\nLine two\nLine three', 'Line one Line two Line three'],
  ['quoted lines', '> Line one\n> Line two\n> Line three\n', 'Line one\nLine two\nLine three', 'Line one Line two Line three'],
  // Hard breaks stay lines. Their marks (the two spaces, the backslash) are in the text shown either way, as before.
  ['lines ended with two spaces', 'Line one  \nLine two  \nLine three\n', 'Line one  \nLine two  \nLine three', 'Line one  \nLine two  \nLine three'],
  ['lines ended with a backslash', 'Line one\\\nLine two\n', 'Line one\\\nLine two', 'Line one\\\nLine two'],
  ['an escaped backslash at a line end', 'Line one\\\\\nLine two\n', 'Line one\\\\\nLine two', 'Line one\\\\ Line two'],
  ['a list', '- Line one\n- Line two\n', 'Line one', 'Line one'],
  ['Chinese lines', '第一行文字\n第二行文字\n', '第一行文字\n第二行文字', '第一行文字第二行文字'],
  ['Chinese then English', '中文一行\nEnglish line\n', '中文一行\nEnglish line', '中文一行 English line'],
  ['Korean lines', '첫째 줄\n둘째 줄\n', '첫째 줄\n둘째 줄', '첫째 줄 둘째 줄'],
];

// The exports: [what, a fragment of the export with the setting off, and with it] for exportDoc.
const exportDoc = 'Line one\nLine two\n\n第一行文字\n第二行文字\n\n> Quoted one\n> Quoted two\n\nHard one  \nHard two\n\n```\na\nb\n```\n';
const exported = [
  ['a paragraph', '<p>Line one<br>Line two</p>', '<p>Line one\nLine two</p>'],
  ['Chinese lines', '<p>第一行文字<br>第二行文字</p>', '<p>第一行文字第二行文字</p>'],
  ['quoted lines', '<p>Quoted one<br>Quoted two</p>', '<p>Quoted one\nQuoted two</p>'],
  ['a hard break', '<p>Hard one<br>Hard two</p>', '<p>Hard one<br>Hard two</p>'],
];

(async () => {
  const { page, errors, mode, flush, load, close } = await openEditor();
  const renderXhtml = async () => {
    await page.evaluate(() => { delete window.__last.RenderedXhtml; window.__deliver('RenderXhtml', { token: 1 }); });
    await page.waitForFunction(() => window.__last.RenderedXhtml, { timeout: 60000 });
    const { xhtml, error } = await page.evaluate(() => window.__last.RenderedXhtml);
    return error ? `error: ${error}` : xhtml;
  };
  const failures = [];
  const check = (ok, what) => { console.log(`${ok ? 'PASS' : 'FAIL'} ${what}`); if (!ok) failures.push(what); };
  const setting = async on => {
    await page.evaluate(on => window.__deliver('SettingsChanged', { joinSoftBreaks: on }), on);
    await new Promise(r => setTimeout(r, 300));
  };
  // The first block's text as the page shows it (innerText follows the CSS: a line ending shown as a space reads as one).
  const shown = async (md, readOnly) => {
    await mode(true, false);
    await load(md);
    await mode(false, readOnly);
    return page.evaluate(() => {
      const first = document.querySelector('#ag-editor-id .ag-paragraph-content');
      return first ? first.innerText.replace(/\n$/, '') : null;
    });
  };
  const lines = s => (s || '').split('\n').length;
  try {
    for (const on of [false, true]) {
      await setting(on);
      const state = on ? 'on' : 'off';
      for (const [what, md, off, joined] of samples) {
        const reading = await shown(md, true);
        const expected = on ? joined : off;
        check(reading === expected, `${state}, reading, ${what}: ${JSON.stringify(reading)}${reading === expected ? '' : ` (expected ${JSON.stringify(expected)})`}`);
        // While editing, the lines as in the file whatever the setting.
        const editing = await shown(md, false);
        check(lines(editing) === lines(off), `${state}, editing, ${what}: ${lines(editing)} line(s) as in the file (${JSON.stringify(editing)})`);
      }
      // The exports: RenderXhtml (Word, send to phone) and Muya's exportHtml (HTML, PDF and picture exports go through
      // the same services/exportHtml.js renderHtml).
      await mode(false, false);
      await load(exportDoc);
      const xhtml = await renderXhtml();
      const html = await page.evaluate(async md => { const muya = window.__typedownMuya; muya.markdown = md; return muya.exportHtml(); }, exportDoc);
      for (const [where, out, br] of [['RenderXhtml', xhtml, '<br />'], ['exportHtml', html, '<br>']]) {
        for (const [what, off, joined] of exported) {
          const expected = (on ? joined : off).replaceAll('<br>', br);
          check(out.includes(expected), `${state}, ${where}, ${what}: ${JSON.stringify(expected)}${out.includes(expected) ? '' : ` not in ${JSON.stringify(out.slice(0, 600))}`}`);
        }
        check(/<code[^>]*>a\nb<\/code>/.test(out), `${state}, ${where}: a code block's lines untouched`);
      }
      await load(samples[0][1]);
      check(await flush() === samples[0][1], `${state}: the text handed back is the file as it was`);
    }
    if (errors.length) failures.push(`page errors: ${errors.join(' | ')}`);
  } finally {
    await close();
  }
  if (failures.length) {
    console.log(`FAIL: ${failures.length}\n  ` + failures.join('\n  '));
    process.exit(1);
  }
  console.log('PASS: single line endings join in reading mode and the exports with the setting, and stay lines without it');
})().catch(e => { console.error(e); process.exit(1); });

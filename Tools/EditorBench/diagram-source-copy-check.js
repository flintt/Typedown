// A selection copied across a diagram block keeps the diagram's source as written (audit 2026-12-23 L19): the copy
// wrote the source into HTML unescaped, so a <br> in a Mermaid label became a line break element (and was lost from
// the Markdown), an <img onerror=...> an element, and "a < b & c" in a flowchart something else.
//
//   node diagram-source-copy-check.js
const { firstDifference, openEditor } = require('./harness');

const fences = [
  ['a Mermaid label with <br> and <img>', '```mermaid\nflowchart LR\n  A["one<br>two"] --> B["<img src=x onerror=top.__xss=1>"]\n```'],
  ['a flowchart with < and &', '```flowchart\nst=>start: a < b & c\ne=>end: <b>End</b>\nst->e\n```'],
  ['a sequence diagram with <i>', '```sequence\nAlice->Bob: <i>hi</i> & bye\n```'],
];

(async () => {
  const { page, errors, mode, load, pause, close } = await openEditor();
  const failures = [];
  const report = (ok, what, detail) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${ok ? '' : ': ' + detail}`); if (!ok) failures.push(what); };
  try {
    for (const [what, fence] of fences) {
      const md = `before\n\n${fence}\n\nafter\n`;
      await mode(true, false); await load(md); await mode(false, false); await pause(600);
      const got = await page.evaluate(() => {
        const s = window.__typedownMuya.contentState;
        const spans = []; (function walk(bs) { for (const b of bs) { if (b.type === 'span') spans.push(b); if (b.children) walk(b.children); } })(s.blocks);
        const from = spans.find(b => b.text === 'before'), to = spans.find(b => b.text === 'after');
        const start = { key: from.key, offset: 0 }, end = { key: to.key, offset: to.text.length };
        s.cursor = { start, end, anchor: start, focus: end }; s.render();
        return s.getClipBoardData().text;
      });
      const want = `before\n\n${fence}\n\nafter`;
      report(got.trim() === want, `${what}: the Markdown copied`, firstDifference(want, got.trim()));
    }
    const ran = await page.evaluate(() => window.__xss);
    report(!ran, 'nothing in a copied source ran', String(ran));
    if (errors.length) failures.push(`page errors: ${errors.join(' | ')}`);
  } finally {
    await close();
  }
  console.log(failures.length ? `${failures.length} FAILED` : 'all passed');
  process.exit(failures.length ? 1 : 0);
})();

// Stacked formats right next to letters (todo 20, 2026-11-11: "Some***ab*** x", "***ab***text" and "~~**ab**~~text" were
// shown as their marks): CommonMark decides whether a run of * or _ can open or close by the characters on either side
// of the whole run (left- and right-flanking, 6.2), not by the characters next to the part of the run one format takes.
// The visual editor's inline parser judged "**" of "***ab***" by the "*" beside it - a punctuation mark - and refused it.
//
// Each line is drawn by the visual editor (Muya's inline tokenizer) and exported to HTML (the marked fork); which
// characters are bold, italic and struck through is compared with markdown-it (CommonMark 0.31 with GFM strikethrough),
// character by character, the marks themselves left out. Bold and italic must match exactly. Struck through: markdown-it
// requires the ~~ to be flanking as well, the editor does not (it never did, and documents rely on it) - the editor may
// strike more, never less.
//
//   node stacked-flanking-check.js
const { openEditor } = require('./harness');
const MarkdownIt = require('markdown-it');

const LINES = [
  // the user's
  'Some***ab*** x',
  '***ab***text',
  '~~**ab**~~text',
  'Some**_ab_** x',
  'x~~**ab**~~ y',
  'text***ab***',
  '***ab***',
  'a ***b*** c',
  'Some***ab***text',
  'Some*__ab__* x',
  '**ab***cd*',
  '*ab***cd**',
  '***a** b*',
  '***a* b**',
  // the flanking rules themselves
  '**foo**bar',
  'foo**bar**',
  '__foo__bar',
  'foo__bar__',
  'snake_case_word',
  'a * b * c',
  'a ** b ** c',
  'a**"foo"**',
  '**"foo"**',
  '*"foo"*bar',
  '**foo "*bar*" foo**',
  '*foo**bar**baz*',
  '**foo*bar*baz**',
  '_foo_bar_',
  '*(*foo*)*',
  '**foo** **bar**',
  '~~ab~~text',
  'text~~ab~~',
  '~~*ab*~~',
  '**~~ab~~**text',
];

// Per visible character: its formats (b, i, s), from an element whose marks are in elements matching `marks`.
function formatsIn(root, marks) {
  const out = [];
  const walk = (node, f) => {
    if (node.nodeType === 3) { for (const ch of node.textContent) out.push([ch, [...f].sort().join('')]); return; }
    if (node.nodeType !== 1) return;
    if (marks && node.matches(marks)) return;
    const tag = node.tagName.toLowerCase();
    const g = new Set(f);
    if (tag === 'strong' || tag === 'b') g.add('b');
    if (tag === 'em' || tag === 'i') g.add('i');
    if (tag === 'del' || tag === 's' || tag === 'strike') g.add('s');
    for (const c of node.childNodes) walk(c, g);
  };
  walk(root, new Set());
  return out;
}

// Still different from CommonMark (2026-12-17), not what todo 20 is about: a run split between two formats (the "rule
// of 3" and the order runs are matched in, 6.2-6.3 - the editor matches a format's marks by a pattern from the left,
// not by a stack of delimiter runs), "_" inside a word followed by more, and a few the export's lexer reads its own way.
// Shown, not failed; one that starts to match is told so (take it out of here).
const KNOWN = {
  visual: new Set(['Some*__ab__* x', '**ab***cd*', '*ab***cd**', '***a** b*', '_foo_bar_', '*(*foo*)*']),
  export: new Set(['Some**_ab_** x', '**ab***cd*', '*ab***cd**', '***a** b*', 'a**"foo"**', '*(*foo*)*']),
};

(async () => {
  const md = new MarkdownIt();
  const { page, errors, mode, load, pause, close } = await openEditor();
  const failures = [];
  const check = (ok, what, seen) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${ok || seen === undefined ? '' : ': ' + seen}`); if (!ok) failures.push(what); };
  const show = a => a.map(([c, f]) => f ? `${c}[${f}]` : c).join('');
  const compare = (got, want) => {
    // (A ~~ markdown-it leaves as text where the editor strikes through: the marks are not compared.)
    if (got.map(x => x[0]).join('').replace(/~/g, '') !== want.map(x => x[0]).join('').replace(/~/g, '')) return false;
    want = want.filter(x => x[0] !== '~');
    got = got.filter(x => x[0] !== '~');
    return got.every(([, f], i) => {
      const w = want[i][1];
      const strip = s => s.replace('s', '');
      // bold and italic exactly; struck: at least where markdown-it strikes
      return strip(f) === strip(w) && (!w.includes('s') || f.includes('s'));
    });
  };
  try {
    await mode(false, false);
    const doc = LINES.join('\n\n') + '\n\nEnd.\n';
    await load(doc);
    await pause(800);
    // Nothing active: the caret in the last paragraph, so the lines show as they read.
    const visual = await page.evaluate(() => {
      const ps = [...document.querySelectorAll('#ag-editor-id p')];
      return ps.map(p => p.innerHTML);
    });
    const exported = await page.evaluate(async lines => {
      const muya = window.__typedownMuya;
      const out = [];
      for (const l of lines) {
        muya.markdown = l + '\n';
        out.push(await muya.exportHtml());
      }
      return out;
    }, LINES);
    check(visual.length === LINES.length + 1, 'the visual editor drew each line as a paragraph', visual.length);
    for (const [i, line] of LINES.entries()) {
      const ref = await page.evaluate((html, fn) => { const d = document.createElement('div'); d.innerHTML = html; return eval('(' + fn + ')')(d, null); }, md.renderInline(line), formatsIn.toString());
      const vis = await page.evaluate((html, fn) => { const d = document.createElement('div'); d.innerHTML = html; return eval('(' + fn + ')')(d, '.ag-remove, .ag-hide, [contenteditable=false], .ag-front-icon'); }, visual[i] ?? '', formatsIn.toString());
      const exp = await page.evaluate((html, fn) => { const d = document.createElement('div'); d.innerHTML = html; const p = d.querySelector('p') || d; return eval('(' + fn + ')')(p, 'style, script'); }, exported[i] ?? '', formatsIn.toString());
      for (const [where, got, known] of [['visual editor', vis, KNOWN.visual], ['HTML export', exp, KNOWN.export]]) {
        const same = compare(got, ref);
        if (known.has(line)) console.log(`  ${same ? 'NOW SAME (take it out of KNOWN)' : 'known'} ${where}: ${JSON.stringify(line)}: got ${show(got)}, CommonMark ${show(ref)}`);
        else check(same, `${where}: ${JSON.stringify(line)}`, `got ${show(got)}, CommonMark ${show(ref)}`);
      }
    }
    check(errors.length === 0, 'no page errors', JSON.stringify(errors));
  } catch (e) {
    check(false, 'ran', e && e.stack || String(e));
  } finally {
    await close();
  }
  console.log(failures.length ? `\n${failures.length} FAILED` : '\nall passed');
  process.exit(failures.length ? 1 : 0);
})();

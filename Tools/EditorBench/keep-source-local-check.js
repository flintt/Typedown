// Keeping the reader's own text worked out for the part a change touched (services/keptSource.ts, the user's 2026-12-23
// request "为啥不在较小的区域进行读取比较"): before, every change merged and read back the whole document - at 140,000
// characters some 37 ms, at 300,000 some 78 (headless Chrome), the cost of the document's length and not of the change.
//
//   1. Typing in documents of 140,000 and 300,000 characters (letters in paragraphs, headings, list items and code, now
//      and then Enter or Backspace): at least 80% of the changes are worked out the local way, the local way's median
//      under 10 ms a change (the caret's mapping with it), and every change gives exactly what the whole way gives.
//   2. The fixtures (hand-written cases, CommonMark's examples, a slice of the 300,000-character document) and two of
//      the repository's documents, random edits of every kind the local way refuses or takes - typing, deleting, lines
//      of fences, HTML, math, tables, definitions, footnotes, list items, setext underlines, blocks moved: each change
//      worked out both ways gives the same text and the same caret.
//   3. The comparison finds a difference where there is one: with a check of the local way left out on purpose (the
//      window's reading back), a change that needs it gives another text than the whole way.
//
//   node keep-source-local-check.js
const fs = require('fs');
const path = require('path');
const { openEditor, sourceFixtures } = require('./harness');
const { ensureDoc300k } = require('./gen-doc300k');

(async () => {
  const { page, mode, close, errors } = await openEditor();
  let failures = 0;
  const check = (ok, what) => { console.log(`${ok ? 'PASS' : 'FAIL'} ${what}`); if (!ok) failures++; };
  try {
    await mode(false, false);
    check(await page.evaluate(() => !!window.__typedownKeepSourceLab), 'the page works the kept source out the local way (__typedownKeepSourceLab)');
    const big = fs.readFileSync(ensureDoc300k(), 'utf8');
    const head = '# Kept\n\n* star one\n* star two\n\n***\n\nEDITHERE paragraph.\n\n';

    // 1. Typing in long documents.
    for (const [name, text] of [['140,000', head + big.slice(0, big.indexOf('\n\n', 140000) + 2)], ['300,000', head + big]]) {
      const r = await page.evaluate((text) => {
        const lab = window.__typedownKeepSourceLab, muya = window.__typedownMuya, stats = window.__typedownSourceKept;
        let s = 7;
        const rnd = () => { s = (s * 1103515245 + 12345) & 0x7fffffff; return s / 0x7fffffff; };
        const normalized = muya.normalizeMarkdown(text);
        const local = { source: text, normalized }, whole = { source: text, normalized };
        let current = normalized;
        const textLines = () => current.split('\n').map((l, i) => /^(#|[A-Za-z]|- |const |console)/.test(l) ? i : -1).filter(i => i >= 0);
        const out = { n: 0, hits: 0, same: 0, ms: [], wholeMs: [] };
        lab.run(local, current.replace('EDITHERE', 'EDITHEREy'), true);
        current = current.replace('EDITHERE', 'EDITHEREy');
        let at = 0;
        for (let k = 0; k < 60; k++) {
          if (k % 10 === 0) {
            const lines = current.split('\n'), pick = textLines(), line = pick[Math.floor(rnd() * pick.length)];
            at = lines.slice(0, line).reduce((n, l) => n + l.length + 1, 0) + Math.floor(rnd() * (lines[line].length + 1));
          }
          const r = rnd();
          let edited;
          if (r < 0.9) { edited = current.slice(0, at) + 'x' + current.slice(at); at++; }
          else if (r < 0.95) { edited = current.slice(0, at) + '\n\n' + current.slice(at); at += 2; }
          else { edited = current.slice(0, at - 1) + current.slice(at); at = Math.max(0, at - 1); }
          const next = muya.normalizeMarkdown(edited);
          if (next === current) continue;
          current = next;
          at = Math.min(at, current.length);
          const before = current.slice(0, at).split('\n');
          const caret = { anchor: { line: before.length - 1, ch: before[before.length - 1].length }, focus: { line: before.length - 1, ch: before[before.length - 1].length } };
          const hits = stats.local;
          let t = performance.now();
          const a = lab.run(local, current, true);
          const ca = JSON.stringify(lab.cursor(local, current, a, caret));
          out.ms.push(performance.now() - t);
          if (stats.local > hits) out.hits++;
          t = performance.now();
          const b = lab.run(whole, current, false);
          const cb = JSON.stringify(lab.cursorWhole(current, b, caret));
          out.wholeMs.push(performance.now() - t);
          out.n++;
          if (a === b && ca === cb) out.same++;
        }
        return out;
      }, text);
      const median = a => [...a].sort((x, y) => x - y)[Math.floor(a.length / 2)];
      console.log(`  ${name}: ${r.n} changes, ${r.hits} the local way; median ${median(r.ms).toFixed(1)} ms (the whole way ${median(r.wholeMs).toFixed(1)} ms)`);
      check(r.hits >= r.n * 0.8, `${name} characters: ${r.hits} of ${r.n} changes worked out the local way (at least 80%)`);
      check(median(r.ms) < 10, `${name} characters: the local way's median ${median(r.ms).toFixed(1)} ms a change (under 10)`);
      check(r.same === r.n, `${name} characters: ${r.same} of ${r.n} changes give what the whole way gives, text and caret`);
    }

    // 2. Random edits of every kind.
    const repo = path.join(__dirname, '../..');
    const documents = sourceFixtures(false).map(([name, text]) => [name, text])
      // docs/ops.md is the edition's own (Typedown has none, and the check failed there): read where it is; automation.md
      // (common) so that Typedown too compares two real documents.
      .concat(['user-guide.md', 'automation.md', 'ops.md'].filter(name => fs.existsSync(path.join(repo, 'docs', name)))
        .map(name => [name, fs.readFileSync(path.join(repo, 'docs', name), 'utf8')]));
    let compared = 0, differing = 0, locally = 0;
    let seed = 1;
    for (const [name, text] of documents) {
      const r = await page.evaluate((text, seed) => {
        const lab = window.__typedownKeepSourceLab, muya = window.__typedownMuya, stats = window.__typedownSourceKept;
        let s = seed;
        const rnd = () => { s = (s * 1103515245 + 12345) & 0x7fffffff; return s / 0x7fffffff; };
        const pick = a => a[Math.floor(rnd() * a.length)];
        const normalized = muya.normalizeMarkdown(text);
        if (normalized === text) return null;
        const local = { source: text, normalized }, whole = { source: text, normalized };
        const pieces = ['plain line', '- bullet', '* star', '1. one', '3) three', '> quote', '```', '~~~', '$$', '<div>', '<!-- c -->', '[id]: http://e.com', '[^1]: note', '| a | b |', '|---|---|', '---', '===', '    code', '# H', '', 'lazy', '<details>', '</details>'];
        const out = { compared: 0, differing: 0, local: 0, example: null };
        let current = normalized;
        for (let step = 0; step < 40; step++) {
          if (step === 20) current = normalized;
          const lines = current.split('\n');
          const k = rnd();
          let edited;
          if (k < 0.6) { const at = Math.floor(rnd() * (current.length + 1)); edited = current.slice(0, at) + (rnd() < 0.7 ? pick(['a', 'x ', '中']) : pick(['*', '`', '|', '#', '>', '-', '\n', '\n\n', '[', '^', '$', '<'])) + current.slice(at); }
          else if (k < 0.75) { const at = Math.floor(rnd() * current.length); edited = current.slice(0, at) + current.slice(at + 1 + Math.floor(rnd() * 4)); }
          else if (k < 0.88) { lines.splice(Math.floor(rnd() * (lines.length + 1)), rnd() < 0.3 ? 1 : 0, pick(pieces)); edited = lines.join('\n'); }
          else if (k < 0.95) { lines.splice(Math.floor(rnd() * lines.length), 1 + Math.floor(rnd() * 3)); edited = lines.join('\n'); }
          else { const a = Math.floor(rnd() * lines.length), block = lines.splice(a, 1 + Math.floor(rnd() * 5)); lines.splice(Math.floor(rnd() * (lines.length + 1)), 0, ...block); edited = lines.join('\n'); }
          // An edit Muya itself cannot write back (an empty footnote definition, "[^1]: " - ExportMarkdown's
          // normalizeFootnote throws, before this change too): left out.
          let next;
          try { next = muya.normalizeMarkdown(edited); } catch { continue; }
          if (next === current || next === normalized) { current = next; continue; }
          current = next;
          const hits = stats.local;
          const a = lab.run(local, current, true);
          if (stats.local > hits) out.local++;
          const b = lab.run(whole, current, false);
          const cl = current.split('\n'), line = Math.floor(rnd() * cl.length);
          const caret = { anchor: { line, ch: 1 }, focus: { line, ch: 1 } };
          out.compared++;
          if (a !== b || JSON.stringify(lab.cursor(local, current, a, caret)) !== JSON.stringify(lab.cursorWhole(current, b, caret))) {
            out.differing++;
            if (!out.example) out.example = { step, current: current.slice(0, 300) };
          }
        }
        return out;
      }, text, seed++).catch(e => ({ error: e.message }));
      if (r && r.error) { check(false, `${name}: ${r.error}`); continue; }
      if (!r) continue;
      compared += r.compared;
      differing += r.differing;
      locally += r.local;
      if (r.differing) console.log(`  ${name}: ${r.differing} differ, first ${JSON.stringify(r.example)}`);
    }
    console.log(`  random edits: ${compared} changes compared, ${locally} the local way`);
    check(compared > 1000 && differing === 0, `random edits: ${differing} of ${compared} changes differ between the local and the whole way`);

    // 3. The local way's checks left out (its reading back and its refusals): the same random edits on CommonMark's
    // examples now give texts other than the whole way's, and the comparison above finds them.
    const spec = require('./spec-data.json');
    let broken = 0, tried = 0;
    for (let i = 0; i < spec.length; i += 25) {
      const text = spec.slice(i, i + 25).map(e => e.markdown).join('\n\n');
      const r = await page.evaluate((text, seed) => {
        const lab = window.__typedownKeepSourceLab, muya = window.__typedownMuya;
        let s = seed;
        const rnd = () => { s = (s * 1103515245 + 12345) & 0x7fffffff; return s / 0x7fffffff; };
        const normalized = muya.normalizeMarkdown(text);
        if (normalized === text) return { tried: 0, broken: 0 };
        const local = { source: text, normalized }, whole = { source: text, normalized };
        let current = normalized, tried = 0, broken = 0;
        lab.testing.skip = 'read back,lines,fences,blocks';
        try {
          for (let step = 0; step < 30; step++) {
            const at = Math.floor(rnd() * (current.length + 1));
            const next = muya.normalizeMarkdown(current.slice(0, at) + ['a', 'x ', '*', '#', '\n'][Math.floor(rnd() * 5)] + current.slice(at));
            if (next === current || next === normalized) continue;
            current = next;
            tried++;
            if (lab.run(local, current, true) !== lab.run(whole, current, false)) broken++;
          }
        } finally {
          lab.testing.skip = '';
        }
        return { tried, broken };
      }, text, 100 + i);
      tried += r.tried;
      broken += r.broken;
    }
    console.log(`  checks left out: ${broken} of ${tried} changes differ`);
    check(broken > 0, 'with the local way\'s checks left out, the comparison finds differences');
  } catch (e) {
    console.log('FAIL ' + e.message);
    failures++;
  }
  if (errors.length) { console.log('FAIL page errors: ' + errors.join(' | ')); failures++; }
  await close();
  console.log(failures ? `${failures} failure(s)` : 'all passed');
  process.exit(failures ? 1 : 0);
})();

// Source mode's "next match" with many matches, and code blocks still highlighted (the 2026-11-17 review's P6, P7):
// - 100,000 characters with 6,000 matches: Find next / previous redraws only the old and the new current match, in one
//   CodeMirror operation (it redrew all 6,000 marks one by one, 770 ms a press); the median press under LIMIT_MS, the
//   current match the only .ag-highlight, the count of marks unchanged, wrapping at the ends;
// - fenced code in several languages in the visual editor gets Prism tokens: each grammar is in the bundle once now
//   (webpackExclude of the .min.js copies), and must still load.
//
//   node find-next-perf-check.js            (STATICS=<dir> for another build; LIMIT_MS=<ms>, default 100)
const { openEditor } = require('./harness');

const LIMIT_MS = Number(process.env.LIMIT_MS || 100);

(async () => {
  const { page, errors, mode, load, pause, close } = await openEditor();
  const failures = [];
  const check = (ok, what, detail) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${ok ? '' : ': ' + detail}`); if (!ok) failures.push(what); };
  const opt = { searchIsCaseSensitive: false, searchIsWholeWord: false, searchIsRegexp: false, selection: {} };
  const send = (name, args) => page.evaluate((n, a) => window.__deliver(n, a), name, args);
  try {
    await mode(true, false);
    // 6,000 lines of about 16 characters, each with one "needle": about 100,000 characters.
    const lines = [];
    for (let i = 0; i < 6000; i++) lines.push(`l${String(i).padStart(4, '0')} needle xx`);
    await load(lines.join('\n') + '\n');
    await pause(300);
    await send('Search', { value: 'needle', opt });
    await pause(500);
    const counts = () => page.evaluate(() => ({
      marks: document.querySelector('.CodeMirror').CodeMirror.getAllMarks().length,
      current: document.querySelectorAll('.ag-highlight').length,
      line: document.querySelector('.CodeMirror').CodeMirror.getCursor('from').line,
    }));
    const first = await counts();
    check(first.marks === 6000, 'every match marked', `${first.marks} marks`);

    // A press timed in the page: the message delivered and handled synchronously (find, remark, selection).
    const press = action => page.evaluate(a => {
      const t = performance.now();
      window.__deliver('Find', { action: a });
      return performance.now() - t;
    }, action);
    const times = [];
    for (let i = 0; i < 15; i++) times.push(await press('next'));
    times.sort((a, b) => a - b);
    const median = times[Math.floor(times.length / 2)];
    console.log(`  next: median ${median.toFixed(1)} ms, max ${times[times.length - 1].toFixed(1)} ms over ${times.length} presses`);
    check(median < LIMIT_MS, `a press of next under ${LIMIT_MS} ms (median)`, `${median.toFixed(1)} ms`);
    await pause(100);
    const after = await counts();
    check(after.marks === 6000, 'still one mark per match after the presses', `${after.marks} marks`);
    check(after.line === first.line + 15, 'the selection moved 15 matches on', `line ${first.line} -> ${after.line}`);
    const currentLine = await page.evaluate(() => {
      const cm = document.querySelector('.CodeMirror').CodeMirror;
      const current = cm.getAllMarks().filter(m => m.className === 'ag-highlight');
      return current.map(m => m.find().from.line);
    });
    check(currentLine.length === 1 && currentLine[0] === after.line, 'one current match, the selected one', JSON.stringify(currentLine));

    // Back past the first match: wraps to the last.
    for (let i = 0; i < 16; i++) await press('previous');
    await pause(100);
    const wrapped = await counts();
    check(wrapped.line === 5999, 'previous before the first wraps to the last', `line ${wrapped.line}`);
    const currentAfterWrap = await page.evaluate(() => document.querySelector('.CodeMirror').CodeMirror.getAllMarks().filter(m => m.className === 'ag-highlight').map(m => m.find().from.line));
    check(currentAfterWrap.length === 1 && currentAfterWrap[0] === 5999, 'one current match after the wrap', JSON.stringify(currentAfterWrap));
    await send('Search', { value: '', opt });

    // Code blocks highlighted in the visual editor.
    await mode(false, false);
    const langs = { python: 'def f(x):\n    return x', rust: 'fn main() { let x = 1; }', csharp: 'public class A { }', yaml: 'key: value', javascript: 'const a = 1' };
    await load(Object.entries(langs).map(([l, code]) => '```' + l + '\n' + code + '\n```\n').join('\n'));
    await page.waitForFunction(n => document.querySelectorAll('pre code .token').length > 0 && document.querySelectorAll('pre[class*="language-"]').length >= n, { timeout: 20000 }, Object.keys(langs).length).catch(() => { });
    await pause(1500);
    const tokens = await page.evaluate(names => Object.fromEntries(names.map(l => {
      const pre = document.querySelector(`pre.language-${l}, pre[data-lang="${l}"], code.language-${l}`)?.closest('pre') ?? null;
      return [l, pre ? pre.querySelectorAll('.token').length : -1];
    })), Object.keys(langs));
    for (const [l, n] of Object.entries(tokens)) check(n > 0, `${l} code block highlighted`, n < 0 ? 'no block found' : 'no tokens');
    check(errors.length === 0, 'no page errors', errors.join(' | '));
  } catch (e) {
    check(false, 'ran to the end', e.stack || e);
  } finally {
    await close();
  }
  console.log(failures.length ? `find-next-perf-check: ${failures.length} failed` : 'find-next-perf-check: all passed');
  process.exit(failures.length ? 1 : 0);
})();

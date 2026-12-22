// A held key's letters appear one by one (a reader's PC 2026-12-22, 1.4.6.12: they came three at a time, four times a second):
// the content report, throttled to every 250 ms for a document whose report costs 10 ms or more, held the page for
// 60-100 ms on a slower PC each time. While a key auto-repeats the report now waits for it to be let go (Muya
// dispatchChangeContentChangeThrottled). A long document (1100+ lines, 46 done runs hidden) is made here; the CPU slowed
// THROTTLE times (default 3); the key held 3 s (keyDown autoRepeat every 33 ms); per painted frame the paragraph's
// length is read. Passes when every key's letter is there and the letters came at most 3 to a frame update (1.4.6.12: 20-70), the longest
// time between two updates under 150 ms.
//
//   node held-key-smooth-check.js            (DOC=<file> TARGET=<text> to use another document)
const { openEditor } = require('./harness');
const fs = require('fs');
// About 40,000 characters: sections of lists with done items, paragraphs, a table, code; item 89 in an ordered list.
function makeDocument() {
  const out = ['# Notes', ''];
  for (let s = 0; s < 46; s++) {
    out.push(`## Section ${s + 1}`, '');
    for (let i = 0; i < 4; i++) out.push(`- [x] ~~done item ${s}.${i} with some words to make it a line of text~~`);
    out.push(`- [ ] open item ${s} with words`, '', `Paragraph ${s}: ` + 'some ordinary words in a sentence, '.repeat(12), '');
    if (s % 9 === 0) out.push('| a | b |', '|---|---|', '| 1 | 2 |', '', '```js', 'const x = 1', '```', '');
  }
  for (let i = 1; i <= 89; i++) out.push(`   ${i}. ${i === 89 ? 'Item eighty-nine ' + 's'.repeat(200) : 'an ordered item ' + i}`);
  out.push('', 'End.', '');
  return out.join('\n');
}

(async () => {
  const doc = process.env.DOC ? fs.readFileSync(process.env.DOC, 'utf8') : makeDocument();
  const { page, mode, load, pause, close } = await openEditor();
  const cdp0 = await page.target().createCDPSession();
  await cdp0.send('Emulation.setCPUThrottlingRate', { rate: +(process.env.THROTTLE || 3) });
  await mode(true, false);
  await page.evaluate(() => window.__deliver('SettingsChanged', { hideDone: true, hideDoneLabel: '{0} hidden · Show' }));
  await load(doc); await mode(false, false);
  await page.waitForFunction(() => !window.__typedownMuya?.renderPending, { timeout: 60000 }); await pause(800);
  const target = process.env.TARGET || (process.env.DOC ? '绑定 Alt+↑/↓ 移动行' : 'Item eighty-nine');
  const box = await page.evaluate(t => {
    const el = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(e => e.textContent.includes(t));
    if (!el) return null; el.scrollIntoView({ block: 'center' }); el.id = el.id || 'held-target';
    window.__heldEl = el;
    const w = document.createTreeWalker(el, NodeFilter.SHOW_TEXT); let last = null; while (w.nextNode()) if (w.currentNode.textContent.trim()) last = w.currentNode;
    const r = document.createRange(); r.setStart(last, last.length - 1); r.setEnd(last, last.length); const b = r.getBoundingClientRect(); return { x: b.right + 1, y: b.top + b.height / 2 };
  }, target);
  await page.mouse.click(box.x, box.y); await pause(500);
  await page.evaluate(() => {
    window.__frames = []; const key = () => { const c = window.__typedownMuya.contentState.cursor; return c && c.start.key };
    const k = key(); const tick = t => { const el = document.querySelector(`[id="${k}"]`); window.__frames.push([t, el ? el.textContent.length : -1]); if (window.__frames.length < 2000) requestAnimationFrame(tick) }; requestAnimationFrame(tick);
  });
  const cdp = await page.target().createCDPSession(); let sent = 0; const stop = Date.now() + 3500;
  // As Windows does: the first key, then the repeat after its delay (500 ms), every 33 ms.
  await cdp.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 's', code: 'KeyS', text: 's', unmodifiedText: 's', windowsVirtualKeyCode: 83 }); sent++;
  await new Promise(r => setTimeout(r, 500));
  const repeatFrom = await page.evaluate(() => window.__frames.length);
  while (Date.now() < stop) { cdp.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 's', code: 'KeyS', text: 's', unmodifiedText: 's', windowsVirtualKeyCode: 83, autoRepeat: true }).catch(() => {}); sent++; await new Promise(r => setTimeout(r, 33)) }
  await cdp.send('Input.dispatchKeyEvent', { type: 'keyUp', key: 's', code: 'KeyS', windowsVirtualKeyCode: 83 });
  await pause(1500);
  const all = await page.evaluate(() => window.__frames); const f = all.slice(repeatFrom - 1); f[0] = all[repeatFrom - 1]; const firstLen = all[0][1];
  const gaps = [], steps = []; let lastChange = null, lastLen = f[0][1];
  for (let i = 1; i < f.length; i++) { gaps.push(f[i][0] - f[i - 1][0]); if (f[i][1] !== lastLen) { steps.push([Math.round(lastChange === null ? 0 : f[i][0] - lastChange), f[i][1] - lastLen]); lastChange = f[i][0]; lastLen = f[i][1] } }
  const pct = (a, p) => Math.round([...a].sort((x, y) => x - y)[Math.floor(a.length * p)]);
  console.log(`keys sent ${sent}; letters added ${f[f.length - 1][1] - f[0][1]}; frames ${f.length}, frame gap p50 ${pct(gaps, .5)} p90 ${pct(gaps, .9)} max ${Math.round(Math.max(...gaps))} ms`);
  console.log(`visible updates ${steps.length}; time between updates p50 ${pct(steps.map(s => s[0]), .5)} p90 ${pct(steps.map(s => s[0]), .9)} max ${Math.max(...steps.map(s => s[0]))} ms; letters per update ${JSON.stringify(steps.slice(1, 40).map(s => s[1]))}`);
  const added = f[f.length - 1][1] - firstLen;
  const most = Math.max(...steps.map(s => s[1])), longest = Math.max(...steps.slice(1).map(s => s[0]));
  const ok = added === sent && most <= 3 && longest < 150 && steps.length > sent / 3;
  console.log(`${ok ? 'PASS' : 'FAIL'}: ${added}/${sent} letters, at most ${most} a frame update, longest gap ${longest} ms`);
  await close(); process.exit(ok ? 0 : 1);
})().catch(e => { console.error(e); process.exit(1) });

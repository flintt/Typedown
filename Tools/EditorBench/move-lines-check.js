// Source mode: Alt+Up/Down moves lines, Shift+Alt+Up/Down copies them (F12, a store review: "no shortcut to move or
// copy a line"), with one cursor, a selection over lines and several cursors; the host's undo asked for, not
// CodeMirror's. Real key presses on the page.
const puppeteer = require('puppeteer-core'); const http = require('http'); const fs = require('fs'); const path = require('path');
const statics = path.resolve(process.env.STATICS || '../../Dev/Typedown/Resources/Statics');
const markdown = 'one\ntwo\nthree\nfour\nfive';
const server = http.createServer((req, res) => {
  let p = decodeURIComponent(req.url.split('?')[0]); if (p === '/') p = '/index.html';
  const f = path.join(statics, p);
  if (!fs.existsSync(f) || fs.statSync(f).isDirectory()) { res.statusCode = 404; return res.end(); }
  fs.createReadStream(f).pipe(res);
});
const open = async (browser, port) => {
  const page = await browser.newPage(); await page.setViewport({ width: 1000, height: 700 });
  const settings = { fontSize: 16, lineHeight: 1.6, editorAreaWidth: '900px', tabSize: 4, textDirection: 'auto', preferLooseListItem: true, listIndentation: '1', tableAlignColumns: false, readOnly: false, sourceCode: true, markdown, basePath: '/tmp', loadId: 1 };
  await page.evaluateOnNewDocument(`(()=>{const ls=[];window.__marks={};window.__history=[];
    window.__deliver=(n,a)=>ls.forEach(l=>l({data:JSON.stringify({name:n,args:a})}));
    const resp={GetSettings:${JSON.stringify(settings)},GetCurrentTheme:{theme:'Light',accentColor:{r:0,g:120,b:212,a:1},background:{R:249,G:249,B:249,A:1}},ContentLoaded:'',GetStringResources:{}};
    window.chrome={webview:{addEventListener:(t,l)=>ls.push(l),dispatchEvent:(e)=>ls.forEach(l=>l(e)),postMessage:(raw)=>{const m=JSON.parse(raw);window.__marks[m.name]=1;
      if(m.name==='HistoryRequested')window.__history.push(m.args);
      if(m.type==='invoke'){setTimeout(()=>window.__deliver(m.id,{code:0,data:m.name in resp?resp[m.name]:null}),0);}}}}})()`);
  await page.goto(`http://127.0.0.1:${port}/index.html`, { waitUntil: 'load' });
  await page.waitForFunction(() => window.__marks.FileLoaded, { timeout: 60000 });
  await page.waitForFunction(() => document.querySelector('.CodeMirror') && document.querySelector('.CodeMirror').CodeMirror, { timeout: 30000 });
  await new Promise(r => setTimeout(r, 400));
  return page;
};
const chord = async (page, mods, key) => {
  for (const m of mods) await page.keyboard.down(m);
  await page.keyboard.press(key);
  for (const m of [...mods].reverse()) await page.keyboard.up(m);
  await new Promise(r => setTimeout(r, 80));
};
const state = page => page.evaluate(() => {
  const cm = document.querySelector('.CodeMirror').CodeMirror;
  return { text: cm.getValue(), sels: cm.listSelections().map(r => [r.anchor.line, r.anchor.ch, r.head.line, r.head.ch]) };
});
const setup = (page, sels) => page.evaluate((sels) => {
  const cm = document.querySelector('.CodeMirror').CodeMirror;
  cm.setValue('one\ntwo\nthree\nfour\nfive'); cm.focus();
  cm.setSelections(sels.map(([al, ac, hl, hc]) => ({ anchor: { line: al, ch: ac }, head: { line: hl, ch: hc } })));
}, sels);
(async () => {
  await new Promise(r => server.listen(0, r)); const port = server.address().port;
  const browser = await puppeteer.launch({ executablePath: process.env.CHROME || '/opt/google/chrome/chrome', headless: 'new', args: ['--no-sandbox'] });
  const page = await open(browser, port);
  const errors = []; page.on('pageerror', e => errors.push(String(e)));
  let ok = true;
  const check = (name, got, want) => {
    const good = JSON.stringify(got) === JSON.stringify(want);
    ok = ok && good;
    console.log(`${good ? 'PASS' : 'FAIL'} ${name}${good ? '' : `\n     got  ${JSON.stringify(got)}\n     want ${JSON.stringify(want)}`}`);
  };
  const cases = [
    ['Alt+Down, one cursor on "two" at 1: the line one down, the cursor with it', [[1, 1, 1, 1]], ['Alt'], 'ArrowDown',
      { text: 'one\nthree\ntwo\nfour\nfive', sels: [[2, 1, 2, 1]] }],
    ['Alt+Up, one cursor on "three": the line one up', [[2, 0, 2, 0]], ['Alt'], 'ArrowUp',
      { text: 'one\nthree\ntwo\nfour\nfive', sels: [[1, 0, 1, 0]] }],
    ['Alt+Up on the first line: nothing moves', [[0, 2, 0, 2]], ['Alt'], 'ArrowUp',
      { text: 'one\ntwo\nthree\nfour\nfive', sels: [[0, 2, 0, 2]] }],
    ['Alt+Down on the last line: nothing moves', [[4, 3, 4, 3]], ['Alt'], 'ArrowDown',
      { text: 'one\ntwo\nthree\nfour\nfive', sels: [[4, 3, 4, 3]] }],
    ['Alt+Down, "two" and "three" selected: both lines one down', [[1, 0, 2, 3]], ['Alt'], 'ArrowDown',
      { text: 'one\nfour\ntwo\nthree\nfive', sels: [[2, 0, 3, 3]] }],
    ['Shift+Alt+Down, a cursor on "two": copied below, the cursor on the copy', [[1, 2, 1, 2]], ['Shift', 'Alt'], 'ArrowDown',
      { text: 'one\ntwo\ntwo\nthree\nfour\nfive', sels: [[2, 2, 2, 2]] }],
    ['Shift+Alt+Up, a cursor on "two": copied above, the cursor stays on the upper one', [[1, 2, 1, 2]], ['Shift', 'Alt'], 'ArrowUp',
      { text: 'one\ntwo\ntwo\nthree\nfour\nfive', sels: [[1, 2, 1, 2]] }],
    ['Shift+Alt+Down, "two" to the start of "four" selected: two lines copied (not "four")', [[1, 0, 3, 0]], ['Shift', 'Alt'], 'ArrowDown',
      { text: 'one\ntwo\nthree\ntwo\nthree\nfour\nfive', sels: [[3, 0, 5, 0]] }],
    ['Shift+Alt+Up on the last line: copied, the cursor on the upper one', [[4, 4, 4, 4]], ['Shift', 'Alt'], 'ArrowUp',
      { text: 'one\ntwo\nthree\nfour\nfive\nfive', sels: [[4, 4, 4, 4]] }],
    ['Shift+Alt+Down, cursors on "one" and "four": each copied', [[0, 1, 0, 1], [3, 1, 3, 1]], ['Shift', 'Alt'], 'ArrowDown',
      { text: 'one\none\ntwo\nthree\nfour\nfour\nfive', sels: [[1, 1, 1, 1], [5, 1, 5, 1]] }],
    ['Shift+Alt+Up, cursors on "one" and "four": each copied, the cursors on the upper ones', [[0, 1, 0, 1], [3, 1, 3, 1]], ['Shift', 'Alt'], 'ArrowUp',
      { text: 'one\none\ntwo\nthree\nfour\nfour\nfive', sels: [[0, 1, 0, 1], [4, 1, 4, 1]] }],
    ['Alt+Down, cursors on "one" and "three": each line one down', [[0, 0, 0, 0], [2, 0, 2, 0]], ['Alt'], 'ArrowDown',
      { text: 'two\none\nfour\nthree\nfive', sels: [[1, 0, 1, 0], [3, 0, 3, 0]] }],
  ];
  for (const [name, sels, mods, key, want] of cases) {
    await setup(page, sels);
    await chord(page, mods, key);
    check(name, await state(page), want);
  }
  // The copy is one change: the host's undo asked for once by Ctrl+Z (CodeMirror's own history not used).
  await setup(page, [[1, 0, 1, 0]]);
  const before = await page.evaluate(() => window.__history.length);
  await chord(page, ['Shift', 'Alt'], 'ArrowDown');
  await chord(page, ['Control'], 'z');
  const after = await page.evaluate(() => ({ asked: window.__history.length, text: document.querySelector('.CodeMirror').CodeMirror.getValue() }));
  check('Ctrl+Z after a copy asks the host for its undo, once, and CodeMirror undoes nothing itself', { asked: after.asked - before, text: after.text },
    { asked: 1, text: 'one\ntwo\ntwo\nthree\nfour\nfive' });
  check('no page errors', errors, []);
  console.log(ok ? 'move-lines-check: all passed' : 'move-lines-check: FAILED');
  await browser.close(); server.close(); process.exit(ok ? 0 : 1);
})().catch(e => { console.error(e); process.exit(1); });

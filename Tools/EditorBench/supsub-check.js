// The "Superscript and subscript" setting (Settings > Editor, `superSubScript`, off by default; todo F07): with it,
// ^text^ is drawn raised and ~text~ lowered in the visual editor, the HTML the exports render and a copy's HTML;
// ~~text~~ is strikethrough either way, and a lone ~ (1~6) stays text. The text handed back is the file's either way,
// and source mode shows the text as it is. Turning it on or off with the document shown draws it again at once.
//
//   node supsub-check.js
const { openEditor } = require('./harness');

const doc = [
  '# Super and sub',
  '',
  'Water is H~2~O and x^2^ squared; x^2^~i~ both.',
  '',
  '~~struck~~ stays, and 1~6 is a range.',
  ''
].join('\n');

(async () => {
  const { page, errors, mode, flush, load, close } = await openEditor();
  const failures = [];
  const check = (ok, what) => { console.log(`${ok ? 'PASS' : 'FAIL'} ${what}`); if (!ok) failures.push(what); };
  const setting = async on => {
    await page.evaluate(on => window.__deliver('SettingsChanged', { superSubScript: on }), on);
    await new Promise(r => setTimeout(r, 400));
  };
  const look = () => page.evaluate(() => {
    const root = document.querySelector('#ag-editor-id');
    return {
      sup: [...root.querySelectorAll('sup')].map(e => e.textContent),
      sub: [...root.querySelectorAll('sub')].map(e => e.textContent),
      del: root.querySelectorAll('del').length,
    };
  });
  const exported = () => page.evaluate(async () => {
    const muya = window.__typedownMuya;
    muya.markdown = muya.getMarkdown();
    const holder = document.createElement('div');
    holder.innerHTML = await muya.exportHtml();
    return { sup: holder.querySelectorAll('sup').length, sub: holder.querySelectorAll('sub').length, del: holder.querySelectorAll('del').length };
  });
  // The whole first paragraph selected and copied (Ctrl+C): the HTML the clipboard gets.
  const copied = () => page.evaluate(() => {
    const s = window.__typedownMuya.contentState;
    const spans = []; (function walk(bs) { for (const b of bs) { if (b.type === 'span') spans.push(b); if (b.children) walk(b.children); } })(s.blocks);
    const from = spans.find(b => b.text.startsWith('Water')), to = spans.find(b => b.text.startsWith('~~struck'));
    const start = { key: from.key, offset: 0 }, end = { key: to.key, offset: to.text.length };
    s.cursor = { start, end, anchor: start, focus: end }; s.render();
    const holder = document.createElement('div');
    const data = s.getClipBoardData();
    holder.innerHTML = data.html;
    return { sup: holder.querySelectorAll('sup').length, sub: holder.querySelectorAll('sub').length, del: holder.querySelectorAll('del').length, text: data.text };
  });
  try {
    for (const on of [false, true, false]) {
      await mode(false, false);
      await setting(on);
      await load(doc);
      const state = on ? 'on' : 'off';
      const seen = await look();
      if (on) {
        check(JSON.stringify(seen.sup) === '["2","2"]' && JSON.stringify(seen.sub) === '["2","i"]', `${state}: x^2^ raised, H~2~O and ~i~ lowered (sup ${JSON.stringify(seen.sup)}, sub ${JSON.stringify(seen.sub)})`);
      } else {
        check(seen.sup.length === 0 && seen.sub.length === 0, `${state}: no superscript or subscript (${seen.sup.length}, ${seen.sub.length})`);
      }
      check(seen.del === 1, `${state}: ~~struck~~ is strikethrough, and only it (${seen.del})`);
      check(await flush() === doc, `${state}: the text handed back is the file as it was`);
      const html = await exported();
      check(html.sup === (on ? 2 : 0) && html.sub === (on ? 2 : 0) && html.del === 1, `${state}: the export as the editor (sup ${html.sup}, sub ${html.sub}, del ${html.del})`);
      const copy = await copied();
      check(copy.sup === (on ? 2 : 0) && copy.sub === (on ? 2 : 0) && copy.del === 1, `${state}: a copy's HTML as the editor (sup ${copy.sup}, sub ${copy.sub}, del ${copy.del})`);
      check(copy.text.includes('H~2~O and x^2^ squared; x^2^~i~ both.') && copy.text.includes('~~struck~~'), `${state}: a copy's Markdown keeps the marks as written (${JSON.stringify(copy.text)})`);
      // Source mode: the text as it is, nothing raised.
      await mode(true, false);
      const source = await page.evaluate(() => ({ text: document.querySelector('.CodeMirror').CodeMirror.getValue(), sup: document.querySelectorAll('.CodeMirror sup, .CodeMirror sub').length }));
      check(source.text === doc && source.sup === 0, `${state}: source mode shows the text as it is (${source.sup} raised or lowered)`);
    }
    // Turned on and off with the document shown: drawn again at once, the text unchanged.
    await mode(false, false);
    await load(doc);
    await setting(true);
    const switched = await look();
    check(switched.sup.length === 2 && switched.sub.length === 2, `turned on with the document shown: drawn at once (sup ${switched.sup.length}, sub ${switched.sub.length})`);
    check(await flush() === doc, 'turned on with the document shown: the text unchanged');
    await setting(false);
    const back = await look();
    check(back.sup.length === 0 && back.sub.length === 0 && back.del === 1, `turned off again: plain text again (sup ${back.sup.length}, sub ${back.sub.length}, del ${back.del})`);
    check(await flush() === doc, 'turned off again: the text unchanged');
    if (errors.length) failures.push(`page errors: ${errors.join(' | ')}`);
  } finally {
    await close();
  }
  if (failures.length) {
    console.log(`FAIL: ${failures.length}\n  ` + failures.join('\n  '));
    process.exit(1);
  }
  console.log('PASS: ^ ^ and ~ ~ raised and lowered with the setting, in the editor, the export and a copy; text without it');
})().catch(e => { console.error(e); process.exit(1); });

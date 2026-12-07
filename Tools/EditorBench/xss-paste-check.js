// A paste must never run what is on the clipboard, and a copy must never run what is in the document. Payloads go in as
// the host hands a paste to the page (the Paste message: text and HTML, as web pages, Word and plain text give them),
// and documents holding payloads are copied (Copy); nothing may run, and the page may hold no handler, script, frame or
// javascript: address afterwards. The page's Content-Security-Policy is left out (harness bypassCSP).
//
// The 2026-12-07 audit's A4: a link whose text is its own address was made a <span> by innerHTML, and an address with
// "&lt;img onerror=...&gt;" in it became that element.
//
//   node xss-paste-check.js
const { openEditor } = require('./harness');
const { mark, htmlPayloads, scanPage, EDITOR_SCRIPTS } = require('./xss-corpus');

const escapeHtml = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
// An address that is also HTML once decoded: no white space in it (the paste takes a link for its address only then).
const address = id => `http://example.com/<img/src="x"onerror="${mark(id)}">`;
const selfLink = id => `<a href="${escapeHtml(address(id))}">${escapeHtml(address(id))}</a>`;

const pastes = [
  // A4, as a web page's link, and the forms around it.
  ['a link whose text is its address', { html: `<p>see ${selfLink('paste-self-link')}</p>`, text: 'see link' }],
  ['the same in a table cell', { html: `<table><tr><td>a</td><td>${selfLink('paste-self-link-cell')}</td></tr><tr><td>1</td><td>2</td></tr></table>`, text: 'a' }],
  ['the same with the clipboard header', { html: `Version:1.0\r\nStartHTML:0000000105\r\nEndHTML:0000000500\r\nStartFragment:0000000141\r\nEndFragment:0000000460\r\nSourceURL:https://example.com/page\r\n<html><body><!--StartFragment-->${selfLink('paste-self-link-cf')}<!--EndFragment--></body></html>`, text: 'x' }],
  ['an address pasted as text (made a link of itself)', { text: `http://example.com/&lt;img/src=x/onerror=${mark('paste-text-address')}&gt;` }],
  ['an address with a tag in it pasted as text', { text: address('paste-text-address-raw') }],
  // Web content.
  ['a picture with a handler', { html: `<p>a<img src="x" onerror="${mark('paste-img')}">b</p>`, text: 'ab' }],
  ['a javascript: link', { html: `<p><a href="javascript:${mark('paste-link')}">click</a></p>`, text: 'click' }],
  ['an SVG and a frame', { html: `<p>a</p><svg onload="${mark('paste-svg')}"></svg><iframe srcdoc="<script>${mark('paste-iframe')}</script>"></iframe><script>${mark('paste-script')}</script>`, text: 'a' }],
  ['a table with payloads in its cells', { html: `<table><tr><td><p>x<img src=x onerror="${mark('paste-cell-p')}"></p></td><td>a<br><img src=x onerror="${mark('paste-cell-br')}"></td></tr><tr><td>1</td><td>2</td></tr></table>`, text: 'x' }],
  ['a late-loaded picture in <noscript>', { html: `<p>t</p><figure><noscript>&lt;img src="x" onerror="${mark('paste-noscript')}"&gt;</noscript><img src="data:image/gif;base64,R0lGODlhAQABAAAAACH5BAEKAAEALAAAAAABAAEAAAICTAEAOw==" data-src="x" onerror="${mark('paste-lazy')}"></figure>`, text: 't' }],
  ['a code block with markup in it', { html: `<pre class="language-x&quot; onmouseover=&quot;${mark('paste-pre-class')}"><code>&lt;img src=x onerror="${mark('paste-pre')}"&gt;</code></pre>`, text: 'code' }],
  ['a page address that runs', { html: `Version:1.0\r\nStartHTML:0000000105\r\nEndHTML:0000000300\r\nStartFragment:0000000141\r\nEndFragment:0000000260\r\nSourceURL:javascript:${mark('paste-source-url')}\r\n<html><body><!--StartFragment--><a href="x">rel</a><img src="y"><!--EndFragment--></body></html>`, text: 'rel' }],
  ['a mutation payload', { html: `<math><mtext><table><mglyph><style><!--</style><img title="--&gt;&lt;img src=x onerror=${mark('paste-mxss')}&gt;">`, text: 'm' }],
  // Plain text that is HTML: it becomes the document's raw HTML.
  ['<ruby> pasted as text', { text: `<ruby>x<img src=x onerror="${mark('paste-text-ruby')}"></ruby>` }],
  ['a picture pasted as text', { text: `a <img src=x onerror="${mark('paste-text-img')}"> b` }],
  ['an HTML block pasted as text', { text: `<div><svg onload="${mark('paste-text-block')}"></svg><img src=x onerror="${mark('paste-text-block-img')}"></div>` }],
  ['a table pasted as text', { text: `<table><tr><td><img src=x onerror="${mark('paste-text-table')}"></td></tr></table>` }],
  ['a paragraph pasted as text', { text: `<p>x<img src=x onerror="${mark('paste-text-p')}"></p>` }],
  ['a link to script pasted as text', { text: `[x](javascript:${mark('paste-text-link')}) <javascript:${mark('paste-text-autolink')}>` }],
  ['pasted as plain text', { type: 'pasteAsPlainText', text: `<ruby>x<img src=x onerror="${mark('paste-plain-ruby')}"></ruby>`, html: `<img src=x onerror="${mark('paste-plain-html')}">` }],
  // Every raw HTML payload of the corpus, as a web page's HTML and as text.
  ...htmlPayloads.map(([id, html]) => [`corpus ${id} as HTML`, { html: `<p>before</p>${html.replace(/'([\w-]+)'\)/g, "'paste-html-$1')").replace(/\['([\w-]+)'\]/g, "['paste-html-$1']")}<p>after</p>`, text: 'before after' }]),
  ...htmlPayloads.map(([id, html]) => [`corpus ${id} as text`, { text: `before ${html.replace(/'([\w-]+)'\)/g, "'paste-text-$1')").replace(/\['([\w-]+)'\]/g, "['paste-text-$1']")} after` }]),
];

// Documents copied whole: the copy's HTML is made from the Markdown again, raw HTML and all.
const copies = [
  ['a picture with a handler, in a paragraph and in a block', `a <img src="x" onerror="${mark('copy-img')}"> b\n\n<div><img src="y" onerror="${mark('copy-block-img')}"></div>\n\nend\n`],
  ['a code block whose language is markup', '```"><img/src=x/onerror=' + mark('copy-code-info') + '>\ncode\n```\n\nend\n'],
  ['<ruby> and an SVG', `<ruby>x<img src=x onerror="${mark('copy-ruby')}"></ruby> and <svg onload="${mark('copy-svg')}"></svg> <img src="a.svg" onerror="${mark('copy-svg-img')}">\n\nend\n`],
  ['a table and a list', `| a |\n|---|\n| <img src=x onerror="${mark('copy-table')}"> |\n\n- <img src=x onerror="${mark('copy-list')}">\n\nend\n`],
];

(async () => {
  const { page, errors, mode, load, pause, close } = await openEditor({ bypassCSP: true });
  const failures = [];
  const fail = what => { console.log(`FAIL ${what}`); failures.push(what); };
  const pass = what => console.log(`PASS ${what}`);
  const ran = () => page.evaluate(() => (window.__xss || []).slice());
  const look = async what => {
    const found = await page.evaluate(scanPage, EDITOR_SCRIPTS);
    if (found.length) fail(`${what}: ${found.length} thing(s) that could run are on the page\n      ${found.slice(0, 4).join('\n      ')}`);
    return found.length === 0;
  };
  const caretAtEnd = async () => {
    const box = await page.evaluate(() => { const r = document.querySelector('#ag-editor-id > *').getBoundingClientRect(); return { x: r.left + 20, y: r.top + r.height / 2 }; });
    await page.mouse.click(box.x, box.y);
    await page.keyboard.press('End');
    await pause(120);
  };
  try {
    // What the page puts on the clipboard.
    await page.evaluate(() => {
      window.__clip = 0;
      const post = window.chrome.webview.postMessage;
      window.chrome.webview.postMessage = raw => { if (JSON.parse(raw).name === 'SetClipboard') window.__clip++; return post(raw); };
    });
    await mode(false, false);
    let clean = 0, pasted = 0;
    let n = 0;
    for (const [name, paste] of pastes) {
      // A text of its own each time: the page does not load again a text it holds.
      await load(`start ${++n}\n`);
      await pause(120);
      await caretAtEnd();
      await page.evaluate(p => window.__deliver('Paste', { type: p.type || 'normal', text: p.text || '', html: p.html || '' }), paste);
      await pause(350);
      const markdown = await page.evaluate(() => window.__typedownMuya.getMarkdown());
      if (markdown.trim() !== `start ${n}`) pasted++;
      if (await look(`paste: ${name}`)) clean++;
    }
    await pause(1500);
    let executed = await ran();
    if (executed.length) fail(`paste: script from the clipboard ran: ${[...new Set(executed)].join(', ')}`);
    else pass(`paste: none of ${pastes.length} pastes ran script`);
    if (clean === pastes.length) pass('paste: no handler, script, frame or javascript: address is on the page after any of them');
    // The pastes are real: nearly all put something in the document (a few are nothing once sanitized).
    if (pasted < pastes.length * 0.8) fail(`paste: only ${pasted} of ${pastes.length} pastes changed the document - the check is not pasting`);
    else pass(`paste: ${pasted} of ${pastes.length} pastes went into the document`);
    await page.evaluate(() => { window.__xss = []; });

    // A link whose text is its address is still pasted as the address, a harmless one as before.
    await load('begin\n');
    await pause(120);
    await caretAtEnd();
    await page.evaluate(() => window.__deliver('Paste', { type: 'normal', text: 'x', html: '<p>see <a href="https://example.com/a?b=1&amp;c=2">https://example.com/a?b=1&amp;c=2</a> and <a href="https://example.com/t">a title</a></p>' }));
    await pause(400);
    const markdown = await page.evaluate(() => window.__typedownMuya.getMarkdown());
    if (markdown.includes('see https://example.com/a?b=1&c=2 and [a title](https://example.com/t)')) pass('paste: a link whose text is its address is pasted as the address');
    else fail(`paste: a link whose text is its address came out as ${JSON.stringify(markdown)}`);

    // Copies: reading mode too (a reader copies there as well).
    for (const [modeName, readOnly] of [['editing', false], ['reading', true]]) {
      await mode(false, readOnly);
      for (const [name, document] of copies) {
        await load(document);
        await pause(200);
        if (readOnly) {
          await page.evaluate(() => { const r = document.createRange(); r.selectNodeContents(document.querySelector('#ag-editor-id')); const s = getSelection(); s.removeAllRanges(); s.addRange(r); });
        } else {
          await caretAtEnd();
          await page.keyboard.down('Control'); await page.keyboard.press('a'); await page.keyboard.up('Control');
        }
        await pause(150);
        await page.evaluate(() => window.__deliver('Copy', { type: 'normal', copyInfo: null }));
        await pause(300);
        await page.evaluate(() => window.__deliver('Copy', { type: 'copyAsHtml', copyInfo: null }));
        await pause(300);
        await look(`copy (${modeName}): ${name}`);
      }
    }
    await pause(1500);
    executed = await ran();
    if (executed.length) fail(`copy: script from the document ran: ${[...new Set(executed)].join(', ')}`);
    else pass(`copy: none of ${copies.length} documents ran script when copied, editing or reading`);
    const copied = await page.evaluate(() => window.__clip);
    if (copied < copies.length * 2) fail(`copy: the clipboard was set ${copied} time(s) - the check is not copying`);
    else pass(`copy: the clipboard was set ${copied} times`);

    // Not a failure here: placing the caret after text pasted into the middle of an inline <svg> throws (the range's
    // offset is past the drawn element's children), with or without a payload in it - nothing runs for it.
    if (errors.length) console.log(`NOTE the page threw ${errors.length} time(s) placing the caret: ${[...new Set(errors)].slice(0, 2).join(' | ')}`);
  } catch (e) {
    fail(`the check itself failed: ${e.stack || e}`);
  } finally {
    await close();
  }
  console.log(failures.length ? `\n${failures.length} FAILED` : '\nPASS: a paste and a copy run nothing');
  process.exit(failures.length ? 1 : 0);
})();

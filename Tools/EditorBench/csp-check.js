// The editor's page has a Content-Security-Policy (public/index.html): script runs only from the page's own files. A
// second line behind the sanitizer - what a document or the clipboard holds cannot run even where sanitizing missed it.
// Checked here: the policy is the page's and says what it must; what the editor itself does goes on under it and breaks
// none of its rules (formulas, every kind of diagram with each renderer, pictures, styles in a document, highlighted
// code, source mode, a search by regular expression - its worker -, an export); and HTML put on the page past the
// sanitizer does not run (an event handler, a javascript: link, an inline script, a frame, eval).
//
//   node csp-check.js
const { openEditor } = require('./harness');

const GIF = 'data:image/gif;base64,R0lGODlhAQABAAAAACH5BAEKAAEALAAAAAABAAEAAAICTAEAOw==';
const DOC = [
  '# Features',
  '',
  'Inline $E = mc^2$ and a <span style="color: rgb(255, 0, 0)" id="styled">styled span</span> and ![data](' + GIF + ') and ![served](theme/served.gif).',
  '',
  '$$\n\\int_0^1 x^2 \\, dx = \\frac{1}{3}\n$$',
  '',
  '```mermaid\nflowchart LR\n  A[Start] --> B{Choice}\n  B -->|yes| C[End]\n```',
  '',
  '```mermaid\nsequenceDiagram\n  Alice->>Bob: Hello\n```',
  '',
  '```flowchart\nst=>start: Start\ne=>end: End\nst->e\n```',
  '',
  '```sequence\nAlice->Bob: Hello\nBob-->Alice: Hi\n```',
  '',
  '```vega-lite\n{"data":{"values":[{"a":"A","b":3},{"a":"B","b":5}]},"transform":[{"calculate":"datum.b * 2","as":"c"},{"filter":"datum.c > 1"}],"mark":"bar","encoding":{"x":{"field":"a","type":"nominal"},"y":{"field":"c","type":"quantitative"},"color":{"condition":{"test":"datum.c > 7","value":"red"},"value":"blue"}}}\n```',
  '',
  '```js\nconst answer = 42;\n```',
  '',
  'last',
  '',
].join('\n');

(async () => {
  const { page, errors, mode, load, pause, close } = await openEditor({
    beforeLoad: page => page.evaluateOnNewDocument(() => {
      window.__csp = [];
      document.addEventListener('securitypolicyviolation', e => window.__csp.push(`${e.effectiveDirective} blocked ${e.blockedURI || 'inline'} (${(e.sourceFile || '').split('/').pop()}:${e.lineNumber})`));
    }),
  });
  const failures = [];
  const check = (ok, what) => { console.log(`${ok ? 'PASS' : 'FAIL'} ${what}`); if (!ok) failures.push(what); };
  const violations = () => page.evaluate(() => window.__csp.splice(0));
  try {
    // The policy.
    const policy = await page.evaluate(() => document.querySelector('head > meta[http-equiv="Content-Security-Policy"]')?.getAttribute('content') || '');
    const directives = Object.fromEntries(policy.split(';').map(d => d.trim().split(/\s+/)).filter(d => d[0]).map(d => [d[0], d.slice(1).join(' ')]));
    check(!!policy, `the page has a Content-Security-Policy (${policy})`);
    check(directives['script-src'] === "'self'", `script only from the page's own files (script-src ${directives['script-src']})`);
    check(directives['default-src'] === "'self'", `default-src is 'self' (${directives['default-src']})`);
    for (const d of ['object-src', 'base-uri', 'form-action', 'frame-src']) check(directives[d] === "'none'", `${d} is 'none' (${directives[d]})`);
    check(!/unsafe-eval|unsafe-hashes|strict-dynamic/.test(policy) && !/unsafe-inline/.test(policy.replace(/style-src[^;]*/, '')), 'no unsafe-inline (but for styles) and no unsafe-eval anywhere in it');
    const before = await page.evaluate(() => [...document.querySelectorAll('head > *')].findIndex(e => e.matches('meta[http-equiv="Content-Security-Policy"]')) < [...document.querySelectorAll('head > *')].findIndex(e => e.matches('script')));
    check(before, 'the policy comes before the page\'s first script');

    // The editor's own work under it. The served picture is a file of the page's own folder.
    const served = await page.evaluate(() => [...document.querySelectorAll('link[rel="stylesheet"]')].map(l => l.getAttribute('href')).find(Boolean));
    await mode(false, false);
    for (const renderer of ['mermaid', 'pele']) {
      await page.evaluate(r => window.__typedownSetMermaidRenderer(r), renderer);
      await load(DOC.replace('theme/served.gif', served || 'missing.gif').replace('# Features', `# Features (${renderer})`));
      await page.waitForFunction(() => {
        const previews = [...document.querySelectorAll('.ag-container-preview')];
        return previews.length >= 6 && previews.every(p => p.querySelector('svg, .katex') || p.classList.contains('ag-math-error'));
      }, { timeout: 60000 }).catch(() => {});
      await pause(800);
      const state = await page.evaluate(() => {
        const previews = [...document.querySelectorAll('.ag-container-preview')];
        return {
          previews: previews.map(p => `${p.closest('figure, pre')?.getAttribute('data-role') || '?'}:${p.querySelector('svg') ? 'svg' : p.querySelector('.katex') ? 'katex' : p.textContent.trim().slice(0, 40)}`),
          failed: previews.filter(p => p.classList.contains('ag-math-error')).length,
          inlineMath: !!document.querySelector('.ag-math-render .katex'),
          dataPicture: [...document.querySelectorAll('#ag-editor-id img')].filter(i => i.src.startsWith('data:') && i.complete && i.naturalWidth > 0).length,
          styledSpan: getComputedStyle(document.querySelector('#ag-editor-id #user-content-styled') || document.body).color,
          highlighted: !!document.querySelector('#ag-editor-id pre .token'),
          vegaBars: document.querySelectorAll('#ag-editor-id .ag-container-preview svg .mark-rect path').length,
        };
      });
      check(state.previews.length === 6 && state.failed === 0 && state.previews.every(p => /:(svg|katex)$/.test(p)), `${renderer}: the formula block and the five diagrams are drawn (${state.previews.join(', ')})`);
      check(state.inlineMath, `${renderer}: the inline formula is typeset`);
      check(state.vegaBars === 2, `${renderer}: the Vega-Lite chart has its two bars, its expressions worked out (${state.vegaBars})`);
      check(state.dataPicture >= 1, `${renderer}: a data: picture shows`);
      check(state.styledSpan === 'rgb(255, 0, 0)', `${renderer}: a style attribute in the document applies (${state.styledSpan})`);
      check(state.highlighted, `${renderer}: code is highlighted`);
      const broke = await violations();
      check(broke.length === 0, `${renderer}: drawing the document broke none of the policy's rules${broke.length ? `: ${[...new Set(broke)].slice(0, 5).join('; ')}` : ''}`);
    }
    await page.evaluate(() => window.__typedownSetMermaidRenderer('mermaid'));

    // A search by regular expression: tried in a worker made from a blob first.
    await page.evaluate(() => window.__deliver('Search', { value: 'F[a-z]+s', opt: { searchIsCaseSensitive: false, searchIsWholeWord: false, searchIsRegexp: true, selection: { anchor: null, focus: null } } }));
    await pause(1200);
    const highlights = await page.evaluate(() => document.querySelectorAll('#ag-editor-id .ag-highlight, #ag-editor-id .ag-selection').length);
    let broke = await violations();
    check(highlights >= 1 && broke.length === 0, `a search by regular expression finds its match, its worker allowed (${highlights} found${broke.length ? `; ${broke.join('; ')}` : ''})`);
    await page.evaluate(() => window.__deliver('Search', { value: '', opt: { searchIsCaseSensitive: false, searchIsWholeWord: false, searchIsRegexp: false, selection: { anchor: null, focus: null } } }));

    // An export: diagrams drawn again for it.
    await page.evaluate(() => {
      window.__export = null;
      const post = window.chrome.webview.postMessage;
      window.chrome.webview.postMessage = raw => { const m = JSON.parse(raw); if (m.type === 'invoke' && m.name === 'ExportCallback') window.__export = m.args; return post(raw); };
      window.__deliver('Export', { type: 'html', context: 1, basePath: '/tmp', title: 'Document', options: {} });
    });
    await page.waitForFunction(() => window.__export, { timeout: 60000 });
    const exported = await page.evaluate(() => window.__export);
    const svgs = ((exported.html || '').match(/<svg/g) || []).length;
    broke = await violations();
    check(!exported.error && svgs >= 5 && /class="katex/.test(exported.html) && broke.length === 0, `an export draws its diagrams and formulas (${svgs} drawings${exported.error ? `; ${exported.error}` : ''}${broke.length ? `; ${broke.join('; ')}` : ''})`);

    // Source mode and reading mode.
    await mode(true, false);
    await pause(500);
    const source = await page.evaluate(() => !!document.querySelector('.CodeMirror .cm-header, .CodeMirror-line'));
    await mode(false, true);
    await pause(1500);
    const reading = await page.evaluate(() => document.querySelectorAll('.ag-container-preview svg').length);
    broke = await violations();
    check(source && reading >= 5 && broke.length === 0, `source mode and reading mode work (${reading} drawings in reading mode${broke.length ? `; ${broke.join('; ')}` : ''})`);

    // Vega-Lite charts whose data is delimited text: read without a function made from the header (vegaFormats.js).
    const chart = data => '```vega-lite\n' + JSON.stringify({ data, mark: 'bar', encoding: { x: { field: 'a', type: 'nominal' }, y: { field: 'b', type: 'quantitative' } } }) + '\n```\n';
    await mode(false, false);
    await load([
      chart({ values: 'a,b\nA,3\n"B, quoted",5', format: { type: 'csv' } }),
      chart({ values: 'a\tb\nA\t3\nB\t5', format: { type: 'tsv' } }),
      chart({ values: 'A|3\nB|5', format: { type: 'dsv', delimiter: '|', header: ['a', 'b'] } }),
      'last\n',
    ].join('\n'));
    await page.waitForFunction(() => document.querySelectorAll('.ag-container-preview svg').length === 3, { timeout: 30000 }).catch(() => {});
    await pause(500);
    const bars = await page.evaluate(() => [...document.querySelectorAll('.ag-container-preview')].map(p => [...p.querySelectorAll('svg .mark-rect path')].filter(b => b.getBBox().height > 1).length));
    broke = await violations();
    check(bars.join() === '2,2,2' && broke.length === 0, `Vega-Lite charts of CSV, TSV and other delimited data are drawn, two bars each (${bars.join()}${broke.length ? `; ${broke.join('; ')}` : ''})`);

    // HTML on the page past the sanitizer: nothing in it runs.
    await page.evaluate(() => {
      window.__ran = [];
      const holder = document.createElement('div');
      holder.id = 'csp-injected';
      holder.innerHTML = '<img src="missing-x" onerror="window.__ran.push(\'img onerror\')">' +
        '<svg onload="window.__ran.push(\'svg onload\')"></svg>' +
        '<a id="csp-link" href="javascript:window.__ran.push(\'javascript: link\')">l</a>' +
        '<button id="csp-button" onclick="window.__ran.push(\'onclick\')">b</button>' +
        '<details open ontoggle="window.__ran.push(\'ontoggle\')"><summary>s</summary></details>' +
        '<iframe srcdoc="<script>parent.__ran.push(\'iframe srcdoc\')<\/script>"></iframe>' +
        '<iframe src="javascript:parent.__ran.push(\'iframe javascript:\')"></iframe>' +
        '<iframe src="https://example.invalid/frame"></iframe>' +
        '<object data="data:text/html,<script>parent.__ran.push(\'object\')<\/script>"></object>';
      document.body.appendChild(holder);
      const script = document.createElement('script');
      script.textContent = 'window.__ran.push("inline script")';
      holder.appendChild(script);
      const data = document.createElement('script');
      data.src = 'data:text/javascript,window.__ran.push("data: script")';
      holder.appendChild(data);
      const remote = document.createElement('script');
      remote.src = 'https://example.invalid/x.js';
      holder.appendChild(remote);
      const span = document.createElement('span');
      span.setAttribute('onclick', 'window.__ran.push("setAttribute onclick")');
      holder.appendChild(span);
      span.click();
      document.getElementById('csp-button').click();
      document.getElementById('csp-link').click();
      // In a task of the page's own: script the debugger runs (this function) may eval whatever the policy says.
      setTimeout(() => {
        try { eval('window.__ran.push("eval")'); } catch (e) { /* refused */ }
        try { new Function('window.__ran.push("new Function")')(); } catch (e) { /* refused */ }
        try { setTimeout('window.__ran.push("setTimeout string")', 0); } catch (e) { /* refused */ }
      }, 0);
    });
    await pause(1500);
    const ran = await page.evaluate(() => window.__ran);
    const refused = await violations();
    check(ran.length === 0, `nothing put on the page past the sanitizer runs${ran.length ? `: ${ran.join(', ')} ran` : ''}`);
    check(refused.some(v => /^script-src/.test(v)) && refused.some(v => /^frame-src/.test(v)) && refused.some(v => /^object-src/.test(v)), `and it is the policy that refuses it (${refused.length} refusals: ${[...new Set(refused.map(v => v.split(' ')[0]))].join(', ')})`);
    check((await page.evaluate(() => { const b = document.createElement('base'); b.href = 'https://example.invalid/'; document.head.appendChild(b); const moved = document.baseURI.startsWith('https://example.invalid'); b.remove(); return moved; })) === false, 'a <base> does not move the page\'s addresses');

    check(errors.length === 0, `the page threw nothing${errors.length ? `: ${[...new Set(errors)].slice(0, 3).join(' | ')}` : ''}`);
  } catch (e) {
    check(false, `the check itself failed: ${e.stack || e}`);
  } finally {
    await close();
  }
  console.log(failures.length ? `\n${failures.length} FAILED` : '\nPASS: the page\'s Content-Security-Policy holds and breaks nothing');
  process.exit(failures.length ? 1 : 0);
})();

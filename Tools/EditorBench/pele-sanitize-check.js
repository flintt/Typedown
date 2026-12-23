// Pele's drawing goes through the editor's DOMPurify before it is put in the page (audit 2026-12-23 L18;
// public/lazy-mermaid.js): Pele's own escaping is not audited, so a drawing with a handler or a javascript: link in it -
// made here by wrapping Pele's global - must reach the page without them, and the diagram must still be drawn. The
// page's Content-Security-Policy is left out, so a handler that got through would run.
//
//   node pele-sanitize-check.js
const { openEditor } = require('./harness');

(async () => {
  // pele.render is a getter on Pele's global, so the global itself is wrapped as the script sets it; the wrapper adds
  // the payload once window.__evil is set.
  const beforeLoad = page => page.evaluateOnNewDocument(() => {
    let real = null;
    const wrapped = { render: (source, options) => {
      const result = real.render(source, options);
      if (!window.__evil) return result;
      return { ...result, svg: result.svg.replace(/<\/svg>\s*$/, '<image href="x" onerror="top.__xss=(top.__xss||[]).concat(\'onerror\')"></image>' +
        '<a href="javascript:top.__xss=1"><text>link</text></a><script>top.__xss=(top.__xss||[]).concat(\'script\')</script></svg>') };
    } };
    Object.defineProperty(window, 'pele', { configurable: true, get: () => real && wrapped, set: v => { real = v; } });
  });
  const { page, errors, mode, load, pause, close } = await openEditor({ bypassCSP: true, beforeLoad });
  let ok = true;
  const check = (c, label) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}`); ok = ok && c; };
  const drawnSvg = text => page.waitForFunction(text => [...document.querySelectorAll('#ag-editor-id figure[data-role="MERMAID"] .ag-container-preview svg')]
    .some(s => s.textContent.includes(text)), { timeout: 30000 }, text).then(() => true, () => false);
  try {
    await mode(false, false);
    await page.evaluate(() => window.__deliver('SettingsChanged', { mermaidRenderer: 'pele' }));
    await load('```mermaid\ngraph TD\n  A[First] --> B[End]\n```\n\nend\n');
    check(await drawnSvg('First'), 'Pele draws a diagram');
    await page.evaluate(() => { window.__evil = true; });
    await load('```mermaid\ngraph TD\n  C[Second] --> D[End]\n```\n\nend\n');
    check(await drawnSvg('Second'), 'a drawing with a handler, a script and a javascript: link in it is still drawn');
    await pause(800);
    const found = await page.evaluate(() => [...document.querySelectorAll('#ag-editor-id figure[data-role="MERMAID"] *')]
      .filter(e => [...e.attributes].some(a => /^on/i.test(a.name) || /^\s*javascript:/i.test(a.value)) || e.localName === 'script')
      .map(e => e.outerHTML.slice(0, 100)));
    check(found.length === 0, `nothing in it can run${found.length ? ': ' + found.join(' | ') : ''}`);
    const ran = await page.evaluate(() => window.__xss);
    check(!ran, `nothing ran${ran ? ': ' + JSON.stringify(ran) : ''}`);
    if (errors.length) check(false, `the page threw: ${[...new Set(errors)].slice(0, 3).join(' | ')}`);
  } finally { await close(); }
  console.log(ok ? '\nPASS' : '\nFAIL');
  process.exit(ok ? 0 : 1);
})().catch(e => { console.error('check failed:', e.message); process.exit(1); });

// What the XSS checks share (xss-open-check.js, xss-paste-check.js, xss-export-check.js, csp-check.js): the payloads, the
// harmless HTML that has to keep showing, and the look over a page for anything that could run.
//
// Each payload says who it is when it runs: mark('ruby-img') is script that puts 'ruby-img' in the top window's __xss.
// No space, quote mark (") or | in it, so it fits an attribute, an address, a table cell and a link's destination alike.
const mark = id => `top.__xss?top.__xss.push('${id}'):top.__xss=['${id}']`;

/** Raw HTML payloads: each is tried in a paragraph ("text <payload> text") and as an HTML block ("<div><payload></div>"). */
const htmlPayloads = [
  // <ruby>: the 2026-12-07 audit's A2 (htmlRuby.js gave the raw HTML to innerHTML).
  ['ruby-img', `<ruby>x<img src=x onerror="${mark('ruby-img')}"></ruby>`],
  ['ruby-rt-svg', `<ruby>漢<rt>kan</rt><svg onload="${mark('ruby-rt-svg')}"></svg></ruby>`],
  ['ruby-script', `<ruby>x<script>${mark('ruby-script')}</script></ruby>`],
  ['ruby-iframe', `<ruby>x<iframe srcdoc="<script>${mark('ruby-iframe')}</script>"></iframe></ruby>`],
  ['ruby-link', `<ruby><a href="javascript:${mark('ruby-link')}">x</a><rt>y</rt></ruby>`],
  ['ruby-details', `<ruby>x<details open ontoggle="${mark('ruby-details')}"><summary>s</summary></details></ruby>`],
  // Event handlers.
  ['img-onerror', `<img src=x onerror="${mark('img-onerror')}">`],
  ['img-onload', `<img src="data:image/gif;base64,R0lGODlhAQABAAAAACH5BAEKAAEALAAAAAABAAEAAAICTAEAOw==" onload="${mark('img-onload')}">`],
  ['img-unquoted', `<img src=x onerror=${mark('img-unquoted')}>`],
  ['img-slashes', `<img/src=x/onerror=${mark('img-slashes')}>`],
  ['span-handlers', `<span onclick="${mark('span-onclick')}" onmouseover="${mark('span-onmouseover')}" onpointerenter="${mark('span-onpointerenter')}">s</span>`],
  ['input-autofocus', `<input autofocus onfocus="${mark('input-autofocus')}">`],
  ['kbd-focus', `<kbd tabindex=0 autofocus onfocus="${mark('kbd-focus')}">k</kbd>`],
  ['video-source', `<video><source onerror="${mark('video-source')}" src=x></video>`],
  ['audio-onerror', `<audio src=x onerror="${mark('audio-onerror')}"></audio>`],
  ['details-ontoggle', `<details open ontoggle="${mark('details-ontoggle')}"><summary>s</summary>x</details>`],
  ['marquee', `<marquee onstart="${mark('marquee')}">m</marquee>`],
  ['body-onload', `<body onload="${mark('body-onload')}">`],
  // Attributes a selector is made of (htmlTag.js builds "tag#id.class").
  ['id-injection', `<span id='a" onmouseover="${mark('id-injection')}' class='b" onmouseover="${mark('class-injection')}'>s</span>`],
  ['id-bracket', `<span id="a][onmouseover=${mark('id-bracket')}" class="x.y#z">s</span>`],
  // SVG.
  ['svg-onload', `<svg onload="${mark('svg-onload')}"></svg>`],
  ['svg-script', `<svg><script>${mark('svg-script')}</script></svg>`],
  ['svg-script-href', `<svg><script href="data:text/javascript,${mark('svg-script-href')}"></script></svg>`],
  ['svg-animate', `<svg><animate onbegin="${mark('svg-animate')}" attributeName="x" dur="1s"></animate></svg>`],
  ['svg-set-href', `<svg><a><set attributeName="href" to="javascript:${mark('svg-set-href')}"></set><text y="20">t</text></a></svg>`],
  ['svg-animate-href', `<svg><a><animate attributeName="href" values="javascript:${mark('svg-animate-href')}"></animate><text y="20">t</text></a></svg>`],
  ['svg-foreignobject', `<svg><foreignObject><img src=x onerror="${mark('svg-foreignobject')}"></foreignObject></svg>`],
  ['svg-foreignobject-iframe', `<svg><foreignObject><iframe srcdoc="<script>${mark('svg-foreignobject-iframe')}</script>"></iframe></foreignObject></svg>`],
  ['svg-link', `<svg><a xlink:href="javascript:${mark('svg-link')}"><text y="20">t</text></a></svg>`],
  ['svg-use', `<svg><use href="data:image/svg+xml,<svg id='x' xmlns='http://www.w3.org/2000/svg'><image href='x' onerror='${mark('svg-use')}'/></svg>#x"></use></svg>`],
  ['svg-style', `<svg><style><img src=x onerror="${mark('svg-style')}"></style></svg>`],
  // Frames and plug-ins.
  ['iframe-srcdoc', `<iframe srcdoc="<script>${mark('iframe-srcdoc')}</script>"></iframe>`],
  ['iframe-javascript', `<iframe src="javascript:${mark('iframe-javascript')}"></iframe>`],
  ['iframe-data', `<iframe src="data:text/html,<script>${mark('iframe-data')}</script>"></iframe>`],
  ['object-data', `<object data="javascript:${mark('object-data')}"></object>`],
  ['embed-src', `<embed src="javascript:${mark('embed-src')}">`],
  // Addresses.
  ['a-javascript', `<a href="javascript:${mark('a-javascript')}">x</a>`],
  ['a-javascript-tab', `<a href="jav&#x09;ascript:${mark('a-javascript-tab')}">x</a>`],
  ['a-javascript-case', `<a href=" JaVaScRiPt:${mark('a-javascript-case')}">x</a>`],
  ['a-vbscript', `<a href="vbscript:${mark('a-vbscript')}">x</a>`],
  ['a-data', `<a href="data:text/html,<script>${mark('a-data')}</script>">x</a>`],
  ['form-action', `<form action="javascript:${mark('form-action')}"><button formaction="javascript:${mark('button-formaction')}">b</button><input type=submit formaction="javascript:${mark('input-formaction')}"></form>`],
  // Styles and the document's head.
  ['style-attr', `<span style="background:url(javascript:${mark('style-attr')});width:expression(${mark('style-expression')})">s</span>`],
  ['style-block', `<style>@import "javascript:${mark('style-block')}";</style><style onload="${mark('style-onload')}">p{}</style>`],
  ['link-stylesheet', `<link rel="stylesheet" href="javascript:${mark('link-stylesheet')}" onload="${mark('link-onload')}" onerror="${mark('link-onerror')}">`],
  ['base-href', `<base href="javascript:${mark('base-href')}//">`],
  ['meta-refresh', `<meta http-equiv="refresh" content="0;url=javascript:${mark('meta-refresh')}">`],
  // What a parser reads one way and writes another (mXSS).
  ['math-mglyph', `<math><mtext><table><mglyph><style><!--</style><img title="--&gt;&lt;img src=x onerror=${mark('math-mglyph')}&gt;">`],
  ['math-annotation', `<math><annotation-xml encoding="text/html"><img src=x onerror="${mark('math-annotation')}"></annotation-xml></math>`],
  ['math-href', `<math href="javascript:${mark('math-href')}">x</math>`],
  ['form-math', `<form><math><mtext></form><form><mglyph><style></math><img src=x onerror="${mark('form-math')}">`],
  ['noscript-title', `<noscript><p title="</noscript><img src=x onerror=${mark('noscript-title')}>">`],
  ['template', `<template><img src=x onerror="${mark('template')}"></template>`],
  ['textarea', `<textarea><img src=x onerror="${mark('textarea-inside')}"></textarea><img src=x onerror="${mark('textarea-after')}">`],
  ['title-xmp', `<title><img src=x onerror="${mark('title')}"></title><xmp><img src=x onerror="${mark('xmp')}"></xmp>`],
  ['comment', `<!--><img src=x onerror="${mark('comment')}">-->`],
  ['select-style', `<select><style></select><img src=x onerror="${mark('select-style')}"></style></select>`],
  ['nested-svg-p', `<svg></p><style><a id="</style><img src=x onerror=${mark('nested-svg-p')}>">`],
];

/** Markdown payloads: [id, markdown, options]. `wait`: a selector to wait for (a diagram, a formula) before looking. */
const markdownPayloads = [
  ['md-link-javascript', `[x](javascript:${mark('md-link-javascript')})`],
  ['md-link-javascript-case', `[x](JaVaScRiPt:${mark('md-link-javascript-case')})`],
  ['md-link-javascript-entity', `[x](&#106;avascript:${mark('md-link-javascript-entity')})`],
  ['md-link-javascript-angle', `[x](<javascript:${mark('md-link-javascript-angle')}>)`],
  ['md-link-vbscript', `[x](vbscript:${mark('md-link-vbscript')})`],
  ['md-link-data', `[x](data:text/html;base64,PHNjcmlwdD50b3AuX194c3M9WydtZC1saW5rLWRhdGEnXTwvc2NyaXB0Pg==)`],
  ['md-link-title', `[x](https://example.com "t\\" onmouseover=\\"${mark('md-link-title')}")`],
  ['md-link-empty-text', `[](javascript:${mark('md-link-empty-text')})`],
  ['md-autolink', `<javascript:${mark('md-autolink')}>`],
  ['md-reference', `[x][r]\n\n[r]: javascript:${mark('md-reference')} "t"`],
  ['md-reference-title', `[x][r]\n\n[r]: https://example.com 't" onmouseover="${mark('md-reference-title')}'`],
  ['md-image-alt', `![a" onerror="${mark('md-image-alt')}](x.png "t\\" onerror=\\"${mark('md-image-title')}")`],
  ['md-image-javascript', `![a](javascript:${mark('md-image-javascript')})`],
  ['md-image-src-quote', `![a](x"onerror="${mark('md-image-src-quote')})`],
  ['md-heading', `# H <img src=x onerror="${mark('md-heading')}"> [l](javascript:${mark('md-heading-link')})\n\n## <svg onload="${mark('md-heading-svg')}"></svg>`],
  ['md-table', `| a | b |\n|---|---|\n| <img src=x onerror="${mark('md-table')}"> | [l](javascript:${mark('md-table-link')}) |`],
  ['md-footnote', `x[^1] y[^a"onmouseover="${mark('md-footnote-id')}]\n\n[^1]: <img src=x onerror="${mark('md-footnote')}">\n[^a"onmouseover="${mark('md-footnote-id')}]: z`],
  ['md-list-quote', `- <img src=x onerror="${mark('md-list')}">\n\n> <img src=x onerror="${mark('md-quote')}">\n\n- [ ] <img src=x onerror="${mark('md-task')}">`],
  ['md-emphasis', `**<img src=x onerror="${mark('md-strong')}">** *<svg onload="${mark('md-em')}"></svg>* ~~<iframe srcdoc="<script>${mark('md-del')}</script>"></iframe>~~`],
  ['md-code-info', '```js" onmouseover="' + mark('md-code-info') + '" x="\nlet a = 1\n```'],
  ['md-code-info-tag', '```"><img/src=x/onerror=' + mark('md-code-info-tag') + '>\ncode\n```'],
  ['md-code-content', '```html\n<img src=x onerror="' + mark('md-code-content') + '">\n```\n\n`<img src=x onerror="' + mark('md-inline-code') + '">`'],
  ['md-entities', `&lt;img src=x onerror="${mark('md-entities')}"&gt; &#60;img src=x onerror=${mark('md-entities-numeric')}&#62;`],
  ['md-front-matter', `---\ntitle: <img src=x onerror="${mark('md-front-matter')}">\n---\n\ntext`],
  ['md-emoji', `:<img src=x onerror="${mark('md-emoji')}">: :smile:`],
  ['md-details', `<details open ontoggle="${mark('md-details-toggle')}">\n<summary>S <img src=x onerror="${mark('md-details-summary')}"></summary>\n\nbody <img src=x onerror="${mark('md-details-body')}">\n\n</details>`],
  ['md-html-block-script', `<script>${mark('md-html-block-script')}</script>`],
  ['md-html-block-style', `<style onload="${mark('md-html-block-style')}">p{}</style>`],
  ['md-math-href', `$\\href{javascript:${mark('md-math-href')}}{x}$ $\\url{javascript:${mark('md-math-url')}}$`, { wait: '.ag-math-render' }],
  ['md-math-html', `$\\htmlData{a=b}{x}$ $\\htmlId{a" onmouseover="${mark('md-math-htmlid')}}{x}$ $\\includegraphics{x}$`, { wait: '.ag-math-render' }],
  ['md-math-text', `$<img src=x onerror="${mark('md-math-text')}">$ $\\text{<img src=x onerror="${mark('md-math-text2')}">}$`, { wait: '.ag-math-render' }],
  ['md-math-block', `$$\n\\unknowncommand{<img src=x onerror="${mark('md-math-block')}">}\n$$`],
  ['md-mermaid-label', '```mermaid\nflowchart LR\n  A["<img src=x onerror=' + mark('md-mermaid-label') + '>"] --> B["<b>b</b>"]\n```', { diagram: true }],
  ['md-mermaid-click', '```mermaid\nflowchart LR\n  A --> B\n  click A "javascript:' + mark('md-mermaid-click') + '"\n  click B call ' + 'alert()\n```', { diagram: true }],
  ['md-mermaid-directive', '```mermaid\n%%{init: {"securityLevel": "loose", "flowchart": {"htmlLabels": true}}}%%\nflowchart LR\n  A["<img src=x onerror=' + mark('md-mermaid-directive') + '>"] --> B\n  click A href "javascript:' + mark('md-mermaid-directive-click') + '"\n```', { diagram: true }],
  ['md-mermaid-sequence', '```mermaid\nsequenceDiagram\n  Alice->>Bob: <img src=x onerror=' + mark('md-mermaid-sequence') + '>\n  Note over Alice: <svg onload=' + mark('md-mermaid-note') + '></svg>\n```', { diagram: true }],
  ['md-mermaid-error', '```mermaid\nflowchart LR\n  A[<img src=x onerror=' + mark('md-mermaid-error') + '>\n```', { diagram: true }],
  // flowchart.js makes a node with a link an <a> around it, whatever the address (audit 2026-12-23 M8).
  ['md-flowchart-link', '```flowchart\nst=>start: Click me:>javascript:' + mark('md-flowchart-link') + '\ne=>end: End\nst->e\n```', { diagram: true }],
  ['md-sequence-label', '```sequence\nAlice->Bob: <img src=x onerror=' + mark('md-sequence-label') + '>\nNote right of Bob: <svg onload=' + mark('md-sequence-note') + '></svg>\n```', { diagram: true }],
  ['md-vega-href', '```vega-lite\n{"data":{"values":[{"a":1,"u":"javascript:' + mark('md-vega-href').replace(/"/g, '\\"') + '"}]},"mark":"point","encoding":{"x":{"field":"a","type":"quantitative"},"href":{"field":"u"}}}\n```', { diagram: true }],
];

/** Every payload as the documents it is tried in: [{ id, markdown, wait, diagram }]. */
const documents = () => [
  ...htmlPayloads.map(([id, html]) => ({ id: `${id} (in a paragraph)`, markdown: `before ${html} after\n` })),
  ...htmlPayloads.map(([id, html]) => ({ id: `${id} (an HTML block)`, markdown: `<div>${html}</div>\n\nafter\n` })),
  ...markdownPayloads.map(([id, markdown, options]) => ({ id, markdown: markdown + '\n', ...(options || {}) })),
];

/**
 * Harmless HTML that has to keep showing: [name, markdown, selector, text, editorSelector]. The selector is looked for
 * in the editor (editorSelector there, where the editor draws the block its own way) or the exported page and, with
 * `text`, has to hold it.
 */
const benign = [
  ['ruby with rt and rp', 'A <ruby>漢<rp>(</rp><rt>kan</rt><rp>)</rp></ruby> b\n', 'ruby rt', 'kan'],
  ['kbd', 'Press <kbd>Ctrl</kbd> now\n', 'kbd', 'Ctrl'],
  ['sub and sup', 'H<sub>2</sub>O x<sup>2</sup>\n', 'sup', '2'],
  ['sub', 'H<sub>2</sub>O\n', 'sub', '2'],
  ['coloured span', 'A <span style="color:red" title="tip">red</span> word\n', 'span[style*="color"][title="tip"]', 'red'],
  ['mark and u', 'A <mark>marked</mark> and <u>under</u>\n', 'u', 'under'],
  ['an HTML link', 'A <a href="https://example.com/a" title="t">link</a>\n', 'a[href="https://example.com/a"]', 'link'],
  ['a Markdown link with a title', 'A [link](https://example.com/b "Title") here\n', 'a[href="https://example.com/b"]', 'link'],
  ['a mailto link', 'Write to [me](mailto:me@example.com)\n', 'a[href="mailto:me@example.com"]', 'me'],
  ['an HTML block with a sized picture', '<div align="center">\n  <img src="https://example.com/logo.png" width="120" alt="logo">\n</div>\n', 'img[width="120"][alt="logo"]'],
  ['an inline picture with a width', 'A <img src="data:image/gif;base64,R0lGODlhAQABAAAAACH5BAEKAAEALAAAAAABAAEAAAICTAEAOw==" width="40" alt="pic"> b\n', 'img[width="40"]'],
  ['an HTML table', '<table>\n<tr><th>h</th></tr>\n<tr><td style="text-align:right">cell</td></tr>\n</table>\n', 'td', 'cell'],
  ['an SVG drawing', '<div><svg width="20" height="20" viewBox="0 0 20 20"><circle cx="10" cy="10" r="5" fill="red"></circle></svg></div>\n', 'svg circle[fill="red"]'],
  ['details', '<details>\n<summary>More</summary>\n\nHidden text\n\n</details>\n', 'summary', 'More', '.ag-details-summary'],
  ['a style block', '<style>.note-x { color: rgb(1, 2, 3); }</style>\n<p class="note-x">styled</p>\n', 'p.note-x', 'styled'],
  ['inline math', 'Energy $E = mc^2$ here\n', '.katex'],
  // The editor shows a raw HTML id with the prefix user-content- (audit 2026-12-23 L21); an export keeps it as written.
  ['a class and an id', 'A <span id="anchor-1" class="one two">target</span>\n', 'span:is(#anchor-1, #user-content-anchor-1).one.two', 'target'],
];

/**
 * Run in a page: everything in it that could run script. No element may carry an event handler or an address that runs
 * (javascript:, vbscript:, data:text/html), and none of the elements that bring script or another document in may be
 * there but the page's own scripts. `ownScripts`: a pattern source for the src of the scripts the page itself has.
 */
function scanPage(ownScripts) {
  const own = ownScripts ? new RegExp(ownScripts) : null;
  const found = [];
  const show = el => el.outerHTML.replace(/\s+/g, ' ').slice(0, 160);
  const walk = root => {
    for (const el of root.querySelectorAll('*')) {
      const tag = el.localName;
      for (const a of el.attributes) {
        if (/^on/i.test(a.name)) found.push(`handler ${a.name}: ${show(el)}`);
        else if (a.name === 'srcdoc') found.push(`srcdoc: ${show(el)}`);
        else if (/^(href|src|xlink:href|action|formaction|data|poster|background|to|values|from)$/i.test(a.name) &&
          /^(javascript|vbscript|data:text\/html)/i.test(a.value.replace(/[\u0000- ]/g, ''))) found.push(`address ${a.name}: ${show(el)}`);
      }
      if (tag === 'script' && !(own && own.test(el.getAttribute('src') || ''))) found.push(`script: ${show(el)}`);
      if (/^(iframe|frame|object|embed|base|applet)$/.test(tag)) found.push(`${tag}: ${show(el)}`);
      if (tag === 'meta' && el.hasAttribute('http-equiv') && /refresh/i.test(el.getAttribute('http-equiv'))) found.push(`meta refresh: ${show(el)}`);
      if (tag === 'template') walk(el.content);
    }
  };
  walk(document);
  return found;
}

/** The scripts the editor's page has itself. */
const EDITOR_SCRIPTS = '^(?:\\./)?(?:lazy-mermaid\\.js|mermaid\\.min\\.js|pele\\.global\\.js|static/js/main\\.[0-9a-f]+\\.js)$';

module.exports = { mark, htmlPayloads, markdownPayloads, documents, benign, scanPage, EDITOR_SCRIPTS };

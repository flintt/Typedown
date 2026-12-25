// A read-only comparison of two texts (ReviewPayload.compare: a host's tab that shows one text against another, in
// reading mode - two versions of a document compared, the user's request of 2026-12-25). The newer text is drawn with
// review mode's marks against the older; nothing typed goes in, nothing is accepted or rejected, no revisions are
// reported back (ReviewState), and where next and previous went and how many differences there are is told instead
// (ReviewPosition). Its three views: the marks, the newer text alone, the older alone over it with the host's banner.
// Then how long a long document's comparison takes: a 6,000-line document with 40 scattered changes and with 600, and two
// texts with nothing in common - time to FileLoaded, to the first paint, to the count of differences, and the longest
// task the page ran meanwhile (each against the same text loaded with no comparison).
//
//   node review-compare-check.js            the checks and the timings
const { openEditor } = require('./harness');

// A long document from a fixed seed: headings, paragraphs, lists, fenced code, tables.
function longDocument(lines, seed = 20261225) {
    let s = seed >>> 0;
    const rnd = () => ((s = (Math.imul(s, 1664525) + 1013904223) >>> 0) / 4294967296);
    const int = (a, b) => a + Math.floor(rnd() * (b - a + 1));
    const pick = list => list[Math.floor(rnd() * list.length)];
    const syl = ['ka', 'lo', 'mi', 'ten', 'ra', 'vo', 'su', 'pel', 'dra', 'ni', 'qua', 'zor', 'be', 'tis', 'ham', 'gu'];
    const word = () => { let w = ''; for (let i = int(1, 3); i > 0; i--) w += pick(syl); return w; };
    const words = n => Array.from({ length: n }, word).join(' ');
    const sentence = () => { const t = words(int(5, 11)); return t[0].toUpperCase() + t.slice(1) + '.'; };
    const out = [];
    let section = 0;
    while (out.length < lines) {
        const r = rnd();
        if (r < 0.06) out.push(`## Section ${++section} ${words(2)}`, '');
        else if (r < 0.5) out.push(Array.from({ length: int(1, 3) }, sentence).join(' '), '');
        else if (r < 0.7) { for (let i = int(2, 5); i > 0; i--) out.push(`- ${words(int(3, 8))}`); out.push(''); }
        else if (r < 0.8) { out.push('```js'); for (let i = int(2, 6); i > 0; i--) out.push(`const ${word()} = ${int(1, 999)}; // ${words(3)}`); out.push('```', ''); }
        else if (r < 0.88) { out.push('| a | b | c |', '|---|---|---|'); for (let i = int(2, 4); i > 0; i--) out.push(`| ${word()} | ${word()} | ${int(1, 99)} |`); out.push(''); }
        else out.push(`1. ${words(4)}`, `2. ${words(5)}`, `3. ${words(3)}`, '');
    }
    return { text: out.slice(0, lines).join('\n') + '\n', rnd, words, sentence };
}

// The same document with `count` changes spread through it: a word changed, a paragraph put in, one taken out, a list
// item added, a table cell changed, a heading reworded.
function changed(text, count, rnd, words, sentence) {
    const lines = text.split('\n');
    const step = Math.floor(lines.length / (count + 1));
    for (let i = count; i >= 1; i--) {
        let at = i * step;
        while (at < lines.length - 1 && lines[at] === '') at++;
        const line = lines[at];
        const kind = i % 6;
        if (line.startsWith('```') || line.startsWith('const ') || line.startsWith('|---')) { lines[at] = line.replace(/(\d+)/, '$1 + 1'); continue; }
        if (kind === 0 && line.length > 20) lines[at] = line.replace(/\b(\w+)\b/, words(1));
        else if (kind === 1) lines.splice(at, 0, sentence() + ' ' + sentence(), '');
        else if (kind === 2 && line && !line.startsWith('#') && !line.startsWith('|')) lines.splice(at, line.startsWith('- ') ? 1 : 2);
        else if (kind === 3 && line.startsWith('- ')) lines.splice(at + 1, 0, `- ${words(4)}`);
        else if (kind === 4 && line.startsWith('|')) lines[at] = line.replace(/\| (\w+) \|/, `| ${words(1)} |`);
        else if (kind === 5 && line.startsWith('##')) lines[at] = line + ' ' + words(1);
        else lines[at] = line + ' ' + words(2);
    }
    void rnd;
    return lines.join('\n');
}

(async () => {
    const { page, errors, mode, flush, pause, close } = await openEditor();
    let ok = true;
    const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${!c && detail !== undefined ? ' - ' + JSON.stringify(detail) : ''}`); ok = ok && c; };
    const marks = () => page.evaluate(() => ({
        ins: document.querySelectorAll('#ag-editor-id .ag-review-ins').length,
        del: document.querySelectorAll('#ag-editor-id .ag-review-del-before, #ag-editor-id .ag-review-del-after, #ag-editor-id .ag-review-strip, .ag-review-ghost').length,
    }));
    const original = () => page.evaluate(() => document.getElementById('td-review-original')?.innerText ?? null);
    const position = () => page.evaluate(() => window.__last.ReviewPosition ?? null);
    let loadId = 100;
    // A load as the host sends it; resolves once the page has reported it and told the comparison's count (when it is one).
    const load = async (text, review) => {
        const id = ++loadId;
        await page.evaluate(({ text, id, review }) => {
            delete window.__last.FileLoaded;
            delete window.__last.ReviewPosition;
            delete window.__last.LoadDrawn;
            window.__longest = 0;
            window.__t0 = performance.now();
            window.__deliver('LoadFile', { text, loadId: id, basePath: '/tmp', review });
        }, { text, id, review });
        await page.waitForFunction(id => window.__last.FileLoaded?.loadId === id, { timeout: 120000 }, id);
        const loaded = await page.evaluate(() => performance.now() - window.__t0);
        let counted = null;
        if (review?.compare) {
            await page.waitForFunction(id => window.__last.ReviewPosition?.loadId === id, { timeout: 120000 }, id);
            counted = await page.evaluate(() => window.__countedAt - window.__t0);
        }
        await page.waitForFunction(id => window.__last.LoadDrawn?.loadId === id || window.__last.FileLoaded?.loadId === id, { timeout: 120000 }, id);
        await pause(1500);
        const drawn = await page.evaluate(() => window.__last.LoadDrawn ?? null);
        const longest = await page.evaluate(() => window.__longest);
        return { loaded: Math.round(loaded), counted: counted === null ? null : Math.round(counted), firstPaint: drawn?.firstPaintMs ?? null, longest: Math.round(longest), position: await position() };
    };
    try {
        // The longest task the page runs (the main thread held: nothing on screen moves), and when the count came.
        await page.evaluate(() => {
            window.__longest = 0;
            new PerformanceObserver(list => { for (const e of list.getEntries()) window.__longest = Math.max(window.__longest, e.duration); }).observe({ type: 'longtask', buffered: false });
            const post = window.chrome.webview.postMessage;
            window.chrome.webview.postMessage = raw => {
                try { if (JSON.parse(raw).name === 'ReviewPosition') window.__countedAt = performance.now(); } catch (e) { /* not ours */ }
                return post(raw);
            };
        });
        await mode(false, true);

        // ---- a small comparison ----
        const older = '# Title\n\nThe cat sat.\n\nGone paragraph.\n\nThe end.\n';
        const newer = '# Title\n\nThe cat sat today.\n\nThe end.\n';
        const labels = { original: 'Older: a version (read-only)' };
        let r = await load(newer, { on: true, view: 'markup', baseline: older, revisions: [], compare: true, labels });
        check(r.position && r.position.count === 2 && r.position.at === 0, 'two differences counted, none gone to yet', r.position);
        const m = await marks();
        check(m.ins > 0 && m.del > 0, 'an insertion and a deletion are marked', m);
        await pause(800);
        check(await page.evaluate(() => !window.__last.ReviewState), 'no revisions reported to the host', await page.evaluate(() => window.__last.ReviewState));
        check(await page.evaluate(() => document.body.classList.contains('read-only')), 'reading mode: the page is read-only');

        // Next and previous: the place told each time.
        await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'next' }));
        await pause(300);
        check((await position())?.at === 1, 'next: the first of two', await position());
        await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'next' }));
        await pause(300);
        check((await position())?.at === 2, 'next again: the second', await position());
        await page.keyboard.down('Alt'); await page.keyboard.press('ArrowUp'); await page.keyboard.up('Alt');
        await pause(300);
        check((await position())?.at === 1, 'Alt+Up: back to the first', await position());
        check(await page.evaluate(() => document.querySelectorAll('.td-review-current').length) > 0, 'the one gone to is outlined');

        // Nothing typed, accepted or rejected changes the text.
        await page.click('#ag-editor-id p');
        await page.keyboard.type('typed');
        await page.keyboard.press('Enter');
        await page.keyboard.press('Backspace');
        await page.keyboard.down('Alt'); await page.keyboard.press('Enter'); await page.keyboard.up('Alt');
        await page.keyboard.down('Alt'); await page.keyboard.press('Backspace'); await page.keyboard.up('Alt');
        for (const command of ['accept', 'reject', 'acceptAll', 'rejectAll'])
            await page.evaluate(command => window.__deliver('ReviewCommand', { command }), command);
        await pause(500);
        check((await flush()) === newer, 'typing, Alt+Enter, Alt+Backspace and the host\'s accept and reject change nothing', await flush());
        check(await page.evaluate(() => !window.__last.MarkdownChange), 'no change reported', await page.evaluate(() => window.__last.MarkdownChange));
        check((await marks()).ins > 0, 'the marks are still there');

        // The views: the newer alone, the older alone over it with the host's banner, the marks again.
        const setView = async view => { await page.evaluate(({ view, id, labels }) => window.__deliver('ReviewSet', { review: { on: true, view, compare: true, labels }, loadId: id }), { view, id: loadId, labels }); await pause(700); };
        await setView('final');
        let shown = await page.evaluate(() => document.querySelector('#ag-editor-id').innerText);
        check((await marks()).ins === 0 && shown.includes('today') && !shown.includes('Gone paragraph'), 'newer only: the newer text, nothing marked', shown);
        await setView('original');
        const o = await original();
        check(o !== null && o.includes('Older: a version (read-only)') && o.includes('Gone paragraph') && !o.includes('today'), 'older only: the older text over the page, the host\'s banner on it', o);
        await setView('markup');
        check(await original() === null && (await marks()).ins > 0, 'markup again: the original gone, the marks back');
        check((await position())?.count === 2, 'still two differences', await position());

        // Another older text for the same newer one (the host's picker): no load, the marks and the count again.
        await page.evaluate(({ id, labels }) => window.__deliver('ReviewSet', { review: { on: true, view: 'markup', compare: true, baseline: '# Title\n\nThe cat sat today.\n\nThe end.\n', labels }, loadId: id }), { id: loadId, labels });
        await pause(700);
        check((await position())?.count === 0 && (await marks()).ins === 0, 'the same text on both sides: no differences', await position());

        // ---- timings ----
        console.log('\ntimings (ms): loaded = LoadFile to FileLoaded; counted = to the count of differences; firstPaint = the page\'s first paint of the document; longest = the longest task meanwhile');
        const doc = longDocument(6000);
        const big = longDocument(20000, 99);
        const cases = [
            ['6,000 lines, 40 changes', changed(doc.text, 40, doc.rnd, doc.words, doc.sentence), doc.text],
            ['6,000 lines, 600 changes', changed(doc.text, 600, doc.rnd, doc.words, doc.sentence), doc.text],
            ['6,000 lines, 1,500 changes', changed(doc.text, 1500, doc.rnd, doc.words, doc.sentence), doc.text],
            ['20,000 lines, 40 changes', changed(big.text, 40, big.rnd, big.words, big.sentence), big.text],
            ['6,000 lines against another 6,000', doc.text, longDocument(6000, 7).text],
        ];
        // Each load a text the page has not had yet: one it kept (Muya's keptDocuments) comes back at once, undrawn.
        let run = 0;
        const fresh = text => `${text}\nRun ${++run}.\n`;
        for (const [label, text, base] of cases) {
            const compared = await load(fresh(text), { on: true, view: 'markup', baseline: base, revisions: [], compare: true, labels });
            const plain = await load(fresh(text), null);
            console.log(`${label} (${text.length} chars): plain reading loaded ${plain.loaded}, first paint ${plain.firstPaint}, longest ${plain.longest} | comparison loaded ${compared.loaded}, first paint ${compared.firstPaint}, counted ${compared.counted} (${compared.position?.count} differences), longest ${compared.longest}`);
            check(compared.position && compared.position.count > 0, `${label}: differences counted`, compared.position);
        }
        check(errors.length === 0, 'no page errors', errors);
    } catch (e) {
        console.log('FAIL ' + (e && e.stack || e));
        ok = false;
    } finally {
        await close();
    }
    process.exit(ok ? 0 : 1);
})();

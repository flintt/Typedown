// An undo or a redo in a long document moves nothing on the screen but the text it changes, in no frame (the user's 45,
// 2026-12-01, trial 1.4.4.1 on hp88, "Ctrl+Y / Ctrl+Z make the page jump; after the fix it still jumps slightly": a
// document of 31,000 characters, 201 blocks, Hide Done Items on). Each undo reloaded the whole text, and a long document
// was drawn anew a part at a time: for most of a second the page changed under the reader - the folded done items coming
// in part by part (19, then 42, then 43 folds), the text around the caret moving with them, a scroll of 4228 px making up
// for the folds above, and the caret's line a few pixels lower after each undo.
// A document like the user's (as hide-done-undo-check.js), the CPU slowed and the rest of a long document drawn in small
// slices (--throttle, 6 by default: the first part of a load painted 250 ms on; on hp88 270 to 560 ms); with Hide Done
// Items off and on, the caret in a paragraph in the window's middle, in one near the top of the document, and on an empty
// line (Enter typed): an edit, then undo, redo, undo, redo as the host sends them (SetMarkdown: the whole text and its
// caret). Every frame from the message until the page is idle, as it is about to be painted: each line on the screen
// where it was before the message or where it ends (the change seen once, not part by part), none of them gone for a
// while, the caret's line too; the caret's line ending where it was, when it is the same line.
//
//   node undo-steady-check.js [--throttle 6] [--fast]
const { openEditor } = require('./harness');

const arg = (name, dflt) => { const i = process.argv.indexOf(name); return i > 0 ? Number(process.argv[i + 1]) : dflt; };
const throttle = arg('--throttle', 6);

(async () => {
    const { page, errors, pause, close } = await openEditor();
    let ok = true;
    const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${detail !== undefined ? ' - ' + JSON.stringify(detail) : ''}`); ok = ok && c; };
    await page.setViewport({ width: 1100, height: 800 });
    const items = n => Array.from({ length: n }, (_, i) => i);
    const words = (s, i, n) => `Section ${s} line ${i}: ` + 'some words of the note that go on for a while '.repeat(n).trim() + '.';
    const doc = items(14).map(s => [
        `## Heading ${s}`,
        words(s, 0, 4),
        items(8).map(i => `- ${i === 1 || i === 2 || i === 5 ? `~~${words(s, 10 + i, 1)}~~` : words(s, 10 + i, 1)}`).join('\n'),
        words(s, 1, 3),
        items(6).map(i => `- [${i % 3 === 0 ? ' ' : 'x'}] Task ${s}.${i} ${words(s, 20 + i, 1)}`).join('\n'),
        words(s, 2, 4),
        `~~${words(s, 3, 2)}~~`,
        `~~${words(s, 4, 2)}~~`,
        words(s, 5, 3),
        words(s, 6, 2),
        items(5).map(i => `${i + 1}. ${i >= 2 && i <= 3 ? `~~${words(s, 30 + i, 1)}~~` : words(s, 30 + i, 1)}`).join('\n'),
        words(s, 7, 3),
        words(s, 8, 2),
        words(s, 9, 3),
    ].join('\n\n')).join('\n\n') + '\n';
    console.log(`document: ${doc.length} characters; CPU slowed ${throttle}x`);
    const cdp = await page.target().createCDPSession();
    // Drawn as slowly as on the user's machine (the rest of a document in small slices, a pause between them; --fast: not).
    if (!process.argv.includes('--fast')) await page.evaluate(() => { window.__typedownProgressiveSliceMs = 3; window.__typedownProgressiveDelayMs = 25; });
    // What Hide Done Items says in the log, every line (the harness keeps only the last of each kind).
    await page.evaluate(() => {
        window.__hdLog = [];
        let last = null;
        Object.defineProperty(window.__last, 'HideDoneLog', { configurable: true, get: () => last, set: v => { last = v; window.__hdLog.push(v.what); } });
    });
    const drawn = () => page.waitForFunction(() => !window.__typedownMuya?.renderPending && !window.__typedownMuya?.loadCursorPending, { timeout: 60000 });
    // The lines on the screen, each by its text (the edit's letters left out) and where it is; the caret's.
    const installWatch = () => page.evaluate(() => {
        window.__screen = () => {
            const lines = [];
            for (const line of document.querySelectorAll('#ag-editor-id .ag-paragraph-content')) {
                const r = line.getBoundingClientRect();
                if (r.height <= 0 || r.bottom <= 0 || r.top >= window.innerHeight) continue;
                lines.push([line.textContent.replace(/XYZ/g, '').slice(0, 40), Math.round(r.top)]);
            }
            const sel = window.getSelection();
            const node = sel.anchorNode;
            const caretLine = (node && (node.nodeType === 1 ? node : node.parentElement))?.closest('.ag-paragraph-content');
            const r = caretLine && caretLine.isConnected ? caretLine.getBoundingClientRect() : null;
            return { lines, caret: r && r.height > 0 ? Math.round(r.top) : null, caretText: caretLine ? caretLine.textContent.replace(/XYZ/g, '').slice(0, 40) : null };
        };
        // Read as each frame is about to be painted: after every frame callback (the load's own come after one registered
        // before them), from a ResizeObserver on an element whose width each frame changes.
        window.__watch = { frames: [], on: false };
        const probe = document.createElement('div');
        probe.style.cssText = 'position:fixed;left:0;top:0;height:1px;width:1px;visibility:hidden;pointer-events:none';
        document.body.appendChild(probe);
        new ResizeObserver(() => { if (window.__watch.on) window.__watch.frames.push(window.__screen()); }).observe(probe);
        const step = () => {
            if (!window.__watch.on) return;
            probe.style.width = probe.style.width === '1px' ? '2px' : '1px';
            requestAnimationFrame(step);
        };
        window.__watchStart = () => { window.__watch = { frames: [], on: true }; requestAnimationFrame(step); };
    });
    // Idle: no frame later than 50 ms for half a second, nothing still to draw.
    const idle = () => page.evaluate(() => new Promise(resolve => {
        let last = performance.now(), quiet = last;
        const step = () => {
            const now = performance.now();
            if (now - last > 50 || window.__typedownMuya?.renderPending || window.__typedownMuya?.loadCursorPending) quiet = now;
            last = now;
            if (now - quiet > 500) return resolve();
            requestAnimationFrame(step);
        };
        requestAnimationFrame(step);
    }));
    let loadId = 400;
    const setMarkdown = (text, cursor) => page.evaluate(({ text, cursor, id }) => window.__deliver('SetMarkdown', { text, cursor, basePath: '/tmp', loadId: id }), { text, cursor, id: ++loadId });
    // Every frame against the screen before the message and the one it ended with: each line on the screen where it was
    // before or where it ended (the change seen once, not part by part), a line on the screen before and after not gone
    // in between; the caret's line where it was before or where it ended.
    const judge = (before, after, frames) => {
        const was = new Map(before.lines), now = new Map(after.lines);
        let caretMoved = 0, linesMoved = 0, worstFrame = -1, worstLine = null, missing = null;
        frames.forEach((f, i) => {
            const ends = [before.caret, after.caret].filter(y => y !== null);
            if (ends.length) {
                const d = f.caret === null ? 999 : Math.min(...ends.map(y => Math.abs(f.caret - y)));
                if (d > caretMoved) caretMoved = d;
            }
            const seen = new Map(f.lines);
            for (const [t, y] of seen) {
                const ys = [was.get(t), now.get(t)].filter(v => v !== undefined);
                if (!ys.length) continue;
                const d = Math.min(...ys.map(v => Math.abs(y - v)));
                if (d > linesMoved) { linesMoved = d; worstFrame = i; worstLine = `${t.slice(0, 24)} at ${y}, was ${was.get(t)}, ends ${now.get(t)}`; }
            }
            for (const [t, y] of was) if (now.has(t) && y > 40 && y < 720 && !seen.has(t) && !missing) missing = `${t.slice(0, 24)} (frame ${i})`;
        });
        return { caretMoved, linesMoved, worstFrame, worstLine, missing, frames: frames.length };
    };
    const cases = [
        { name: 'middle', line: 'Section 7 line 2:', edit: 'XYZ', center: true },
        { name: 'near the top', line: 'Section 0 line 1:', edit: 'XYZ', center: false },
        { name: 'empty line', line: 'Section 7 line 5:', edit: 'Enter', center: true },
    ];
    try {
        await installWatch();
        for (const hideDone of [false, true]) {
            for (const c of cases) {
                const label = `Hide done ${hideDone ? 'on' : 'off'}, caret ${c.name}`;
                await cdp.send('Emulation.setCPUThrottlingRate', { rate: 1 });
                await page.evaluate(hideDone => window.__deliver('SettingsChanged', { sourceCode: false, readOnly: false, hideDone, hideDoneLabel: '{0} hidden · Show' }), hideDone);
                await page.evaluate(({ text, id }) => { delete window.__last.FileLoaded; window.__deliver('LoadFile', { text, loadId: id, basePath: '/tmp' }); }, { text: doc, id: ++loadId });
                await page.waitForFunction(id => window.__last.FileLoaded?.loadId === id, { timeout: 60000 }, loadId);
                await drawn();
                await pause(1200);
                const at = await page.evaluate(({ line: text, center }) => {
                    const p = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(e => e.textContent.startsWith(text));
                    if (center) window.scrollTo(0, window.scrollY + p.getBoundingClientRect().top - window.innerHeight / 2);
                    else window.scrollTo(0, 0);
                    const r = p.getBoundingClientRect();
                    return { x: r.right - 4, y: r.bottom - 8 };
                }, c);
                await pause(400);
                await page.mouse.click(at.x, at.y);
                await pause(400);
                await page.keyboard.press('End');
                await pause(300);
                const caretBefore = await page.evaluate(() => window.__last.CursorChange?.cursor);
                if (c.edit === 'Enter') await page.keyboard.press('Enter');
                else await page.keyboard.type(c.edit);
                await pause(600);
                const caretAfter = await page.evaluate(() => window.__last.CursorChange?.cursor);
                await page.evaluate(() => { delete window.__last.ContentFlushed; window.__deliver('FlushContent', { token: 7 }); });
                await page.waitForFunction(() => window.__last.ContentFlushed, { timeout: 30000 });
                const typed = await page.evaluate(() => window.__last.ContentFlushed.text);
                check(typed !== doc, `${label}: the edit went in`);
                await cdp.send('Emulation.setCPUThrottlingRate', { rate: throttle });
                for (const [what, text, cursor] of [['undo', doc, caretBefore], ['redo', typed, caretAfter], ['undo again', doc, caretBefore], ['redo again', typed, caretAfter]]) {
                    await idle();
                    const before = await page.evaluate(() => window.__screen());
                    await page.evaluate(() => { delete window.__last.LoadDrawn; window.__hdLog.length = 0; window.__watchStart(); });
                    await setMarkdown(text, cursor);
                    await pause(100);
                    await drawn();
                    await idle();
                    const frames = await page.evaluate(() => { window.__watch.on = false; return window.__watch.frames; });
                    const after = await page.evaluate(() => window.__screen());
                    const how = await page.evaluate(() => ({ apply: window.__typedownLastApply, firstPaint: window.__last.LoadDrawn?.firstPaintMs ?? null, hideDone: window.__hdLog.slice(0, 6) }));
                    const j = judge(before, after, frames);
                    const sameLine = before.caretText !== null && before.caretText === after.caretText;
                    const end = before.caret === null || after.caret === null ? null : after.caret - before.caret;
                    const detail = { ...j, how, caretBefore: before.caret, caretAfter: after.caret, caretText: after.caretText };
                    if (sameLine) check(end !== null && Math.abs(end) <= 3, `${label}, ${what}: the caret's line ends where it was on the screen (${end} px)`, detail);
                    check(j.caretMoved <= 3, `${label}, ${what}: in no frame is the caret's line elsewhere (at most ${j.caretMoved} px off)`, detail);
                    check(j.linesMoved <= 3 && !j.missing, `${label}, ${what}: nor any line on the screen (at most ${j.linesMoved} px off${j.missing ? ', one gone for a while' : ''})`, detail);
                }
            }
        }
        if (errors.length) { ok = false; console.log('page errors: ' + errors.join(' | ')); }
    } catch (e) {
        check(false, 'ran to the end', String(e && e.stack || e));
    } finally {
        await close();
    }
    console.log(ok ? 'all passed' : 'FAILED');
    process.exit(ok ? 0 : 1);
})();

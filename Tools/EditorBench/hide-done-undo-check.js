// Undo and redo in a long document keep the caret's line where it was on the screen, Hide Done Items on as off (the user,
// 2026-11-30, trial 1.4.3.28 on hp: a document of 31,000 characters, 201 blocks, 44 runs of done items folded - each Ctrl+Z
// and Ctrl+Y made the text jump, to the same place every time). An undo or a redo comes from the host as the whole text and
// its caret (SetMarkdown), and a long document is drawn again a part at a time, the caret's block first. With Hide Done
// Items on, its keeping the line in its place as the folds changed took the line of the half-drawn page (its first slice:
// the caret not on the screen yet, the first line on the screen) and, as the rest was drawn, scrolled thousands of pixels to
// put that line back where it had been in the half-drawn page.
// A document like the user's, done items (struck list items, ticked tasks, struck paragraphs) above and below the caret;
// a paragraph in the middle of the window edited; the undo and the redo as the host sends them, twice each; the caret's
// line on the screen before and after each, and the page's scroll, with Hide Done Items off (the reference) and on.
//
//   node hide-done-undo-check.js
const { openEditor } = require('./harness');

(async () => {
    const { page, errors, pause, close } = await openEditor();
    let ok = true;
    const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${detail !== undefined ? ' - ' + JSON.stringify(detail) : ''}`); ok = ok && c; };
    await page.setViewport({ width: 1100, height: 800 });
    const items = n => Array.from({ length: n }, (_, i) => i);
    // 14 sections of 14 top-level blocks (about 200), about 31,000 characters: a heading, paragraphs, a list with two runs
    // of struck items, a task list with ticked ones, two struck paragraphs one after the other.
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
    console.log(`document: ${doc.length} characters`);
    // Drawn as slowly as on the user's machine (hp: the rest of the document came in slices over 160 ms, after the load's
    // second go at putting the page back, 100 ms on): small slices, a pause between them.
    const slow = process.argv.includes('--fast') ? null : { slice: 3, delay: 25 };
    if (slow) await page.evaluate(slow => { window.__typedownProgressiveSliceMs = slow.slice; window.__typedownProgressiveDelayMs = slow.delay; }, slow);
    // What Hide Done Items says in the log, every line (the harness keeps only the last of each kind).
    await page.evaluate(() => {
        window.__hdLog = [];
        let last = null;
        Object.defineProperty(window.__last, 'HideDoneLog', { configurable: true, get: () => last, set: v => { last = v; window.__hdLog.push(v.what); } });
    });
    const drawn = () => page.waitForFunction(() => !window.__typedownMuya?.renderPending && !window.__typedownMuya?.loadCursorPending, { timeout: 60000 });
    // The caret's line on the screen, and the page's scroll.
    const state = () => page.evaluate(() => {
        const sel = window.getSelection();
        const node = sel.anchorNode;
        const line = (node && (node.nodeType === 1 ? node : node.parentElement))?.closest('.ag-paragraph-content');
        return { top: line ? Math.round(line.getBoundingClientRect().top * 10) / 10 : null, text: line ? line.textContent.slice(0, 24) : null, scroll: Math.round(window.scrollY) };
    });
    // The caret's line followed every frame while a load is drawn: how far it strayed on the way.
    const follow = () => page.evaluate(() => {
        window.__hdFollow = { tops: [], on: true };
        const step = () => {
            if (!window.__hdFollow.on) return;
            const sel = window.getSelection();
            const node = sel.anchorNode;
            const line = (node && (node.nodeType === 1 ? node : node.parentElement))?.closest('.ag-paragraph-content');
            if (line && line.isConnected) window.__hdFollow.tops.push(Math.round(line.getBoundingClientRect().top));
            requestAnimationFrame(step);
        };
        requestAnimationFrame(step);
    });
    const followed = () => page.evaluate(() => { window.__hdFollow.on = false; return window.__hdFollow.tops; });
    let loadId = 100;
    const setMarkdown = (text, cursor) => page.evaluate(({ text, cursor, id }) => window.__deliver('SetMarkdown', { text, cursor, basePath: '/tmp', loadId: id }), { text, cursor, id: ++loadId });
    try {
        for (const hideDone of [false, true]) {
            const label = hideDone ? 'Hide done on' : 'Hide done off';
            await page.evaluate(hideDone => window.__deliver('SettingsChanged', { sourceCode: false, readOnly: false, hideDone, hideDoneLabel: '{0} hidden · Show' }), hideDone);
            await page.evaluate(({ text, id }) => { delete window.__last.FileLoaded; window.__deliver('LoadFile', { text, loadId: id, basePath: '/tmp' }); }, { text: doc, id: ++loadId });
            await page.waitForFunction(id => window.__last.FileLoaded?.loadId === id, { timeout: 60000 }, loadId);
            await drawn();
            await pause(1500);
            const folded = await page.evaluate(() => document.querySelectorAll('#ag-editor-id .td-done-first').length);
            if (hideDone) check(folded >= 40, `${label}: the done items are folded (runs)`, folded);
            // Section 7's first paragraph (blocks 98 on) in the middle of the window, clicked, edited.
            const at = await page.evaluate(() => {
                const p = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(e => e.textContent.startsWith('Section 7 line 2:'));
                window.scrollTo(0, window.scrollY + p.getBoundingClientRect().top - window.innerHeight / 2);
                const r = p.getBoundingClientRect();
                return { x: r.left + 60, y: r.top + 8 };
            });
            await pause(400);
            await page.mouse.click(at.x, at.y);
            await pause(400);
            const caretBefore = await page.evaluate(() => window.__last.CursorChange?.cursor);
            await page.keyboard.type('XYZ');
            await pause(600);
            const caretAfter = await page.evaluate(() => window.__last.CursorChange?.cursor);
            const edited = await page.evaluate(() => { delete window.__last.ContentFlushed; window.__deliver('FlushContent', { token: 7 }); });
            await page.waitForFunction(() => window.__last.ContentFlushed, { timeout: 30000 });
            const typed = await page.evaluate(() => window.__last.ContentFlushed.text);
            check(typed !== doc && typed.includes('XYZ'), `${label}: the edit went in`, edited);
            for (const [what, text, cursor] of [['undo', doc, caretBefore], ['redo', typed, caretAfter], ['undo again', doc, caretBefore], ['redo again', typed, caretAfter]]) {
                const before = await state();
                await page.evaluate(() => { window.__hdLog.length = 0; });
                await follow();
                await setMarkdown(text, cursor);
                await pause(100);
                await drawn();
                await pause(900);
                const tops = await followed();
                const after = await state();
                const log = await page.evaluate(() => window.__hdLog.slice());
                const moved = after.top === null || before.top === null ? null : Math.round((after.top - before.top) * 10) / 10;
                const strayed = before.top === null ? null : Math.max(0, ...tops.map(t => Math.abs(t - before.top)));
                const detail = { before, after, strayedOnTheWay: strayed, frames: tops.length, tops: tops.slice(0, 24).join(' '), log: log.slice(0, 8) };
                check(moved !== null && Math.abs(moved) <= 3, `${label}, ${what}: the caret's line stays where it was on the screen (moved ${moved} px)`, detail);
                // And on the way: in no frame while the rest is drawn does it go elsewhere (it went 150 px up and back with
                // Hide Done Items off, 500 px down and back with it on, frame after frame).
                check(strayed !== null && strayed <= 4, `${label}, ${what}: and in no frame on the way does it stray (at most ${strayed} px)`, { tops: detail.tops });
                const same = t => (t || '').replace('XYZ', '').slice(0, 16);
                check(before.text !== null && after.text !== null && same(after.text) === same(before.text), `${label}, ${what}: the caret is in the line edited`, { before: before.text, after: after.text });
            }
        }
        if (errors.length) { ok = false; console.log('page errors: ' + errors.join(' | ')); }
    } finally {
        await close();
    }
    console.log(ok ? 'all passed' : 'FAILED');
    process.exit(ok ? 0 : 1);
})();

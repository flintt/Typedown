// An undo or a redo in a long document costs no reload, and the first key after it no drawing of the whole document (the
// 2026-11-17 review's P11: an undo was a SetMarkdown loading the whole text anew, a long one drawn a part at a time, and
// the next key drew the rest of it at once - 1104 ms on 300,000 characters). Since a51759943 an undo goes into the
// document shown (Muya.setMarkdownInPlace) and the next key is quick; what was left was the undo itself: the lines on
// the screen and the line Hide Done Items keeps were looked for from the document's top, every line asked for its box,
// and the lines off the screen of a long document are laid out only when asked - the first undo 460 sections down took
// 9.2-10.5 s on the Linux test machine, another 0.9 s (services/firstLine.ts now).
// The 300,000-character document (gen-doc300k.js) in the visual editor: four edits in a row - a paragraph, a list item,
// a table cell, a code block - then the host's undo four times and redo four times (SetMarkdown: the whole text and the
// caret the host keeps), and a key typed after an undo. Each step: the page holds exactly the text (FlushContent), the
// caret where the history put it (CursorChange after the step, and where the next typed letter lands), the outline as
// before, nothing left to draw (no load drawn a part at a time); timed, the step from the message to the frame after it
// and the key after it from its keydown to the frame after it, each under its limit (LIMIT_MS, default 1000 - on the Linux test machine
// about 300-450 ms - and KEY_MS, default 300 - about 50 ms), and the text the key typed where the caret was.
//
//   node undo-render-check.js            (STATICS=<dir> for another build; LIMIT_MS, KEY_MS; PROFILE=<dir>)
const fs = require('fs');
const { openEditor, firstDifference } = require('./harness');

// On CI's shared runners looser defaults (the old worst step was 8.6 s on the Linux test machine, so a return of it still fails).
const LIMIT_MS = Number(process.env.LIMIT_MS || (process.env.CI ? 3000 : 1000));
const KEY_MS = Number(process.env.KEY_MS || (process.env.CI ? 1000 : 300));

(async () => {
    const { page, errors, mode, flush, load, pause, close } = await openEditor();
    const failures = [];
    const check = (ok, what, detail) => { console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}${ok || detail === undefined ? '' : ': ' + (typeof detail === 'string' ? detail : JSON.stringify(detail))}`); if (!ok) failures.push(what); };
    const times = { step: [], key: [] };
    try {
        await page.setViewport({ width: 1100, height: 800 });
        await mode(false, false);
        const base = fs.readFileSync(require('./gen-doc300k').ensureDoc300k(), 'utf8');
        console.log(`document: ${base.length} characters`);
        await load(base);
        const drawn = () => page.waitForFunction(() => !window.__typedownMuya?.renderPending && !window.__typedownMuya?.loadCursorPending, { timeout: 120000 });
        await drawn();
        await pause(800);
        const toc = () => page.evaluate(() => JSON.stringify((window.__toc || []).map(t => [t.lvl ?? t.level, t.content ?? t.text])));
        const tocBase = await toc();

        // The place of each edit: the start of the first line of an element of section n, scrolled to the window's middle.
        const clickEnd = async (selector, section) => {
            const at = await page.evaluate(({ selector, section }) => {
                const heads = [...document.querySelectorAll('#ag-editor-id h2')];
                const head = heads.find(h => (h.querySelector('.ag-atx-line')?.textContent ?? '').replace(/^#+\s*/, '').trim() === `Section ${section}`);
                // The first element of the kind after the heading.
                const all = [...document.querySelectorAll(`#ag-editor-id ${selector}`)];
                const el = all.find(e => head.compareDocumentPosition(e) & Node.DOCUMENT_POSITION_FOLLOWING);
                el.scrollIntoView({ block: 'center' });
                const r = el.getBoundingClientRect();
                return { x: r.left + 6, y: r.top + Math.min(r.height / 2, 9) };
            }, { selector, section });
            await pause(200);
            // Typed where the click put the caret: End is not reported to the host (no CursorChange), and the history
            // would keep the caret from the click.
            await page.mouse.click(at.x, at.y);
            await pause(500);
        };
        const caret = () => page.evaluate(() => window.__last.CursorChange?.cursor);
        const edits = [
            ['paragraph', 'p', 400, 'XYZ'],
            ['list item', 'li p', 420, 'LIX'],
            ['table cell', 'td', 440, 'TBX'],
            ['code block', 'pre .ag-code-content', 460, 'CDX'],
        ];
        // texts[i]: the text after i edits; before[i], after[i]: the caret before and after edit i (as the host keeps them).
        const texts = [base], before = [], after = [];
        for (const [what, selector, section, letters] of edits) {
            await clickEnd(selector, section);
            before.push(await caret());
            await page.keyboard.type(letters);
            await pause(500);
            after.push(await caret());
            const text = await flush();
            const prev = texts[texts.length - 1];
            // The first edit may write the rest of the document in the editor's own way (the first-edit normalization).
            check(text.split(letters).length === 2 && text.length >= prev.length + letters.length, `edit in a ${what} went in`, `${prev.length} -> ${text.length}`);
            texts.push(text);
        }

        let loadId = 900;
        // PROFILE=<dir>: each step's CPU profile written there (step-<n>.cpuprofile), for prof-summary.js.
        const cdp = process.env.PROFILE ? await page.target().createCDPSession() : null;
        if (cdp) { await cdp.send('Profiler.enable'); await cdp.send('Profiler.setSamplingInterval', { interval: 200 }); }
        let stepNo = 0;
        // A step of the host's history, timed from the message to the frame after it; how the page took it.
        const step = async (text, cursor) => {
            const id = ++loadId;
            if (cdp) await cdp.send('Profiler.start');
            const result = await page.evaluate(({ text, cursor, id }) => new Promise(resolve => {
                window.__typedownLastApply = null;
                delete window.__last.LoadDrawn;
                const t0 = performance.now();
                window.__deliver('SetMarkdown', { text, cursor, basePath: '/tmp', loadId: id });
                const wait = () => {
                    if (window.__typedownLastApply === null || window.__typedownMuya?.loadCursorPending) return requestAnimationFrame(wait);
                    requestAnimationFrame(() => resolve({ ms: performance.now() - t0, apply: window.__typedownLastApply, pending: !!window.__typedownMuya?.renderPending }));
                };
                requestAnimationFrame(wait);
            }), { text, cursor, id });
            if (cdp) fs.writeFileSync(require('path').join(process.env.PROFILE, `step-${++stepNo}.cpuprofile`), JSON.stringify((await cdp.send('Profiler.stop')).profile));
            await pause(400);
            return result;
        };
        // A key, timed from its keydown to the frame after it.
        const timedKey = async key => {
            await page.evaluate(() => {
                window.__keyTime = null;
                window.addEventListener('keydown', () => {
                    const t0 = performance.now();
                    requestAnimationFrame(() => { window.__keyTime = performance.now() - t0; });
                }, { capture: true, once: true });
            });
            await page.keyboard.type(key);
            await page.waitForFunction(() => window.__keyTime !== null, { timeout: 60000 });
            return page.evaluate(() => window.__keyTime);
        };
        const sameCaret = (a, b) => JSON.stringify(a) === JSON.stringify(b);
        const judge = async (label, r, text, cursor) => {
            times.step.push(r.ms);
            console.log(`  ${label}: ${r.ms.toFixed(0)} ms (${r.apply}${r.pending ? ', drawn a part at a time' : ''})`);
            check(r.apply === 'in place', `${label}: into the document shown`, r.apply);
            check(!r.pending, `${label}: nothing left to draw`);
            check(r.ms < LIMIT_MS, `${label}: under ${LIMIT_MS} ms`, `${r.ms.toFixed(0)} ms`);
            const held = await flush();
            check(held === text, `${label}: the page holds the history's text`, held === text ? '' : firstDifference(text, held));
            const at = await caret();
            check(sameCaret(at, cursor), `${label}: the caret where the history put it`, { at, cursor });
            check(await toc() === tocBase, `${label}: the outline as before`);
        };

        // Undo four times: back to the text before each edit, the caret where it was before it.
        for (let i = edits.length; i >= 1; i--) await judge(`undo of the ${edits[i - 1][0]} edit`, await step(texts[i - 1], before[i - 1]), texts[i - 1], before[i - 1]);
        // Redo four times.
        for (let i = 1; i <= edits.length; i++) await judge(`redo of the ${edits[i - 1][0]} edit`, await step(texts[i], after[i - 1]), texts[i], after[i - 1]);
        // An undo, then a key: timed, and where it lands - where the undone letters began (the caret before that edit).
        // Twice: the code block edit, then (from that text, the Q in it) the table cell edit.
        for (const i of [4, 3]) {
            const r = await step(texts[i - 1], before[i - 1]);
            await judge(`undo of the ${edits[i - 1][0]} edit before a key`, r, texts[i - 1], before[i - 1]);
            const ms = await timedKey('Q');
            times.key.push(ms);
            console.log(`  first key after it: ${ms.toFixed(0)} ms`);
            check(ms < KEY_MS, `the first key after the undo of the ${edits[i - 1][0]} edit under ${KEY_MS} ms`, `${ms.toFixed(0)} ms`);
            await pause(400);
            const held = await flush();
            // The text before the edit with Q where its letters began.
            const letters = edits[i - 1][3];
            const at = texts[i].indexOf(letters);
            const expected = texts[i - 1].slice(0, at) + 'Q' + texts[i - 1].slice(at);
            check(held === expected, `the key after the undo of the ${edits[i - 1][0]} edit typed where the caret was`, held === expected ? '' : firstDifference(expected, held));
        }
        check(errors.length === 0, 'no page errors', errors.join(' | '));
    } catch (e) {
        check(false, 'ran to the end', e.stack || String(e));
    } finally {
        await close();
    }
    const med = a => a.length ? [...a].sort((x, y) => x - y)[Math.floor(a.length / 2)].toFixed(0) : '-';
    const max = a => a.length ? Math.max(...a).toFixed(0) : '-';
    console.log(`steps: median ${med(times.step)} ms, max ${max(times.step)} ms; first keys: ${times.key.map(t => t.toFixed(0)).join(', ')} ms`);
    console.log(failures.length ? `undo-render-check: ${failures.length} failed` : 'undo-render-check: all passed');
    process.exit(failures.length ? 1 : 0);
})();

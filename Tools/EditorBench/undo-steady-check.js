// An undo or a redo in a long document moves nothing on the screen but the text it changes, in no frame (the user's 45,
// 2026-12-01, trial 1.4.4.1 on hp88, "Ctrl+Y / Ctrl+Z make the page jump; after the fix it still jumps slightly": a
// document of 31,000 characters, 201 blocks, Hide Done Items on). Each undo reloaded the whole text, and a long document
// was drawn anew a part at a time: for most of a second the page changed under the reader - the folded done items coming
// in part by part (19, then 42, then 43 folds), the text around the caret moving with them, a scroll of 4228 px making up
// for the folds above, and the caret's line a few pixels lower after each undo. In 1.4.4.2 an undo went into the
// document shown, but the page still jumped, the caret on the screen too: the list the note undone is in was drawn
// again unfolded, the caret was taken for far below the window and the page went there, then the folds came back and
// the keys' release took the page back up to the caret - 415 -> 1016, 688 -> 1905 -> 990 in the user's log.
// A document like the user's (as hide-done-undo-check.js), the CPU slowed and the rest of a long document drawn in small
// slices (--throttle, 6 by default: the first part of a load painted 250 ms on; on hp88 270 to 560 ms); with Hide Done
// Items off and on, the caret in a paragraph in the window's middle, in one near the top of the document, and on an empty
// line (Enter typed); and in the user's own document's shape (fixtures/undo-steady-notes.md), the caret in a note of a
// long list of struck notes, on the screen and with the window 1500 px below and above it: an edit, then undo, redo,
// undo, redo as the host sends them (SetMarkdown: the whole text and its caret; Ctrl down and both keys up in the page).
// Every frame from the message until the page is idle, as it is about to be painted: the page's scroll where it was or
// where it ends (one step), each line on the screen where it was before the message or where it ends (the change seen
// once, not part by part), none of them gone for a while, the caret's line too; with the caret on the screen the page
// does not move and the caret's line ends where it was; away from it, the caret brought into view. Who scrolled, with
// where from, is in each line's details.
//
//   node undo-steady-check.js [--throttle 6] [--fast] [--doc <file> --line <start of a line>]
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
            return { lines, caret: r && r.height > 0 ? Math.round(r.top) : null, caretText: caretLine ? caretLine.textContent.replace(/XYZ/g, '').slice(0, 40) : null, scroll: Math.round(window.scrollY) };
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
        window.__watchStart = () => { window.__watch = { frames: [], on: true, calls: [] }; requestAnimationFrame(step); };
        // Who scrolls the page meanwhile: each call, where from (the browser's own scrolling - anchoring, a selection put
        // out of view - shows only in the frames).
        const from = () => (new Error().stack || '').split('\n').slice(3, 7).map(l => l.trim().replace(/^at /, '').replace(/\(?https?:\/\/[^)]*\//, '(')).join(' < ');
        const wrap = (target, name) => {
            const original = target[name];
            if (!original) return;
            target[name] = function (...args) {
                if (window.__watch.on) window.__watch.calls.push(`${name}(${args.map(a => typeof a === 'object' ? JSON.stringify(a) : String(a)).join(', ')}) at ${Math.round(window.scrollY)}: ${from()}`);
                return original.apply(this, args);
            };
        };
        wrap(window, 'scrollTo'); wrap(window, 'scrollBy'); wrap(Element.prototype, 'scrollIntoView'); wrap(Element.prototype, 'scrollIntoViewIfNeeded');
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
        // The page's scroll: where it was or where it ends, never somewhere on the way (it went 1905 px down and came back
        // to 990, the user's 1.4.4.2).
        const scrolls = frames.map(f => f.scroll);
        const scrollOff = Math.max(0, ...scrolls.map(y => Math.min(Math.abs(y - before.scroll), Math.abs(y - after.scroll))));
        return { caretMoved, linesMoved, worstFrame, worstLine, missing, frames: frames.length, scrollOff, scrolls: [...new Set(scrolls)].slice(0, 12).join(' ') };
    };
    // The user's own document (typeleaf.md, 1.4.4.2) as a stand-in of the same shape (fixtures/undo-steady-notes.md: its letters
    // and characters replaced, its Markdown kept): task lists at the top, then a top-level numbered list whose first item
    // holds 49 notes, most of them struck through (folded with Hide Done Items on), the caret in note 45 - an undo there
    // draws that whole top-level list again - and more lists of notes below.
    const listDoc = require('fs').readFileSync(require('path').join(__dirname, 'fixtures', 'undo-steady-notes.md'), 'utf8');
    // --doc <file> --line <start of the line>: a document of one's own instead (the user's own, a copy kept out of the
    // repository), the caret at the end of that line.
    const own = process.argv.includes('--doc') ? require('fs').readFileSync(process.argv[process.argv.indexOf('--doc') + 1], 'utf8').replace(/^\uFEFF/, '').replace(/\r\n/g, '\n') : null;
    const ownLine = own ? process.argv[process.argv.indexOf('--line') + 1] : null;
    const listCases = own ? { doc: own, line: ownLine } : { doc: listDoc, line: 'Undo here:' };
    const cases = own ? [] : [
        { name: 'middle', line: 'Section 7 line 2:', edit: 'XYZ', center: true },
        { name: 'near the top', line: 'Section 0 line 1:', edit: 'XYZ', center: false },
        { name: 'empty line', line: 'Section 7 line 5:', edit: 'Enter', center: true },
    ];
    cases.push(
        { name: 'in a long list of struck notes, on the screen', edit: 'XYZ', center: true, ...listCases },
        // The reader scrolled away from the caret: the page brought to it, in one step.
        { name: 'in a long list of struck notes, the window below it', edit: 'XYZ', center: true, ...listCases, away: 1500 },
        { name: 'in a long list of struck notes, the window above it', edit: 'XYZ', center: true, ...listCases, away: -1500 },
    );
    try {
        await installWatch();
        for (const hideDone of [false, true]) {
            for (const c of cases) {
                const label = `Hide done ${hideDone ? 'on' : 'off'}, caret ${c.name}`;
                await cdp.send('Emulation.setCPUThrottlingRate', { rate: 1 });
                await page.evaluate(hideDone => window.__deliver('SettingsChanged', { sourceCode: false, readOnly: false, hideDone, hideDoneLabel: '{0} hidden · Show' }), hideDone);
                const base = c.doc || doc;
                await page.evaluate(({ text, id }) => { delete window.__last.FileLoaded; window.__deliver('LoadFile', { text, loadId: id, basePath: '/tmp' }); }, { text: base, id: ++loadId });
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
                check(typed !== base, `${label}: the edit went in`);
                await cdp.send('Emulation.setCPUThrottlingRate', { rate: throttle });
                for (const [what, text, cursor] of [['undo', base, caretBefore], ['redo', typed, caretAfter], ['undo again', base, caretBefore], ['redo again', typed, caretAfter]]) {
                    if (c.away) {
                        await page.evaluate(away => {
                            const node = window.getSelection().anchorNode;
                            const line = (node && (node.nodeType === 1 ? node : node.parentElement))?.closest('.ag-paragraph-content');
                            window.scrollTo(0, window.scrollY + line.getBoundingClientRect().top - window.innerHeight / 2 + away);
                        }, c.away);
                        await pause(300);
                    }
                    await idle();
                    const before = await page.evaluate(() => window.__screen());
                    await page.evaluate(() => { delete window.__last.LoadDrawn; window.__hdLog.length = 0; window.__watchStart(); });
                    // As on the user's machine: the host takes the Z (or Y), the page has Ctrl going down and both coming up.
                    const key = what.startsWith('undo') ? 'z' : 'y';
                    await page.keyboard.down('Control');
                    await setMarkdown(text, cursor);
                    await pause(60);
                    await page.keyboard.up(key);
                    await page.keyboard.up('Control');
                    await pause(100);
                    await drawn();
                    await idle();
                    const frames = await page.evaluate(() => { window.__watch.on = false; return window.__watch.frames; });
                    const after = await page.evaluate(() => window.__screen());
                    const how = await page.evaluate(() => ({ apply: window.__typedownLastApply, firstPaint: window.__last.LoadDrawn?.firstPaintMs ?? null, hideDone: window.__hdLog.slice(0, 6), calls: window.__watch.calls.slice(0, 6) }));
                    const j = judge(before, after, frames);
                    const sameLine = before.caretText !== null && before.caretText === after.caretText;
                    const end = before.caret === null || after.caret === null ? null : after.caret - before.caret;
                    const detail = { ...j, how, caretBefore: before.caret, caretAfter: after.caret, caretText: after.caretText };
                    check(j.scrollOff <= 3, `${label}, ${what}: the page goes to its place in one step (at most ${j.scrollOff} px elsewhere on the way)`, { scrollBefore: before.scroll, scrollAfter: after.scroll, scrolls: j.scrolls, hideDone: how.hideDone, calls: how.calls });
                    if (c.away) {
                        check(after.caret !== null && after.caret >= 0 && after.caret < 800 - 20, `${label}, ${what}: the caret brought into view`, detail);
                        continue;
                    }
                    check(Math.abs(after.scroll - before.scroll) <= 3, `${label}, ${what}: the caret on the screen, the page does not move (${before.scroll} -> ${after.scroll})`, detail);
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

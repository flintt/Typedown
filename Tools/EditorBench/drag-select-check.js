// Selecting by dragging with the left button held (the user's 70, 2026-12-16: "左键拖动选择区域文本进行复制时候，拖动老是丢失，
// 好像左键松开了，其实并没有"): pressed in the first paragraph and moved slowly down over paragraphs, a list, a table and a
// code block, with pauses held still on the way, the selection follows the pointer at every step - its far end is in
// the block under the pointer, it only grows, and it is never let go (the anchor stays where the press was). In the
// visual editor (also with the caret's block and a selection change re-rendering things on the way) and in source mode;
// a long drag held at the window's bottom edge (the page scrolls) and back up; and review mode with revisions in every
// paragraph and in a table's cells - there the selection collapsed to the press whenever its end went into the table
// (review mode read the caret at each selection change through Muya's getCursorRange, which "fixed" a selection whose
// end was between two cells by putting it back on the page).
//
//   node drag-select-check.js
const { openEditor } = require('./harness');

(async () => {
    const { page, errors, mode, load, pause, close } = await openEditor();
    let ok = true;
    const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${!c && detail !== undefined ? ' - ' + JSON.stringify(detail).slice(0, 1500) : ''}`); ok = ok && c; };
    const lines = ['# Drag to select', ''];
    for (let i = 1; i <= 6; i++) lines.push(`Paragraph P${i}: with **bold**, *italic*, \`code\` and a [link](https://example.com) to read.`, '');
    lines.push('- item L1 with *words*', '- item L2', '  - nested L3', '- [ ] task L4', '');
    lines.push('| Head A | Head B |', '| --- | --- |', '| cell T1 | **x** |', '| cell T2 | y |', '| cell T3 | z |', '');
    lines.push('```js', 'const C1 = 1', 'const C2 = 2', '```', '');
    for (let i = 7; i <= 12; i++) lines.push(`Paragraph P${i}: with $x^2$ a formula and words to fill the line.`, '');
    const md = lines.join('\n') + '\n';
    // What is under a point and where the selection is: its text's length, its ends' blocks.
    const state = (x, y) => page.evaluate(({ x, y }) => {
        const s = getSelection();
        const blockOf = n => { const e = n && (n.nodeType === 1 ? n : n.parentElement); const b = e && e.closest('p, li, td, th, h1, pre, .CodeMirror-line, .ag-paragraph, figure'); return b ? b.textContent.trim().slice(0, 30) : null; };
        const under = document.elementFromPoint(x, y);
        return { length: s.toString().length, anchor: blockOf(s.anchorNode), focus: blockOf(s.focusNode), under: blockOf(under) };
    }, { x, y });
    const cmState = (x, y) => page.evaluate(({ x, y }) => { const e = document.querySelector('.CodeMirror').CodeMirror; const a = e.getCursor('anchor'), h = e.getCursor('head'); return { length: e.getSelection().length, anchor: a.line, head: h.line, under: e.coordsChar({ left: x, top: y }, 'window').line }; }, { x, y });
    const boxOf = text => page.evaluate(text => {
        const all = [...document.querySelectorAll('#ag-editor-id *, .CodeMirror-line, .CodeMirror-line *')].filter(e => e.textContent.includes(text) && e.getBoundingClientRect().height);
        const e = all.filter(e => !all.some(o => o !== e && e.contains(o)))[0];
        const r = e.getBoundingClientRect();
        return { x: r.left + 6, y: r.top + r.height / 2 };
    }, text);
    // Pressed at `from`, moved to each block of `through` in small steps (a hand's speed), held still a while at some.
    async function drag(label, from, through, sample) {
        const start = await boxOf(from);
        await page.mouse.move(start.x, start.y);
        await page.mouse.down();
        const seen = [];
        let last = { x: start.x, y: start.y };
        for (const [i, to] of through.entries()) {
            const b = await boxOf(to);
            const x = b.x + 40, y = b.y;
            for (let k = 1; k <= 8; k++) {
                await page.mouse.move(last.x + (x - last.x) * k / 8, last.y + (y - last.y) * k / 8);
                await pause(30);
            }
            last = { x, y };
            if (i % 3 === 1) await pause(1200);
            await pause(80);
            seen.push({ to, ...(await sample(x, y)) });
        }
        await page.mouse.up();
        return seen;
    }
    try {
        await page.setViewport({ width: 1200, height: 1500 });
        // The log line for a drag that loses its selection (services/dragWatch.ts): "collapsed" when something sets the
        // selection back while the button is held - and none for any drag after this one.
        {
            await mode(false, false);
            await load(md, '/tmp/drag.md');
            await pause(500);
            const a = await boxOf('P1:'), b = await boxOf('P3:');
            await page.mouse.move(a.x, a.y);
            await page.mouse.down();
            for (let k = 1; k <= 8; k++) { await page.mouse.move(a.x + 40, a.y + (b.y - a.y) * k / 8); await pause(30); }
            await page.evaluate(() => getSelection().collapseToStart());
            await pause(100);
            await page.mouse.up();
            const told = await page.evaluate(() => window.__last.DragSelectLog);
            check(told && told.what === 'collapsed' && told.longest > 50 && told.now === 0, 'a selection set back during a drag: told to the host as "collapsed"', told);
        }
        for (const source of [false, true]) {
            await mode(source, false);
            await load(md, '/tmp/drag.md');
            await pause(600);
            const through = ['P2:', 'P4:', 'P6:', 'item L1', 'nested L3', 'task L4', 'cell T1', 'cell T3', 'C2', 'P8:', 'P10:'];
            const seen = await drag(source ? 'source' : 'visual', 'P1:', through, source ? cmState : state);
            const name = source ? 'source mode' : 'visual editor';
            let grew = true, followed = true, anchored = true;
            for (let i = 0; i < seen.length; i++) {
                const s = seen[i];
                if (i && s.length <= seen[i - 1].length) grew = false;
                if (source) {
                    if (s.anchor !== 2) anchored = false;
                    if (s.head !== s.under) followed = false;
                } else {
                    if (!s.anchor || !s.anchor.includes('P1:')) anchored = false;
                    if (!s.focus || s.focus !== s.under) followed = false;
                }
            }
            check(anchored, `${name}: the selection kept its start in P1 all the way`, seen);
            check(followed, `${name}: its far end in the block under the pointer at every step`, seen);
            check(grew, `${name}: it only grew while dragging down`, seen.map(s => s.length));
        }
        // A long drag: down past the window's bottom edge and held there (the page scrolls under it), then back up into the
        // text: the selection still starts where the press was and ends under the pointer.
        for (const source of [false, true]) {
            await mode(source, false);
            const long = ['# Long drag', ''];
            for (let i = 1; i <= 160; i++) long.push(`Long paragraph Q${i}: with **bold** and *italic* words, a \`code\` span and more text to wrap the line once or twice in the window.`, '');
            await load(long.join('\n') + '\n', '/tmp/long.md');
            await pause(800);
            await page.evaluate(() => { scrollTo(0, 0); const s = document.querySelector('.CodeMirror-scroll'); if (s) s.scrollTop = 0; });
            await pause(300);
            const start = await boxOf('Q2:');
            await page.mouse.move(start.x, start.y);
            await page.mouse.down();
            const vh = await page.evaluate(() => innerHeight);
            const seen = [];
            for (let k = 1; k <= 10; k++) { await page.mouse.move(start.x + 100, start.y + (vh - 5 - start.y) * k / 10); await pause(30); }
            for (let k = 0; k < 30; k++) { await page.mouse.move(start.x + 100 + (k % 2), vh - 5); await pause(100); if (k % 10 === 9) seen.push(await (source ? cmState(start.x + 100, vh - 5) : state(start.x + 100, vh - 5))); }
            for (let k = 1; k <= 10; k++) { await page.mouse.move(start.x + 100, vh - 5 - (vh / 2) * k / 10); await pause(30); }
            await pause(300);
            seen.push(await (source ? cmState(start.x + 100, vh / 2) : state(start.x + 100, vh / 2 - 5)));
            await page.mouse.up();
            const name = source ? 'source mode' : 'visual editor';
            const lastOne = seen[seen.length - 1];
            check(seen.every(s => source ? s.anchor === 4 : (s.anchor || '').includes('Q2:')), `${name}, a long drag: the start kept`, seen);
            check(seen.slice(0, 3).every((s, i) => !i || (source ? s.length >= seen[i - 1].length : s.length > seen[i - 1].length)), `${name}, a long drag: held at the bottom edge, it grew as the page scrolled`, seen.map(s => s.length));
            check(source ? lastOne.head === lastOne.under : lastOne.focus === lastOne.under, `${name}, a long drag: back up in the text, its end under the pointer`, lastOne);
        }
        // A long drag let go where it ended, at the window's bottom edge after the page scrolled under it (the user's 70b,
        // 2026-12-17: "长距离拖动（带有滚动）松开拖动后会跳到最开始，应该保持最后的位置不动"): the page stays where it is at
        // the release - the selection's far end in view - and does not go back to the selection's start.
        for (const source of [false, true]) {
            {
                await mode(source, false);
                const long = ['# Long drag', ''];
                for (let i = 1; i <= 160; i++) long.push(`Long paragraph R${i}: with **bold** and *italic* words, a \`code\` span and more text to wrap the line once or twice in the window.`, '');
                await load(long.join('\n') + '\n', '/tmp/long2.md');
                await pause(800);
                await page.evaluate(() => { scrollTo(0, 0); const s = document.querySelector('.CodeMirror-scroll'); if (s) s.scrollTop = 0; });
                await pause(300);
                const scrolled = () => page.evaluate(() => { const s = document.querySelector('.CodeMirror-scroll'); return Math.round(Math.max(window.scrollY, s && s.offsetParent ? s.scrollTop : 0)); });
                const start = await boxOf('R2:');
                await page.mouse.move(start.x, start.y);
                await page.mouse.down();
                const vh = await page.evaluate(() => innerHeight);
                for (let k = 1; k <= 10; k++) { await page.mouse.move(start.x + 100, start.y + (vh - 5 - start.y) * k / 10); await pause(30); }
                for (let k = 0; k < 40; k++) { await page.mouse.move(start.x + 100 + (k % 2), vh - 5); await pause(100); }
                const before = await scrolled();
                const sel = await (source ? cmState(start.x + 100, vh - 5) : state(start.x + 100, vh - 5));
                await page.mouse.up();
                const after = [];
                for (const t of [50, 300, 1000]) { await pause(t); after.push(await scrolled()); }
                const name = `${source ? 'source mode' : 'visual editor'}, a long drag let go at the bottom edge`;
                // (CodeMirror does not scroll under a held synthetic pointer in headless Chrome: source mode's release is
                // checked by E2E SEL06 with a real mouse; here only that nothing moves the page at the release.)
                if (!source) check(before > 1500 && sel.length > 1000, `${name}: the page scrolled under the drag first`, { before, sel });
                check(after.every(a => Math.abs(a - before) <= 60), `${name}: the page stays where the drag ended (no jump back to the start)`,
                    { before, after, writers: await page.evaluate(() => window.__typedownScrolls ? window.__typedownScrolls(3000) : null) });
                const kept = await (source ? cmState(start.x + 100, vh - 5) : state(start.x + 100, vh - 5));
                check(kept.length >= sel.length, `${name}: the selection kept`, { sel, kept });
            }
        }
        // Review mode on, revisions in every paragraph: held still over one (its buttons come after half a second) and moved
        // on, the selection still follows.
        {
            await mode(false, false);
            const base = md.replace(/with \*\*bold\*\*/g, 'with **strong**').replace(/words to fill/g, 'text to fill').replace(/cell T/g, 'row T');
            await page.evaluate(({ text, baseline }) => { delete window.__last.FileLoaded; window.__deliver('LoadFile', { text, loadId: 99, basePath: '/tmp', path: 'C:\\r.md', review: { on: true, baseline, revisions: [] } }); }, { text: md, baseline: base });
            await page.waitForFunction(() => window.__last.FileLoaded?.loadId === 99, { timeout: 60000 });
            await pause(900);
            const marked = await page.evaluate(() => document.querySelectorAll('#ag-editor-id [data-rid]').length);
            check(marked > 3, 'review mode: revisions drawn', marked);
            const through = ['P2:', 'P4:', 'P6:', 'item L1', 'cell T1', 'cell T3', 'C2', 'P8:', 'P10:'];
            const start = await boxOf('P1:');
            await page.mouse.move(start.x, start.y);
            await page.mouse.down();
            const seen = [];
            let last = start;
            for (const to of through) {
                // Over the revised word itself where there is one.
                const b = await page.evaluate(t => { const p = [...document.querySelectorAll('#ag-editor-id p, #ag-editor-id td, #ag-editor-id li, #ag-editor-id pre')].find(e => e.textContent.includes(t)); const r = (p.querySelector('[data-rid]') || p).getBoundingClientRect(); return { x: r.left + Math.min(r.width / 2, 40), y: r.top + r.height / 2 }; }, to);
                for (let k = 1; k <= 8; k++) { await page.mouse.move(last.x + (b.x - last.x) * k / 8, last.y + (b.y - last.y) * k / 8); await pause(30); }
                last = b;
                for (let k = 0; k < 9; k++) { await page.mouse.move(b.x + (k % 2), b.y); await pause(100); }
                const s = await state(b.x, b.y);
                s.to = to;
                s.bar = await page.evaluate(() => { const a = document.querySelector('.td-review-actions, [class*=review-actions]'); if (!a) return null; const r = a.getBoundingClientRect(); return r.height ? { top: Math.round(r.top), bottom: Math.round(r.bottom), left: Math.round(r.left), right: Math.round(r.right) } : null; });
                seen.push(s);
            }
            await page.mouse.up();
            check(seen.every(s => (s.anchor || '').includes('P1:')), 'review mode: the start kept', seen);
            check(seen.every(s => s.focus && s.focus === s.under), 'review mode: its end under the pointer at every step', seen);
            check(seen.every((s, i) => !i || s.length > seen[i - 1].length), 'review mode: it grew at every step', seen.map(s => s.length));
        }
        // A press inside the selection there is and a drag from it (the user's 70: "拖动老是丢失，好像左键松开了"): a new
        // selection from the press, not a drag of the selected text - which the editor never drops anywhere, so nothing
        // was selected and nothing moved, as if the button had been let go.
        {
            await mode(false, false);
            await page.evaluate(text => { delete window.__last.FileLoaded; window.__deliver('LoadFile', { text, loadId: 200, basePath: '/tmp', path: 'C:\\\\in.md' }); }, md);
            await page.waitForFunction(() => window.__last.FileLoaded?.loadId === 200, { timeout: 60000 });
            await pause(500);
            const a = await boxOf('P2:'), b = await boxOf('P5:');
            await page.mouse.click(a.x, a.y);
            await page.mouse.move(a.x, a.y);
            await page.mouse.down();
            for (let k = 1; k <= 8; k++) { await page.mouse.move(a.x + 60, a.y + (b.y - a.y) * k / 8); await pause(30); }
            await page.mouse.up();
            await pause(300);
            const first = await state(a.x, a.y);
            const p3 = await boxOf('P3:'), p7 = await boxOf('P7:');
            await page.evaluate(() => { window.__ds = 0; document.addEventListener('dragstart', () => window.__ds++, true); });
            const from = { x: p3.x + 80, y: p3.y };
            await page.mouse.move(from.x, from.y);
            await page.mouse.down();
            for (let k = 1; k <= 12; k++) { await page.mouse.move(from.x + 10, from.y + (p7.y - from.y) * k / 12); await pause(40); }
            const during = await state(from.x + 10, p7.y);
            await page.mouse.up();
            await pause(300);
            const dragged = await page.evaluate(() => window.__ds);
            check(first.length > 100, 'a selection made first (P2 to P5)', first);
            check(dragged === 0 && during.length > 50 && (during.anchor || '').includes('P3:') && (during.focus || '').includes('P7:'), 'a press inside it and a drag: a new selection from P3 to P7, no drag of the text', { dragged, during });
        }
        check((await page.evaluate(() => window.__count.DragSelectLog)) === 1, 'no drag after it was told as lost', await page.evaluate(() => window.__last.DragSelectLog));
        check(errors.length === 0, 'no page errors', errors);
    } catch (e) {
        console.log('FAIL ' + (e && e.stack || e));
        ok = false;
    } finally {
        await close();
    }
    console.log(ok ? 'ALL PASS' : 'SOME FAILED');
    process.exit(ok ? 0 : 1);
})();

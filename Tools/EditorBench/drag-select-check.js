// Selecting by dragging with the left button held (the user's 70, 2026-12-16: "左键拖动选择区域文本进行复制时候，拖动老是丢失，
// 好像左键松开了，其实并没有"): pressed in the first paragraph and moved slowly down over paragraphs, a list, a table and a
// code block, with pauses held still on the way, the selection follows the pointer at every step - its far end is in
// the block under the pointer, it only grows, and it is never let go (the anchor stays where the press was). In the
// visual editor (also with the caret's block and a selection change re-rendering things on the way) and in source mode.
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

// Marks on each kind of block (the user's 68, 2026-12-16: "在一些情况下标记去不掉；标记表格的时候行数不对，只能标记到表格的
// 顶部"): a table's row is marked where the caret is (not the table's first line), each drawn ribbon is beside the block
// the caret was in, and the same key with the caret where it was takes the mark off again - for table rows, a code
// block's line, a formula, list items (nested too), a quotation, a heading; adjacent rows each with their ribbon; source
// mode's row line, seen in the visual editor and taken off there; a row whose text was edited keeps its mark.
//
//   node marks-blocks-check.js
const { openEditor } = require('./harness');

(async () => {
    const { page, errors, mode, flush, pause, close } = await openEditor();
    let ok = true;
    const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${!c && detail !== undefined ? ' - ' + JSON.stringify(detail) : ''}`); ok = ok && c; };
    const lines = [
        '# Marks on blocks', '', 'Intro paragraph.', '',
        '| Name | Value |', '| --- | --- |', '| r1 | one |', '| r2 | two |', '| r3 | three |', '| r4 | four |', '| r5 | five |', '',
        'After the table.', '',
        '```js', 'let alpha = 1', 'let beta = 2', '```', '',
        '$$', 'x^2 + y^2', '$$', '',
        '<div>html block</div>', '',
        '- item one', '- item two', '  - nested item', '- item three', '',
        '> quoted line one', '> quoted line two', '',
        '## Heading two', '', 'Last paragraph.',
    ];
    const md = lines.join('\n') + '\n';
    const lineOf = s => lines.indexOf(s);
    const command = c => page.evaluate(c => window.__deliver('MarksCommand', { command: c }), c);
    const marks = () => page.evaluate(() => (window.__typedownMarks || { marks: [] }).marks);
    // The element in the visual editor that holds this text (the innermost), its box.
    // ("sel:..." - the element a selector finds: a formula's or an HTML block's rendering.) Only an element that is
    // what the page shows at its point (a formula's hidden code is not).
    const boxOf = text => page.evaluate(text => {
        const shown = e => { const r = e.getBoundingClientRect(); const at = r.height && document.elementFromPoint(r.left + Math.min(8, r.width / 2), r.top + r.height / 2); return !!at && (e === at || e.contains(at)); };
        const find = test => text.startsWith('sel:') ? [...document.querySelectorAll(text.slice(4))] : [...document.querySelectorAll('#ag-editor-id *')].filter(e => !e.closest('.katex-mathml') && e.textContent.includes(text) && test(e));
        // Brought into the window first (the page is longer than it once a formula is open).
        const first = find(e => e.getBoundingClientRect().height > 0).filter((e, _, all) => !all.some(o => o !== e && e.contains(o)))[0];
        if (first) { const r = first.getBoundingClientRect(); if (r.top < 0 || r.bottom > innerHeight) first.scrollIntoView({ block: 'center' }); }
        const all = find(shown);
        const e = all.filter(e => !all.some(o => o !== e && e.contains(o)))[0];
        if (!e) return null;
        const r = (e.closest('td, th') || e).getBoundingClientRect();
        const t = e.getBoundingClientRect();
        return { x: t.left + Math.min(text.startsWith('sel:') ? 20 : 8, t.width / 2), y: t.top + t.height / 2, top: r.top, bottom: r.bottom };
    }, text);
    const clickIn = async text => {
        const b = await boxOf(text);
        if (!b) throw new Error(`nothing shows "${text}"`);
        await page.mouse.click(b.x, b.y);
        await pause(250);
        return b;
    };
    const ribbons = () => page.evaluate(() => [...document.querySelectorAll('.td-marks .td-mark')].map(x => { const r = x.getBoundingClientRect(); return { top: r.top, bottom: r.bottom }; }));
    // The ribbons drawn (once the page has drawn them) beside the row or block of this box.
    const ribbonsBeside = async box => { await pause(300); const b = (await boxOf(box)) || {}; return (await ribbons()).filter(r => r.bottom > b.top && r.top < b.bottom).length; };
    try {
        await mode(false, false);
        await page.evaluate(md => {
            delete window.__last.FileLoaded;
            window.__deliver('LoadFile', { text: md, loadId: 7, basePath: '/tmp', path: 'C:\\docs\\blocks.md', marks: [] });
        }, md);
        await page.waitForFunction(() => window.__last.FileLoaded?.loadId === 7, { timeout: 60000 });
        await pause(400);

        // A table: the row the caret is in, not the table's first line.
        await clickIn('four');
        await command('toggle');
        await pause(200);
        let m = await marks();
        check(m.length === 1 && m[0].line === lineOf('| r4 | four |'), 'a table: the caret\'s row is marked (r4), not the table\'s top', { m, want: lineOf('| r4 | four |') });
        check(await ribbonsBeside('four') === 1 && await ribbonsBeside('Name') === 0, 'a table: the ribbon beside row r4, none at the header', await ribbons());
        await clickIn('two');
        await command('toggle');
        await clickIn('three');
        await command('toggle');
        await pause(200);
        m = await marks();
        check(m.map(x => x.line).join() === [lineOf('| r2 | two |'), lineOf('| r3 | three |'), lineOf('| r4 | four |')].join(), 'a table: rows r2, r3 and r4 marked, each its own', m);
        check(await ribbonsBeside('two') === 1 && await ribbonsBeside('three') === 1 && await ribbonsBeside('four') === 1, 'adjacent rows: a ribbon beside each', await ribbons());
        await clickIn('three');
        await command('toggle');
        await pause(200);
        m = await marks();
        check(m.map(x => x.line).join() === [lineOf('| r2 | two |'), lineOf('| r4 | four |')].join(), 'a table: toggle in r3 takes r3\'s mark off, r2 and r4 kept', m);
        check(await ribbonsBeside('three') === 0, 'a table: r3\'s ribbon gone', await ribbons());
        await clickIn('Value');
        await command('toggle');
        await pause(200);
        m = await marks();
        check(m.some(x => x.line === lineOf('| Name | Value |')) && m.length === 3, 'a table: the header row marked on its own', m);
        await clickIn('Value');
        await command('toggle');
        await clickIn('two');
        await command('toggle');
        await clickIn('four');
        await command('toggle');
        await pause(300);
        m = await marks();
        check(m.length === 0 && (await ribbons()).length === 0, 'a table: every row\'s mark taken off by toggling in it again', { m, r: await ribbons() });

        // Every kind of block: marked with the caret in it, the ribbon beside it, taken off again from the same place.
        // A formula, an HTML block: their rendering clicked (Muya's caret stayed in the block before, and Ctrl+F2 toggled
        // that one's mark).
        // (A formula clicked opens its code, its picture floating over what follows: clicked again, it is the code.)
        for (const [text, start, again] of [['let beta', '```js'], ['sel:#ag-editor-id [data-role=MULTIPLEMATH] .ag-container-preview .katex-html', '$$', 'sel:#ag-editor-id [data-role=MULTIPLEMATH] .ag-code-content'], ['sel:#ag-editor-id [data-role=HTML] .ag-html-preview > div', '<div>html block</div>'], ['item two', '- item two'], ['nested item', '  - nested item'], ['item three', '- item three'], ['quoted line two', '> quoted line one'], ['Heading two', '## Heading two'], ['Intro paragraph', 'Intro paragraph.']]) {
            await clickIn(text);
            await command('toggle');
            await pause(250);
            m = await marks();
            const where = await page.evaluate(() => { const n = getSelection().anchorNode; const p = []; for (let x = n && (n.nodeType === 1 ? n : n.parentElement); x && x.id !== 'ag-editor-id'; x = x.parentElement) p.push(x.tagName + '.' + String(x.className || '').split(' ')[1]); return p.join('<'); });
            check(m.length === 1 && m[0].line === lineOf(start), `${text}: marked at its block's line`, { m, want: lineOf(start), selection: where });
            const shown = (await ribbons()).length;
            check(shown === 1, `${text}: one ribbon drawn`, await ribbons());
            await clickIn(again || text);
            await command('toggle');
            await pause(250);
            m = await marks();
            check(m.length === 0, `${text}: the same key with the caret there takes the mark off`, m);
            await pause(150);
            check((await ribbons()).length === 0, `${text}: its ribbon gone`, await ribbons());
        }

        // Source mode: a row's line marked there; the visual editor shows it beside that row and takes it off from it.
        await mode(true, false);
        await page.evaluate(l => { const e = document.querySelector('.CodeMirror').CodeMirror; e.setCursor({ line: l, ch: 4 }); e.focus(); }, lineOf('| r3 | three |'));
        await command('toggle');
        await pause(200);
        m = await marks();
        check(m.length === 1 && m[0].line === lineOf('| r3 | three |'), 'source mode: the caret\'s row line marked', m);
        await mode(false, false);
        await pause(400);
        check(await ribbonsBeside('three') === 1, 'visual mode: that mark beside row r3', await ribbons());
        // Typing in the marked row: the mark stays with it.
        await clickIn('three');
        await page.keyboard.press('End');
        await page.keyboard.type('X');
        await pause(900);
        const text = await flush();
        m = await marks();
        const now = text.split('\n');
        check(m.length === 1 && /threeX/.test(now[m[0].line] || ''), 'typing in the marked row: the mark on its line still', { m, line: now[m[0]?.line] });
        await clickIn('threeX');
        await command('toggle');
        await pause(200);
        m = await marks();
        check(m.length === 0, 'the edited row: toggle in it takes the mark off', m);
        // Marks on every kind of block, kept from before: each ribbon is beside its block, and Ctrl+F2 with the caret
        // put there (a click beside the ribbon, in the block's text) takes that mark off - a ribbon that cannot be taken
        // off where it is drawn is "a mark that will not go".
        const kinds = [
            '---', 'title: front', '---', '',
            '# Kinds', '', 'Para before.', '',
            '```mermaid', 'graph TD', '  A-->B', '```', '',
            '<div>html block</div>', '',
            '***', '',
            'Text right above a table', '| K | V |', '| - | - |', '| k1 | v1 |', '| k2 | v2 |', '',
            '> - quoted item', '> - quoted item two', '',
            '1. first', '2. second', '',
            '- [ ] task open', '- [x] task done', '',
            'Para after.',
        ];
        const starts = ['# Kinds', 'Para before.', '```mermaid', '<div>html block</div>', 'Text right above a table', '| k1 | v1 |', '| k2 | v2 |', '> - quoted item two', '2. second', '- [ ] task open', 'Para after.'].map(s => kinds.indexOf(s));
        await page.evaluate(({ md, marks }) => {
            delete window.__last.FileLoaded;
            window.__deliver('LoadFile', { text: md, loadId: 8, basePath: '/tmp', path: 'C:\\docs\\kinds.md', marks });
        }, { md: kinds.join('\n') + '\n', marks: starts.map(l => ({ line: l, text: kinds[l].replace(/^[#>\-\d.\s\[\]x]*/, '').trim() || kinds[l] })) });
        await page.waitForFunction(() => window.__last.FileLoaded?.loadId === 8, { timeout: 60000 });
        await pause(800);
        m = await marks();
        const drawn = await ribbons();
        check(m.length === starts.length && drawn.length === m.length, 'kinds: every kept mark found and drawn, one ribbon each', { m, drawn: drawn.length });
        for (let round = 0; round < starts.length + 2; round++) {
            const before = await marks();
            // The first ribbon brought into the window.
            await page.evaluate(() => { const x = document.querySelector('.td-marks .td-mark'); if (!x) return; const r = x.getBoundingClientRect(); if (r.top < 40 || r.bottom > innerHeight - 40) scrollBy(0, r.top - innerHeight / 2); });
            await pause(300);
            const shown = await page.evaluate(() => [...document.querySelectorAll('.td-marks .td-mark')].map(x => { const r = x.getBoundingClientRect(); return { y: r.top + r.height / 2 }; }));
            if (!shown.length) break;
            // The first ribbon's block: the text beside it (the leftmost text at its height).
            const at = await page.evaluate(y => {
                const ed = document.getElementById('ag-editor-id');
                const left = ed.getBoundingClientRect().left;
                for (let x = left + 10; x < left + 600; x += 8) {
                    const e = document.elementFromPoint(x, y);
                    if (e && ed.contains(e) && e !== ed && !e.closest('.ag-front-icon')) return { x: x + 4, y, what: e.textContent.trim().slice(0, 30) };
                }
                return null;
            }, shown[0].y);
            if (!at) { check(false, 'kinds: something to click beside the ribbon', shown[0]); break; }
            await page.mouse.click(at.x, at.y);
            await pause(300);
            await command('toggle');
            await pause(400);
            const after = await marks();
            const gone = before.filter(b => !after.some(a => a.line === b.line));
            check(after.length === before.length - 1 && gone.length === 1, `kinds: Ctrl+F2 beside the ribbon at "${at.what}" takes that block's mark off`, { before, after });
            if (after.length >= before.length) break;
        }
        check((await marks()).length === 0 && (await ribbons()).length === 0, 'kinds: all marks taken off where they were drawn', await marks());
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

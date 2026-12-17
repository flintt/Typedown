// Marks in a document (the user's 54, 2026-12-03; services/marks.ts): the host's marks put on the text at a load (found
// by their text when the lines moved, dropped when the text is gone), a ribbon beside each marked block in the visual
// editor's margin, toggle / next / previous / clear from the host's MarksCommand, the caret on the mark and the block in
// view, the marks following typing above them, source mode's marked lines, reading mode's jump, each change reported
// (MarksChanged) - and the text never touched.
//
//   node marks-check.js
const { openEditor } = require('./harness');

(async () => {
    const { page, errors, mode, flush, pause, close } = await openEditor();
    let ok = true;
    const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${!c && detail !== undefined ? ' - ' + JSON.stringify(detail) : ''}`); ok = ok && c; };
    const lines = ['# Marks', '', 'Intro paragraph.', ''];
    for (let i = 1; i <= 60; i++) lines.push(`Filler ${i} with words to fill a line.`, '');
    lines.push('- alpha item', '- beta item', '- gamma item', '');
    for (let i = 61; i <= 120; i++) lines.push(`Filler ${i} with words to fill a line.`, '');
    lines.push('Closing paragraph.');
    const md = lines.join('\n') + '\n';
    const beta = lines.indexOf('- beta item');
    const command = c => page.evaluate(c => window.__deliver('MarksCommand', { command: c }), c);
    const marks = () => page.evaluate(() => (window.__typedownMarks || { marks: [] }).marks);
    const caret = () => page.evaluate(() => {
        const n = getSelection().anchorNode; const e = n && (n.nodeType === 1 ? n : n.parentElement);
        const b = e && e.closest('#ag-editor-id li, #ag-editor-id p, #ag-editor-id h1');
        if (!b) return null;
        const r = b.getBoundingClientRect();
        return { text: b.textContent.trim(), inView: r.top >= 0 && r.bottom <= innerHeight };
    });
    const ribbons = () => page.evaluate(() => [...document.querySelectorAll('.td-marks .td-mark')].map(x => {
        const r = x.getBoundingClientRect(); const y = r.top + r.height / 2;
        const b = [...document.querySelectorAll('#ag-editor-id li, #ag-editor-id p, #ag-editor-id h1')].filter(b => { const q = b.getBoundingClientRect(); return q.height && y >= q.top && y <= q.bottom && !b.querySelector('li') }).pop();
        const text = b && b.querySelector('.ag-paragraph-content, .ag-atx-line');
        return { beside: b ? b.textContent.trim() : null, left: Math.round(r.right), textLeft: text ? Math.round(text.getBoundingClientRect().left) : null };
    }));
    try {
        await mode(false, false);
        // Stored marks of a text that changed since: two lines more at the top; one mark's text gone.
        await page.evaluate(({ md, beta }) => {
            delete window.__last.FileLoaded;
            window.__deliver('LoadFile', { text: md, loadId: 7, basePath: '/tmp', path: 'C:\\docs\\marks.md', marks: [{ line: 0, text: 'Marks' }, { line: beta - 2, text: 'beta item' }, { line: 5, text: 'Not there any more' }] });
        }, { md, beta });
        await page.waitForFunction(() => window.__last.FileLoaded?.loadId === 7, { timeout: 60000 });
        await pause(400);
        let m = await marks();
        check(JSON.stringify(m) === JSON.stringify([{ line: 0, text: 'Marks' }, { line: beta, text: 'beta item' }]), 'a load: the marks found by their text, the one whose text is gone dropped', m);
        const told = await page.evaluate(() => window.__last.MarksChanged);
        check(told && told.loadId === 7 && told.path === 'C:\\docs\\marks.md' && told.marks.length === 2, 'the load\'s marks told to the host', told);
        let r = await ribbons();
        check(r.some(x => x.beside && x.beside.endsWith('Marks') && x.textLeft !== null && x.left < x.textLeft - 20), 'a ribbon beside the heading, in the margin left of the text', r);

        // Toggle on the intro paragraph (a click in it), next and previous round the document.
        const at = await page.evaluate(() => { const e = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(x => x.textContent.includes('Intro')); const q = e.getBoundingClientRect(); return { x: q.left + 30, y: q.top + q.height / 2 }; });
        await page.mouse.click(at.x, at.y);
        await pause(200);
        await command('toggle');
        await pause(200);
        m = await marks();
        check(m.map(x => x.text).join('|') === 'Marks|Intro paragraph.|beta item', 'toggle marks the caret\'s paragraph', m);
        await command('next');
        await pause(300);
        let c = await caret();
        check(c && c.text.includes('beta item') && c.inView, 'next: the caret on the list item far down, in view', c);
        r = await ribbons();
        check(r.some(x => x.beside && x.beside.includes('beta item')), 'a ribbon beside the list item', r);
        await command('next');
        await pause(300);
        c = await caret();
        check(c && c.text.endsWith('Marks') && c.inView, 'next from the last: round to the first', c);
        await command('previous');
        await pause(300);
        c = await caret();
        check(c && c.text.includes('beta item'), 'previous from the first: the last', c);
        // Toggle on a marked block takes the mark off.
        await command('toggle');
        await pause(200);
        m = await marks();
        check(m.map(x => x.text).join('|') === 'Marks|Intro paragraph.', 'toggle on a marked block takes its mark off', m);
        await command('toggle');
        await pause(200);

        // Typing above: the marks move along.
        await command('previous');
        await pause(200);
        await page.keyboard.press('Home');
        await page.keyboard.press('Enter');
        await page.keyboard.type('Typed above.');
        await page.keyboard.press('Enter');
        await pause(1200);
        const text = await flush();
        const now = text.split('\n');
        m = await marks();
        check(m.length === 3 && m.every(x => now[x.line] !== undefined && now[x.line].includes(x.text)), 'after typing, each mark on its text\'s line', { m, lines: m.map(x => now[x.line]) });

        // Source mode: the marked lines, and next on them.
        await mode(true, false);
        await pause(400);
        const cm = await page.evaluate(() => { const e = document.querySelector('.CodeMirror').CodeMirror; let n = 0; for (let i = 0; i < e.lineCount(); i++) if ((e.lineInfo(i).wrapClass || '').includes('cm-td-mark')) n++; return n; });
        check(cm === 3, 'source mode: three lines marked', cm);
        await page.evaluate(() => { const e = document.querySelector('.CodeMirror').CodeMirror; e.setCursor({ line: 0, ch: 0 }); });
        await command('next');
        await command('next');
        await pause(300);
        const src = await page.evaluate(() => { const e = document.querySelector('.CodeMirror').CodeMirror; const l = e.getCursor().line; return e.getLine(l); });
        check(src === '- beta item', 'source mode: next twice, the caret on the list item\'s line', src);

        // Reading mode: next brings the mark into the window.
        await mode(false, true);
        await page.evaluate(() => scrollTo(0, 0));
        await pause(300);
        await command('next');
        await command('next');
        await pause(400);
        const reading = await page.evaluate(() => { const b = [...document.querySelectorAll('#ag-editor-id li')].find(l => l.textContent.includes('beta item')); const q = b.getBoundingClientRect(); return { inView: q.top >= 0 && q.bottom <= innerHeight, y: Math.round(scrollY) }; });
        check(reading.inView && reading.y > 0, 'reading mode: next twice scrolls the list item into view', reading);

        // Reading mode, nothing selected (todo 54: "阅读模式里不能用 Ctrl+F2 加标记（没有选区时）"): toggle on the mark just
        // gone to takes it off, again puts it back; with no mark gone to, toggle marks the block at the window's top.
        {
            const texts = async () => (await marks()).map(x => x.text).join('|');
            const before = await texts();
            await page.evaluate(() => getSelection().removeAllRanges());
            await command('toggle');
            await pause(300);
            check(!(await texts()).includes('beta item'), 'reading mode, no selection: toggle on the mark gone to takes it off', await texts());
            await command('toggle');
            await pause(300);
            check((await texts()) === before, 'reading mode: toggle again puts it back', await texts());
            await page.evaluate(() => { const p = [...document.querySelectorAll('#ag-editor-id p')].find(x => x.textContent.includes('Filler 100 with')); scrollTo(0, scrollY + p.getBoundingClientRect().top - 2); getSelection().removeAllRanges(); });
            await pause(400);
            await command('toggle');
            await pause(300);
            check((await texts()).includes('Filler 100 with words to fill a line.'), 'reading mode, no selection, the window scrolled: toggle marks the block at its top', await texts());
            await command('toggle');
            await pause(300);
            check((await texts()) === before, 'reading mode: toggle again there takes it off', await texts());
        }
        // A ribbon clicked (todo 54: "标记旁的书签图标不能点"): its mark taken off, as Notepad++'s bookmark margin does; the
        // text untouched.
        {
            await mode(false, false);
            await pause(400);
            await page.evaluate(() => scrollTo(0, 0));
            await pause(300);
            const before = (await marks()).length;
            const at = await page.evaluate(() => { const x = document.querySelector('.td-marks .td-mark'); if (!x) return null; const r = x.getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; });
            check(!!at, 'a ribbon to click', at);
            if (at) {
                const hit = await page.evaluate(({ x, y }) => { const e = document.elementFromPoint(x, y); return e ? e.className : null; }, at);
                await page.mouse.click(at.x, at.y);
                await pause(400);
                const after = await marks();
                check(after.length === before - 1 && !after.some(x => x.text === 'Marks'), 'a click on the heading\'s ribbon takes its mark off', { hit, after });
                check((await ribbons()).length === after.length, 'and its ribbon', await ribbons());
                const told = await page.evaluate(() => window.__last.MarksChanged);
                check(told && told.marks.length === after.length, 'told to the host', told);
            }
        }

        // Source mode: a marked line's number clicked (its ribbon is there) takes that mark off.
        {
            await mode(true, false);
            await pause(400);
            const before = await marks();
            const at = await page.evaluate(() => { const e = document.querySelector('.CodeMirror').CodeMirror; for (let i = 0; i < e.lineCount(); i++) if ((e.lineInfo(i).wrapClass || '').includes('cm-td-mark')) { e.scrollIntoView({ line: i, ch: 0 }); const g = e.lineInfo(i).gutterMarkers; const n = [...document.querySelectorAll('.CodeMirror-linenumber')].find(x => x.textContent.trim() === String(i + 1)); if (!n) return null; const r = n.getBoundingClientRect(); return { line: i, x: r.left + r.width / 2, y: r.top + r.height / 2 }; } return null; });
            check(!!at, 'source mode: a marked line\'s number on screen', at);
            if (at) {
                await page.mouse.click(at.x, at.y);
                await pause(400);
                const after = await marks();
                check(after.length === before.length - 1 && !after.some(m => m.line === at.line), 'source mode: a click on a marked line\'s number takes its mark off', { before, after });
            }
        }

        // Clear.
        await mode(false, false);
        await command('clear');
        await pause(400);
        m = await marks();
        r = await ribbons();
        check(m.length === 0 && r.length === 0, 'clear: no marks, no ribbons', { m, r });
        const last = await page.evaluate(() => window.__last.MarksChanged);
        check(last && last.marks.length === 0, 'clearing told to the host', last);
        check((await flush()) === text, 'the text is never changed by the marks');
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

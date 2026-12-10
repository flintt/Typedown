// Review mode's views, as Word's (the user, 2026-12-08: "审阅在不显示时候不能接受或拒绝；支持显示修订前和修订后，像word那样"):
// markup (the revisions marked: the only view where they are accepted or rejected), final (the text as it is, nothing
// marked) and original (the text before the revisions over the editor, read-only). In final and original nothing
// accepts or rejects - not the host's commands, not Alt+Enter or Alt+Backspace (a notice says why), not the buttons
// (none come), not the right-click (no revision reported). The original shows the deleted text and not the inserted,
// in the visual editor rendered and in source mode as its Markdown; the editor under it is read-only (typing changes
// nothing), and the text the host is given (FlushContent: a save, an export) is the document's own, never the original.
// A payload from before the views (show: false) is the final view. Back in markup, accept all works.
const { openEditor } = require('./harness');

(async () => {
    const { page, errors, mode, flush, pause, close } = await openEditor();
    let ok = true;
    const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${!c && detail !== undefined ? ' - ' + JSON.stringify(detail) : ''}`); ok = ok && c; };
    const review = () => page.evaluate(() => window.__typedownReview());
    const buttonsShown = () => page.evaluate(() => { const a = document.getElementById('td-review-actions'); return !!a && getComputedStyle(a).display !== 'none'; });
    const marks = () => page.evaluate(() => document.querySelectorAll('#ag-editor-id .ag-review-ins, #ag-editor-id .ag-review-strip, .ag-review-ghost, .cm-review-ins, .cm-review-del, .cm-review-del-lines').length);
    const original = () => page.evaluate(() => document.getElementById('td-review-original')?.innerText ?? null);
    const notice = () => page.evaluate(() => { const n = document.getElementById('td-review-notice'); return n && n.classList.contains('td-review-notice-shown') ? n.textContent : null; });
    const setView = async (view, extra = {}) => {
        await page.evaluate(({ view, extra }) => window.__deliver('ReviewSet', { review: { on: true, view, labels: { held: 'HELD', original: 'ORIGINAL BANNER' }, ...extra }, loadId: 70 }), { view, extra });
        await pause(600);
    };
    const keys = async () => {
        await page.keyboard.down('Alt'); await page.keyboard.press('Enter'); await page.keyboard.up('Alt');
        await pause(200);
        await page.keyboard.down('Alt'); await page.keyboard.press('Backspace'); await page.keyboard.up('Alt');
        await pause(200);
    };
    const commands = async () => {
        for (const command of ['accept', 'reject', 'acceptAll', 'rejectAll']) {
            await page.evaluate(command => window.__deliver('ReviewCommand', { command }), command);
            await pause(150);
        }
    };
    try {
        await mode(false, false);
        const baseline = '# Title\n\nThe cat sat.\n\nGone paragraph.\n\nThe end.\n';
        const text = '# Title\n\nThe cat sat today.\n\nThe end.\n';
        await page.evaluate(({ text, baseline }) => {
            delete window.__last.FileLoaded;
            window.__deliver('LoadFile', { text, loadId: 70, basePath: '/tmp', review: { on: true, baseline, revisions: [], labels: { accept: 'Accept', reject: 'Reject', held: 'HELD', original: 'ORIGINAL BANNER' } } });
        }, { text, baseline });
        await page.waitForFunction(() => window.__last.FileLoaded?.loadId === 70, { timeout: 60000 });
        await pause(500);
        let r = await review();
        check(r.view === 'markup' && r.revisions.length === 2, 'markup: two revisions, the view markup', r);
        check(await marks() > 0, 'markup: the revisions are marked');

        // Final: nothing marked, nothing accepted or rejected, said why.
        await setView('final');
        r = await review();
        check(r.view === 'final' && r.show === false, 'final: the page is in the final view', r);
        check(await marks() === 0, 'final: nothing marked', await marks());
        check(await original() === null, 'final: no original over the editor');
        const visible = await page.evaluate(() => document.querySelector('#ag-editor-id').innerText);
        check(visible.includes('today') && !visible.includes('Gone paragraph'), 'final: the page reads as the text is', visible);
        await page.click('#ag-editor-id p');
        await pause(300);
        await keys();
        check(await notice() === 'HELD', 'final: Alt+Enter says why nothing was accepted', await notice());
        await commands();
        r = await review();
        check(r.revisions.length === 2 && r.baseline === baseline, 'final: keys and the host\'s commands accept or reject nothing', r);
        check((await flush()) === text, 'final: the text is unchanged', await flush());
        check(!(await buttonsShown()), 'final: no buttons');
        await page.click('#ag-editor-id p', { button: 'right' });
        await pause(300);
        let target = await page.evaluate(() => window.__typedownContextMenuTarget);
        check(target && (!target.review || target.review.revision === null), 'final: the right-click reports no revision', target);
        await page.keyboard.press('Escape');

        // A payload from before the views: show false is the final view, true the markup.
        await setView(undefined, { show: true });
        check((await review()).view === 'markup', 'show true (no view): markup', await review());
        await setView(undefined, { show: false });
        check((await review()).view === 'final', 'show false (no view): final', await review());

        // Original: the text before the revisions, over the editor, read-only.
        await setView('original');
        r = await review();
        check(r.view === 'original', 'original: the page is in the original view', r);
        await page.waitForFunction(() => !!document.getElementById('td-review-original'), { timeout: 10000 }).catch(() => {});
        let shown = await original();
        check(shown !== null && shown.includes('Gone paragraph') && shown.includes('The cat sat.') && !shown.includes('today'), 'original: the deleted paragraph is there, the inserted word is not', shown);
        check(shown !== null && shown.includes('ORIGINAL BANNER'), 'original: the banner says what it is', shown);
        check(await page.evaluate(() => document.body.classList.contains('read-only')), 'original: the editor under it is read-only');
        check(await page.evaluate(() => document.body.classList.contains('td-review-original-shown')), 'original: the page says so on its body');
        // Typing, Enter, Backspace, a paste through the host, a replace: nothing changes the text.
        await page.mouse.click(400, 300);
        await page.keyboard.type('XYZ');
        await page.keyboard.press('Enter');
        await page.keyboard.press('Backspace');
        await page.evaluate(() => window.__deliver('Paste', { type: 'normal', text: 'PASTED' }));
        await page.evaluate(() => window.__deliver('Replace', { value: 'REPLACED', opt: {} }));
        await keys();
        await commands();
        await pause(400);
        check((await flush()) === text, 'original: typing, a paste and a replace change nothing; the host is given the document\'s own text', await flush());
        r = await review();
        check(r.revisions.length === 2 && r.baseline === baseline, 'original: nothing accepted or rejected', r);
        check(await notice() === 'HELD', 'original: Alt+Enter says why', await notice());
        // Source mode: the original's Markdown.
        await mode(true, false);
        await pause(800);
        shown = await original();
        check(shown !== null && shown.includes('# Title') && shown.includes('Gone paragraph.') && !shown.includes('today'), 'original in source mode: its Markdown', shown);
        check(await page.evaluate(() => { const cm = document.querySelector('.CodeMirror'); return !!cm && cm.CodeMirror.getOption('readOnly'); }), 'original in source mode: the source editor is read-only');
        await page.keyboard.type('QQ');
        await pause(300);
        check((await flush()) === text, 'original in source mode: typing changes nothing', await flush());
        await mode(false, false);
        await pause(800);
        check((await original() ?? '').includes('Gone paragraph'), 'original back in the visual editor: rendered again', await original());

        // Markup again: the original gone, the editor editable, accept all works.
        await setView('markup');
        check(await original() === null, 'markup again: the original is gone');
        check(await page.evaluate(() => !document.body.classList.contains('read-only')), 'markup again: the editor is editable');
        check(await marks() > 0, 'markup again: the revisions are marked again');
        await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'acceptAll' }));
        await pause(400);
        r = await review();
        check(r.revisions.length === 0 && r.baseline === text, 'markup again: accept all works', r);

        // Review off from the original view: the original goes with it.
        await setView('original');
        check(await original() !== null, 'original again (nothing to show but the text)');
        await page.evaluate(() => window.__deliver('ReviewSet', { review: null, loadId: 70 }));
        await pause(500);
        check(await original() === null && await page.evaluate(() => !document.body.classList.contains('read-only')), 'review off: the original gone, the editor editable');

        // Tables in the original view (the user on 1.4.5.23: some tables shown as lines of pipes). What review mode takes
        // into the baseline as writing - a table's delimiter row grown by a column, cells padded again - left a baseline
        // whose table has more columns in its delimiter row than in its header: no table to Markdown. Every table of the
        // original is a table: a column added, a row put in, a cell written longer (the column padded), a table put in
        // (not in the original), a table deleted (in it), both in the visual editor and in source mode's... (source mode
        // shows the Markdown: only the visual editor renders).
        const tablesBase = [
            '# Tables', '',
            '| A | B |', '| --- | --- |', '| a1 | b1 |', '| a2 | b2 |', '',
            'Between.', '',
            '| Name | Value |', '| ---- | ----- |', '| x | 1 |', '| y | 2 |', '',
            '| Kept | Cell |', '| --- | --- |', '| short | s |', '',
            '| Gone | Table |', '| --- | --- |', '| g | t |', '',
            'The end.', '',
        ].join('\n')
        const tablesText = [
            '# Tables', '',
            '| A | B | C |', '| --- | --- | --- |', '| a1 | b1 | c1 |', '| a2 | b2 | c2 |', '',
            'Between.', '',
            '| Name | Value |', '| ---- | ----- |', '| x | 1 |', '| new | 9 |', '| y | 2 |', '',
            '| Kept                     | Cell |', '| ------------------------ | ---- |', '| short and much longer now | s    |', '',
            '| Put | In |', '| --- | --- |', '| p | i |', '',
            'The end.', '',
        ].join('\n')
        await page.evaluate(({ text, baseline }) => {
            delete window.__last.FileLoaded;
            window.__deliver('LoadFile', { text, loadId: 72, basePath: '/tmp', review: { on: true, view: 'markup', baseline, revisions: [], labels: { held: 'HELD', original: 'ORIGINAL BANNER' } } });
        }, { text: tablesText, baseline: tablesBase });
        await page.waitForFunction(() => window.__last.FileLoaded?.loadId === 72, { timeout: 60000 });
        await pause(800);
        await page.evaluate(() => window.__deliver('ReviewSet', { review: { on: true, view: 'original', labels: { held: 'HELD', original: 'ORIGINAL BANNER' } }, loadId: 72 }));
        await page.waitForFunction(() => !!document.getElementById('td-review-original'), { timeout: 10000 }).catch(() => {});
        await pause(900);
        const tables = await page.evaluate(() => {
            const o = document.getElementById('td-review-original');
            return o ? { tables: o.querySelectorAll('table').length, pipes: [...o.querySelectorAll('p')].filter(p => /\|\s*-{3,}/.test(p.textContent)).length, heads: [...o.querySelectorAll('table thead tr')].map(r => r.children.length) } : null;
        });
        check(tables && tables.tables === 4 && tables.pipes === 0, 'original: every table of the original is a table (4), none a line of pipes', { tables, baseline: (await review()).baseline });
        check(tables && JSON.stringify(tables.heads) === JSON.stringify([2, 2, 2, 2]), 'original: each table with the columns it had (the column added is not there)', tables);
        const tablesShown = await page.evaluate(() => document.getElementById('td-review-original')?.innerText ?? '');
        check(tablesShown.includes('Gone') && !tablesShown.includes('Put') && !tablesShown.includes('new') && !tablesShown.includes('c1'), 'original: the deleted table there, the put-in table, row and column not', tablesShown);
        await page.evaluate(() => window.__deliver('ReviewSet', { review: { on: true, view: 'markup' }, loadId: 72 }));
        await pause(500);

        // Rejecting over a baseline stored with such a table (header 2 cells, delimiter row 3 - as review mode kept it
        // before) never writes that table into the document: the text written has as many delimiter cells as header
        // cells, its alignment kept; accepting leaves the text as it is.
        const brokenBase = '# T\n\n| A | B |\n| :-- | --: | --- |\n| a1 | b1 |\n\nThe end.\n'
        const wideText = '# T\n\n| A | B | C |\n| :-- | --: | --- |\n| a1 | b1 | c1 |\n\nThe end.\n'
        const tableOk = t => {
            const lines = t.split('\n'), cells = l => l.trim().replace(/^\|/, '').replace(/\|$/, '').split('|').length
            const d = lines.findIndex(l => /^\|?\s*:?-+/.test(l) && l.includes('|'))
            return d > 0 && cells(lines[d - 1]) === cells(lines[d])
        }
        let brokenLoad = 74
        const loadBroken = async () => {
            const id = ++brokenLoad
            await page.evaluate(({ text, baseline, id }) => {
                delete window.__last.FileLoaded;
                window.__deliver('LoadFile', { text, loadId: id, basePath: '/tmp', review: { on: true, view: 'markup', baseline, revisions: [] } });
            }, { text: wideText, baseline: brokenBase, id });
            await page.waitForFunction(id => window.__last.FileLoaded?.loadId === id, { timeout: 60000 }, id);
            await pause(700);
        }
        await loadBroken();
        await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'rejectAll' }));
        await pause(700);
        let written = await flush();
        check(tableOk(written) && !written.includes('C') && /\| :-- \| --: \|/.test(written), 'reject all over a broken baseline: the table written is a table (2 delimiter cells, alignment kept)', written);
        check(await page.evaluate(() => document.querySelectorAll('#ag-editor-id table').length) === 1, 'reject all: the editor shows it as a table');
        r = await review();
        check(r.revisions.length === 0 && tableOk(r.baseline), 'reject all: nothing left to review, the baseline mended too', r);
        await loadBroken();
        await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'next' }));
        await pause(300);
        await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'reject' }));
        await pause(700);
        written = await flush();
        check(tableOk(written), 'rejecting the one revision in the table: the table written is a table', written);
        await loadBroken();
        await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'acceptAll' }));
        await pause(700);
        check((await flush()) === wideText, 'accept all over a broken baseline: the text as it was', await flush());

        // One scroll bar in the original view (the user on 1.4.5.23: two - the original's own beside the host's). The
        // host draws the page's one bar from what the page reports (OnScroll, services/scrollbar): while the original is
        // shown that is the original, which draws no bar of its own; and the place is kept from view to view.
        const many = Array.from({ length: 160 }, (_, i) => `Paragraph ${i} has enough words in it to be a line of its own.`)
        const longBase = many.join('\n\n') + '\n'
        const longText = longBase.replace('Paragraph 80 has', 'Paragraph 80 now has')
        await page.evaluate(({ text, baseline }) => {
            delete window.__last.FileLoaded;
            window.__deliver('LoadFile', { text, loadId: 90, basePath: '/tmp', review: { on: true, view: 'markup', baseline, revisions: [], labels: { held: 'HELD', original: 'ORIGINAL BANNER' } } });
        }, { text: longText, baseline: longBase });
        await page.waitForFunction(() => window.__last.FileLoaded?.loadId === 90, { timeout: 60000 });
        await pause(800);
        const setLongView = async view => {
            await page.evaluate(view => window.__deliver('ReviewSet', { review: { on: true, view, labels: { held: 'HELD', original: 'ORIGINAL BANNER' } }, loadId: 90 }), view);
            await pause(900);
        };
        // The paragraph at the top of what the reader sees (below the banner), by its number.
        const topParagraph = () => page.evaluate(() => {
            const o = document.getElementById('td-review-original');
            const x = Math.round(window.innerWidth / 2);
            for (let y = 60; y < 400; y += 8) {
                const e = document.elementFromPoint(x, y);
                const line = e && e.closest('p, .CodeMirror-line');
                const m = line && /Paragraph (\d+)/.exec(line.textContent || '');
                if (m && (!o || o.contains(line))) return Number(m[1]);
                // Source mode's original: one block of text - the line at that height, by the lines above it.
                if (o && e && e.closest('.td-review-original-source')) {
                    const pre = e.closest('.td-review-original-source');
                    const lh = parseFloat(getComputedStyle(pre).lineHeight) || 24;
                    const n = Math.floor((y - pre.getBoundingClientRect().top) / lh);
                    const text = pre.textContent.split('\n').slice(n).join('\n');
                    const t = /Paragraph (\d+)/.exec(text);
                    if (t) return Number(t[1]);
                }
            }
            return null;
        });
        const bars = () => page.evaluate(() => {
            const o = document.getElementById('td-review-original');
            const s = window.__last.OnScroll;
            return {
                own: o ? o.offsetWidth - o.clientWidth : null,
                overlayMax: o ? o.scrollHeight - o.clientHeight : null,
                reportedMax: s ? s.maximumY : null,
                reportedY: s ? s.scrollY : null,
                overlayY: o ? o.scrollTop : null,
            };
        });
        const near = (a, b) => a !== null && b !== null && Math.abs(a - b) <= 8;
        for (const source of [false, true]) {
            const where = source ? 'source mode' : 'visual editor';
            await mode(source, false);
            await setLongView('markup');
            // Halfway down the document.
            await page.evaluate(source => {
                const cm = document.querySelector('.CodeMirror-scroll');
                if (source && cm) cm.scrollTop = (cm.scrollHeight - cm.clientHeight) / 2;
                else window.scrollTo(0, (document.documentElement.scrollHeight - window.innerHeight) / 2);
            }, source);
            await pause(500);
            const before = await topParagraph();
            await setLongView('original');
            const b = await bars();
            check(b.own === 0, `${where}, original: the original draws no scroll bar of its own (only the host's)`, b);
            check(b.overlayMax > 0 && b.reportedMax !== null && Math.abs(b.reportedMax - b.overlayMax) <= 2, `${where}, original: the host's one bar shows the original (its height reported)`, b);
            const there = await topParagraph();
            check(near(there, before), `${where}: showing the original keeps the place (paragraph ${before} at the top)`, { before, there });
            // The host's bar moves the original.
            await page.evaluate(() => window.__deliver('OnScroll', { scrollX: 0, scrollY: 400 }));
            await pause(400);
            check(Math.abs(((await bars()).overlayY ?? -1) - 400) <= 2, `${where}, original: the host's bar scrolls the original`, await bars());
            // Further down in the original, then back to the revisions: the same place.
            await page.evaluate(() => { const o = document.getElementById('td-review-original'); o.scrollTop = (o.scrollHeight - o.clientHeight) * 0.8; });
            await pause(500);
            const down = await topParagraph();
            await setLongView('markup');
            const back = await topParagraph();
            check(near(back, down), `${where}: back to show revisions, the place the original was at (paragraph ${down})`, { down, back });
            const after = await bars();
            check(after.reportedMax !== null && after.overlayMax === null, `${where}, markup again: the host's bar is the editor's again`, after);
        }
        await mode(false, false);

        check(errors.length === 0, 'no page errors', errors);
    } catch (e) {
        console.log('FAIL ' + (e && e.stack || e));
        ok = false;
    } finally {
        await close();
    }
    process.exit(ok ? 0 : 1);
})();

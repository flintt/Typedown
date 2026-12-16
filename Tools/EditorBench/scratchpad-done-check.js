// Put in Scratchpad leaves the done items out (the user, 2026-12-03): the host's QuerySelectionMarkdown with skipDone
// answers the selection's Markdown without the ticked tasks, the list items and paragraphs struck through whole (a done
// item's items with it), as Hide Done Items has them, and says how many were left out; without skipDone (a template's
// {{selection}}) and Copy keep them. Done items only: nothing. A selection within one done item's text: as it is.
//
//   node scratchpad-done-check.js
const { openEditor } = require('./harness');

(async () => {
    const { page, errors, mode, load, flush, pause, close } = await openEditor();
    let ok = true;
    const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${!c && detail !== undefined ? ' - ' + JSON.stringify(detail) : ''}`); ok = ok && c; };
    const md = '# SK03\n\n- keep one\n- [ ] open task\n- [x] ticked task\n- ~~struck item~~\n  - child of struck\n- parent stays\n  - [x] done child\n  - open child\n- last kept\n\n~~struck paragraph~~\n\nSome ~~partly~~ struck.\n\nend line\n';
    // A click at the start of the line with `from`, Shift+Down till the line with `to`, Shift+End - as a person selects.
    const select = async (from, to) => {
        const at = await page.evaluate(t => { const e = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(x => x.textContent.includes(t)); const r = e.getBoundingClientRect(); return { x: r.left + 2, y: r.top + r.height / 2 }; }, from);
        await page.mouse.click(at.x, at.y);
        await pause(200);
        await page.keyboard.press('Home');
        for (let i = 0; i < 20; i++) {
            const there = await page.evaluate(t => { const n = getSelection().focusNode; const e = n && (n.nodeType === 1 ? n : n.parentElement); const l = e && e.closest('.ag-paragraph-content'); return !!l && l.textContent.includes(t); }, to);
            if (there) break;
            await page.keyboard.down('Shift'); await page.keyboard.press('ArrowDown'); await page.keyboard.up('Shift');
            await pause(60);
        }
        await page.keyboard.down('Shift'); await page.keyboard.press('End'); await page.keyboard.up('Shift');
        await pause(300);
        console.log(`selected ${from} .. ${to}: ` + JSON.stringify(await page.evaluate(() => String(getSelection()))));
    };
    let token = 0;
    const query = async skipDone => {
        const t = ++token;
        await page.evaluate((t, skipDone) => { delete window.__last.SelectionMarkdown; window.__deliver('QuerySelectionMarkdown', { token: t, skipDone }); }, t, skipDone);
        await page.waitForFunction(t => window.__last.SelectionMarkdown?.token === t, { timeout: 5000 }, t);
        return page.evaluate(() => window.__last.SelectionMarkdown);
    };
    try {
        await mode(false, false);
        await load(md);
        await pause(500);

        // To the end of the document: Ctrl+Shift+End (Shift+Down from the list's first item did not go on in headless
        // Chrome).
        await select('keep one', 'keep one');
        await page.keyboard.down('Control'); await page.keyboard.down('Shift'); await page.keyboard.press('End'); await page.keyboard.up('Shift'); await page.keyboard.up('Control');
        await pause(300);
        const all = await query(false);
        console.log('without skipDone: ' + JSON.stringify(all));
        for (const k of ['keep one', 'ticked task', 'struck item', 'child of struck', 'done child', 'struck paragraph', 'end line'])
            check(all.text.includes(k), `without skipDone: '${k}' kept`, all.text);
        const put = await query(true);
        console.log('skipDone: ' + JSON.stringify(put));
        for (const k of ['keep one', 'open task', 'parent stays', 'open child', 'last kept', 'partly', 'end line'])
            check(put.text.includes(k), `skipDone: '${k}' kept`, put.text);
        for (const k of ['ticked task', 'struck item', 'child of struck', 'done child', 'struck paragraph'])
            check(!put.text.includes(k), `skipDone: '${k}' left out`, put.text);
        check(put.left === 4, 'four done blocks left out (the struck item\'s child goes with it, not counted)', put.left);

        await select('ticked task', 'child of struck');
        const only = await query(true);
        check(only.text.trim() === '' && only.left === 2, 'done items only: nothing, two left out', only);

        await select('ticked task', 'ticked task');
        const within = await query(true);
        check(within.text.includes('ticked task') && within.left === 0, 'within one done item\'s text: as it is', within);

        check((await flush()) === md, 'the text is unchanged', await flush());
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

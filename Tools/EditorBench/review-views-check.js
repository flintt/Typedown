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
        check(errors.length === 0, 'no page errors', errors);
    } catch (e) {
        console.log('FAIL ' + (e && e.stack || e));
        ok = false;
    } finally {
        await close();
    }
    process.exit(ok ? 0 : 1);
})();

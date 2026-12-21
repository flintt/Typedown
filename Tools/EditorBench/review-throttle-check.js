// The text's report to the host is throttled while typing in a long document (Muya's dispatchChangeContentChangeThrottled:
// at most one every 250 ms). The 250 ms were counted from the start of the last report: once a report took longer than
// that - review mode with 300 revisions, where the report works the revisions out again and draws them - every key was
// the next report's, 30 reports for 30 keys (the performance review's P14). Counted from its end, the keys between two
// reports go in one.
//
// A document of about 110,000 characters in review with 300 revisions; 30 letters typed 40 ms apart, as it is and with each
// report made to take 300 ms (the host's postMessage held for it): the reports counted, the last one with every letter.
const { openEditor } = require('./harness');

(async () => {
    const { page, errors, mode, pause, close, flush } = await openEditor();
    let ok = true;
    const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${detail !== undefined ? ' - ' + JSON.stringify(detail) : ''}`); ok = ok && c; };
    const doc = word => '# Review throttle\n\n' + Array.from({ length: 1200 }, (_, i) =>
        `Paragraph ${i} has a ${i % 4 === 0 ? word(i) : 'plain'} word and some more text after it, to fill the line.`).join('\n\n') + '\n';
    const baseline = doc(() => 'plain'), text = doc(i => `changed${i}`);
    let loadId = 70;
    const load = async () => {
        const id = ++loadId;
        await page.evaluate(({ text, baseline, id }) => {
            delete window.__last.FileLoaded;
            window.__deliver('LoadFile', { text, loadId: id, basePath: '/tmp', review: { on: true, baseline, revisions: [], labels: { accept: 'Accept', reject: 'Reject' } } });
        }, { text, baseline, id });
        await page.waitForFunction(id => window.__last.FileLoaded?.loadId === id, { timeout: 60000 }, id);
        await page.evaluate(() => { try { window.__typedownMuya?.completeRender?.(); } catch { } });
        await pause(1500);
        await page.evaluate(() => {
            const el = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(e => e.textContent.startsWith('Paragraph 601 '));
            el.scrollIntoView({ block: 'center' });
            const range = document.createRange();
            range.selectNodeContents(el);
            range.collapse(false);
            const sel = window.getSelection();
            sel.removeAllRanges();
            sel.addRange(range);
            el.closest('[contenteditable]')?.focus();
        });
        await pause(300);
    };
    const keys = 'abcdefghijklmnopqrstuvwxyzabcd';
    // Typed; the reports counted while typing and until they stop (the last one comes after the throttle's wait).
    const typeCounted = async () => {
        const before = await page.evaluate(() => window.__count.MarkdownChange || 0);
        for (const ch of keys) { await page.keyboard.type(ch); await pause(40); }
        await pause(1500);
        const reports = await page.evaluate(() => window.__count.MarkdownChange || 0) - before;
        const last = await page.evaluate(() => window.__last.MarkdownChange?.text || '');
        return { reports, lastHasAll: last.includes('to fill the line.' + keys) };
    };
    try {
        await mode(false, false);
        await load();
        const revisions = await page.evaluate(() => window.__typedownReview().revisions.length);
        check(revisions >= 300, 'review on: the document has its revisions', { revisions, chars: text.length });
        const plain = await typeCounted();
        console.log(`30 keys 40 ms apart, ${revisions} revisions: ${plain.reports} reports`);
        check(plain.lastHasAll, 'the last report holds every letter typed', plain);
        check(plain.reports <= 15, 'the reports are throttled (not one a key)', plain);

        // Each report made to take 300 ms: more than the throttle's 250.
        await load();
        await page.evaluate(() => {
            const wv = window.chrome.webview, post = wv.postMessage;
            wv.postMessage = raw => {
                if (typeof raw === 'string' && raw.includes('"MarkdownChange"')) { const until = performance.now() + 300; while (performance.now() < until) { } }
                return post(raw);
            };
        });
        const slow = await typeCounted();
        console.log(`30 keys 40 ms apart, reports taking 300 ms: ${slow.reports} reports`);
        check(slow.lastHasAll, 'slow reports: the last holds every letter typed', slow);
        check(slow.reports <= 15, 'slow reports: still throttled (the wait counted from the end of the last)', slow);
        const held = await flush();
        check(held.includes('to fill the line.' + keys + '\n'), 'the text flushed holds the letters typed', held.slice(held.indexOf('Paragraph 601 '), held.indexOf('Paragraph 602 ')));
        check(errors.length === 0, 'no page errors', errors);
    } catch (e) {
        check(false, 'ran to the end', String(e && e.stack || e));
    } finally {
        await close();
        process.exit(ok ? 0 : 1);
    }
})();

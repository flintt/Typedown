// Review mode on the page (services/reviewSession.ts, docs/todo.md "审阅模式"): a document loaded with its baseline,
// what is typed marked as the reader's revision, what a program writes marked with its name, a paragraph deleted shown
// as a strip, accept (into the baseline) and reject (the text put back) from the host's commands and the keys, the
// marks in source mode too, hidden and gone when the host says so - and nothing of it in the text.
const crypto = require('crypto');
const { openEditor } = require('./harness');

const sha = text => crypto.createHash('sha256').update(text, 'utf8').digest('hex');

(async () => {
    const { page, errors, mode, flush, pause, close } = await openEditor();
    let ok = true;
    const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${!c && detail !== undefined ? ' - ' + JSON.stringify(detail) : ''}`); ok = ok && c; };
    const review = () => page.evaluate(() => window.__typedownReview());
    const state = () => page.evaluate(() => window.__last.ReviewState);
    let op = 0;
    const apply = async (text, source) => {
        const base = await flush();
        const operationId = `op${++op}`;
        await page.evaluate(({ operationId, baseContentHash, text, source }) => {
            delete window.__last.DocumentEditApplied;
            window.__deliver('ApplyDocumentEdit', { operationId, baseContentHash, text, source });
        }, { operationId, baseContentHash: sha(base), text, source });
        await page.waitForFunction(id => window.__last.DocumentEditApplied?.operationId === id, { timeout: 30000 }, operationId);
        await pause(500);
    };
    const loadInReview = async (text, extra = {}) => {
        await page.evaluate(({ text, extra }) => {
            delete window.__last.FileLoaded;
            window.__deliver('LoadFile', { text, loadId: 50, basePath: '/tmp', review: { on: true, baseline: text, revisions: [], labels: { accept: 'Accept', reject: 'Reject' }, ...extra } });
        }, { text, extra });
        await page.waitForFunction(() => window.__last.FileLoaded?.loadId === 50, { timeout: 60000 });
        await pause(500);
    };
    const caretAtEndOf = async selector => {
        await page.evaluate(selector => {
            const el = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content, #ag-editor-id .ag-atx-line')].find(e => e.textContent.includes(selector));
            const range = document.createRange();
            range.selectNodeContents(el);
            range.collapse(false);
            const sel = window.getSelection();
            sel.removeAllRanges();
            sel.addRange(range);
            el.closest('[contenteditable]')?.focus();
        }, selector);
        await pause(100);
    };
    try {
        await mode(false, false);
        const base = '# Title\n\nThe cat sat.\n\nSecond paragraph.\n\nThird paragraph.\n';
        await loadInReview(base);
        check((await review()).on && (await review()).revisions.length === 0, 'loaded in review: no revisions');

        // The reader types: a revision of the reader's, marked green, not in the text.
        await caretAtEndOf('The cat sat.');
        await page.keyboard.type(' Indeed');
        await pause(500);
        let r = await review();
        check(r.revisions.length === 1 && r.revisions[0].newText === ' Indeed' && r.revisions[0].source === '', 'typing is the reader\'s revision', r.revisions);
        const ins = await page.evaluate(() => [...document.querySelectorAll('#ag-editor-id .ag-review-ins')].map(e => e.textContent).join('|'));
        check(ins.includes('Indeed'), 'the inserted text is marked', ins);
        check((await flush()) === base.replace('sat.', 'sat. Indeed'), 'the text has nothing of the marks');
        await pause(400);
        const reported = await state();
        check(reported && reported.inserted === 1 && reported.revisions.length === 1 && reported.revisions[0].line === 3, 'the host is told the revisions', reported);

        // A program writes: its revision has its name.
        const now = await flush();
        await apply(now.replace('Second paragraph.', 'Second paragraph, revised.'), { name: 'Bot', session: 's1' });
        r = await review();
        const bot = r.revisions.find(x => x.source === 'Bot');
        check(bot && bot.newText.includes('revised') && r.revisions.length === 2, 'the program\'s write is its revision', r.revisions);
        const tag = await page.evaluate(() => document.querySelector('#ag-editor-id .ag-review-tagged')?.getAttribute('data-review-source'));
        check(tag === 'Bot', 'its paragraph is tagged with the program', tag);
        // The tag in the left margin, clear of the text (the user's 3.16); a dot when the window is narrow.
        const tagPlace = async () => { await pause(200); return page.evaluate(() => {
            const t = document.querySelector('.td-review-tag'), leaf = document.querySelector('#ag-editor-id .ag-review-tagged');
            if (!t || !leaf) return null;
            const a = t.getBoundingClientRect(), b = leaf.getBoundingClientRect();
            return { text: t.textContent, title: t.title, dot: t.classList.contains('td-review-tag-dot'), right: a.right, textLeft: b.left, top: a.top, leafTop: b.top, leafBottom: b.bottom };
        }); };
        const wide = page.viewport();
        await page.setViewport({ width: 1400, height: wide.height });
        let placed = await tagPlace();
        check(placed && placed.text === 'Bot' && placed.right <= placed.textLeft - 8 && placed.top >= placed.leafTop - 4 && placed.top < placed.leafBottom,
            'the program\'s name is in the left margin beside its block, clear of the text', placed);
        await page.setViewport({ width: 600, height: wide.height });
        placed = await tagPlace();
        check(placed && placed.dot && placed.title === 'Bot' && placed.right <= placed.textLeft && placed.right > 0, 'in a narrow window a dot, the name on hover', placed);
        await page.setViewport(wide);

        // A paragraph deleted: a block of its own where it was (a ghost).
        await apply((await flush()).replace('Third paragraph.\n', '').replace(/\n\n$/, '\n'), { name: 'Bot', session: 's1' });
        const strip = await page.evaluate(() => [...document.querySelectorAll('#ag-editor-id .ag-review-ghost')].map(e => e.textContent));
        check(strip.some(s => s && s.includes('Third paragraph.')), 'the deleted paragraph is shown where it was', { strip, r: await review(), text: await flush(), html: await page.evaluate(() => document.querySelector('#ag-editor-id').innerHTML.slice(-1500)) });

        // Each revision its own buttons, with who made it and when beside them: the program's says its name and a time.
        let meta = null;
        for (let i = 0; i < 6 && !(meta && meta.includes('Bot')); i++) {
            await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'next' }));
            await pause(250);
            meta = await page.evaluate(() => document.querySelector('#td-review-actions .td-review-meta')?.textContent ?? null);
        }
        check(meta && meta.includes('Bot') && /\d{1,2}:\d\d/.test(meta), 'the buttons say the revision\'s source and time', meta);
        const outlined = await page.evaluate(() => [...document.querySelectorAll('.td-review-current')].map(e => e.getAttribute('data-rid') || e.getAttribute('data-del-above-rid') || e.getAttribute('data-del-below-rid')));
        const forId = await page.evaluate(() => document.getElementById('td-review-actions').dataset.for);
        check(outlined.length > 0 && outlined.every(id => id === forId), 'the revision the buttons are for is outlined, and only it', { outlined, forId });

        // Rendered for Word: the revisions as <ins> and <del> with their source and time.
        await page.evaluate(() => { delete window.__last.RenderedXhtml; window.__deliver('RenderXhtml', { token: 77, revisions: true }) });
        await page.waitForFunction(() => window.__last.RenderedXhtml?.token === 77, { timeout: 30000 });
        const xhtml = await page.evaluate(() => window.__last.RenderedXhtml.xhtml);
        check(/<ins[^>]*data-rev-source="Bot"/.test(xhtml) && /data-rev-para="del"|<del[^>]*data-rev-source="Bot"/.test(xhtml) && !/[\ue000-\ue005]/.test(xhtml), 'rendered for Word: <ins> and <del> with the source', xhtml.slice(0, 400));
        await page.evaluate(() => { delete window.__last.RenderedXhtml; window.__deliver('RenderXhtml', { token: 78 }) });
        await page.waitForFunction(() => window.__last.RenderedXhtml?.token === 78, { timeout: 30000 });
        check(!/data-rev/.test(await page.evaluate(() => window.__last.RenderedXhtml.xhtml)), 'rendered without revisions when not asked');

        // Accept all of the program's: into the baseline, the reader's stays.
        await page.evaluate(() => { delete window.__last.ReviewState; window.__deliver('ReviewCommand', { command: 'acceptAll', source: 'Bot' }) });
        await pause(400);
        r = await review();
        check(r.revisions.length === 1 && r.revisions[0].source === '', 'accept all of one source leaves the others', r.revisions);
        check(r.baseline.includes('revised') && !r.baseline.includes('Third'), 'accepted into the baseline', r.baseline);
        const afterAccept = await state();
        check(afterAccept && typeof afterAccept.baseline === 'string' && afterAccept.outcomes.length === 2 && afterAccept.outcomes.every(o => o.outcome === 'accepted' && o.source === 'Bot'), 'the host is told the new baseline and the outcomes', afterAccept && afterAccept.outcomes);

        // Next, then Alt+Backspace: the reader's revision rejected, the text as the baseline.
        await caretAtEndOf('Title');
        await page.evaluate(() => { delete window.__last.MarkdownChange });
        await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'next' }));
        await pause(300);
        const actions = await page.evaluate(() => { const a = document.getElementById('td-review-actions'); return a && getComputedStyle(a).display !== 'none' ? a.querySelector('.td-review-accept').title : null });
        check(typeof actions === 'string' && actions.startsWith('Accept'), 'the buttons show beside the revision the caret went to', { actions, r: await review(), sel: await page.evaluate(() => { const s = getSelection(); return s.anchorNode && (s.anchorNode.parentElement.outerHTML.slice(0, 200) + ' @' + s.anchorOffset) }) });
        await page.keyboard.down('Alt');
        await page.keyboard.press('Backspace');
        await page.keyboard.up('Alt');
        await pause(600);
        r = await review();
        const text = await flush();
        check(r.revisions.length === 0 && text === r.baseline, 'Alt+Backspace rejects it: the text is the baseline', { text, revisions: r.revisions });
        const change = await page.evaluate(() => window.__last.MarkdownChange);
        check(change && change.text === text && change.origin === 'user', 'the reject is told as the reader\'s edit', change);

        // Source mode: the same revisions marked there.
        await apply(text.replace('# Title', '# A Title'), { name: 'Bot', session: 's1' });
        await mode(true, false);
        await pause(400);
        const cm = await page.evaluate(() => [...document.querySelectorAll('.CodeMirror .cm-review-ins')].map(e => e.textContent).join('|'));
        check(cm.includes('A'), 'source mode marks the revision', cm);
        await mode(false, false);

        // Hidden, then review off: no marks.
        await page.evaluate(() => window.__deliver('ReviewSet', { review: { on: true, show: false } }));
        await pause(300);
        let marks = await page.evaluate(() => document.querySelectorAll('#ag-editor-id .ag-review-ins, #ag-editor-id .ag-review-tagged').length);
        check(marks === 0 && (await review()).revisions.length === 1, 'hidden: no marks, the revision still there', marks);
        await page.evaluate(() => window.__deliver('ReviewSet', { review: { on: false } }));
        await pause(300);
        marks = await page.evaluate(() => document.querySelectorAll('#ag-editor-id [class*="ag-review"]').length);
        check(marks === 0 && !(await review()).on, 'review off: nothing marked', marks);

        // Loaded again with the revisions the host kept: matched by their place, the program's name kept.
        const kept = afterAccept.revisions;
        await loadInReview('# T\n\nOne more.\n', { baseline: '# T\n\nOne.\n', revisions: [{ id: 'kept1', baseStart: 8, baseEnd: 8, newText: ' more', source: 'Bot', time: 5 }] });
        r = await review();
        check(r.revisions.length === 1 && r.revisions[0].id === 'kept1' && r.revisions[0].source === 'Bot', 'revisions kept by the host come back with their source', r.revisions);
        void kept;

        // A word deleted right before bold, a link, code: drawn on a character that shows, not inside the hidden marks.
        await loadInReview('Plain **bold** and [a link](http://e.com) end.\n', { baseline: 'Plain x **bold** and y [a link](http://e.com) end z `c`.\n' });
        await loadInReview('Plain **bold** and [a link](http://e.com) end `c`.\n', { baseline: 'Plain x **bold** and y [a link](http://e.com) end z `c`.\n' });
        const hidden = await page.evaluate(() => [...document.querySelectorAll('#ag-editor-id [data-del-before], #ag-editor-id [data-del-after]')].map(e => ({ text: e.textContent, hidden: !!e.closest('.ag-hide') })));
        check(hidden.length === 3 && hidden.every(h => !h.hidden), 'deletions beside hidden marks are drawn where they show', hidden);

        // Three links deleted together (the user, 2026-11-07): a strip each, a line each, a long one broken onto the next
        // line rather than cut off, and each its own buttons - the middle one rejected alone.
        const long = 'https://example.com/' + 'a-very-long-path-segment/'.repeat(12) + 'end';
        const links = `# Links\n\nBefore.\n\n${long}\n\nhttps://example.com/two\n\nhttps://example.com/three\n\nAfter.\n`;
        await loadInReview('# Links\n\nBefore.\n\nAfter.\n', { baseline: links });
        r = await review();
        check(r.revisions.length === 3 && r.revisions.every(x => x.kind === 'delete'), 'three blocks deleted together are three deletions', r.revisions);
        const strips = await page.evaluate(() => [...document.querySelectorAll('#ag-editor-id .ag-review-ghost')].map(e => {
            const box = e.getBoundingClientRect(), page = document.querySelector('#ag-editor-id').getBoundingClientRect();
            return { rid: e.getAttribute('data-rid'), text: e.textContent, height: box.height, right: box.right, leafRight: page.right, white: getComputedStyle(e).whiteSpace };
        }));
        check(strips.length === 3 && new Set(strips.map(s => s.rid)).size === 3, 'a strip each, each its own revision', strips);
        check(strips.every(s => !s.text.includes('\n')) && strips[0].text === long, 'each strip its paragraph, on a line of its own', strips.map(s => s.text));
        check(strips[0].height > strips[1].height * 1.5 && strips.every(s => s.right <= s.leafRight + 1), 'a long link breaks onto the next line inside the page', strips);
        const middle = await page.evaluate(() => { const b = document.querySelectorAll('#ag-editor-id .ag-review-ghost')[1].getBoundingClientRect(); return { x: b.left + 20, y: b.top + b.height / 2 }; });
        await page.mouse.move(middle.x, middle.y);
        // (The buttons follow the mouse after half a second.)
        await pause(900);
        const shownFor = await page.evaluate(() => document.getElementById('td-review-actions')?.dataset.for);
        check(shownFor === strips[1].rid, 'over the middle strip, the buttons are for it', { shownFor, strips });
        // Hover alone outlines nothing (the borders got in the way of reading, the user's 16); the pointer on the buttons
        // outlines what they act on, and off them again nothing.
        const outlinedIds = () => page.evaluate(() => [...new Set([...document.querySelectorAll('.td-review-current')].map(e => e.getAttribute('data-rid') || e.getAttribute('data-del-above-rid') || e.getAttribute('data-del-below-rid')))]);
        check((await outlinedIds()).length === 0, 'hovering a revision outlines nothing', await outlinedIds());
        const cross = await page.evaluate(() => { const b = document.querySelector('#td-review-actions .td-review-reject').getBoundingClientRect(); return { x: b.left + b.width / 2, y: b.top + b.height / 2 }; });
        await page.mouse.move(cross.x, cross.y, { steps: 4 });
        await pause(200);
        check(JSON.stringify(await outlinedIds()) === JSON.stringify([strips[1].rid]), 'the pointer on the buttons outlines the revision they are for', await outlinedIds());
        await page.mouse.click(cross.x, cross.y);
        await pause(500);
        const afterReject = await flush();
        check(afterReject === '# Links\n\nBefore.\n\nhttps://example.com/two\n\nAfter.\n', 'its ✗ puts back that link alone, in its place', afterReject);
        r = await review();
        check(r.revisions.length === 2 && r.revisions.map(x => x.id).join() === [strips[0].rid, strips[2].rid].join(), 'the other two are still their own deletions', r.revisions);

        // Code blocks (the user, 2026-12-23: a Reddit post kept in a ```text block, 37 of 75 changes in it, could only be
        // seen as one bar): each revision in the code marked word by word as in a paragraph - put in green, taken out struck
        // through where it was (a line taken out on a line of its own), in pseudo-elements, never in the text, a copy, the
        // Muya model or the Word export; each with its own buttons and keys; Prism's colours kept; typing in the code keeps
        // the marks, the caret and the text right. Diagrams are still drawn whole (a bar).
        const post = ['I have been using this app for a while now.', 'The sync works great on my phone.', 'But the desktop version is slow.', 'Overall I recommend it.'];
        const postNew = ['I have been using this app for two months.', 'The sync works great on my phone.', 'Support replied within a day.', 'All in all I recommend it.'];
        const js = ['const total = items.length;', 'console.log(total);'];
        const jsNew = ['const total = items.size;', 'console.log(total);'];
        const codeDoc = (p, j) => '# Post\n\nIntro paragraph.\n\n```text\n' + p.join('\n') + '\n```\n\n```js\n' + j.join('\n') + '\n```\n\nOutro.\n';
        const codeBase = codeDoc(post, js);
        // (The desktop line taken out, the support line put in after the first, words changed in two lines and in the js.)
        const postNow = [postNew[0], postNew[2], postNew[1], postNew[3]];
        const codeNow = codeDoc(postNow, jsNew);
        await loadInReview(codeBase);
        await apply(codeNow, { name: 'Bot', session: 's2' });
        r = await review();
        const codeView = () => page.evaluate(() => {
            const pres = [...document.querySelectorAll('#ag-editor-id pre')];
            const at = (pre, sel) => [...pre.querySelectorAll(sel)];
            return pres.map(pre => ({
                lang: pre.querySelector('code')?.className || '',
                text: pre.querySelector('.ag-code-content')?.textContent ?? pre.textContent,
                ins: at(pre, '.ag-review-ins').map(e => e.textContent),
                del: at(pre, '[data-del-before], [data-del-after]').map(e => e.getAttribute('data-del-before') ?? e.getAttribute('data-del-after')),
                shown: at(pre, '[data-del-before], [data-del-after]').map(e => getComputedStyle(e, e.hasAttribute('data-del-before') ? '::before' : '::after').content),
                rids: [...new Set(at(pre, '[data-rid]').map(e => e.getAttribute('data-rid')))],
                bar: !!pre.querySelector('.ag-review-whole'),
                tokens: at(pre, '.token').length,
                tag: pre.querySelector('.ag-review-tagged')?.getAttribute('data-review-source') ?? null,
            }));
        });
        let views = await codeView();
        const [textPre, jsPre] = views;
        const codeRids = r.revisions.map(x => x.id);
        check(r.revisions.length >= 4 && r.revisions.every(x => x.source === 'Bot'), 'code: the program\'s changes in the two code blocks are revisions', r.revisions.map(x => [x.oldText, x.newText]));
        // (Word by word as the comparison has it, the same as in source mode: "a while now" → "two months" may be two runs.)
        const joined = list => list.join(' ').replace(/\s+/g, ' ');
        check(textPre && /two/.test(joined(textPre.ins)) && /months/.test(joined(textPre.ins)) && textPre.ins.some(t => t.includes('Support replied within a day.')) && /All/.test(joined(textPre.ins)),
            'code: what was put in is marked word by word in the ```text block', textPre);
        check(textPre && /while now/.test(joined(textPre.del)) && /desktop version is slow\./.test(joined(textPre.del)) && textPre.del.some(t => /slow\.\n/.test(t)) && /Over/.test(joined(textPre.del)),
            'code: what was taken out is shown where it was, a line taken out as a line', textPre && textPre.del);
        check(textPre && textPre.shown.some(c => c.includes('desktop version')), 'code: the deleted line is drawn (its pseudo-element)', textPre && textPre.shown);
        check(jsPre && jsPre.tokens > 0 && jsPre.ins.some(t => t.includes('size')) && jsPre.del.some(t => t.includes('length')), 'code: in a ```js block too, Prism\'s colours kept', jsPre);
        check(views.every(v => !v.bar), 'code: no bar beside a code block whose revisions are marked in it', views.map(v => v.bar));
        check(await page.evaluate(() => document.querySelectorAll('#ag-editor-id .ag-review-ghost').length) === 0, 'code: no line of code drawn as a block outside the code');
        check(codeRids.every(id => views.some(v => v.rids.includes(id))), 'code: every revision has its own mark in the code', { codeRids, views: views.map(v => v.rids) });
        check(textPre && textPre.tag === 'Bot', 'code: the program\'s tag beside the code block', textPre && textPre.tag);
        // Nothing of it in the text: the page's, the model's, a copy's.
        check((await flush()) === codeNow, 'code: the document\'s text has nothing of the marks', await flush());
        check(textPre.text.replace(/\n$/, '') === postNow.join('\n'),
            'code: the code\'s text on the page is the document\'s (the deleted words not in it)', textPre.text);
        const copied = await page.evaluate(() => {
            const code = document.querySelectorAll('#ag-editor-id pre .ag-code-content')[0];
            // From its first character to its last, as a drag or Shift+arrows leave it: in text nodes (Muya reads an end
            // in the element itself, selectNodeContents', as a character offset - before and after this change alike).
            const nodes = [];
            const walker = document.createTreeWalker(code, NodeFilter.SHOW_TEXT);
            for (let n = walker.nextNode(); n; n = walker.nextNode()) nodes.push(n);
            const range = document.createRange();
            range.setStart(nodes[0], 0);
            range.setEnd(nodes[nodes.length - 1], nodes[nodes.length - 1].data.length);
            const sel = getSelection();
            sel.removeAllRanges();
            sel.addRange(range);
            code.closest('[contenteditable]')?.focus();
            document.dispatchEvent(new Event('selectionchange'));
            return new Promise(resolve => setTimeout(() => {
                const data = new DataTransfer();
                code.dispatchEvent(new ClipboardEvent('copy', { clipboardData: data, bubbles: true, cancelable: true }));
                const muya = window.__typedownMuya.contentState.getClipBoardData();
                resolve({ text: data.getData('text/plain'), html: data.getData('text/html'), native: sel.toString(), muya: muya.text, muyaHtml: muya.html });
            }, 150));
        });
        check(!/while now|desktop|Overall/.test(copied.text + copied.html + copied.native + copied.muya + copied.muyaHtml) && copied.muya.replace(/\n$/, '') === postNow.join('\n') && /Support replied/.test(copied.text || copied.native),
            'code: a copy of the code has nothing of the deleted words', copied);
        // A Word export with the revisions: the code as it is now, as before (revisions are not split out in code).
        await page.evaluate(() => { delete window.__last.RenderedXhtml; window.__deliver('RenderXhtml', { token: 79, revisions: true }) });
        await page.waitForFunction(() => window.__last.RenderedXhtml?.token === 79, { timeout: 30000 });
        const codeXhtml = await page.evaluate(() => window.__last.RenderedXhtml.xhtml);
        const pres = codeXhtml.match(/<pre[\s\S]*?<\/pre>/g) || [];
        check(pres.length === 2 && /two months/.test(pres[0]) && /Support replied/.test(pres[0]) && !/desktop|while now/.test(pres[0]) && !/<(ins|del)\b/.test(pres.join('')) && !/[\ue000-\ue005]/.test(codeXhtml),
            'code: rendered for Word, the code is the document\'s, no marks in it', pres);

        // Typing in the code (Prism draws it again at each key): the marks stay, the caret and the text right.
        const caretInCode = (index, after) => page.evaluate(({ index, after }) => {
            const code = document.querySelectorAll('#ag-editor-id pre .ag-code-content')[index];
            const at = code.textContent.indexOf(after) + after.length;
            const walker = document.createTreeWalker(code, NodeFilter.SHOW_TEXT);
            let left = at;
            for (let n = walker.nextNode(); n; n = walker.nextNode()) {
                if (left <= n.data.length) {
                    const range = document.createRange();
                    range.setStart(n, left);
                    range.collapse(true);
                    const sel = getSelection();
                    sel.removeAllRanges();
                    sel.addRange(range);
                    code.closest('[contenteditable]')?.focus();
                    return true;
                }
                left -= n.data.length;
            }
            return false;
        }, { index, after });
        await caretInCode(0, 'within a day.');
        await pause(200);
        await page.keyboard.type(' Thanks');
        await pause(600);
        const typedText = await flush();
        check(typedText === codeNow.replace('within a day.', 'within a day. Thanks'), 'code: the letters typed went in at the caret, in order', typedText);
        views = await codeView();
        check(views[0].ins.join('|').includes('Thanks') && /desktop version is slow\./.test(joined(views[0].del)) && /months/.test(joined(views[0].ins)) && JSON.stringify(views[0].del) === JSON.stringify(textPre.del),
            'code: typed in the code, the marks are all still there and the new letters marked', views[0]);
        const caretAfter = await page.evaluate(() => {
            const s = getSelection(), code = document.querySelectorAll('#ag-editor-id pre .ag-code-content')[0];
            const range = document.createRange();
            range.setStart(code, 0);
            range.setEnd(s.anchorNode, s.anchorOffset);
            return { at: range.toString().length, text: code.textContent };
        });
        check(caretAfter.at === caretAfter.text.indexOf('day. Thanks') + 'day. Thanks'.length, 'code: the caret is after the letters typed', caretAfter);
        await page.keyboard.press('Backspace');
        await page.keyboard.press('Backspace');
        await pause(500);
        check((await flush()) === codeNow.replace('within a day.', 'within a day. Than'), 'code: Backspace in a marked line takes the letters before the caret', await flush());

        // Chinese by an IME in a marked run of the code: the composition goes in whole, where the caret was.
        await caretInCode(0, 'Support replied');
        const ime = await page.target().createCDPSession();
        await ime.send('Input.imeSetComposition', { text: 'zhong', selectionStart: 5, selectionEnd: 5 });
        await pause(150);
        await ime.send('Input.imeSetComposition', { text: '中文', selectionStart: 2, selectionEnd: 2 });
        await pause(150);
        await ime.send('Input.insertText', { text: '中文' });
        await pause(600);
        await ime.detach();
        const imeText = await flush();
        check(imeText === codeNow.replace('within a day.', 'within a day. Than').replace('Support replied', 'Support replied中文'), 'code: an IME\'s composition in a marked run goes in whole at the caret', imeText);
        check((await codeView())[0].ins.join('').includes('中文'), 'code: what the IME put in is marked', (await codeView())[0].ins);

        // Each revision on its own: Alt+↓ to it, Alt+Backspace rejects it alone; in the end all rejected, the baseline.
        const rejectEach = async (sourceMode) => {
            await loadInReview(codeNow, { baseline: codeBase });
            if (sourceMode) await mode(true, false);
            await pause(300);
            const steps = [];
            for (let i = 0; i < 12; i++) {
                const before = await review();
                if (!before.revisions.length) break;
                await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'next' }));
                await pause(250);
                const forId = await page.evaluate(() => document.getElementById('td-review-actions')?.dataset.for);
                await page.keyboard.down('Alt');
                await page.keyboard.press('Backspace');
                await page.keyboard.up('Alt');
                await pause(400);
                const after = await review();
                steps.push({ forId, gone: before.revisions.filter(x => !after.revisions.some(y => y.id === x.id)).map(x => x.id), left: after.revisions.length, text: await flush() });
            }
            if (sourceMode) await mode(false, false);
            return steps;
        };
        const visualSteps = await rejectEach(false);
        check(visualSteps.length >= 4 && visualSteps.every(s => s.gone.length === 1 && s.gone[0] === s.forId), 'code: each Alt+Backspace rejects the one revision the buttons were for, alone', visualSteps.map(s => [s.forId, s.gone]));
        check(visualSteps.length && visualSteps[visualSteps.length - 1].text === codeBase, 'code: all rejected one by one, the text is the baseline', visualSteps.map(s => s.text));
        const sourceSteps = await rejectEach(true);
        check(JSON.stringify(sourceSteps.map(s => s.text)) === JSON.stringify(visualSteps.map(s => s.text)), 'code: the same steps in source mode give the same texts', { visual: visualSteps.map(s => s.text), source: sourceSteps.map(s => s.text) });
        // Accept one with Alt+Enter: into the baseline, the others stay.
        await loadInReview(codeNow, { baseline: codeBase });
        await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'next' }));
        await pause(250);
        const toAccept = await page.evaluate(() => document.getElementById('td-review-actions')?.dataset.for);
        const countBefore = (await review()).revisions.length;
        await page.keyboard.down('Alt');
        await page.keyboard.press('Enter');
        await page.keyboard.up('Alt');
        await pause(400);
        r = await review();
        check(r.revisions.length === countBefore - 1 && !r.revisions.some(x => x.id === toAccept) && (await flush()) === codeNow, 'code: Alt+Enter accepts the one revision, the text as it was', { toAccept, left: r.revisions.length, countBefore });
        // The buttons beside a revision in the code: on its line.
        const placeOf = await page.evaluate(() => {
            const a = document.getElementById('td-review-actions'), id = a?.dataset.for;
            const mark = id && document.querySelector(`#ag-editor-id pre [data-rid="${id}"]`);
            if (!mark || getComputedStyle(a).display === 'none') return null;
            const m = mark.getBoundingClientRect(), b = a.getBoundingClientRect();
            return { inCode: true, markTop: m.top, markBottom: m.bottom, top: b.top, bottom: b.bottom };
        });
        await page.evaluate(() => window.__deliver('ReviewCommand', { command: 'next' }));
        await pause(300);
        const placed2 = await page.evaluate(() => {
            const a = document.getElementById('td-review-actions'), id = a?.dataset.for;
            const mark = id && document.querySelector(`#ag-editor-id pre [data-rid="${id}"]`);
            if (!mark || getComputedStyle(a).display === 'none') return null;
            const m = mark.getBoundingClientRect(), b = a.getBoundingClientRect();
            return { markTop: m.top, markBottom: m.bottom, top: b.top, bottom: b.bottom };
        });
        check(placed2 && placed2.bottom > placed2.markTop - 4 && placed2.top < placed2.markBottom + 4, 'code: the buttons are beside the revision\'s line in the code', { placeOf, placed2 });
        // Filtered to another program: nothing marked in the code (these revisions are the reader's: loaded with them).
        await page.evaluate(() => window.__deliver('ReviewSet', { review: { on: true, filter: 'Nobody' } }));
        await pause(300);
        check(await page.evaluate(() => document.querySelectorAll('#ag-editor-id pre .ag-review-ins, #ag-editor-id pre [data-del-before], #ag-editor-id pre [data-del-after]').length) === 0, 'code: filtered to another source, nothing marked in the code');
        await page.evaluate(() => window.__deliver('ReviewSet', { review: { on: true, filter: '' } }));
        await pause(300);
        check(await page.evaluate(() => document.querySelectorAll('#ag-editor-id pre .ag-review-ins').length) > 0, 'code: filtered to their source, marked again');
        await page.evaluate(() => window.__deliver('ReviewSet', { review: { on: true, filter: null } }));
        await pause(200);
        // A diagram's code is still drawn whole: a bar beside it, nothing in its source.
        const dia = (c) => '# D\n\n```mermaid\n' + c + '\n```\n\nEnd.\n';
        await loadInReview(dia('graph TD\n  A-->B\n  B-->C'), { baseline: dia('graph TD\n  A-->B') });
        await pause(800);
        const diaView = await page.evaluate(() => ({
            bar: !!document.querySelector('#ag-editor-id figure .ag-review-whole'),
            inSource: document.querySelectorAll('#ag-editor-id figure pre .ag-review-ins, #ag-editor-id figure pre [data-del-before]').length,
        }));
        check(diaView.bar && diaView.inSource === 0, 'code: a diagram is still marked whole (a bar), nothing in its source', diaView);

        // The user's 91 (2026-12-24): a word changed is the word deleted and the word put in, not "ere" and "is".
        // The user's 90: all the revisions in a selection accepted or rejected at once - Alt+Enter, Alt+Backspace, and
        // the context menu's items (the page tells the host how many the selection takes in as the right button goes down).
        const selBase = '# Sel\n\nOne there here.\n\nTwo words here.\n\nThree last here.\n\nFour end.\n';
        await loadInReview(selBase);
        await apply(selBase.replace('there', 'this').replace('words', 'items').replace('last', 'final').replace('end.', 'stop.'), { name: 'Bot', session: 's9' });
        r = await review();
        check(r.revisions.length === 4 && JSON.stringify(r.revisions.map(x => [x.oldText, x.newText])) === JSON.stringify([['there', 'this'], ['words', 'items'], ['last', 'final'], ['end', 'stop']]),
            'a word changed is the whole word deleted and the whole word put in (there → this, not ere → is)', r.revisions.map(x => [x.oldText, x.newText]));
        const selectParagraphs = async (from, to) => {
            await page.evaluate(({ from, to }) => {
                const paras = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')];
                const texts = el => { const w = document.createTreeWalker(el, NodeFilter.SHOW_TEXT); const out = []; for (let n = w.nextNode(); n; n = w.nextNode()) if (!n.parentElement.closest('[data-del-before], [data-del-after]')) out.push(n); return out; };
                const a = texts(paras.find(e => e.textContent.includes(from))), b = texts(paras.find(e => e.textContent.includes(to)));
                const range = document.createRange();
                range.setStart(a[0], 0);
                range.setEnd(b[b.length - 1], b[b.length - 1].data.length);
                const sel = window.getSelection();
                sel.removeAllRanges();
                sel.addRange(range);
                paras[0].closest('[contenteditable]')?.focus();
            }, { from, to });
            await pause(200);
        };
        // Alt+Enter with the second and third paragraphs selected: their two revisions accepted, the others left.
        await selectParagraphs('Two', 'Three');
        await page.keyboard.down('Alt');
        await page.keyboard.press('Enter');
        await page.keyboard.up('Alt');
        await pause(500);
        r = await review();
        check(r.revisions.length === 2 && r.revisions.map(x => x.newText).join() === 'this,stop' && r.baseline.includes('Two items here.') && r.baseline.includes('Three final here.') && r.baseline.includes('One there here.'),
            'Alt+Enter with text selected accepts the revisions in the selection, and only them', { revisions: r.revisions, baseline: r.baseline });
        check((await flush()) === selBase.replace('there', 'this').replace('words', 'items').replace('last', 'final').replace('end.', 'stop.'), 'accepting changes nothing of the text');
        // Right-click in the selected last paragraph: one revision in the selection, told to the host; its item rejects it.
        await selectParagraphs('Four', 'Four');
        const rightDownIn = async text => {
            const at = await page.evaluate(text => {
                const el = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(e => e.textContent.includes(text));
                const b = el.getBoundingClientRect();
                return { x: b.left + 6, y: b.top + b.height / 2 };
            }, text);
            await page.evaluate(() => { delete window.__last.ContextMenuTarget; });
            await page.mouse.move(at.x, at.y);
            await page.mouse.down({ button: 'right' });
            await pause(50);
            const told = await page.evaluate(() => window.__last.ContextMenuTarget);
            await page.mouse.up({ button: 'right' });
            await pause(200);
            return told;
        };
        let told = await rightDownIn('Four');
        check(told && told.review && told.review.selection === 1, 'a right-click with text selected tells the host how many revisions the selection takes in', told);
        await page.evaluate(() => window.__deliver('ContextMenuAction', { action: 'reviewRejectSelection' }));
        await pause(500);
        r = await review();
        let selText = await flush();
        check(r.revisions.length === 1 && r.revisions[0].newText === 'this' && selText.includes('Four end.') && selText.includes('One this here.'), 'Reject changes in selection puts back the selection\'s revisions, and only them', { revisions: r.revisions, selText });
        // No selection (a caret): none in the selection, the menu's items not offered.
        await caretAtEndOf('One this here.');
        told = await rightDownIn('Two');
        check(told && told.review && told.review.selection === 0, 'a right-click with nothing selected: no revisions in a selection', told);
        // Source mode: a selection in CodeMirror, Alt+Backspace rejects the revisions in it.
        await apply((await flush()).replace('Two items', 'Two more items').replace('Three final', 'Three very final'), { name: 'Bot', session: 's9' });
        await mode(true, false);
        await pause(400);
        await page.evaluate(() => {
            const cm = document.querySelector('.CodeMirror').CodeMirror;
            const t = cm.getValue(), from = t.indexOf('Two'), to = t.indexOf('Four');
            cm.focus();
            cm.setSelection(cm.posFromIndex(from), cm.posFromIndex(to));
        });
        await pause(200);
        await page.keyboard.down('Alt');
        await page.keyboard.press('Backspace');
        await page.keyboard.up('Alt');
        await pause(500);
        r = await review();
        selText = await flush();
        check(r.revisions.length === 1 && r.revisions[0].newText === 'this' && selText.includes('Two items here.') && selText.includes('Three final here.'), 'source mode: Alt+Backspace with text selected rejects the revisions in the selection', { revisions: r.revisions.map(x => [x.oldText, x.newText]), selText });
        await mode(false, false);
        await pause(300);

        // Turned on by the host just after it sent a document, before the page took the load in: on for that document.
        await page.evaluate(() => {
            delete window.__last.FileLoaded;
            window.__deliver('LoadFile', { text: '# Late\n\nText.\n', loadId: 60, basePath: '/tmp', review: null });
            window.__deliver('ReviewSet', { loadId: 60, review: { on: true, baseline: '# Late\n\nText.\n', revisions: [] } });
        });
        await page.waitForFunction(() => window.__last.FileLoaded?.loadId === 60, { timeout: 60000 });
        await pause(400);
        r = await review();
        check(r.on && r.baseline === '# Late\n\nText.\n' && r.revisions.length === 0, 'review turned on for a load not in yet goes with it', r);
        check(errors.length === 0, 'no page errors', errors);
    } catch (e) {
        console.log('FAIL ' + (e && e.stack || e));
        ok = false;
    } finally {
        await close();
    }
    process.exit(ok ? 0 : 1);
})();

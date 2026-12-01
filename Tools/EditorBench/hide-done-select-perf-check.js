// Ctrl+A in a long document answers about as soon as a click, Hide Done Items off or on, and with it on a key, a click and
// an undo cost what they cost with it off (the user, 2026-12-01, trial 1.4.3.28 on hp88: "performance got worse; Ctrl+A
// select-all is slow to respond too", and "with Hide done items off it seems slightly better, but still noticeably slow" -
// a document of 31,000 characters, 201 blocks, 42 runs of done items folded; the selection's count came 126-315 ms after
// Ctrl+A with Hide Done Items off, 160-804 ms with it on).
// A document like the user's (as hide-done-undo-check.js), the CPU slowed (--throttle, 4 by default) as on the user's
// machine; with Hide Done Items off and on, each of these done a few times (--runs, 5): a click into a paragraph, a letter
// typed, Ctrl+A as the host sends it (the key taken by the host, SelectAll to the page; the keys' release still the
// page's), a click after it, and an undo as the host sends it (SetMarkdown: the whole text and its caret). Of each: how
// long until the page said what changed (SelectionChange, CursorChange), until the page was idle again (no frame later
// than 50 ms for half a second), and the main thread's busy time (sampled), the medians compared: with Hide Done Items on
// against off, and Ctrl+A, the click after it and the undo against a click.
//
//   node hide-done-select-perf-check.js [--throttle 4] [--runs 5] [--profile]
const { openEditor } = require('./harness');

const arg = (name, dflt) => { const i = process.argv.indexOf(name); return i > 0 ? Number(process.argv[i + 1]) : dflt; };
const throttle = arg('--throttle', 4);
const runs = arg('--runs', 5);
const profiling = process.argv.includes('--profile');

(async () => {
    const { page, errors, pause, close } = await openEditor();
    let ok = true;
    const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${detail !== undefined ? ' - ' + JSON.stringify(detail) : ''}`); ok = ok && c; };
    await page.setViewport({ width: 1100, height: 800 });
    const items = n => Array.from({ length: n }, (_, i) => i);
    // As hide-done-undo-check.js: 14 sections of 14 top-level blocks (about 200), about 31,000 characters, 40-odd runs.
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
    console.log(`document: ${doc.length} characters; CPU slowed ${throttle}x; ${runs} runs`);
    // When the page said each thing to the host.
    await page.evaluate(() => {
        window.__at = {};
        const post = window.chrome.webview.postMessage;
        window.chrome.webview.postMessage = raw => {
            try { const m = JSON.parse(raw); if (m.name) window.__at[m.name] = performance.now(); } catch { }
            return post(raw);
        };
    });
    const cdp = await page.target().createCDPSession();
    await cdp.send('Profiler.enable');
    await cdp.send('Profiler.setSamplingInterval', { interval: 250 });
    const drawn = () => page.waitForFunction(() => !window.__typedownMuya?.renderPending && !window.__typedownMuya?.loadCursorPending, { timeout: 60000 });
    // Idle: no frame later than 50 ms after the one before for 500 ms; the end of the last late one, from t0.
    const idle = () => page.evaluate(() => new Promise(resolve => {
        let last = performance.now(), lastLate = last, quiet = last;
        const step = () => {
            const now = performance.now();
            if (now - last > 50) { lastLate = now; quiet = now; }
            last = now;
            if (now - quiet > 500) return resolve(Math.round(lastLate - window.__t0));
            requestAnimationFrame(step);
        };
        requestAnimationFrame(step);
    }));
    // One action measured: what it waits on (`said`: the message that tells it done), until idle, busy (sampled).
    const measure = async (act, said, wait) => {
        await idle();
        await page.evaluate(() => { window.__t0 = performance.now(); window.__at = {}; });
        await cdp.send('Profiler.start');
        await act();
        if (wait) await wait();
        const idleAt = await idle();
        const { profile } = await cdp.send('Profiler.stop');
        const saidAt = said ? await page.evaluate(name => window.__at[name] ? Math.round(window.__at[name] - window.__t0) : null, said) : null;
        const byId = new Map(profile.nodes.map(n => [n.id, n]));
        let busy = 0;
        const self = new Map();
        profile.samples.forEach((id, i) => {
            const n = byId.get(id);
            if (n.callFrame.functionName === '(idle)') return;
            const ms = (profile.timeDeltas[i] || 0) / 1000;
            busy += ms;
            const k = `${n.callFrame.functionName || '(anon)'} ${n.callFrame.url.split('/').pop()}:${n.callFrame.lineNumber + 1}:${n.callFrame.columnNumber}`;
            self.set(k, (self.get(k) || 0) + ms);
        });
        return { said: saidAt, idle: idleAt, busy: Math.round(busy), top: [...self.entries()].sort((a, b) => b[1] - a[1]).slice(0, 12).map(([k, v]) => `${v.toFixed(0)}ms ${k}`) };
    };
    const median = xs => { const s = xs.filter(x => x !== null).sort((a, b) => a - b); return s.length ? s[Math.floor(s.length / 2)] : null; };
    const clickAt = text => page.evaluate(text => {
        const p = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(e => e.textContent.startsWith(text));
        const r = p.getBoundingClientRect();
        return { x: r.left + 60, y: r.top + 8 };
    }, text);
    let loadId = 200;
    const results = {};
    try {
        for (const hideDone of [false, true]) {
            const label = hideDone ? 'on' : 'off';
            await cdp.send('Emulation.setCPUThrottlingRate', { rate: 1 });
            await page.evaluate(hideDone => window.__deliver('SettingsChanged', { sourceCode: false, readOnly: false, hideDone, hideDoneLabel: '{0} hidden · Show' }), hideDone);
            await page.evaluate(({ text, id }) => { delete window.__last.FileLoaded; window.__deliver('LoadFile', { text, loadId: id, basePath: '/tmp' }); }, { text: doc, id: ++loadId });
            await page.waitForFunction(id => window.__last.FileLoaded?.loadId === id, { timeout: 60000 }, loadId);
            await drawn();
            await pause(1500);
            const folded = await page.evaluate(() => document.querySelectorAll('#ag-editor-id .td-done-first').length);
            if (hideDone) check(folded >= 40, `Hide done on: the done items are folded (runs)`, folded);
            // Section 7's paragraphs in the window's middle.
            await page.evaluate(() => {
                const p = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(e => e.textContent.startsWith('Section 7 line 2:'));
                window.scrollTo(0, window.scrollY + p.getBoundingClientRect().top - window.innerHeight / 2);
            });
            await pause(400);
            await cdp.send('Emulation.setCPUThrottlingRate', { rate: throttle });
            const r = results[label] = { click: [], key: [], ctrlA: [], clickAfter: [], undo: [] };
            for (let n = 0; n < runs; n++) {
                const first = n % 2 ? 'Section 7 line 5:' : 'Section 7 line 2:';
                const second = n % 2 ? 'Section 7 line 2:' : 'Section 7 line 5:';
                let at = await clickAt(first);
                r.click.push(await measure(() => page.mouse.click(at.x, at.y), 'CursorChange'));
                const caret = await page.evaluate(() => window.__last.CursorChange?.cursor);
                r.key.push(await measure(() => page.keyboard.type('x'), 'CursorChange'));
                // Ctrl+A as the host has it: Ctrl goes down in the page, the A is the host's (SelectAll), both come up.
                r.ctrlA.push(await measure(async () => {
                    await page.keyboard.down('Control');
                    await page.evaluate(() => window.__deliver('SelectAll', null));
                    await page.keyboard.up('a');
                    await page.keyboard.up('Control');
                }, 'SelectionChange'));
                const all = await page.evaluate(() => window.getSelection().toString().length);
                if (n === 0) check(all > 25000, `Hide done ${label}: Ctrl+A selected the document`, all);
                at = await clickAt(second);
                r.clickAfter.push(await measure(() => page.mouse.click(at.x, at.y), 'CursorChange'));
                r.undo.push(await measure(() => page.evaluate(({ text, cursor, id }) => window.__deliver('SetMarkdown', { text, cursor, basePath: '/tmp', loadId: id }), { text: doc, cursor: caret, id: ++loadId }), 'CursorChange', drawn));
            }
            const back = await page.evaluate(() => { window.__deliver('FlushContent', { token: 9 }); });
            void back;
        }
        await cdp.send('Emulation.setCPUThrottlingRate', { rate: 1 });
        const sum = {};
        for (const label of ['off', 'on']) {
            sum[label] = {};
            for (const [what, list] of Object.entries(results[label])) {
                sum[label][what] = { said: median(list.map(x => x.said)), idle: median(list.map(x => x.idle)), busy: median(list.map(x => x.busy)) };
                console.log(`hide done ${label.padEnd(3)} ${what.padEnd(10)} said ${String(sum[label][what].said).padStart(5)} ms  idle ${String(sum[label][what].idle).padStart(5)} ms  busy ${String(sum[label][what].busy).padStart(5)} ms   (busy each: ${list.map(x => x.busy).join(' ')})`);
                if (profiling) {
                    const worst = list.slice().sort((a, b) => b.busy - a.busy)[0];
                    console.log(`PROFILE ${label} ${what}\nPROFILE   ` + worst.top.join('\nPROFILE   '));
                }
            }
        }
        // As ratios to Hide Done Items off, so a slower machine (the CI's) is held to the same; a few ms more allowed for
        // what is small.
        for (const what of ['ctrlA', 'clickAfter', 'click', 'key', 'undo']) {
            const off = sum.off[what], on = sum.on[what];
            check(on.busy <= off.busy * 1.3 + 15 * throttle, `${what}: with Hide done on the page is busy hardly longer than with it off (busy ms)`, { off: off.busy, on: on.busy });
        }
        check(sum.on.ctrlA.said <= sum.off.ctrlA.said * 1.3 + 15 * throttle, 'ctrlA: the selection is told as soon with Hide done on as off (ms)', { off: sum.off.ctrlA.said, on: sum.on.ctrlA.said });
        // And with it off as on, against a click into a paragraph on the same machine: Ctrl+A, the click after it and an
        // undo told about as soon as a click. Before, Ctrl+A drew the whole document again and any class changed on the
        // page styled all of it again (a code theme's rule): Ctrl+A 2.4 times a click with Hide done off, 3.4 times on;
        // the click after it and an undo (the whole text drawn anew) twice.
        for (const label of ['off', 'on']) {
            const click = sum[label].click.said;
            for (const what of ['ctrlA', 'clickAfter', 'undo']) {
                const said = sum[label][what].said;
                check(said !== null && click !== null && said <= click * 1.7, `Hide done ${label}, ${what}: told within 1.7 times a click's time (ms)`, { [what]: said, click });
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

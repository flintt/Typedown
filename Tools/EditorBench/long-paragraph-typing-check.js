// A key in a long paragraph of a long document costs little, and a held key does not starve the host (a reader's PC, 2026-12-22):
// the user's document (1157 lines, 38,000 characters, 46 runs of done items hidden) with a list item "89." of 3000
// letters took 70 ms a key in the visual editor - the inline tokenizer went over the line's length squared (the auto link
// extension's address part) and over the line five times a key, and the content report (18 ms) ran at every key. A held
// key (auto-repeat every 33 ms) outran the page; FlushContent (a save, a tab switch) waited behind the keys for minutes.
//
// A document like it is made here (headings, lists with ordered items up to "   89.", done items "- [x] ~~x~~", tables,
// code, 1100+ lines), with item 89 3000 letters long. With Hide Done Items on and off: the caret clicked at the end of
// item 89, 20 keys one at a time (the median under BUDGET_MS, before about 70 ms), then the key held (keyDown with
// autoRepeat every 33 ms for 4 s) - a FlushContent sent while it is held is answered within FLUSH_HELD_MS (before: none in
// 6 s), and the text flushed after letting go is the document with every key typed, nothing lost.
//
//   node long-paragraph-typing-check.js
const { openEditor } = require('./harness');

const BUDGET_MS = 35 // per key, median of 20 (round trip through puppeteer included; about 12 ms here after the fix, 70 before)
const FLUSH_HELD_MS = 1500 // a flush while a key is held (after the fix about 30 ms here)
const HELD_MS = 4000
const RUN = 3000

function makeDocument() {
    const lines = ['# 长文档', '', '用于测试长段落输入的文档。', '']
    let section = 0
    while (lines.length < 1000) {
        section++
        lines.push(`## 第 ${section} 节`, '', `第 ${section} 节的说明，带 **粗体**、\`代码\` 和 [链接](https://example.com/${section})。`, '')
        lines.push('- [x] ~~已完成的事~~', '- [x] ~~另一件完成的事~~', '- [ ] 还没做的事', '')
        lines.push('| 列一 | 列二 | 列三 |', '| --- | --- | --- |')
        for (let r = 0; r < 4; r++) lines.push(`| ${section}.${r} | 值 ${r} | 说明 ${r} |`)
        lines.push('', '```js', `const n${section} = ${section}`, 'console.log(n' + section + ')', '```', '')
        lines.push('1. 第一项', '2. ~~完成的一项~~', '3. 第三项', '')
    }
    lines.push('## 清单', '')
    for (let i = 1; i <= 120; i++) {
        const n = String(i).padStart(3) + '.'
        if (i === 89) lines.push(`${n} 绑定 Alt+↑/↓ 移动行、Shift+Alt+↑/↓ 复制行 ${'s'.repeat(RUN)}`)
        else if (i % 7 === 0) lines.push(`${n} ~~做完的第 ${i} 项~~`)
        else lines.push(`${n} 第 ${i} 项，说明文字。`)
        if (i % 10 === 0) lines.push('', '    - [x] ~~子项完成~~', '    - [ ] 子项', '')
    }
    lines.push('', '结束。', '')
    return lines.join('\n')
}

(async () => {
    const doc = makeDocument()
    const { page, errors, mode, load, pause, close } = await openEditor()
    let ok = true
    const check = (c, label, detail) => { console.log(`${c ? 'PASS' : 'FAIL'} ${label}${detail !== undefined ? ' - ' + JSON.stringify(detail) : ''}`); ok = ok && c }
    const flush = token => page.evaluate(async token => {
        const t0 = performance.now()
        window.__flushed = window.__flushed || {}
        delete window.__last.ContentFlushed
        window.__deliver('FlushContent', { token })
        while (performance.now() - t0 < 20000) {
            const f = window.__last.ContentFlushed
            if (f && f.token === token) return { ms: Math.round(performance.now() - t0), text: f.text }
            await new Promise(r => setTimeout(r, 10))
        }
        return { ms: -1, text: null }
    }, token)
    let token = 100
    try {
        check(doc.split('\n').length > 1100, 'the document has 1100+ lines', doc.split('\n').length)
        for (const hide of [true, false]) {
            const tag = hide ? 'hide done on' : 'hide done off'
            await mode(true, false)
            await page.evaluate(hide => window.__deliver('SettingsChanged', { hideDone: hide, hideDoneLabel: '{0} hidden · Show' }), hide)
            await load(doc)
            await mode(false, false)
            await page.waitForFunction(() => !window.__typedownMuya?.renderPending, { timeout: 60000 })
            await pause(500)
            const runs = await page.evaluate(() => document.querySelectorAll('#ag-editor-id [data-hidden-run]').length)
            check(hide ? runs > 20 : runs === 0, `${tag}: done items ${hide ? '' : 'not '}folded`, runs)
            // A click after the last letter of item 89.
            const box = await page.evaluate(() => {
                const el = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(e => e.textContent.includes('绑定 Alt+↑/↓ 移动行'))
                if (!el) return null
                el.scrollIntoView({ block: 'end' }) // its last line in view: the item is taller than the window
                const w = document.createTreeWalker(el, NodeFilter.SHOW_TEXT); let last = null
                while (w.nextNode()) if (w.currentNode.textContent.trim()) last = w.currentNode
                const r = document.createRange(); r.setStart(last, last.length - 1); r.setEnd(last, last.length)
                const rect = r.getBoundingClientRect(); return { x: rect.right + 1, y: rect.top + rect.height / 2 }
            })
            if (!box) { check(false, `${tag}: item 89 found`); continue }
            await page.mouse.click(box.x, box.y)
            await pause(400)
            const at = await page.evaluate(() => { const c = window.__typedownMuya.contentState.cursor; const b = window.__typedownMuya.contentState.getBlock(c.start.key); return { atEnd: c.start.offset === b.text.length, item89: b.text.includes('绑定 Alt') } })
            check(at.atEnd && at.item89, `${tag}: the caret at the end of item 89`, at)

            const times = []
            for (let i = 0; i < 20; i++) { const t0 = Date.now(); await page.keyboard.down('s'); await page.keyboard.up('s'); times.push(Date.now() - t0) }
            const median = [...times].sort((a, b) => a - b)[10]
            check(median < BUDGET_MS, `${tag}: a key in a ${RUN}-letter item costs under ${BUDGET_MS} ms (median of 20)`, times.join(' '))

            const cdp = await page.target().createCDPSession()
            let sent = 0
            const stop = Date.now() + HELD_MS
            const pump = (async () => {
                while (Date.now() < stop) {
                    cdp.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 's', code: 'KeyS', text: 's', unmodifiedText: 's', windowsVirtualKeyCode: 83, autoRepeat: sent > 0 }).catch(() => {})
                    sent++
                    await new Promise(r => setTimeout(r, 33))
                }
            })()
            await pause(1500)
            const held = await Promise.race([flush(++token), new Promise(r => setTimeout(() => r({ ms: -1 }), 6000))])
            check(held.ms >= 0 && held.ms < FLUSH_HELD_MS, `${tag}: a flush while the key is held answered within ${FLUSH_HELD_MS} ms`, held.ms)
            await pump
            await cdp.send('Input.dispatchKeyEvent', { type: 'keyUp', key: 's', code: 'KeyS', windowsVirtualKeyCode: 83 })
            const t1 = Date.now()
            const after = await flush(++token)
            check(after.ms >= 0 && Date.now() - t1 < 3000, `${tag}: after letting go a flush is answered within 3 s`, Date.now() - t1)
            const expected = doc.replace('s'.repeat(RUN), 's'.repeat(RUN + 20 + sent))
            check(after.text === expected, `${tag}: the text flushed is the document with all ${20 + sent} keys typed`, after.text === null ? null : (after.text.match(/s{100,}/) || [''])[0].length - RUN)
            await cdp.detach()
        }
        check(errors.length === 0, 'no page errors', errors.slice(0, 3))
    } finally {
        await close()
    }
    console.log(ok ? 'ALL PASS' : 'SOME FAILED')
    process.exit(ok ? 0 : 1)
})().catch(e => { console.error(e); process.exit(1) })

import '../components/Muya/lib/config'; // first: config and utils import each other
import { cellText, splitRow, findSourceTable, sourceGrid, sourceCell, rangeOf, cut, formatTable, displayWidth, decodeEntity } from './tableText';

test('a cell reads as its text: links, code, emphasis, escapes, entities, HTML, images, footnotes', () => {
    expect(cellText('[the text](https://example.com "T")')).toBe('the text');
    expect(cellText('`a \\| b`')).toBe('a | b');
    expect(cellText('**bold** *it* ~~gone~~ ==hi==')).toBe('bold it gone hi');
    expect(cellText('a \\| b \\* c')).toBe('a | b * c');
    expect(cellText('Tom &amp; Jerry &lt;3 &#169; &#x4e2d;')).toBe('Tom & Jerry <3 © 中');
    expect(cellText('<kbd>Ctrl</kbd>+<span style="color:red">C</span>')).toBe('Ctrl+C');
    expect(cellText('![a picture](x.png)')).toBe('a picture');
    expect(cellText('<https://example.com>')).toBe('https://example.com');
    expect(cellText('$x^2$')).toBe('x^2');
    expect(cellText('note[^1]')).toBe('note[1]');
    expect(cellText('note[^1]', { footnote: false })).toBe('note[^1]');
    expect(cellText('  spaced  ')).toBe('spaced');
    expect(cellText('')).toBe('');
});

test('a <br> in a cell is a line break', () => {
    expect(cellText('one<br>two<br/>three<br />four')).toBe('one\ntwo\nthree\nfour');
    expect(cellText('one <br> two')).toBe('one\ntwo');
});

test('a source row splits at the pipes that are not escaped and not in code', () => {
    expect(splitRow('| a | b \\| c | `x | y` |').map(c => c.text)).toEqual(['a', 'b \\| c', '`x | y`']);
    expect(splitRow('a | b').map(c => c.text)).toEqual(['a', 'b']);
    expect(splitRow('| a |  |').map(c => c.text)).toEqual(['a', '']);
    expect(splitRow('| a ` b | c').map(c => c.text)).toEqual(['a ` b', 'c']);
    const cells = splitRow('| ab | cd |');
    expect(cells[0]).toEqual({ text: 'ab', start: 2, end: 5 });
    expect(cells[1].start).toBe(7);
});

const doc = [
    'Intro | not a table',
    '',
    '| Name | Note | Score |',
    '| :--- | :-: | ---: |',
    '| Ann | [site](https://a.com), "quoted" | `10` |',
    '| Bob \\| Jr | one<br>two | 7 |',
    '',
    '```',
    '| x | y |',
    '| - | - |',
    '```',
];

test('the table around a source line: its lines and alignments; none in a paragraph or a fence', () => {
    expect(findSourceTable(doc, 0)).toBeNull();
    expect(findSourceTable(doc, 1)).toBeNull();
    const t = findSourceTable(doc, 4)!;
    expect(t).toEqual({ from: 2, to: 5, aligns: ['left', 'center', 'right'] });
    expect(findSourceTable(doc, 2)).toEqual(t);
    expect(findSourceTable(doc, 3)).toEqual(t);
    expect(findSourceTable(doc, 8)).toBeNull();
    expect(findSourceTable(['a | b', '- | -', '1 | 2'], 2)).toEqual({ from: 0, to: 2, aligns: ['', ''] }); // no outer pipes (GFM)
    expect(findSourceTable(['a | b', '---', '1 | 2'], 2)).toBeNull(); // a rule, not a delimiter row
});

test('a paragraph line just above a table is not part of it', () => {
    const lines = ['some | words', '| a | b |', '| - | - |', '| 1 | 2 |'];
    expect(findSourceTable(lines, 3)).toEqual({ from: 1, to: 3, aligns: ['', ''] });
    expect(findSourceTable(lines, 0)).toBeNull();
});

test('the grid, cells by position, and ranges', () => {
    const t = findSourceTable(doc, 4)!;
    const grid = sourceGrid(doc, t);
    expect(grid.rows).toEqual([
        ['Name', 'Note', 'Score'],
        ['Ann', '[site](https://a.com), "quoted"', '`10`'],
        ['Bob \\| Jr', 'one<br>two', '7'],
    ]);
    expect(sourceCell(doc, t, 4, 3)).toEqual({ row: 1, column: 0 });
    expect(sourceCell(doc, t, 5, doc[5].indexOf('two'))).toEqual({ row: 2, column: 1 });
    expect(sourceCell(doc, t, 3, 2)).toBeNull();
    expect(sourceCell(doc, t, 2, doc[2].length)).toEqual({ row: 0, column: 2 });
    expect(rangeOf({ row: 2, column: 1 }, { row: 1, column: 2 })).toEqual({ r1: 1, c1: 1, r2: 2, c2: 2 });
    expect(rangeOf({ row: 1, column: 1 }, { row: 1, column: 1 })).toBeNull();
    const part = cut(grid, { r1: 1, c1: 1, r2: 2, c2: 2 });
    expect(part).toEqual({ rows: [['[site](https://a.com), "quoted"', '`10`'], ['one<br>two', '7']], aligns: ['center', 'right'], header: false });
    expect(cut(grid, null).header).toBe(true);
});

const rows = [
    ['Name', 'Note', 'Score'],
    ['Ann', '[site](https://a.com), "quoted"', '`10`'],
    ['Bob \\| Jr', 'one<br>two', '7'],
];

test('CSV: RFC 4180 quoting, CRLF between records, a <br> a line break inside its quoted field', () => {
    expect(formatTable(rows, 'csv')).toBe(
        'Name,Note,Score\r\n' +
        'Ann,"site, ""quoted""",10\r\n' +
        'Bob | Jr,"one\ntwo",7');
    expect(formatTable([['a,b', 'a"b', 'plain', '']], 'csv')).toBe('"a,b","a""b",plain,');
});

test('TSV: tabs between cells; a <br> and a tab in a cell are spaces', () => {
    expect(formatTable(rows, 'tsv')).toBe('Name\tNote\tScore\nAnn\tsite, "quoted"\t10\nBob | Jr\tone two\t7');
    expect(formatTable([['a\tb', 'c']], 'tsv')).toBe('a b\tc');
});

test('plain text: columns lined up with spaces, a rule under the header, the column alignment, a <br> over two lines', () => {
    expect(formatTable(rows, 'text', { header: true, aligns: ['left', 'center', 'right'] })).toBe([
        'Name      Note            Score',
        '--------  --------------  -----',
        'Ann       site, "quoted"     10',
        'Bob | Jr       one            7',
        ' '.repeat(15) + 'two',
    ].join('\n'));
    // Without the header row (a range of body cells): no rule.
    expect(formatTable([['1', '22'], ['333', '4']], 'text')).toBe('1    22\n333  4');
});

test('wide characters count as two columns', () => {
    expect(displayWidth('中文ab')).toBe(6);
    expect(formatTable([['名字', 'x'], ['Al', 'y']], 'text', { header: true })).toBe('名字  x\n----  -\nAl    y');
});

test('entities', () => {
    expect(decodeEntity('&unknown;')).toBe('&unknown;');
    expect(decodeEntity('&#65;')).toBe('A');
});

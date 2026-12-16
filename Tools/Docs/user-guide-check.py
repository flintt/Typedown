#!/usr/bin/env python3
"""Checks that the user guide's translations keep the same structure as the guide they come from, so a section added
to one and not the others cannot go missing for some readers unseen. Help > User guide opens the one for the interface
language (UserGuide.cs): docs/user-guide.md (Simplified Chinese), docs/user-guide.en.md, docs/user-guide.<lang>.md.

- docs/user-guide.en.md against docs/user-guide.md: the same headings, level for level and in the same order, outside
  code blocks.
- every docs/user-guide.<lang>.md against docs/user-guide.en.md, more strictly, since they are translated from it: the
  same headings level for level; the same code blocks, character for character; the same inline code spans, links'
  addresses (other than #anchors; a page of the guide may be the reader's language's, user-guide.phone.de.md for
  user-guide.phone.en.md), pictures, keyboard shortcuts and table rows; and every #anchor link finds a heading
  of its own file (as the editor finds it: letters and digits alike, the rest ignored).
- an edition's supplement (docs/user-guide.edition.md, .en.md, .<lang>.md, added at the end of the guide it opens) is
  held to the same rules, where the edition has one; a language with a guide then needs a supplement too.

    python3 Tools/Docs/user-guide-check.py
"""
import collections, glob, os, re, sys, unicodedata

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..')
DOCS = os.path.join(ROOT, 'docs')


def read(name):
    return unicodedata.normalize('NFC', open(os.path.join(DOCS, name), encoding='utf-8-sig').read())


def parse(name):
    """The parts of a guide a translation keeps: headings, code blocks, and from the prose its inline code, link
    addresses, pictures, shortcuts and table rows."""
    headings, blocks, code, links, anchors, images, keys = [], [], [], [], [], [], []
    rows = 0
    fence, block = None, []
    for line in read(name).splitlines():
        m = re.match(r'\s*(`{3,}|~{3,})', line)
        if fence:
            if m and m.group(1)[0] == fence[0] and len(m.group(1)) >= len(fence) and not line.strip()[len(m.group(1)):].strip():
                blocks.append('\n'.join(block))
                fence = None
            else:
                block.append(line)
            continue
        if m and not (m.group(1)[0] == '`' and '`' in line.strip()[len(m.group(1)):]):
            fence, block = m.group(1), [line.strip()]
            continue
        h = re.match(r'(#{1,6})\s+(.*)', line)
        if h:
            headings.append((len(h.group(1)), h.group(2).strip()))
        if re.match(r'\s*\|.*\|\s*$', line):
            rows += 1
        span = r'(?<!`)(`+)(?!`)(.+?)(?<!`)\1(?!`)'  # closed by as many backticks as opened it, as Markdown has it
        code += [s.strip() for _, s in re.findall(span, line)]
        prose = re.sub(span, ' ', line)
        for alt, target in re.findall(r'!\[([^\]]*)\]\(([^)\s]+)', prose):
            images.append(target)
        for target in re.findall(r'(?<!!)\[[^\]]*\]\(([^)\s]+)', prose):
            (anchors if target.startswith('#') else links).append(target)
        links += re.findall(r'(?<![(\w])https?://[^\s)>\]]+', prose)
        keys += re.findall(r'\b(?:Ctrl|Alt|Shift)(?:\+(?:Ctrl|Alt|Shift))*\+(?:F\d{1,2}|Enter|Tab|Home|End|Backspace|Esc'
                           r'|Space|Delete|Up|Down|Left|Right|[A-Za-z0-9](?![^\W_])|[=\-\\`\[\]/,])', prose)
        keys += re.findall(r'(?<![\w+])F(?:[1-9]|1[0-2])\b(?!\+)', prose)
    return dict(headings=headings, blocks=blocks, code=code, links=links, anchors=anchors, images=images, keys=keys,
                rows=rows)


# Inline code of the English guides that is an example in words, though written without spaces, or a folder Windows
# names in the reader's language.
WORDED = {'<summary>Title</summary>', '<u>**bold**</u>', 'A{{text}}', '#headings', 'diary/{{date}}.md',
          'Pictures\\Typedown', 'Documents\\Typedown\\themes\\'}


def loose(text):
    """As the editor matches a #fragment with a heading (clickEvent.js scrollToAnchor): letters and digits only."""
    return ''.join(c for c in text.lower() if unicodedata.category(c)[0] in 'LN')


def same_levels(a_name, a, b_name, b):
    if [l for l, _ in a] == [l for l, _ in b]:
        return []
    out = [f'docs/{b_name} does not have docs/{a_name}\'s headings:']
    for i in range(max(len(a), len(b))):
        x = a[i] if i < len(a) else (0, '-')
        y = b[i] if i < len(b) else (0, '-')
        out.append(f'{"  " if x[0] == y[0] else "!!"} {"#" * x[0]} {x[1]:<40} | {"#" * y[0]} {y[1]}')
    return out


def differ(what, a, b):
    """The items one list has more of than the other, both ways."""
    ca, cb = collections.Counter(a), collections.Counter(b)
    missing, extra = list((ca - cb).elements()), list((cb - ca).elements())
    out = []
    if missing:
        out.append(f'{what} missing: ' + ', '.join(repr(x)[:80] for x in missing[:8]))
    if extra:
        out.append(f'{what} not in the English: ' + ', '.join(repr(x)[:80] for x in extra[:8]))
    return out


def translation(en_name, name, lang):
    en, tr = parse(en_name), parse(name)
    gone = [t for t in tr['links'] if not re.match(r'\w+:', t) and not os.path.exists(os.path.join(DOCS, t))]
    # A page beside the guide in the reader's language stands for the English one (user-guide.phone.de.md).
    tr['links'] = [re.sub(rf'\.{re.escape(lang)}\.md$', '.en.md', t) if t.startswith('user-guide.') else t for t in tr['links']]
    out = same_levels(en_name, en['headings'], name, tr['headings'])
    out += [f'the link {t} opens no file of docs/' for t in gone]
    if en['blocks'] != tr['blocks']:
        for i, (x, y) in enumerate(zip(en['blocks'], tr['blocks'])):
            if x != y:
                out.append(f'code block {i + 1} differs from the English one (code blocks are kept as they are)')
        if len(en['blocks']) != len(tr['blocks']):
            out.append(f'{len(tr["blocks"])} code blocks, the English has {len(en["blocks"])}')
    # Inline code: as many spans, and the technical ones (ASCII, no spaces: paths, variables, file names, syntax) as
    # they are; an example in words (`***bold italic***`, `Minutes 001.md`) may be the reader's language.
    if len(en['code']) != len(tr['code']):
        out.append(f'{len(tr["code"])} inline code spans, the English has {len(en["code"])}')
    technical = [c for c in en['code'] if re.fullmatch(r'[!-~]+', c) and c not in WORDED]
    out += differ('inline code', technical, [c for c in tr['code'] if c in technical])
    out += differ('links', en['links'], tr['links'])
    out += differ('pictures', en['images'], tr['images'])
    out += differ('shortcuts', en['keys'], tr['keys'])
    if len(en['anchors']) != len(tr['anchors']):
        out.append(f'{len(tr["anchors"])} #anchor links, the English has {len(en["anchors"])}')
    own = {loose(t) for _, t in tr['headings']}
    out += [f'the link {a} finds no heading of its own' for a in tr['anchors'] if loose(a[1:]) not in own]
    if en['rows'] != tr['rows']:
        out.append(f'{tr["rows"]} table rows, the English has {en["rows"]}')
    return [f'docs/{name}: {o}' if not o.startswith('docs/') and not o[:2] in ('  ', '!!') else o for o in out]


def languages(prefix):
    """The translations of a guide: docs/<prefix>.<lang>.md, the language a tag (de, pt, zh-Hant), not another page."""
    out = []
    for path in sorted(glob.glob(os.path.join(DOCS, prefix + '.*.md'))):
        lang = os.path.basename(path)[len(prefix) + 1:-3]
        if lang != 'en' and re.fullmatch(r'[a-z]{2,3}(-[A-Z][a-z]{3}|-[A-Z]{2})?', lang):
            out.append(lang)
    return out


exists = lambda n: os.path.exists(os.path.join(DOCS, n))
problems, said = [], []
langs = languages('user-guide')
edition = exists('user-guide.edition.md') or exists('user-guide.edition.en.md')
for zh_name, en_name, prefix in [('user-guide.md', 'user-guide.en.md', 'user-guide')] + \
        ([('user-guide.edition.md', 'user-guide.edition.en.md', 'user-guide.edition')] if edition else []):
    for name in (zh_name, en_name):
        if not exists(name):
            print(f'FAIL docs/{name} is missing: the guide comes in Chinese and English')
            sys.exit(1)
    found = same_levels(zh_name, parse(zh_name)['headings'], en_name, parse(en_name)['headings'])
    problems += found
    if not found:
        said.append(f'OK docs/{zh_name} and docs/{en_name} have the same {len(parse(en_name)["headings"])} headings')
    for lang in sorted(set(langs) | set(languages(prefix))):
        name = f'{prefix}.{lang}.md'
        if not exists(name):
            problems.append(f'docs/{name} is missing: docs/user-guide.{lang}.md has no {"supplement" if edition else "guide"} beside it')
            continue
        found = translation(en_name, name, lang)
        problems += found
        if not found:
            said.append(f'OK docs/{name} keeps docs/{en_name}\'s headings, code, links and shortcuts')
print('\n'.join(said))
if problems:
    print('FAIL\n' + '\n'.join(problems))
sys.exit(1 if problems else 0)

#!/usr/bin/env python3
"""Reports how complete each translation is, against en.

    python3 Tools/Translations/check.py            # summary, one line per language
    python3 Tools/Translations/check.py de ja      # the missing keys of those languages
    python3 Tools/Translations/check.py --missing  # every language's missing keys
    python3 Tools/Translations/check.py --strict   # exit 1 if any language has a gap or a known mistranslation (CI)

Strings live in Dev/Typedown.Core/Resources/Strings/<lang>/<file>.resw. A key that a
language does not have falls back to the project's default language at runtime, so a gap
shows up as a mixed-language interface rather than an error.
"""
import html, json, os, re, sys

ROOT = os.path.join(os.path.dirname(__file__), '..', '..', 'Dev', 'Typedown.Core', 'Resources', 'Strings')
FILES = ['CommonResources.resw', 'DialogResources.resw', 'SettingsResources.resw', 'Resources.resw', 'PhoneResources.resw']

def strip_comments(text):
    """The .resw template carries sample entries (Name1, Bitmap1, Icon1) inside a comment."""
    return re.sub(r'<!--.*?-->', '', text, flags=re.S)



def entries(lang, name):
    path = os.path.join(ROOT, lang, name)
    if not os.path.exists(path):
        return {}
    text = strip_comments(open(path, encoding='utf-8').read())
    return {m.group(1): m.group(2) for m in re.finditer(r'<data name="([^"]+)"[^>]*>\s*<value>(.*?)</value>', text, re.S)}


def main():
    args = [a for a in sys.argv[1:] if not a.startswith('-')]
    show_missing = '--missing' in sys.argv or bool(args)
    reference = {f: entries('en', f) for f in FILES}
    total = sum(len(v) for v in reference.values())
    langs = sorted(d for d in os.listdir(ROOT) if os.path.isdir(os.path.join(ROOT, d)))
    if args:
        langs = [l for l in langs if l in args]
    rows = []
    for lang in langs:
        gaps = {f: [k for k in reference[f] if k not in entries(lang, f)] for f in FILES}
        have = total - sum(len(v) for v in gaps.values())
        rows.append((have / total, lang, have, gaps))
    for pct, lang, have, gaps in sorted(rows, reverse=True):
        print(f"{lang:10} {have:4}/{total}  {pct*100:5.1f}%")
        if show_missing:
            for f, keys in gaps.items():
                for key in keys:
                    print(f"    {f.replace('Resources.resw',''):9} {key} = {reference[f][key]}")
    # Each file a well-formed XML document first: the build's resource compiler stops at one that is not ("PRI224 root
    # node not found": a header cut inside the template's comment, 2026-12-03) while the counts above, read by pattern,
    # look complete.
    import xml.dom.minidom
    broken = []
    for lang in langs:
        for f in FILES:
            path = os.path.join(ROOT, lang, f)
            if os.path.exists(path):
                try:
                    xml.dom.minidom.parseString(open(path, encoding='utf-8').read().lstrip('\ufeff').encode())
                except Exception as e:
                    broken.append(f"{lang}/{f}: {e}")
    for lang in langs:
        for f in FILES:
            for key, value in entries(lang, f).items():
                if re.search(r'&amp;(gt|lt|amp|quot|apos);', value):
                    broken.append(f"{lang}/{f}: {key} is escaped twice (the interface shows the entity): {value[:60]}")
    # The placeholders as in English, {0} and the named ones the editor fills in ({identifier} of a missing footnote had
    # been translated in 31 languages, so the footnote's name never showed: 2026-12-06).
    for lang in langs:
        for f in FILES:
            for key, value in entries(lang, f).items():
                have, want = (sorted(re.findall(r'\{\w+\}', v)) for v in (value, reference[f].get(key, '')))
                if key in reference[f] and have != want:
                    broken.append(f"{lang}/{f}: {key} has placeholders {have}, English {want}")
    for line in broken:
        print("NOT XML " + line)
    # Every Send to phone text the code asks for is in English (2026-12-03: "send" was left out when the texts moved here,
    # so every language lacked it, the check above saw nothing, and the menus showed the key).
    code = os.path.join(os.path.dirname(__file__), '..', '..', 'Dev', 'Typedown', 'Mobile', 'PhoneReading.cs')
    if 'PhoneResources.resw' in FILES and os.path.exists(code):
        asked = set(re.findall(r'\bF\("([A-Za-z0-9]+)"\)', open(code, encoding='utf-8').read()))
        for key in sorted(asked - set(reference['PhoneResources.resw'])):
            broken.append(f"en/PhoneResources.resw: no '{key}', which Dev/Typedown/Mobile/PhoneReading.cs asks for")
            print("MISSING " + broken[-1])
    incomplete = [r for r in rows if r[0] < 1]
    print(f"\n{len(rows) - len(incomplete)}/{len(rows)} complete; {len(incomplete)} with gaps")
    wrong = mistranslations(langs)
    for line in wrong:
        print("WRONG " + line)
    print(f"{len(wrong)} known mistranslation(s)")
    if '--strict' in sys.argv and (incomplete or wrong or broken):
        # A gap is not an error at runtime — the key falls back to English — so nothing fails until someone
        # sees one English line in their own language. This is what makes it fail earlier.
        if incomplete:
            print("run with --missing to see them, and add them to every language before merging")
        if wrong:
            print("put them right with Tools/Translations/apply.py --replace")
        return 1
    return 0


def mistranslations(langs):
    """A word translated by its dictionary sense, back again: the values Tools/Translations/mistranslations.json
    lists for a key, and a switch's Off that says Close (most languages had it, from an English "Close")."""
    path = os.path.join(os.path.dirname(__file__), 'mistranslations.json')
    known = json.load(open(path, encoding='utf-8')) if os.path.exists(path) else {}
    found = []
    for lang in langs:
        values = {}
        by_file = {f: {k: html.unescape(v).strip() for k, v in entries(lang, f).items()} for f in FILES}
        for f in FILES:
            values.update(by_file[f])
        for key, bad in known.get(lang, {}).items():
            bad = [b.strip() for b in bad]
            for f in FILES:
                if by_file[f].get(key) in bad:
                    found.append(f"{lang} {key} = {by_file[f][key]} in {f} (a known mistranslation)")
        # A key in two files (Save, Ok, Cancel, Delete, Error: CommonResources and DialogResources) says the same in both:
        # Common's had the dictionary sense in some 40 languages while the dialog's was right (Greek Save = Σώζω, rescue;
        # Finnish Säästää, economise), found 2026-12-06.
        seen = {}
        for f in FILES:
            for key, value in by_file[f].items():
                if key in seen and seen[key][1] != value:
                    found.append(f"{lang} {key} = {seen[key][1]} in {seen[key][0]} but {value} in {f}: one text for one key")
                seen.setdefault(key, (f, value))
        # Thai, Lao, Khmer and Bengali say off and close with one word (ปิด, ປິດ, បិទ, বন্ধ), as Windows' own switches do.
        if lang not in ('th', 'lo', 'km', 'bn') and values.get('Off') and values.get('Off') == values.get('Close'):
            found.append(f"{lang} Off = {values['Off']}, the same as Close: a switch's off, not closing")
    return found


if __name__ == '__main__':
    sys.exit(main())

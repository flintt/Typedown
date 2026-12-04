#!/usr/bin/env python3
"""Fails on a synchronous wait in the code that runs on a window's thread (the user, 2026-12-04: Windows closed trial
1.4.5.7 as hung three times): .Result, .Wait(, .GetAwaiter().GetResult(), WaitOne(, Thread.Sleep( in the UI-facing
folders. A wait that is right - a task already completed, a test host's hook, work known to be off the window's thread -
says so on its line: `// ui-wait-ok: <reason>`.

    python3 Tools/Gates/ui-blocking-check.py            the repository's UI-facing code
    python3 Tools/Gates/ui-blocking-check.py FILE...    those files
    python3 Tools/Gates/ui-blocking-check.py --self-test  the fixture: every line marked BAD found, no other
"""
import os, re, sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..')
FOLDERS = ['Dev/Typedown.Core/Controls', 'Dev/Typedown.Core/Pages', 'Dev/Typedown.Core/ViewModels',
           'Dev/Typedown/Windows', 'Dev/Typedown/Mobile', 'Dev/Edition']
# ".Result" as a member read (not a type named Result: "ImageBatchUpload.Result result;").
WAITS = re.compile(r'\.Result\b(?!\s+[A-Za-z_]\w*\s*[;=,)])|\.Wait\(|\.GetAwaiter\(\)\.GetResult\(\)|\bWaitOne\(|\bThread\.Sleep\(')
ALLOW = 'ui-wait-ok:'


def hits(path):
    found = []
    with open(path, encoding='utf-8-sig') as f:
        for n, line in enumerate(f, 1):
            code = line.split('//', 1)[0]
            if WAITS.search(code) and ALLOW not in line:
                found.append((n, line.strip()))
    return found


def files():
    for folder in FOLDERS:
        base = os.path.join(ROOT, folder)
        for dirpath, _, names in os.walk(base):
            if os.sep + 'bin' in dirpath or os.sep + 'obj' in dirpath:
                continue
            for name in names:
                if name.endswith('.cs'):
                    yield os.path.join(dirpath, name)


def self_test():
    fixture = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'fixtures', 'ui-blocking', 'waits.cs.txt')
    expected = {n for n, line in enumerate(open(fixture, encoding='utf-8'), 1) if line.rstrip().endswith('// BAD')}
    found = {n for n, _ in hits(fixture)}
    if found != expected:
        print(f'self-test failed: expected lines {sorted(expected)}, found {sorted(found)}')
        return 1
    print(f'self-test: the {len(expected)} waits found, the allowed and the look-alikes not')
    return 0


def main(argv):
    if argv == ['--self-test']:
        return self_test()
    paths = argv or list(files())
    bad = 0
    for path in sorted(paths):
        for n, text in hits(path):
            bad += 1
            print(f'{os.path.relpath(path, ROOT)}:{n}: a synchronous wait on a window\'s thread? {text}')
    if bad:
        print(f'{bad} wait(s): make them async, or say why on the line with "// {ALLOW} <reason>"')
        return 1
    print('no synchronous waits in the UI-facing code')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))

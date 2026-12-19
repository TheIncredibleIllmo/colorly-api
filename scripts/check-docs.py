#!/usr/bin/env python3
"""Checks the Markdown links in this repository.

Rules (see "Where docs live" in CLAUDE.md):
  1. A relative link must point at a file or folder that exists.
  2. A relative link must stay inside this repository. A document in the other repo (colorlyb-web)
     is linked with its full https://github.com/... address, because a relative path out of the
     repo works on one machine and breaks on GitHub.
  3. No design document about the web app lives here: docs/frontend/ is not allowed. Web docs
     belong in colorlyb-web/docs.

Run from anywhere: ./scripts/check-docs.py   (exit code 1 when something is wrong)
An optional argument checks another folder instead of this repository (used to check colorlyb-web).
"""
import os
import re
import sys
from urllib.parse import unquote

ROOT = os.path.abspath(sys.argv[1]) if len(sys.argv) > 1 else os.path.abspath(
    os.path.join(os.path.dirname(__file__), '..'))
SKIP = {'node_modules', '.git', '.next', 'bin', 'obj', 'TestResults', '.venv'}
LINK = re.compile(r'\]\(([^)\s]+)(?:\s+"[^"]*")?\)')
REFDEF = re.compile(r'^\[[^\]]+\]:\s*(\S+)')


def targets(path):
    in_fence = False
    with open(path, encoding='utf-8') as f:
        for number, line in enumerate(f, 1):
            if line.lstrip().startswith('```'):
                in_fence = not in_fence
                continue
            if in_fence:
                continue
            found = LINK.findall(line)
            ref = REFDEF.match(line)
            if ref:
                found.append(ref.group(1))
            for t in found:
                yield number, t


def main():
    problems = []
    if os.path.isdir(os.path.join(ROOT, 'docs', 'frontend')):
        problems.append('docs/frontend/ exists: web app docs belong in colorlyb-web/docs')
    checked = 0
    for d, dirs, files in os.walk(ROOT):
        dirs[:] = [x for x in dirs if x not in SKIP]
        for name in files:
            if not name.endswith('.md'):
                continue
            path = os.path.join(d, name)
            shown = os.path.relpath(path, ROOT)
            for number, target in targets(path):
                if re.match(r'^[a-zA-Z][a-zA-Z0-9+.-]*:', target) or target.startswith('#'):
                    continue
                checked += 1
                rel = unquote(re.split(r'[?#]', target, maxsplit=1)[0])
                if not rel:
                    continue
                resolved = os.path.normpath(os.path.join(d, rel))
                if not (resolved == ROOT or resolved.startswith(ROOT + os.sep)):
                    problems.append(f'{shown}:{number}: link leaves the repository: {target} (use the https://github.com/... address)')
                elif not os.path.exists(resolved):
                    problems.append(f'{shown}:{number}: broken link: {target}')
    for p in problems:
        print(p)
    print(f'{checked} relative links checked, {len(problems)} problem(s)')
    return 1 if problems else 0


sys.exit(main())

#!/usr/bin/env python3
"""Makes the next commit of a binary release branch (D071: one branch per build) from a package archive, without
touching the working tree, and optionally pushes it.

    python3 X/Build/release_branch.py --archive X/Build/artifacts/mac-package/PrePoMax-X-macos-arm64.zip \\
        --branch release/macos-arm64-preview --readme README.md --notice NOTICE.md \\
        --message "PrePoMax-X macOS ARM64 preview N: ... (source abcdef12)" [--push]

The branch holds README.md, LICENSE (kept from the branch), NOTICE.md, the archive split into parts below GitHub's
100 MB file limit (<archive>.part-00, -01, ...) and SHA256SUMS of the whole archive. The commit is made with a
temporary index on top of origin/<branch> (fetched first; a new branch starts without a parent and needs --license),
checked to reassemble to the archive, and pushed only as a fast-forward of the fetched head. Works for the macOS zip
and the Linux tar.gz alike (X/Build/Linux/build-package.sh, CI).
"""
import argparse
import hashlib
import os
import subprocess
import sys
import tempfile
from pathlib import Path

PART_SIZE = 99_600_000
CO_AUTHOR = 'Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>'


def git(*args, env=None, input=None):
    result = subprocess.run(['git', *args], capture_output=True, text=True, env=env, input=input)
    if result.returncode != 0:
        raise SystemExit('git ' + ' '.join(args) + ' failed:\n' + result.stderr)
    return result.stdout.strip()


def sha256(path):
    digest = hashlib.sha256()
    with open(path, 'rb') as f:
        for block in iter(lambda: f.read(1 << 20), b''):
            digest.update(block)
    return digest.hexdigest()


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--archive', type=Path, required=True)
    p.add_argument('--branch', required=True)
    p.add_argument('--readme', type=Path, required=True)
    p.add_argument('--notice', type=Path, required=True)
    p.add_argument('--license', type=Path, help='LICENSE for a new branch (an existing branch keeps its own)')
    p.add_argument('--message', required=True)
    p.add_argument('--remote', default='origin')
    p.add_argument('--push', action='store_true')
    a = p.parse_args()
    archive = a.archive.resolve()
    name = archive.name
    # The head the commit goes on: fetched now, so a branch someone else moved is not overwritten
    if subprocess.run(['git', 'ls-remote', '--exit-code', '--heads', a.remote, a.branch],
                      capture_output=True).returncode == 0:
        git('fetch', '-q', a.remote, a.branch)
    parent = subprocess.run(['git', 'rev-parse', '--verify', '-q', f'{a.remote}/{a.branch}^{{commit}}'],
                            capture_output=True, text=True).stdout.strip()
    if not parent and not a.license:
        raise SystemExit(f'{a.remote}/{a.branch} does not exist: give --license for a new branch')
    with tempfile.TemporaryDirectory() as work:
        work = Path(work)
        # The parts and the checksum of the whole archive
        parts = []
        with open(archive, 'rb') as f:
            for i in range(100):
                block = f.read(PART_SIZE)
                if not block:
                    break
                part = work / f'{name}.part-{i:02d}'
                part.write_bytes(block)
                parts.append(part)
        digest = sha256(archive)
        sums = work / 'SHA256SUMS'
        sums.write_text(f'{digest}  {name}\n')
        joined = hashlib.sha256()
        for part in parts:
            joined.update(part.read_bytes())
        if joined.hexdigest() != digest:
            raise SystemExit('the parts do not reassemble to the archive')
        # The tree, built in a temporary index
        env = {**os.environ, 'GIT_INDEX_FILE': str(work / 'index')}
        git('read-tree', '--empty', env=env)
        def add(path, as_name):
            blob = git('hash-object', '-w', str(path))
            git('update-index', '--add', '--cacheinfo', f'100644,{blob},{as_name}', env=env)
        for part in parts:
            add(part, part.name)
        add(sums, 'SHA256SUMS')
        add(a.readme.resolve(), 'README.md')
        add(a.notice.resolve(), 'NOTICE.md')
        if parent and not a.license:
            blob = git('rev-parse', f'{parent}:LICENSE')
            git('update-index', '--add', '--cacheinfo', f'100644,{blob},LICENSE', env=env)
        else:
            add(a.license.resolve(), 'LICENSE')
        tree = git('write-tree', env=env)
    commit = git('commit-tree', tree, *(['-p', parent] if parent else []),
                 input=a.message.rstrip() + '\n\n' + CO_AUTHOR + '\n')
    if git('cat-file', '-t', commit) != 'commit':
        raise SystemExit('no commit was made')
    print(f'{a.branch}: {commit} (parent {parent or "none"}, {len(parts)} parts, archive {digest[:16]}...)')
    if a.push:
        if parent and subprocess.run(['git', 'merge-base', '--is-ancestor', parent, commit]).returncode != 0:
            raise SystemExit('not a fast-forward of the fetched head')
        git('push', '-q', a.remote, f'{commit}:refs/heads/{a.branch}')
        git('fetch', '-q', a.remote, a.branch)
        remote = git('rev-parse', f'{a.remote}/{a.branch}')
        if remote != commit:
            raise SystemExit(f'the remote head is {remote}, not {commit}')
        print(f'pushed; {a.remote}/{a.branch} = {remote}')


if __name__ == '__main__':
    main()

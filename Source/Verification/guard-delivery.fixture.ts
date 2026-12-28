// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { delimiter, dirname, join, resolve } from 'node:path';
import type { TestContext } from 'node:test';

export const corpus = resolve(import.meta.dirname, '../../.cratis/ai');
const scripts = join(corpus, 'hooks/scripts');

export type OpenPull = { number: number; branch: string };

/**
 * A repository that uses the corpus, on branch `feature` with one committed source change, beside an `origin` on disk.
 * Its one gate passes while `gate` holds "pass". A stand-in `gh` lists the pull requests in `pulls.json`.
 */
export function deliveryRepository(t: TestContext) {
    const directory = realpathSync(mkdtempSync(join(tmpdir(), 'cratis-delivery-spec-')));
    t.after(() => rmSync(directory, { recursive: true, force: true }));
    const root = join(directory, 'Cratis/Example');
    const bin = join(directory, 'bin');
    const pulls = join(directory, 'pulls.json');
    mkdirSync(bin);
    writeFileSync(join(bin, 'gh'), `#!/usr/bin/env bash\ncat '${pulls}'\n`, { mode: 0o755 });
    const env: NodeJS.ProcessEnv = {
        ...process.env, PATH: `${bin}${delimiter}${process.env.PATH}`, GIT_AUTHOR_NAME: 'spec', GIT_AUTHOR_EMAIL: 'spec@cratis.io',
        GIT_COMMITTER_NAME: 'spec', GIT_COMMITTER_EMAIL: 'spec@cratis.io', GIT_CONFIG_GLOBAL: '/dev/null', CRATIS_HOOKS_ALLOW_UNVERIFIED_PR: '0',
    };
    delete env.CRATIS_HOOKS_GATES;
    delete env.CLAUDE_PROJECT_DIR;

    const git = (...args: string[]) => {
        const result = spawnSync('git', args, { cwd: root, env, encoding: 'utf8' });
        assert.equal(result.status, 0, result.stderr);
        return result.stdout.trim();
    };
    const write = (path: string, content: string) => {
        mkdirSync(dirname(join(root, path)), { recursive: true });
        writeFileSync(join(root, path), content);
    };
    const commit = (path: string, content: string) => {
        write(path, content);
        git('add', '.');
        git('commit', '-q', '-m', `change ${path}`);
    };
    const open = (...open: OpenPull[]) => writeFileSync(pulls, JSON.stringify(open.map(({ number, branch }) => ({
        number, head: { ref: branch, repo: { full_name: 'Cratis/Example' } },
    }))));

    mkdirSync(root, { recursive: true });
    git('init', '-q', '-b', 'main');
    git('init', '-q', '--bare', join(directory, 'origin/Cratis/Example.git'));
    git('remote', 'add', 'origin', join(directory, 'origin/Cratis/Example.git'));
    write('.cratis/ai/quality-gates.project.json', JSON.stringify({ gates: [
        { id: 'go-specs', changed: ['**/*.go'], command: ['grep', '-q', 'pass', 'gate'] },
    ] }));
    commit('gate', 'pass');
    git('push', '-q', '-u', 'origin', 'main');
    git('switch', '-q', '-c', 'feature');
    commit('main.go', 'package main');
    open();

    const verify = (...args: string[]) => spawnSync(process.execPath, [join(scripts, 'cratis-verify-delivery.mjs'), ...args], { cwd: root, env, encoding: 'utf8' });
    const guard = (payload: object, extra: NodeJS.ProcessEnv = {}) => spawnSync('bash', [join(scripts, 'cratis-guard-delivery.sh')], {
        cwd: root, env: { ...env, ...extra }, encoding: 'utf8', input: JSON.stringify({ cwd: root, session_id: 'session', ...payload }),
    });
    const shell = (command: string, payload: object = {}, extra: NodeJS.ProcessEnv = {}) => guard({ tool_name: 'Bash', tool_input: { command }, ...payload }, extra);
    return { directory, root, env, git, write, commit, open, verify, guard, shell };
}

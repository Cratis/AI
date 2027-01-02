// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

/** The delivery verifier runs however a session wraps it; a script that is not a checkout's own verifier is never admitted. */
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { copyFileSync, mkdirSync, mkdtempSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import test from 'node:test';

const scripts = resolve(import.meta.dirname, '../../.cratis/ai/hooks/scripts');
const guard = join(scripts, 'cratis-guard-shell-writes.sh');
const verify = '.cratis/ai/hooks/scripts/cratis-verify-delivery.mjs';
const check = '.cratis/ai/hooks/scripts/cratis-check-pr.mjs';
const BLOCK = 'block';
const ALLOW = 'allow';

function checkout(root: string) {
    mkdirSync(join(root, '.cratis/ai/hooks/scripts'), { recursive: true });
    writeFileSync(join(root, '.cratis/ai.manifest.json'), '{}');
    writeFileSync(join(root, verify), '// a verifier\n');
    writeFileSync(join(root, check), '// a checker\n');
    mkdirSync(join(root, '.ai-work'), { recursive: true });
    writeFileSync(join(root, '.ai-work/body.md'), '## Fixed\n');
    copyFileSync(join(scripts, 'cratis-guard-shell-writes-verify.mjs'), join(root, '.cratis/ai/hooks/scripts/cratis-guard-shell-writes-verify.mjs'));
}

function repositories() {
    const base = realpathSync(mkdtempSync(join(tmpdir(), 'cratis-verify-guard-')));
    const main = join(base, 'main');
    const other = join(base, 'elsewhere');
    const linked = join(base, 'linked');
    mkdirSync(main);
    mkdirSync(other);
    const git = (...args: string[]) => assert.equal(spawnSync('git', ['-C', main, ...args], { encoding: 'utf8' }).status, 0, args.join(' '));
    git('init', '-q');
    git('-c', 'user.email=a@b.c', '-c', 'user.name=n', 'commit', '-q', '--allow-empty', '-m', 'init');
    git('worktree', 'add', '-q', linked, '-b', 'linked');
    checkout(main);
    checkout(linked);
    checkout(other);
    return { base, main, linked, other, dispose: () => rmSync(base, { recursive: true, force: true }) };
}

const verdict = (command: string, cwd: string) => {
    const result = spawnSync('bash', [guard], {
        cwd, encoding: 'utf8', input: JSON.stringify({ cwd, tool_name: 'Bash', tool_input: { command } }),
        env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0', CLAUDE_PROJECT_DIR: cwd },
    });
    assert.ok(result.status === 0 || result.status === 2, `unexpected guard exit ${result.status}: ${result.stderr}`);
    return result.status === 2 ? BLOCK : ALLOW;
};

test('the verifier is admitted however it is wrapped', () => {
    const repo = repositories();
    try {
        const rtk = "export RTK_DB_PATH='/var/folders/x/T/pi-rtk-optimizer/history.db'; ";
        const cases = [
            `node ${verify}`,
            `node ${verify} --base origin/main --directory ${repo.linked}`,
            `${rtk}node ${verify}`,
            `${rtk}node ${verify} --directory '${repo.linked}'`,
            `RTK_DB_PATH=/tmp/h.db node ${verify}`,
            `rtk node ${verify}`,
            `rtk proxy node ${verify}`,
            `timeout 600 node ${verify}`,
            `nice -n 10 node ${verify}`,
            `node ./${verify}`,
            `node ${repo.main}/${verify}`,
            `node ${repo.linked}/${verify}`,
            `cd ${repo.linked} && node ${verify}`,
            `${rtk}cd ${repo.linked} && rtk proxy node ${verify} --base origin/main`,
            `node ${verify} 2>&1 | tail -20`,
            `node ${verify} | tail -n 40`,
            `node ${verify} --directory ${repo.linked} 2>&1 | head -50`,
        ];
        const wrong = cases.filter(command => verdict(command, repo.main) !== ALLOW);
        assert.deepEqual(wrong, [], 'refused');
    } finally { repo.dispose(); }
});

test('the verifier of another repository, and anything chained to it, is not admitted', () => {
    const repo = repositories();
    try {
        const cases = [
            `cd ${repo.other} && node ${verify}`,
            `node ${verify} --unknown`,
            `node ${verify} --base`,
            `node ${verify} --base $B`,
            `node ${verify} --directory \`pwd\``,
            `node ${verify} --directory $(pwd)`,
            `node ${verify} > .mcp.json`,
            `node ${verify} 2>&1 | tee .env`,
            `node ${verify} 2>&1 | sh`,
            `node ${verify}; cp a .mcp.json`,
            `node ${verify} && echo x > .env`,
            `node ${verify} & cp a .mcp.json`,
            `X=1 node ${verify}`,
            `env node ${verify}`,
            `NODE_OPTIONS=--require=x node ${verify}`,
            `export RTK_DB_PATH=/tmp/h.db; cp a .mcp.json; node ${verify}`,
            `export PATH=/tmp; node ${verify}`,
            `cd /nowhere && node ${verify}`,
            `rtk node --eval x ${verify}`,
            `node -r x ${verify}`,
            `node ${verify}x`,
            `node .cratis/ai/hooks/scripts/../scripts/cratis-verify-delivery.mjs`,
            `echo x > ${verify}`,
            `cp x ${verify}`,
            `sed -i s/a/b/ ${verify}`,
        ];
        const wrong = cases.filter(command => verdict(command, repo.main) !== BLOCK);
        assert.deepEqual(wrong, [], 'admitted');
    } finally { repo.dispose(); }
});

test('the pull-request checker is admitted however it is wrapped, with its own options and a body file of the repository', () => {
    const repo = repositories();
    try {
        const rtk = "export RTK_DB_PATH='/var/folders/x/T/pi-rtk-optimizer/history.db'; ";
        const cases = [
            `node ${check}`,
            `node ${check} --body-file .ai-work/body.md --label patch`,
            `node ${check} --strict --pr 12 --repo Cratis/AI`,
            `${rtk}node ${check} --body-file .ai-work/body.md`,
            `${rtk}cd ${repo.linked} && rtk proxy node ${check} --body-file .ai-work/body.md 2>&1 | tail -5`,
            `node ${check} --body-file ${repo.linked}/.ai-work/body.md --add-label minor --remove-label patch`,
            `node ${repo.linked}/${check} --base origin/main`,
        ];
        const wrong = cases.filter(command => verdict(command, repo.main) !== ALLOW);
        assert.deepEqual(wrong, [], 'refused');
    } finally { repo.dispose(); }
});

test('the checker is not admitted by the helper with another option, a body file outside the repository or a secret, or from another repository', () => {
    const repo = repositories();
    try {
        const helper = (command: string) => spawnSync('node', [join(scripts, 'cratis-guard-shell-writes-verify.mjs'), repo.main, command], { encoding: 'utf8' }).status;
        const cases = [
            `node ${check} --unknown x`,
            `node ${check} --body-file`,
            `node ${check} --body-file /etc/passwd`,
            `node ${check} --body-file ${repo.other}/.ai-work/body.md`,
            `node ${check} --body-file .git/config`,
            `node ${check} --body-file .env`,
            `node ${check} --label $L`,
            `node ${check} --strict 2>&1 | tee x`,
            `cd ${repo.other} && node ${check}`,
            `node ${check} > .mcp.json`,
        ];
        assert.deepEqual(cases.filter(command => helper(command) !== 1), [], 'admitted');
        assert.equal(helper(`node ${check} --body-file .ai-work/body.md`), 0);
    } finally { repo.dispose(); }
});

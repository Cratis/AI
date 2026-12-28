// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawn, spawnSync } from 'node:child_process';
import { once } from 'node:events';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import test, { type TestContext } from 'node:test';

const root = resolve(import.meta.dirname, '../..');
const bridge = join(root, '.cratis/ai/harnesses/cursor/hooks.mjs');
const store = 'cratis-guard-store-mutations.sh';
const guards = [store, 'cratis-guard-secrets.sh', 'cratis-guard-delivery.sh', 'cratis-guard-pr-body.sh', 'cratis-guard-shell-writes.sh', 'cratis-guard-writes.sh'];
const replay = 'cratis chronicle observers replay my-observer --yes';

function payload(command = 'git status') {
    return { hook_event_name: 'beforeShellExecution', conversation_id: 'cursor-test', workspace_roots: [root], command, cwd: root, sandbox: false };
}

function fixture(t: TestContext, scripts: Record<string, string> = {}) {
    const directory = mkdtempSync(join(tmpdir(), 'cursor-hooks-'));
    t.after(() => rmSync(directory, { recursive: true, force: true }));
    for (const guard of guards) writeFileSync(join(directory, guard), scripts[guard] ?? 'exit 0');
    return directory;
}

function native(input: unknown) {
    return spawnSync(process.execPath, [bridge], {
        cwd: root, encoding: 'utf8', timeout: 25000, input: typeof input === 'string' ? input : JSON.stringify(input),
        env: { ...process.env, CRATIS_HOOKS_ALLOW_STORE_MUTATIONS: '0', CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
    });
}

async function guarded(input: unknown, options: { scriptsDirectory: string; platform?: string }) {
    const { cursorGuard } = await import(pathToFileURL(bridge).href);
    return cursorGuard(JSON.stringify(input), options);
}

function denied(code: number | null, output: unknown) {
    assert.equal(code, 2);
    const decision = typeof output === 'string' ? JSON.parse(output) : output;
    assert.ok(typeof decision.user_message === 'string' && decision.user_message.trim());
    assert.deepEqual(decision, { permission: 'deny', user_message: decision.user_message, agent_message: decision.user_message });
}

test('native Cursor configuration fails closed and runs from the project root', () => {
    const template = JSON.parse(readFileSync(join(root, '.cratis/ai/harnesses/cursor/hooks.json'), 'utf8'));
    const { command } = template.hooks.beforeShellExecution[0];
    assert.deepEqual(template, { version: 1, hooks: {
        beforeShellExecution: [{ command, timeout: 30, failClosed: true }],
        preToolUse: [{ command, matcher: '^(Write|Delete|MCP:.*)$', timeout: 30, failClosed: true }],
    } });
    const result = spawnSync('bash', ['-c', command], { cwd: root, encoding: 'utf8', timeout: 25000, input: JSON.stringify(payload()) });
    assert.equal(result.status, 0, result.stderr);
    assert.deepEqual(JSON.parse(result.stdout), { permission: 'allow' });
});

test('a Chronicle replay is denied', () => {
    const result = native(payload(replay));
    denied(result.status, result.stdout);
});

function filePayload(tool_name: string, tool_input: object) {
    return { hook_event_name: 'preToolUse', conversation_id: 'cursor-test', workspace_roots: [root], cwd: '', tool_name, tool_input };
}

for (const [tool, key] of [['Write', 'file_path'], ['Delete', 'file_path'], ['Delete', 'path']]) {
    test(`${tool} with ${key} is denied for a protected file and allowed for an ordinary one`, () => {
        const [blocked, allowed] = ['.env', 'Source/notes.txt'].map(name => native(filePayload(tool, { [key]: join(root, name) })));
        denied(blocked.status, blocked.stdout);
        assert.match(blocked.stderr, /cratis-guard-writes/);
        assert.equal(allowed.status, 0, allowed.stderr);
        assert.deepEqual(JSON.parse(allowed.stdout), { permission: 'allow' });
    });
}

const refusedFileCalls = {
    'a Write without a file': filePayload('Write', { content: 'value' }),
    'a Write with a file that is not text': filePayload('Write', { file_path: 42, path: 'notes.txt' }),
    'a Delete that also names a protected file': filePayload('Delete', { file_path: 'notes.txt', path: '.env' }),
    'a Delete of a blank path': filePayload('Delete', { path: ' ' }),
    'a file tool without a name': filePayload('', { file_path: 'notes.txt' }),
    'an event name that is not text': { ...filePayload('Write', { file_path: 'notes.txt' }), hook_event_name: ['preToolUse'] },
};

for (const [name, input] of Object.entries(refusedFileCalls)) {
    test(`${name} is denied`, () => {
        const result = native(input);
        denied(result.status, result.stdout);
    });
}

for (const input of [{ target: 'notes.txt' }, { path: ['notes.txt'] }]) {
    test(`a Delete with the unknown arguments ${JSON.stringify(input)} is allowed with a warning`, () => {
        const result = native(filePayload('Delete', input));
        assert.equal(result.status, 0);
        assert.match(result.stderr, /could not read the file/);
    });
}

test('a relative Write path is checked from the project folder when the cwd is blank', () => {
    const result = native(filePayload('Write', { file_path: '.env' }));
    denied(result.status, result.stdout);
    assert.match(result.stderr, /no usable working directory/);
    assert.match(result.stderr, /cratis-guard-writes/);
});

const unusableDirectories = { blank: '', missing: undefined, deleted: join(root, 'no-such-directory'), relative: 'relative', file: bridge };

for (const [name, cwd] of Object.entries(unusableDirectories)) {
    test(`a ${name} cwd is replaced by the project folder and the command is still checked`, () => {
        const [allowed, blocked] = ['git status', replay].map(command => native({ ...payload(command), cwd }));
        assert.equal(allowed.status, 0, allowed.stderr);
        assert.deepEqual(JSON.parse(allowed.stdout), { permission: 'allow' });
        assert.match(allowed.stderr, /no usable working directory/);
        denied(blocked.status, blocked.stdout);
        assert.match(blocked.stderr, /no usable working directory/);
        assert.match(blocked.stderr, /cratis-guard-store-mutations/);
    });
}

test('the guards receive and run in the project folder when the cwd is blank', async t => {
    const check = `const { cwd } = JSON.parse(require('fs').readFileSync(0, 'utf8')); console.error(JSON.stringify([cwd, process.cwd()]))`;
    const scriptsDirectory = fixture(t, { [store]: `node -e "$(cat <<'CHECK'\n${check}\nCHECK\n)"` });
    const result = await guarded({ ...payload(), cwd: '' }, { scriptsDirectory });
    assert.equal(result.code, 0);
    assert.deepEqual(JSON.parse(result.context[1]), [process.cwd(), process.cwd()]);
});

test('a guard failure still reports the replaced cwd', async t => {
    const result = await guarded({ ...payload(), cwd: '' }, { scriptsDirectory: fixture(t, { [store]: 'exit 1' }) });
    denied(result.code, result.output);
    assert.match(result.context[0], /no usable working directory/);
});

for (const output of ['[]', '42', 'null', '{"decision":true}', '{"hookSpecificOutput":[]}', '{"hookSpecificOutput":{"permissionDecision":"ask"}}']) {
    test(`a guard that exits 0 with the unreadable verdict ${output} blocks the command`, async t => {
        const scriptsDirectory = fixture(t, { [store]: `printf '%s' '${output}'` });
        const result = await guarded(payload(), { scriptsDirectory });
        denied(result.code, result.output);
    });
}

const malformed = {
    'bad JSON': '{',
    'null payload': 'null',
    'another event': { ...payload(), hook_event_name: 'beforeMCPExecution' },
    'missing command': { ...payload(), command: undefined },
    'NUL byte in a command': payload('git status\0'),
};

for (const [name, input] of Object.entries(malformed)) {
    test(`${name} is explicitly denied`, () => {
        const result = native(input);
        denied(result.status, result.stdout);
    });
}

test('stdin that never closes is denied before the native timeout', { timeout: 8000 }, async t => {
    const child = spawn(process.execPath, [bridge], { cwd: root, stdio: 'pipe' });
    t.after(() => { child.kill(); });
    let stdout = '';
    child.stdout.setEncoding('utf8').on('data', chunk => { stdout += chunk; });
    const [code] = await once(child, 'close');
    denied(code, stdout);
});

const failures = {
    'missing guard': undefined,
    'unexpected nonzero exit': 'exit 1',
    'signal': 'kill -TERM $$',
    'malformed guard output': 'printf not-json',
};

for (const [name, script] of Object.entries(failures)) {
    test(`${name} denies a shell command`, async t => {
        const scriptsDirectory = fixture(t, script === undefined ? {} : { [store]: script });
        if (script === undefined) rmSync(join(scriptsDirectory, store));
        const result = await guarded(payload(), { scriptsDirectory });
        denied(result.code, result.output);
    });
}

test('a guard warning is kept out of the hook response', async t => {
    const result = await guarded(payload(), { scriptsDirectory: fixture(t, { [store]: 'printf warning >&2' }) });
    assert.deepEqual(result, { code: 0, output: { permission: 'allow' }, context: ['warning'] });
});

test('Windows sessions are allowed without running the POSIX guards', async t => {
    const result = await guarded(payload(), { scriptsDirectory: fixture(t, { [store]: 'exit 1' }), platform: 'win32' });
    assert.deepEqual([result.code, result.output], [0, { permission: 'allow' }]);
});

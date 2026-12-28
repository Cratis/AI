// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawn, spawnSync } from 'node:child_process';
import { once } from 'node:events';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import test from 'node:test';

const root = resolve(import.meta.dirname, '../..');
const bridge = join(root, '.cratis/ai/harnesses/copilot/hooks.mjs');
const store = 'cratis-guard-store-mutations.sh';
const secrets = 'cratis-guard-secrets.sh';
const pullRequest = 'cratis-guard-pr-body.sh';
const delivery = 'cratis-guard-delivery.sh';
const shellWrites = 'cratis-guard-shell-writes.sh';
const writes = 'cratis-guard-writes.sh';
const replay = 'cratis chronicle observers replay my-observer --yes';

function payload(command = 'git status') {
    return { cwd: root, sessionId: 'copilot-test', toolName: 'bash', toolArgs: { command } };
}

function fixture(scripts: Record<string, string> = {}) {
    const directory = mkdtempSync(join(tmpdir(), 'copilot-hooks-'));
    for (const guard of [store, secrets, delivery, pullRequest, shellWrites, writes]) {
        writeFileSync(join(directory, guard), scripts[guard] ?? 'exit 0', { mode: 0o644 });
    }
    return { directory, cleanup: () => rmSync(directory, { recursive: true, force: true }) };
}

function native(input: unknown) {
    return spawnSync(process.execPath, [bridge], {
        cwd: root, encoding: 'utf8', timeout: 25000, input: typeof input === 'string' ? input : JSON.stringify(input),
        env: { ...process.env, CRATIS_HOOKS_ALLOW_STORE_MUTATIONS: '0', CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
    });
}

async function guarded(input: unknown, options: { scriptsDirectory: string; executable?: string; totalBudgetMs?: number }) {
    const { copilotGuard } = await import(pathToFileURL(bridge).href);
    return copilotGuard(JSON.stringify(input), options);
}

function denied(code: number | null, output: unknown, stderr: string) {
    assert.equal(code, 2, stderr);
    const decision = typeof output === 'string' ? JSON.parse(output) : output;
    assert.ok(decision && typeof decision.permissionDecisionReason === 'string' && decision.permissionDecisionReason.trim());
    assert.deepEqual(decision, { permissionDecision: 'deny', permissionDecisionReason: decision.permissionDecisionReason });
    assert.equal(stderr.trim(), decision.permissionDecisionReason.trim());
    return decision.permissionDecisionReason as string;
}

test('native Copilot configuration registers one pre-tool command and works from a nested cwd', () => {
    const template = JSON.parse(readFileSync(join(root, '.cratis/ai/harnesses/copilot/hooks.json'), 'utf8'));
    const command = template.hooks.preToolUse[0].bash;
    assert.equal(typeof command, 'string');
    assert.deepEqual(template, { version: 1, hooks: { preToolUse: [{ type: 'command', bash: command, timeoutSec: 30 }] } });
    const nested = join(root, 'Source/Verification');
    const result = spawnSync('bash', ['-c', command], {
        cwd: nested, encoding: 'utf8', timeout: 25000, input: JSON.stringify({ ...payload(), cwd: nested }),
    });
    assert.equal(result.status, 0, result.stderr);
    assert.equal(result.stdout, '');
});

const shapes = {
    'CLI object': payload,
    'CLI JSON string': (command: string) => ({ ...payload(command), toolArgs: JSON.stringify({ command }) }),
    'CLI mixed-case tool': (command: string) => ({ ...payload(command), toolName: 'Bash' }),
    'VS Code snake_case': (command: string) => ({ cwd: root, session_id: 'copilot-test', tool_name: 'run_in_terminal', tool_input: { command } }),
    'VS Code mixed-case tool': (command: string) => ({ cwd: root, session_id: 'copilot-test', tool_name: 'RUN_IN_TERMINAL', tool_input: { command } }),
};

for (const [name, makePayload] of Object.entries(shapes)) {
    test(`${name} allows read-only shell input and denies a Chronicle replay`, () => {
        const allowed = native(makePayload('git status'));
        const blocked = native(makePayload(replay));
        assert.deepEqual([allowed.status, blocked.status], [0, 2], `${allowed.stderr}\n${blocked.stderr}`);
        assert.equal(allowed.stdout, '');
        denied(blocked.status, blocked.stdout, blocked.stderr);
    });
}

for (const toolName of ['view', 'read_bash', 'LIST_BASH', 'stop_bash']) {
    test(`${toolName} is allowed without running the guards`, async t => {
        const f = fixture({ [store]: 'exit 1', [writes]: 'exit 1' });
        t.after(f.cleanup);
        const result = await guarded({ toolName, toolArgs: { path: 'fixture.txt' } }, { scriptsDirectory: f.directory });
        assert.equal(result.code, 0, result.reason);
        assert.equal(result.output, undefined);
    });
}

for (const toolName of ['powershell', 'PowerShell', 'pwsh', 'write_bash', 'Write_Bash', 'write_powershell',
    'async_bash', 'new_shell', 'manage_Pwsh', 'open_terminal', 'remote_exec', 'run_command',
    'sh', 'ZSH', 'cmd', 'run_task', 'create_and_run_task', ' bash', 'shell.bash']) {
    test(`${toolName} is explicitly denied`, () => {
        const result = native({ ...payload(), toolName });
        denied(result.status, result.stdout, result.stderr);
    });
}

const patch = (...lines: string[]) => ['*** Begin Patch', ...lines, '*** End Patch', ''].join('\n');
const fileCalls = {
    'create': (path: string) => ({ toolName: 'create', toolArgs: { path, file_text: 'value' } }),
    'edit': (path: string) => ({ toolName: 'edit', toolArgs: { path, old_str: 'old', new_str: 'new' } }),
    'edit with encoded arguments': (path: string) => ({ toolName: 'edit', toolArgs: JSON.stringify({ path, old_str: 'old', new_str: 'new' }) }),
    'apply_patch': (path: string) => ({ toolName: 'apply_patch', toolArgs: patch('*** Add File: ordinary.txt', '+value', `*** Update File: ${path}`, '@@', '-old', '+new') }),
    'apply_patch with an input argument': (path: string) => ({ toolName: 'apply_patch', toolArgs: { input: patch(`*** Delete File: ${path}`) } }),
};

for (const [name, call] of Object.entries(fileCalls)) {
    test(`${name} is denied for a protected file and allowed for an ordinary one`, () => {
        const [relative, absolute, ordinary] = ['.env', join(root, '.env'), 'Source/notes.txt']
            .map(path => native({ cwd: root, sessionId: 'copilot-test', ...call(path) }));
        for (const result of [relative, absolute]) {
            assert.match(denied(result.status, result.stdout, result.stderr), /cratis-guard-writes/);
        }
        assert.equal(ordinary.status, 0, ordinary.stderr);
        assert.equal(ordinary.stdout, '');
    });
}

const unreadableFileCalls = {
    'edit without a path': { toolName: 'edit', toolArgs: { old_str: 'old', new_str: 'new' } },
    'create with a control character in the path': { toolName: 'create', toolArgs: { path: 'notes\n.txt' } },
    'edit with a relative cwd': { cwd: 'relative', toolName: 'edit', toolArgs: { path: 'notes.txt' } },
    'patch without a file header': { toolName: 'apply_patch', toolArgs: patch('+value') },
    'patch without text': { toolName: 'apply_patch', toolArgs: {} },
};

for (const [name, call] of Object.entries(unreadableFileCalls)) {
    test(`${name} is explicitly denied`, () => {
        const result = native({ cwd: root, ...call });
        denied(result.status, result.stdout, result.stderr);
    });
}

test('a write guard that fails denies the edit', async t => {
    const f = fixture({ [writes]: 'exit 1' });
    t.after(f.cleanup);
    const result = await guarded({ cwd: root, ...fileCalls.edit('notes.txt') }, { scriptsDirectory: f.directory });
    denied(result.code, result.output, result.reason ?? '');
});

const malformed = {
    'bad JSON': '{',
    'missing tool': {},
    'non-string tool': { ...payload(), toolName: 42 },
    'bad shell args JSON': { ...payload(), toolArgs: '{' },
    'missing command': { ...payload(), toolArgs: {} },
    'relative cwd': { ...payload(), cwd: 'relative' },
    'file cwd': { ...payload(), cwd: bridge },
    'NUL byte in a command': payload('git status\0'),
    'oversized view input': () => ({ toolName: 'view', toolArgs: { content: 'x'.repeat(16 * 1024 * 1024) } }),
};

for (const [name, input] of Object.entries(malformed)) {
    test(`${name} is explicitly denied`, () => {
        const result = native(typeof input === 'function' ? input() : input);
        denied(result.status, result.stdout, result.stderr);
    });
}

test('stdin that never closes is denied before the native timeout', { timeout: 8000 }, async t => {
    const child = spawn(process.execPath, [bridge], { cwd: root, stdio: 'pipe' });
    t.after(() => { child.kill(); });
    let stdout = '', stderr = '';
    child.stdout.setEncoding('utf8').on('data', chunk => { stdout += chunk; });
    child.stderr.setEncoding('utf8').on('data', chunk => { stderr += chunk; });
    const [code] = await once(child, 'close');
    denied(code, stdout, stderr);
});

const failures = {
    'missing guard': undefined,
    'unexpected nonzero exit': 'exit 1',
    'signal': 'kill -TERM $$',
    'malformed guard output': 'printf not-json',
};

for (const [name, script] of Object.entries(failures)) {
    test(`${name} denies a shell tool call`, async t => {
        const f = fixture(script === undefined ? {} : { [store]: script });
        t.after(f.cleanup);
        if (script === undefined) rmSync(join(f.directory, shellWrites));
        const result = await guarded(payload(), { scriptsDirectory: f.directory });
        denied(result.code, result.output, result.reason ?? '');
    });
}

test('guard warnings leave a shell tool call allowed without protocol output', async t => {
    const f = fixture({ [store]: 'printf "%s\\n" warning >&2' });
    t.after(f.cleanup);
    const result = await guarded(payload(), { scriptsDirectory: f.directory });
    assert.equal(result.code, 0, result.reason);
    assert.equal(result.output, undefined);
    assert.deepEqual(result.context, ['warning']);
});

test('guards share a single time budget', async t => {
    const f = fixture({ [store]: 'sleep 0.7', [secrets]: 'sleep 0.7' });
    t.after(f.cleanup);
    const result = await guarded(payload(), { scriptsDirectory: f.directory, totalBudgetMs: 1200 });
    assert.equal(denied(result.code, result.output, result.reason ?? ''), 'Guard budget exceeded.');
});

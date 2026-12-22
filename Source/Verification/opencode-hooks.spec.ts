// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { cpSync, mkdirSync, mkdtempSync, realpathSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import test, { type TestContext } from 'node:test';

const root = resolve(import.meta.dirname, '../..');
const harness = join(root, '.cratis/ai/harnesses/opencode');
const store = 'cratis-guard-store-mutations.sh';
const guards = [store, 'cratis-guard-secrets.sh', 'cratis-guard-pr-body.sh', 'cratis-guard-shell-writes.sh'];
const replay = 'cratis chronicle observers replay my-observer --yes';

function fixture(t: TestContext, scripts: Record<string, string> = {}) {
    const directory = mkdtempSync(join(tmpdir(), 'opencode-hooks-'));
    t.after(() => rmSync(directory, { recursive: true, force: true }));
    for (const guard of guards) writeFileSync(join(directory, guard), scripts[guard] ?? 'exit 0');
    return directory;
}

async function guarded(args: unknown, options: { scriptsDirectory: string }, directory = root) {
    const { opencodeGuard } = await import(pathToFileURL(join(harness, 'hooks.mjs')).href);
    return opencodeGuard({ sessionID: 'opencode-test', args, directory }, options);
}

async function plugin(path = join(harness, 'plugins/cratis-ai.js'), client: unknown = undefined) {
    const hooks = await (await import(pathToFileURL(path).href)).CratisShellGuards({ client, directory: root });
    return (tool: string, args: unknown) => hooks['tool.execute.before']({ tool, sessionID: 'opencode-test', callID: 'call' }, { args });
}

test('every plugin export is a plugin function, as the OpenCode loader requires', async () => {
    const exports = await import(pathToFileURL(join(harness, 'plugins/cratis-ai.js')).href);
    assert.deepEqual(Object.entries(exports).map(([name, value]) => [name, typeof value]), [['CratisShellGuards', 'function']]);
});

test('the plugin allows read-only shell input and stops a Chronicle replay', async () => {
    const before = await plugin();
    await before('bash', { command: 'git status' });
    await assert.rejects(before('bash', { command: replay }), /cratis chronicle observers replay/);
});

test('other tools run without the shell guards', async () => {
    await (await plugin())('read', { filePath: 'fixture.txt', command: replay });
});

test('a linked plugin finds the corpus, and stops the shell tool when the adapter is missing', async t => {
    const project = realpathSync(mkdtempSync(join(tmpdir(), 'opencode-plugin-')));
    t.after(() => rmSync(project, { recursive: true, force: true }));
    const corpus = join(project, '.cratis/ai');
    for (const path of ['harnesses/opencode', 'hooks/scripts']) cpSync(join(root, '.cratis/ai', path), join(corpus, path), { recursive: true });
    mkdirSync(join(project, '.opencode/plugins'), { recursive: true });
    const link = join(project, '.opencode/plugins/cratis-ai.js');
    symlinkSync('../../.cratis/ai/harnesses/opencode/plugins/cratis-ai.js', link);
    const before = await plugin(link);
    await before('bash', { command: 'git status' });

    // A module that failed to import is not cached, but one that loaded is: remove it before a fresh plugin import.
    const broken = join(project, '.opencode/plugins/broken.js');
    rmSync(join(corpus, 'harnesses/opencode/hooks.mjs'));
    cpSync(join(corpus, 'harnesses/opencode/plugins/cratis-ai.js'), broken);
    await assert.rejects((await plugin(broken))('bash', { command: 'git status' }));
});

const malformed = {
    'missing arguments': undefined,
    'missing command': {},
    'blank command': { command: ' ' },
    'NUL byte in a command': { command: 'git status\0' },
    'non-string workdir': { command: 'git status', workdir: 42 },
    'missing workdir': { command: 'git status', workdir: 'does-not-exist' },
};

for (const [name, args] of Object.entries(malformed)) {
    test(`${name} stops the shell tool`, async t => {
        await assert.rejects(guarded(args, { scriptsDirectory: fixture(t) }), { name: 'Error' });
    });
}

test('guards run in the working directory OpenCode resolves', async t => {
    const scriptsDirectory = fixture(t, { [store]: 'pwd -P >&2' });
    const real = realpathSync(root);
    assert.deepEqual(await guarded({ command: 'git status' }, { scriptsDirectory }), [real]);
    assert.deepEqual(await guarded({ command: 'git status', workdir: 'Source' }, { scriptsDirectory }), [join(real, 'Source')]);
});

const failures = {
    'missing guard': undefined,
    'unexpected nonzero exit': 'exit 1',
    'signal': 'kill -TERM $$',
    'malformed guard output': 'printf not-json',
};

for (const [name, script] of Object.entries(failures)) {
    test(`${name} stops the shell tool`, async t => {
        const scriptsDirectory = fixture(t, script === undefined ? {} : { [store]: script });
        if (script === undefined) rmSync(join(scriptsDirectory, store));
        await assert.rejects(guarded({ command: 'git status' }, { scriptsDirectory }), { name: 'Error' });
    });
}

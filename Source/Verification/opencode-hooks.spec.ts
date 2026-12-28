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
const guards = [store, 'cratis-guard-secrets.sh', 'cratis-guard-delivery.sh', 'cratis-guard-pr-body.sh', 'cratis-guard-shell-writes.sh'];
const replay = 'cratis chronicle observers replay my-observer --yes';
const sessionID = 'opencode-test';
const sessionDirectory = join(root, 'Source');
process.env.CRATIS_HOOKS_ALLOW_PROTECTED_WRITES = '0';
process.env.CRATIS_HOOKS_ALLOW_STORE_MUTATIONS = '0';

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

type BeforeTool = (event: { tool: string; sessionID: string; input: unknown }) => Promise<void>;
const versions = [['V1', 'bash'], ['V2', 'shell']] as const;

async function plugin(version: 'V1' | 'V2', path = join(harness, 'plugins/cratis-ai.js'), getSession = async (request: { sessionID: string }) => {
    assert.equal(request.sessionID, sessionID);
    return { location: { directory: sessionDirectory } };
}) {
    const { default: definition } = await import(pathToFileURL(path).href);
    if (version === 'V1') {
        const hooks = await definition.server({ directory: root });
        return (tool: string, args: unknown) => hooks['tool.execute.before']({ tool, sessionID, callID: 'call' }, { args });
    }
    const hooks: { before?: BeforeTool } = {};
    await definition.setup({
        location: { directory: root },
        session: { get: getSession },
        tool: { hook: (name: string, callback: BeforeTool) => { if (name === 'execute.before') hooks.before = callback; } },
    });
    const before = hooks.before;
    assert.ok(before);
    return (tool: string, input: unknown) => before({ tool, sessionID, input });
}

for (const [version, shell] of versions) {
    test(`${version} allows read-only shell input and denies a Chronicle replay`, async () => {
        const before = await plugin(version);
        await before(shell, { command: 'git status' });
        await assert.rejects(before(shell, { command: replay }));
        await before('read', { filePath: 'fixture.txt', command: replay });
    });

    test(`${version} stops the shell tool when a linked plugin loses its adapter`, async t => {
        const project = realpathSync(mkdtempSync(join(tmpdir(), 'opencode-plugin-')));
        t.after(() => rmSync(project, { recursive: true, force: true }));
        const corpus = join(project, '.cratis/ai');
        for (const path of ['harnesses/opencode', 'hooks/scripts']) cpSync(join(root, '.cratis/ai', path), join(corpus, path), { recursive: true });
        mkdirSync(join(project, '.opencode/plugins'), { recursive: true });
        const link = join(project, '.opencode/plugins/cratis-ai.js');
        symlinkSync('../../.cratis/ai/harnesses/opencode/plugins/cratis-ai.js', link);
        const before = await plugin(version, link);
        await before(shell, { command: 'git status' });

        const broken = join(project, '.opencode/plugins/broken.js');
        rmSync(join(corpus, 'harnesses/opencode/hooks.mjs'));
        cpSync(join(corpus, 'harnesses/opencode/plugins/cratis-ai.js'), broken);
        await assert.rejects((await plugin(version, broken))(shell, { command: 'git status' }));
    });
}

test('V2 resolves a relative workdir from the session subdirectory', async () => {
    await (await plugin('V2'))('shell', { command: 'git status', workdir: 'Verification' });
});

test('V2 accepts an explicit local absolute workdir when session lookup fails', async () => {
    const before = await plugin('V2', undefined, async () => { throw new Error(); });
    await before('shell', { command: 'git status', workdir: `local:${root}` });
    await assert.rejects(before('shell', { command: 'git status' }));
});

for (const workdir of ['gpu:/tmp', 'wrk_example:/tmp', 'file:///tmp', '/no-such-opencode-workdir']) {
    test(`V2 denies workdir ${workdir}`, async () => {
        await assert.rejects((await plugin('V2'))('shell', { command: 'git status', workdir }));
    });
}

for (const [version, pathField, patchTool] of [['V1', 'filePath', 'apply_patch'], ['V2', 'path', 'patch']] as const) {
    for (const tool of ['edit', 'write']) {
        test(`${version} ${tool} guards only valid, unprotected file paths`, async () => {
            const before = await plugin(version);
            const protectedPath = version === 'V1' ? '.cratis/ai.json' : '../.cratis/ai.json';
            await before(tool, { [pathField]: 'notes.txt' });
            for (const path of [undefined, 42, '', 'bad\0path', protectedPath]) {
                await assert.rejects(before(tool, { [pathField]: path }));
            }
        });
    }

    test(`${version} ${patchTool} checks all patch targets before allowing the call`, async () => {
        const before = await plugin(version);
        const protectedPath = version === 'V1' ? '.cratis/ai.json' : '../.cratis/ai.json';
        const patch = (...lines: string[]) => ({ patchText: ['*** Begin Patch', ...lines, '*** End Patch'].join('\n') });
        await before(patchTool, patch('*** Add File: notes.txt', '+note'));
        await assert.rejects(before(patchTool, patch('*** Add File: notes.txt', '+note', `*** Delete File:${protectedPath}`)));
        await assert.rejects(before(patchTool, patch('*** Update File: notes.txt', `*** Move to: ${protectedPath}`)));
        await assert.rejects(before(patchTool, patch('*** Add File: notes.txt', '+note', '*** Delete File:')));
    });
}

test('V2 file edit accepts a local path but denies a path on another machine', async () => {
    const before = await plugin('V2');
    await before('edit', { path: `local:${join(sessionDirectory, 'notes.txt')}` });
    await before('edit', { path: 'docs:notes.md' });
    await assert.rejects(before('edit', { path: 'gpu:/tmp/notes.txt' }));
});

test('V2 patch refuses a file name whose control character the harness parsers treat differently', async () => {
    const before = await plugin('V2');
    await assert.rejects(before('patch', { patchText: '*** Begin Patch\n*** Add File: notes.txt\u0085\n+x\n*** End Patch' }));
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

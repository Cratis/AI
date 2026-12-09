// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

/**
 * The Claude hook wiring must not depend on the scripts' execute bit. An install or checkout can lose it
 * (Cratis/AI#480), and Claude Code treats `Permission denied` as a non-blocking hook error, so a script
 * invoked directly would silently stop guarding. Every wired command therefore runs its script through `bash`.
 */

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { chmodSync, copyFileSync, mkdirSync, mkdtempSync, readFileSync, realpathSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { spawnSync } from 'node:child_process';

const root = resolve(import.meta.dirname, '../..');
const templatePath = join(root, '.cratis/ai/hooks/settings.template.json');

type Hook = { type: string; command: string };
type Entry = { matcher?: string; hooks: Hook[] };

function wiredCommands(): string[] {
    const template = JSON.parse(readFileSync(templatePath, 'utf8')) as { hooks: Record<string, Entry[]> };
    return Object.values(template.hooks).flat().flatMap(entry => entry.hooks.map(hook => hook.command));
}

test('every Claude hook command runs its script through bash', () => {
    const commands = wiredCommands();
    assert.ok(commands.length >= 5, `expected the five wired guards, found ${commands.length}`);
    for (const command of commands) {
        assert.match(command, /^bash "\$CLAUDE_PROJECT_DIR"\/\.cratis\/ai\/hooks\/scripts\/[a-z-]+\.sh( --hook)?$/, command);
    }
});

test('the secrets guard is wired on Bash beside the store-mutation guard', () => {
    const template = JSON.parse(readFileSync(templatePath, 'utf8')) as { hooks: Record<string, Entry[]> };
    const bash = template.hooks.PreToolUse.find(entry => entry.matcher === 'Bash');
    const commands = bash?.hooks.map(hook => hook.command) ?? [];
    assert.ok(commands.some(command => command.endsWith('/cratis-guard-secrets.sh')), 'the secrets guard is wired on Bash');
    assert.ok(commands.some(command => command.endsWith('/cratis-guard-shell-writes.sh')), 'the shell-write guard is wired on Bash');
    assert.ok(commands.some(command => command.endsWith('/cratis-guard-store-mutations.sh')), 'the store-mutation guard stays wired');
});

test('the wired secrets guard still blocks when its script has lost the execute bit', () => {
    const command = wiredCommands().find(candidate => candidate.endsWith('/cratis-guard-secrets.sh'));
    assert.ok(command, 'the secrets guard is wired');
    const project = mkdtempSync(join(tmpdir(), 'hook-wiring-secrets-'));
    try {
        const scripts = join(project, '.cratis/ai/hooks/scripts');
        spawnSync('mkdir', ['-p', scripts]);
        for (const file of ['cratis-guard-secrets.sh', 'hook-lib.sh']) {
            copyFileSync(join(root, '.cratis/ai/hooks/scripts', file), join(scripts, file));
            chmodSync(join(scripts, file), 0o644);
        }
        const run = spawnSync('bash', ['-c', command!], {
            input: JSON.stringify({ session_id: 't', cwd: project, tool_name: 'Bash', tool_input: { command: 'kubectl get secrets -o json' } }),
            cwd: project, encoding: 'utf8',
            env: { ...process.env, CLAUDE_PROJECT_DIR: project, CRATIS_HOOKS_ALLOW_SECRET_READS: '0' },
        });
        assert.equal(run.status, 2, `expected a block (exit 2), got ${run.status}: ${run.stderr}`);
    } finally {
        rmSync(project, { recursive: true, force: true });
    }
});

test('the wired shell-write guard still blocks when all its scripts have lost the execute bit', () => {
    const command = wiredCommands().find(candidate => candidate.endsWith('/cratis-guard-shell-writes.sh'));
    assert.ok(command, 'the shell-write guard is wired');
    const project = mkdtempSync(join(tmpdir(), 'hook-wiring-shell-writes-'));
    try {
        assert.equal(spawnSync('git', ['init', '-q', project]).status, 0);
        const scripts = join(project, '.cratis/ai/hooks/scripts');
        assert.equal(spawnSync('mkdir', ['-p', scripts]).status, 0);
        for (const file of ['cratis-guard-shell-writes.sh', 'cratis-guard-writes.sh', 'hook-lib.sh']) {
            copyFileSync(join(root, '.cratis/ai/hooks/scripts', file), join(scripts, file));
            chmodSync(join(scripts, file), 0o644);
        }
        const run = spawnSync('bash', ['-c', command], {
            input: JSON.stringify({ cwd: project, tool_name: 'Bash', tool_input: { command: 'echo x > .mcp.json' } }),
            cwd: project, encoding: 'utf8',
            env: { ...process.env, CLAUDE_PROJECT_DIR: project, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
        });
        assert.equal(run.status, 2, run.stderr);
        assert.match(run.stderr, /BLOCKED by cratis-guard-shell-writes/);
        assert.match(run.stderr, /protected reference '\.mcp\.json' \(cratis-guard-writes\)/);
    } finally { rmSync(project, { recursive: true, force: true }); }
});

test('a wired guard still blocks when its script has lost the execute bit', () => {
    const command = wiredCommands().find(candidate => candidate.endsWith('/cratis-guard-writes.sh'));
    assert.ok(command, 'the write guard is wired');
    const project = mkdtempSync(join(tmpdir(), 'hook-wiring-'));
    try {
        const scripts = join(project, '.cratis/ai/hooks/scripts');
        spawnSync('mkdir', ['-p', scripts]);
        for (const file of ['cratis-guard-writes.sh', 'hook-lib.sh']) {
            copyFileSync(join(root, '.cratis/ai/hooks/scripts', file), join(scripts, file));
            chmodSync(join(scripts, file), 0o644);
        }
        const payload = JSON.stringify({
            session_id: 't', cwd: project, tool_name: 'Edit',
            tool_input: { file_path: join(project, 'Directory.Packages.props'), new_string: 'x' },
        });
        const run = spawnSync('bash', ['-c', command!], {
            input: payload, cwd: project, encoding: 'utf8',
            env: { ...process.env, CLAUDE_PROJECT_DIR: project },
        });
        assert.equal(run.status, 2, `expected a block (exit 2), got ${run.status}: ${run.stderr}`);
    } finally {
        rmSync(project, { recursive: true, force: true });
    }
});

test('the scanner returns fixed advice only for small regular project sources', t => {
    const dir = realpathSync(mkdtempSync(join(tmpdir(), 'scanner-')));
    t.after(() => rmSync(dir, { recursive: true, force: true }));
    const script = join(root, '.cratis/ai/hooks/scripts/cratis-pattern-scan.sh');
    const scan = (name: string, pad = '') => {
        const input = JSON.stringify({ pad, tool_input: { file_path: join(dir, name) } });
        const result = spawnSync('bash', [script], { input, env: { ...process.env, CLAUDE_PROJECT_DIR: dir }, encoding: 'utf8' });
        assert.equal(result.status, 0);
        return result.stdout;
    };
    for (const name of ['untrusted.cs', 'tls.pem.cs', 'generated.g.cs']) writeFileSync(join(dir, name), 'untrusted.AutoMap ()');
    for (const name of ['untrusted.cs', 'tls.pem.cs']) {
        const advice = scan(name);
        assert.match(advice, /AutoMap/);
        assert.doesNotMatch(advice, /untrusted/);
    }
    symlinkSync('untrusted.cs', join(dir, 'linked.cs'));
    for (const path of ['missing.cs', 'linked.cs', 'generated.g.cs']) assert.equal(scan(path), '');
    assert.equal(scan('untrusted.cs', 'x'.repeat(16385)), '');
    writeFileSync(join(dir, 'untrusted.cs'), '.AutoMap()' + ' '.repeat(65536));
    assert.equal(scan('untrusted.cs'), '');
});

const advisoryFixtures = [
    ['cratis-ieventlog-in-handle', 'Operation.cs', '[Command] void Handle(IEventLog log) {}', 'void Handle(IEventLog log) {}'],
    ['cratis-controller-base', 'Operation.cs', 'using Microsoft.AspNetCore.Mvc;\nclass Demo : ControllerBase {}', 'class Demo : ControllerBase {}'],
    ['cratis-route-on-readmodel', 'Operation.cs', '[ReadModel]\n[Route("demo")]\nrecord Demo;', '[Route("demo")]\nrecord Demo;'],
    ['cratis-primereact-dialog-import', 'Operation.tsx', "import { Dialog } from 'primereact/dialog';", "import { Dialog } from '@cratis/components';"],
    ['cratis-automap-call', 'Operation.cs', 'model.AutoMap();', '[NoAutoMap]\nclass Demo { void Map() { model.AutoMap(); } }'],
];

test('Claude advises on changed patterns without blocking edits', () => {
    const { hooks } = JSON.parse(readFileSync(templatePath, 'utf8')) as { hooks: Record<string, Entry[]> };
    const entry = hooks.PostToolUse?.find(e => e.hooks.some(h => h.command.includes('cratis-pattern-scan.sh')));
    assert.ok(entry?.matcher);
    const matcher = new RegExp(`^(?:${entry.matcher})$`);
    for (const tool of ['Write', 'Edit', 'MultiEdit', 'NotebookEdit']) assert.match(tool, matcher);
    assert.doesNotMatch('Read', matcher);
    const command = entry.hooks.find(h => h.command.includes('cratis-pattern-scan.sh'))!.command;
    const scripts = '.cratis/ai/hooks/scripts';
    const base = join(root, '.ai-work');
    mkdirSync(base, { recursive: true });
    const cwd = mkdtempSync(join(base, 'patterns-'));
    try {
        mkdirSync(join(cwd, scripts), { recursive: true });
        for (const name of ['cratis-pattern-scan.sh', 'cratis-guard-secrets.sh', 'hook-lib.sh']) copyFileSync(join(root, scripts, name), join(cwd, scripts, name));
        for (const [id, file, changed, benign] of advisoryFixtures) for (const content of [changed, benign]) {
            const path = join(cwd, file);
            writeFileSync(path, content + '\n');
            const result = spawnSync('bash', ['-c', command], { cwd, encoding: 'utf8',
                input: JSON.stringify({ cwd, session_id: `${id}-${content === changed}`, tool_name: 'Edit', tool_input: { file_path: path } }),
                env: { ...process.env, CLAUDE_PROJECT_DIR: cwd, TMPDIR: cwd },
            });
            assert.equal(result.status, 0, result.stderr);
            const decision = result.stdout.trim() ? JSON.parse(result.stdout).hookSpecificOutput?.additionalContext : undefined;
            assert.equal(Boolean(decision), content === changed, id);
        }
    } finally { rmSync(cwd, { recursive: true, force: true }); }
});

test('native reviewer allowlists grant only read and search', async () => {
    const { generatePiAgents } = await import('../Harness.Setup/pi-agents.ts');
    const { generateOpenCodeAgents } = await import('../Harness.Setup/opencode-agents.ts');
    const corpus = join(root, '.cratis/ai');
    for (const adapter of generatePiAgents(corpus).filter(a => a.source.endsWith('-reviewer.md'))) {
        assert.match(adapter.content, /^tools: read, grep, find$/m);
    }
    for (const adapter of generateOpenCodeAgents(corpus).filter(a => a.source.endsWith('-reviewer.md'))) {
        assert.deepEqual(adapter.content.split('permission:\n')[1].split('---')[0].trim().split('\n').map(s => s.trim()), ['"*": deny', 'read: allow', 'grep: allow', 'glob: allow']);
    }
});

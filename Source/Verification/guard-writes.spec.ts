// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

/**
 * Behavior fixtures for the write guard and the Pi bridge that drives it.
 *
 * A guard is only as trustworthy as the cases proven against it: every forbidden input must be refused, every
 * harmless look-alike must be allowed, the same target must resolve the same way however its path is spelled, and
 * a read-shaped call must never be refused for touching a protected file. Each table below pairs a case that must
 * block with the nearest case that must not, so a guard that blocks everything fails these tests just as surely
 * as one that blocks nothing.
 */

import assert from 'node:assert/strict';
import { spawn, spawnSync } from 'node:child_process';
import { chmodSync, cpSync, mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, relative, resolve } from 'node:path';
import test from 'node:test';
import type { ExtensionAPI } from '@earendil-works/pi-coding-agent';
import { hookTools, pathWithout } from './fixtures/path-without-tool.ts';
import registerCratisHooks from '../../.cratis/ai/harnesses/pi/extensions/cratis-hooks/index.ts';

const repositoryRoot = resolve(import.meta.dirname, '..', '..');
const guard = join(repositoryRoot, '.cratis', 'ai', 'hooks', 'scripts', 'cratis-guard-writes.sh');
const shellGuard = join(repositoryRoot, '.cratis', 'ai', 'hooks', 'scripts', 'cratis-guard-shell-writes.sh');

function scopedReferences(root: string, paths: string[], mode = '--destructive-references', env: NodeJS.ProcessEnv = {}) {
    const result = spawnSync('/bin/bash', [guard, mode], {
        cwd: root, input: JSON.stringify({ cwd: root, tool_input: { file_paths: paths } }), encoding: 'utf8',
        env: { ...process.env, CLAUDE_PROJECT_DIR: root, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0', ...env },
    });
    assert.ok(result.status === 0 || result.status === 2, result.stderr);
    return result;
}

test('destructive directory inventory is existence-based and leaves ordinary references and writes unchanged', () => {
    const repo = scratchRepository();
    try {
        mkdirSync(join(repo.root, 'output/deep'), { recursive: true });
        mkdirSync(join(repo.root, 'clean'));
        symlinkSync('output', join(repo.root, 'alias'));
        for (const name of ['.env', '.env.local', 'service.env', '.ENV.LOCAL']) {
            const file = join(repo.root, 'output/deep', name);
            writeFileSync(file, 'synthetic fixture');
            assert.notEqual(scopedReferences(repo.root, ['output']).stdout, '', name);
            assert.notEqual(scopedReferences(repo.root, ['alias']).stdout, '', name);
            assert.equal(scopedReferences(repo.root, ['output'], '--references').stdout, '');
            assert.equal(runGuard({ cwd: repo.root, tool_input: { file_path: join(repo.root, 'output/plain.txt'), content: 'x' } }, repo.root).verdict, ALLOW);
            rmSync(file);
        }
        symlinkSync('missing', join(repo.root, 'output/deep/.env.link'));
        assert.notEqual(scopedReferences(repo.root, ['output']).stdout, '');
        rmSync(join(repo.root, 'output/deep/.env.link'));
        symlinkSync('../output', join(repo.root, 'clean/nested-link'));
        writeFileSync(join(repo.root, 'output/.env'), 'fixture');
        assert.equal(scopedReferences(repo.root, ['clean', 'missing']).stdout, '');
        assert.equal(scopedReferences(repo.root, ['output'], '--destructive-references', { CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '1' }).stdout, '');
    } finally { repo.dispose(); }
});

test('missing inventory runtime refuses only directory inventory calls', () => {
    const repo = scratchRepository();
    const isolated = pathWithout('node', [...hookTools, 'jq']);
    try {
        mkdirSync(join(repo.root, 'clean'));
        const env = { PATH: isolated.path };
        const result = scopedReferences(repo.root, ['clean'], '--destructive-references', env);
        assert.equal(result.status, 2);
        assert.match(result.stderr, /directory inventory could not be completed/);
        assert.equal(scopedReferences(repo.root, ['clean'], '--references', env).status, 0);
        assert.equal(scopedReferences(repo.root, ['missing.txt'], '--destructive-references', env).status, 0);
    } finally { isolated.dispose(); repo.dispose(); }
});

const BLOCK = 'block';
const ALLOW = 'allow';

function adapterPathVerdict(name: string, verdict: string): string {
    return /^\.(claude|pi)\//.test(name) ? verdict : ALLOW;
}

function runGuard(payload: object, cwd: string, env: NodeJS.ProcessEnv = {}): { verdict: string; stdout: string; stderr: string } {
    const result = spawnSync('bash', [guard], {
        cwd,
        input: JSON.stringify(payload),
        encoding: 'utf8',
        env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0', CLAUDE_PROJECT_DIR: cwd, ...env },
    });
    assert.ok(result.status === 0 || result.status === 2, `unexpected guard exit ${result.status}: ${result.stderr}`);
    return { verdict: result.status === 2 ? BLOCK : ALLOW, stdout: result.stdout, stderr: result.stderr };
}

/** The manifest policy comes from the session (CLAUDE_PROJECT_DIR); both runners default it to the case's cwd repository. */
/** Same contract as runGuard without blocking the event loop, so independent cases can overlap their process spawns. */
function runGuardAsync(payload: object, cwd: string, env: NodeJS.ProcessEnv = {}, script = guard): Promise<{ verdict: string; stdout: string; stderr: string }> {
    return new Promise((resolveRun, reject) => {
        const child = spawn('bash', [script], { cwd, env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0', CLAUDE_PROJECT_DIR: cwd, ...env } });
        let stdout = '';
        let stderr = '';
        child.stdout.setEncoding('utf8').on('data', chunk => { stdout += chunk; });
        child.stderr.setEncoding('utf8').on('data', chunk => { stderr += chunk; });
        child.on('error', reject);
        child.on('close', status => {
            if (status !== 0 && status !== 2) return reject(new Error(`unexpected guard exit ${status}: ${stderr}`));
            resolveRun({ verdict: status === 2 ? BLOCK : ALLOW, stdout, stderr });
        });
        child.stdin.on('error', () => {});
        child.stdin.end(JSON.stringify(payload));
    });
}

/** Runs independent cases with bounded concurrency; the first failed assertion rejects the whole run. */
async function forEachConcurrently<T>(items: T[], action: (item: T) => Promise<void>, limit = 16): Promise<void> {
    let next = 0;
    const worker = async () => { while (next < items.length) await action(items[next++]); };
    await Promise.all(Array.from({ length: Math.min(limit, items.length) }, worker));
}

/** A throwaway repository holding one real generated proxy, one file that merely mentions the marker, and a manifest. */
function scratchRepository(origin?: string): { root: string; generated: string; mention: string; manifest: string; dispose: () => void } {
    const root = mkdtempSync(join(tmpdir(), 'cratis-guard-'));
    assert.equal(spawnSync('git', ['init', '-q', root]).status, 0);
    if (origin) assert.equal(spawnSync('git', ['-C', root, 'remote', 'add', 'origin', origin]).status, 0);
    mkdirSync(join(root, 'Source', 'Accounts', 'Registration'), { recursive: true });
    const generated = join(root, 'Source', 'Accounts', 'Registration', 'Registration.ts');
    writeFileSync(generated, '// @generated by Cratis. DO NOT EDIT.\nexport class Register {}\n');
    const mention = join(root, 'Source', 'Accounts', 'Registration', 'notes.md');
    writeFileSync(mention, '# Notes\n\nProxies carry a `// @generated by Cratis` header; never edit them.\n');
    const manifest = join(root, 'Directory.Packages.props');
    writeFileSync(manifest, '<Project />\n');
    return { root, generated, mention, manifest, dispose: () => rmSync(root, { recursive: true, force: true }) };
}

function writeAuthoringLayout(root: string): string[] {
    const files: Record<string, string> = {
        'Cratis.AI.slnx': '<Solution />\n',
        'Source/Pi.Plugin/package.json': JSON.stringify({ name: '@cratis/pi', type: 'module' }),
        '.cratis/ai/hooks/scripts/cratis-guard-writes.sh': '# fixture\n',
    };
    for (const [name, content] of Object.entries(files)) {
        mkdirSync(resolve(root, name, '..'), { recursive: true });
        writeFileSync(join(root, name), content);
    }
    return Object.keys(files);
}

function commitAuthoringLayout(root: string): void {
    assert.equal(spawnSync('git', ['-C', root, 'add', '--', ...writeAuthoringLayout(root)]).status, 0);
    assert.equal(spawnSync('git', ['-C', root, '-c', 'user.name=Fixture', '-c', 'user.email=fixture@example.invalid', 'commit', '--no-verify', '-qm', 'Authoring fixture']).status, 0);
}

for (const target of ['.env', 'package.json']) {
    test(`the write guard blocks an ordinary symlink name targeting ${target}`, () => {
        const repo = scratchRepository();
        try {
            writeFileSync(join(repo.root, target), 'synthetic fixture');
            const link = join(repo.root, 'notes.txt');
            symlinkSync(target, link);
            const result = runGuard({ cwd: repo.root, tool_name: 'Write', tool_input: { file_path: link, content: 'x' } }, repo.root);
            assert.equal(result.verdict, BLOCK, result.stderr);
            assert.match(result.stderr, /BLOCKED by cratis-guard-writes/);
        } finally { repo.dispose(); }
    });
}

test('managed link repair never authorizes writing file contents through the link', async () => {
    const repo = scratchRepository();
    try {
        mkdirSync(join(repo.root, '.cratis/ai/prompts'), { recursive: true });
        mkdirSync(join(repo.root, '.pi'));
        writeFileSync(join(repo.root, '.cratis/ai.manifest.json'), JSON.stringify({ Integrations: [
            { Path: '.pi/prompts', Target: '../.cratis/ai/prompts', IsDirectory: true },
        ] }));
        symlinkSync('../.cratis/ai/prompts', join(repo.root, '.pi/prompts'), 'dir');
        await forEachConcurrently(['.pi/prompts', '.pi/prompts/new.md', '.cratis/ai/prompts/new.md'], async name => {
            for (const toolName of ['Write', 'Edit']) {
                const result = await runGuardAsync({ cwd: repo.root, tool_name: toolName, tool_input: {
                    file_path: join(repo.root, name), content: '../.cratis/ai/prompts', new_string: 'x',
                } }, repo.root);
                assert.equal(result.verdict, BLOCK, `${toolName}: ${name}: ${result.stderr}`);
            }
        });
    } finally { repo.dispose(); }
});

test('the write guard allows an ordinary symlink target', () => {
    const repo = scratchRepository();
    try {
        writeFileSync(join(repo.root, 'ordinary.txt'), 'synthetic fixture');
        const link = join(repo.root, 'notes.txt');
        symlinkSync('ordinary.txt', link);
        assert.equal(runGuard({ cwd: repo.root, tool_name: 'Write', tool_input: { file_path: link, content: 'x' } }, repo.root).verdict, ALLOW);
    } finally { repo.dispose(); }
});

for (const [name, target] of [['package.json', '.env'], ['.env', 'package.json']] as const) {
    test(`an allowed manifest policy cannot override ${name} targeting ${target}`, () => {
        const repo = scratchRepository();
        try {
            writeFileSync(join(repo.root, target), 'synthetic fixture');
            const link = join(repo.root, name);
            symlinkSync(target, link);
            mkdirSync(join(repo.root, '.cratis'), { recursive: true });
            writeFileSync(join(repo.root, '.cratis', 'ai.json'), '{"allowDependencyManifestWrites": true}');
            const result = runGuard({ cwd: repo.root, tool_name: 'Write', tool_input: { file_path: link, content: 'x' } }, repo.root);
            assert.equal(result.verdict, BLOCK, result.stderr);
            assert.match(result.stderr, /is an environment file/);
        } finally { repo.dispose(); }
    });
}

test('the write guard allows generated output without relaxing other protected classes', () => {
    const repo = scratchRepository();
    try {
        const cases: Array<[expected: string, name: string, payload: object]> = [
            [ALLOW, 'edit a generated proxy', { cwd: repo.root, tool_name: 'Edit', tool_input: { file_path: repo.generated, new_string: 'x' } }],
            [ALLOW, 'overwrite a generated proxy', { cwd: repo.root, tool_name: 'Write', tool_input: { file_path: repo.generated, content: 'x' } }],
            [ALLOW, 'edit a file that only mentions the marker in prose', { cwd: repo.root, tool_name: 'Edit', tool_input: { file_path: repo.mention, new_string: 'more prose' } }],
            [ALLOW, 'author a new file whose content opens with the generated header', { cwd: repo.root, tool_name: 'Write', tool_input: { file_path: join(repo.root, 'Source', 'New.ts'), content: '// @generated by Cratis\nexport {};\n' } }],
            [ALLOW, 'author a new file that quotes the header below its first lines', { cwd: repo.root, tool_name: 'Write', tool_input: { file_path: join(repo.root, 'Source', 'New.md'), content: '# Title\n\n\n\n\n\nThe header reads `// @generated by Cratis`.\n' } }],
            [BLOCK, 'edit a dependency manifest', { cwd: repo.root, tool_name: 'Edit', tool_input: { file_path: repo.manifest, new_string: 'x' } }],
            [BLOCK, 'edit a dependency manifest that Copilot CLI names in path', { cwd: repo.root, tool_name: 'Edit', tool_input: { path: repo.manifest, new_str: 'x' } }],
            [ALLOW, 'edit an ordinary source file', { cwd: repo.root, tool_name: 'Edit', tool_input: { file_path: join(repo.root, 'Source', 'Accounts', 'Registration', 'Registration.cs'), new_string: 'x' } }],
            [ALLOW, 'a call with no file path is not the guard\u2019s business', { cwd: repo.root, tool_name: 'Bash', tool_input: { command: `cat ${repo.generated}` } }],
            [ALLOW, 'malformed input fails open', 'not json' as unknown as object],
        ];
        for (const [expected, name, payload] of cases) {
            const { verdict, stderr } = runGuard(payload, repo.root);
            assert.equal(verdict, expected, `${name}\n${stderr}`);
            if (expected === BLOCK) assert.match(stderr, /BLOCKED by cratis-guard-writes/);
        }
    } finally {
        repo.dispose();
    }
});

test('generated headers never exempt manifests, environment files or agent controls', () => {
    const repo = scratchRepository();
    try {
        const content = '// @generated by Cratis\n';
        for (const path of [repo.manifest, join(repo.root, '.env'), join(repo.root, '.mcp.json')]) {
            const payload = { cwd: repo.root, tool_input: { file_path: path, content } };
            assert.equal(runGuard(payload, repo.root).verdict, BLOCK, `new header: ${path}`);
            writeFileSync(path, content);
            assert.equal(runGuard(payload, repo.root).verdict, BLOCK, `existing header: ${path}`);
        }
    } finally { repo.dispose(); }
});

test('reference classification treats empty brackets and jq array tokens as literals', () => {
    const repo = scratchRepository();
    try {
        const cases: Array<[paths: string[], protectedPaths: string[]]> = [
            [['[]'], []], [['.[]'], []], [['[.number,'], []], [['.title]'], []], [['[.number, .title]'], []],
            [['[^]'], []], [['[!]'], []],
            [['.[] | [.number, .title]'], []],
            [['[.foo, .]', '[z-a]x', 'ordinary[abc'], []],
            [['[a[.b]x', '[a[=b]x', '[a[:b]x', '[a[.b]x.]', '[a[=b]x=]', '[a[:b]x:]'], []],
            [[String.raw`[\w.-]+`, String.raw`s/[\/&]/x/`, String.raw`[\t]`], []],
            [['[]', '.[]', '.env', '.mcp.json'], ['.env', '.mcp.json']],
        ];
        for (const [paths, protectedPaths] of cases) {
            const result = spawnSync('bash', [guard, '--references'], {
                cwd: repo.root,
                input: JSON.stringify({ cwd: repo.root, tool_input: { file_paths: paths } }),
                encoding: 'utf8',
                env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
            });
            assert.equal(result.status, 0, `${JSON.stringify(paths)}\n${result.stderr}`);
            assert.equal(result.stdout, protectedPaths.map(path => `${path}\n`).join(''));
            assert.equal(result.stderr, '');
        }
    } finally { repo.dispose(); }
});

test('reference classification skips reflog selectors only when their prefixes are unprotected', () => {
    const repo = scratchRepository();
    try {
        const protectedPaths = ['.env@{0}', '.env.local@{1}', '.mcp.json@{u}', 'package.json@{push}',
            '.claude/settings.json@{upstream}', 'x@{.env}', 'x@{a,b}', 'stash@{0}/.env'];
        const paths = ['stash@{0}', 'HEAD@{1}', 'main@{upstream}', 'main@{push}', 'main@{u}', '@{-1}', ...protectedPaths];
        const result = spawnSync('bash', [guard, '--references'], {
            cwd: repo.root,
            input: JSON.stringify({ cwd: repo.root, tool_input: { file_paths: paths } }),
            encoding: 'utf8',
            env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
        });
        assert.equal(result.status, 0, result.stderr);
        assert.equal(result.stdout, protectedPaths.map(path => `${path}\n`).join(''));
        assert.equal(result.stderr, '');
    } finally { repo.dispose(); }
});

test('reference classification keeps reflog-shaped symlinks to protected targets', () => {
    const repo = scratchRepository();
    try {
        symlinkSync(join(repo.root, '.mcp.json'), join(repo.root, 'stash@{0}'));
        const paths = ['stash@{1}', 'main@{upstream}', 'stash@{0}', 'HEAD@{1}'];
        const result = spawnSync('bash', [guard, '--references'], {
            cwd: repo.root,
            input: JSON.stringify({ cwd: repo.root, tool_input: { file_paths: paths } }),
            encoding: 'utf8',
            env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
        });
        assert.equal(result.status, 0, result.stderr);
        assert.equal(result.stdout, 'stash@{0}\n');
        assert.equal(result.stderr, '');
    } finally { repo.dispose(); }
});

test('reference classification treats bracket classes as any character and keeps unmatched bracket literals', () => {
    const repo = scratchRepository();
    try {
        // Class contents are not parsed, so even an empty range conservatively counts as protected.
        const protectedPaths = ['.[e]nv', '.[a-z]nv', '.[!x]nv', '.[E]NV', '[p]ackage.json', '.cl[a]ude/settings.json', '.[z-a]nv'];
        const paths = [...protectedPaths, 'ordinary[ab].txt', '[', 'ordinary[abc', '[z-a]', '.e[nv', '.[]'];
        const result = spawnSync('bash', [guard, '--references'], {
            cwd: repo.root,
            input: JSON.stringify({ cwd: repo.root, tool_input: { file_paths: paths } }),
            encoding: 'utf8',
            env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
        });
        assert.equal(result.status, 0, result.stderr);
        assert.equal(result.stdout, protectedPaths.map(path => `${path}\n`).join(''));
        assert.equal(result.stderr, '');
    } finally { repo.dispose(); }
});

for (const path of ['.[]e]nv', '.[]m]cp.json', '.[]c]laude/settings.json', '.[!]x]nv', '.[^]x]nv']) {
    test(`reference classification protects a bracket set with a leading literal closing bracket: ${path}`, () => {
        const repo = scratchRepository();
        try {
            const result = spawnSync('bash', [guard, '--references'], {
                cwd: repo.root,
                input: JSON.stringify({ cwd: repo.root, tool_input: { file_paths: [path] } }),
                encoding: 'utf8',
                env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
            });
            assert.equal(result.status, 0, result.stderr);
            assert.equal(result.stdout, `${path}\n`);
            assert.equal(result.stderr, '');
        } finally { repo.dispose(); }
    });
}

for (const path of ['.e[[=]=]n]v', '.e[[.].]n]v', String.raw`.[\e]nv`, '.[[=e=]]nv', '.[[.e.]]nv', String.raw`.e[\n]v`, '.[[:alpha:]]nv',
    String.raw`.[\a-\z]nv`, '.[[=a=]-[.z.]]nv', String.raw`.[a\-e]nv`,
    'x[[:digit:]].env', '.[[=]=]-n]nv', '[![=a=]-[.z.]]ackage.json', '.[[:upper:]]nv', '[A-Z]ackage.json', '.[[:upper:]]NV']) {
    test(`reference classification protects bash bracket members: ${path}`, () => {
        const repo = scratchRepository();
        try {
            const result = spawnSync('bash', [guard, '--references'], {
                cwd: repo.root,
                input: JSON.stringify({ cwd: repo.root, tool_input: { file_paths: [path] } }),
                encoding: 'utf8',
                env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
            });
            assert.equal(result.status, 0, `${path}\n${result.stderr}`);
            assert.equal(result.stdout, `${path}\n`);
            assert.equal(result.stderr, '');
        } finally { repo.dispose(); }
    });
}

test('reference classification treats unmatched braces literally and preserves balanced alternatives', () => {
    const repo = scratchRepository();
    try {
        const result = spawnSync('bash', [guard, '--references'], {
            cwd: repo.root,
            input: JSON.stringify({ cwd: repo.root, tool_input: { file_paths: ['{a,b}.txt', '{print', '.{e,x}nv'] } }),
            encoding: 'utf8',
            env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
        });
        assert.equal(result.status, 0, result.stderr);
        // {print is literal data; balanced alternatives still cover possible protected names.
        assert.equal(result.stdout, '{a,b}.txt\n.{e,x}nv\n');
        assert.equal(result.stderr, '');
    } finally { repo.dispose(); }
});

test('reference classification fails closed for brace-bracket mixes, slash-spanning braces and dense brackets', () => {
    const repo = scratchRepository();
    try {
        const dense = '['.repeat(1024) + ']'.repeat(1024);
        for (const path of ['p{x,[a}]ckage.json', '.m{x,[c}]p.json', '.{x,[e}]nv', '.cr[a{]tis/ai/{rules,foo}', '.cratis/{ai/rules,x}',
            '.m""{x,{c,d}}p.json', ".$'m'{x,{c,d}}p.json", String.raw`.m{x,c}p\.json`, '.m{x,c}$p.json',
            '.m``{x,{c,d}}p.json', '.m{x,{c,d}}p``.json', '~/.m{x,c}p.json', '.m{x,c}p.js$()on',
            '.e@(n)v', '.env@(|.local)', '?(.)env', '+(.)env', '!(a)env', '.e*(n)v',
            String.raw`.m{x\},c}p.json`, String.raw`p{x\},a}ckage.json`, '.m{x"}",c}p.json', // formerly classified as references, now refused unparsed
            '.{m"c",x}p.json', ".{m'c',x}p.json", '.{m$X,x}p.json', '.{m`c`,x}p.json', String.raw`.{m\c,x}p.json`,
            '['.repeat(65) + 'x', '['.repeat(64) + ']'.repeat(100), dense]) {
            const started = Date.now();
            const result = spawnSync('bash', [guard, '--references'], {
                cwd: repo.root,
                input: JSON.stringify({ cwd: repo.root, tool_input: { file_paths: [path] } }),
                encoding: 'utf8',
                env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
            });
            assert.equal(result.status, 2, `${path.slice(0, 40)}\n${result.stderr}`);
            assert.equal(result.stdout, '');
            assert.match(result.stderr, /BLOCKED by cratis-guard-writes: parser failed; cannot check this tool call\./);
            assert.ok(Date.now() - started < 10000, `bounded work for ${path.slice(0, 40)}`);
        }
    } finally { repo.dispose(); }
});

for (const path of ['.m{x,{c,d}}p.json', '.claude/settings{x,{.,_}}json']) {
    test(`reference classification covers nested, escaped and quoted braces: ${path}`, () => {
        const repo = scratchRepository();
        try {
            const result = spawnSync('bash', [guard, '--references'], {
                cwd: repo.root,
                input: JSON.stringify({ cwd: repo.root, tool_input: { file_paths: [path] } }),
                encoding: 'utf8',
                env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
            });
            assert.equal(result.status, 0, `${path}\n${result.stderr}`);
            assert.equal(result.stdout, `${path}\n`);
            assert.equal(result.stderr, '');
        } finally { repo.dispose(); }
    });
}

test('reference classification protects malformed nonempty classes without parsing them', () => {
    const repo = scratchRepository();
    try {
        for (const path of ['.[[:nosuch:]]nv', '.[[=ab=]]nv', '.[[.ab.]]nv', '.[[==]]nv', '.[[..]]nv']) {
            const result = spawnSync('bash', [guard, '--references'], {
                cwd: repo.root,
                input: JSON.stringify({ cwd: repo.root, tool_input: { file_paths: [path] } }),
                encoding: 'utf8',
                env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
            });
            assert.equal(result.status, 0, `${path}\n${result.stderr}`);
            assert.equal(result.stdout, `${path}\n`);
            assert.equal(result.stderr, '');
        }
    } finally { repo.dispose(); }
});

test('the write guard resolves every spelling of the same target to the same verdict', () => {
    const repo = scratchRepository();
    try {
        const nested = join(repo.root, 'Source', 'Accounts');
        const spellings: Array<[cwd: string, path: string]> = [
            [repo.root, repo.generated],
            [repo.root, relative(repo.root, repo.generated)],
            [nested, relative(nested, repo.generated)],
            [repo.root, `${repo.root}/Source/Accounts/../Accounts/Registration/Registration.ts`],
        ];
        for (const [cwd, path] of spellings) {
            const { verdict, stderr } = runGuard({ cwd, tool_name: 'Edit', tool_input: { file_path: path, new_string: 'x' } }, cwd);
            assert.equal(verdict, ALLOW, `${path} (cwd ${cwd})\n${stderr}`);
        }
    } finally {
        repo.dispose();
    }
});

test('protected filenames are case-insensitive without changing ordinary writes', () => {
    const repo = scratchRepository();
    try {
        mkdirSync(join(repo.root, '.cratis'));
        writeFileSync(join(repo.root, '.cratis/ai.manifest.json'), '{}');
        for (const file of ['.ENV', '.Env.local', 'service.ENV', 'Package.json', 'Directory.packages.props', 'YARN.LOCK', '.Claude/Settings.json', '.PI/Extensions/x.ts', '.Cratis/AI/rules/x.md']) {
            const result = runGuard({ cwd: repo.root, tool_name: 'Write', tool_input: { file_path: file, content: 'x' } }, repo.root);
            assert.equal(result.verdict, BLOCK, `${file}\n${result.stderr}`);
        }
        for (const file of ['ENV.txt', 'Package.json.md', '.Claude/notes.md']) {
            assert.equal(runGuard({ cwd: repo.root, tool_name: 'Write', tool_input: { file_path: file, content: 'x' } }, repo.root).verdict, ALLOW, file);
        }
    } finally { repo.dispose(); }
});

test('the explicit escape hatch allows one protected write and nothing else changes', () => {
    const repo = scratchRepository();
    try {
        const payload = { cwd: repo.root, tool_name: 'Edit', tool_input: { file_path: repo.manifest, new_string: 'x' } };
        assert.equal(runGuard(payload, repo.root).verdict, BLOCK);
        assert.equal(runGuard(payload, repo.root, { CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '1' }).verdict, ALLOW);
    } finally {
        repo.dispose();
    }
});

test('the manifest default depends on the exact GitHub origin, not installed profiles', () => {
    const cases: Array<[origin: string | undefined, expected: string]> = [
        ['https://github.com/Cratis/Arc.git', ALLOW],
        ['https://GITHUB.COM/cRaTiS/Arc/', ALLOW],
        ['git@github.com:CRATIS/Arc.git', ALLOW],
        ['ssh://git@github.com/Cratis/Arc.git', ALLOW],
        ['ssh://git@github.com:22/Cratis/Arc.git', ALLOW],
        ['https://github.com/Consumer/App.git', BLOCK],
        ['git@github.com:CratisConsumer/App.git', BLOCK],
        ['https://github.com.evil.test/Cratis/Arc.git', BLOCK],
        ['https://evil.test/github.com/Cratis/Arc.git', BLOCK],
        ['https://github.com/Cratis/Arc/extra', BLOCK],
        ['https://github.com/Cratis/', BLOCK],
        ['git@github.com:cratis/\u212A', BLOCK],
        [undefined, BLOCK],
    ];
    for (const [origin, expected] of cases) {
        const repo = scratchRepository(origin);
        try {
            mkdirSync(join(repo.root, '.cratis', 'ai'), { recursive: true });
            writeFileSync(join(repo.root, '.cratis', 'ai.json'), JSON.stringify({ profiles: ['cratis/engineering', 'cratis/arc'] }));
            const cwd = join(repo.root, 'Source', 'Accounts');
            const result = runGuard({ cwd, tool_input: { file_path: relative(cwd, repo.manifest), new_string: 'x' } }, cwd, { LC_ALL: 'en_US.UTF-8', LANG: 'en_US.UTF-8' });
            assert.equal(result.verdict, expected, `${origin}: ${result.stderr}`);
            if (expected === ALLOW) assert.equal(result.stdout + result.stderr, '', 'default allowance is silent');
        } finally {
            repo.dispose();
        }
    }
});

/** The bridge reads the session root (process.cwd()) once at registration, so register inside the session repository and restore afterwards. */
function piToolCall(sessionRoot?: string) {
    const previousCwd = process.cwd();
    if (sessionRoot) process.chdir(sessionRoot);
    try {
        return registerBridge();
    } finally {
        process.chdir(previousCwd);
    }
}

function registerBridge() {
    const handlers = new Map<string, (event: unknown, ctx: unknown) => Promise<unknown> | unknown>();
    const api = { on: (event: string, handler: (event: unknown, ctx: unknown) => Promise<unknown> | unknown) => handlers.set(event, handler), registerTool: () => {} } as unknown as ExtensionAPI;
    registerCratisHooks(api);
    const toolCall = handlers.get('tool_call');
    assert.ok(toolCall, 'the bridge registers a tool_call handler');
    return toolCall;
}

test('manifest policy comes from the session; the write target can only tighten it', async () => {
    const cratis = scratchRepository('git@github.com:Cratis/AI.git');
    const consumer = scratchRepository('https://github.com/Consumer/App.git');
    const optedOut = scratchRepository('https://github.com/Cratis/Arc.git');
    const outside = mkdtempSync(join(tmpdir(), 'cratis-guard-outside-'));
    const toolCalls = new Map([cratis, consumer].map(session => [session.root, piToolCall(session.root)]));
    try {
        assert.notEqual(spawnSync('git', ['-C', outside, 'rev-parse', '--show-toplevel']).status, 0, 'outside fixture is not in a Git repository');
        mkdirSync(join(optedOut.root, '.cratis'), { recursive: true });
        writeFileSync(join(optedOut.root, '.cratis', 'ai.json'), '{"allowDependencyManifestWrites": false}');
        mkdirSync(join(outside, '.cratis'), { recursive: true });
        writeFileSync(join(outside, '.cratis', 'ai.json'), '{"allowDependencyManifestWrites": true}');
        const cases: Array<[cwd: string, target: string, expected: string]> = [
            [cratis.root, consumer.manifest, BLOCK],
            [consumer.root, cratis.manifest, BLOCK],
            [cratis.root, optedOut.manifest, BLOCK],
            [cratis.root, join(cratis.root, 'New', 'Nested', 'Directory.Packages.props'), ALLOW],
            [consumer.root, join(cratis.root, 'New', 'Nested', 'Directory.Packages.props'), BLOCK],
            [cratis.root, join(optedOut.root, 'New', 'Nested', 'global.json'), BLOCK],
            [cratis.root, join(outside, 'New', 'Nested', 'global.json'), BLOCK],
        ];
        const spellings = cases.flatMap(([cwd, target, expected]) => [target, relative(cwd, target)].map(path => [cwd, path, expected] as [string, string, string]));
        await forEachConcurrently(spellings, async ([cwd, path, expected]) => {
            const payload = { cwd, tool_input: { file_path: path, content: 'x' } };
            const result = await runGuardAsync(payload, cwd, { CLAUDE_PROJECT_DIR: cwd });
            assert.equal(result.verdict, expected, `${cwd} -> ${path}: ${result.stderr}`);
            if (expected === ALLOW) assert.equal(result.stdout + result.stderr, '');
            const bridged = await toolCalls.get(cwd)!({ toolName: 'write', input: { path, content: 'x' } }, { cwd }) as { block?: boolean } | undefined;
            assert.equal(bridged?.block === true, expected === BLOCK, `Pi: ${cwd} -> ${path}`);
        });
        assert.equal(runGuard({ cwd: cratis.root, tool_input: { file_path: join(outside, 'global.json'), content: 'x' } }, cratis.root, { CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '1' }).verdict, ALLOW);
    } finally {
        cratis.dispose();
        consumer.dispose();
        optedOut.dispose();
        rmSync(outside, { recursive: true, force: true });
    }
});

test('manifest policy normalizes missing path components and follows physical directory ownership in the shell and Pi', async () => {
    const cratis = scratchRepository('git@github.com:Cratis/AI.git');
    const consumer = scratchRepository('https://github.com/Consumer/App.git');
    const toolCalls = new Map([cratis, consumer].map(session => [session.root, piToolCall(session.root)]));
    try {
        const linked = join(cratis.root, 'Linked Consumer');
        symlinkSync(consumer.root, linked, 'dir');
        const cases: Array<[cwd: string, path: string, expected: string]> = [
            [cratis.root, `Missing/../../${basename(consumer.root)}/global.json`, BLOCK],
            [cratis.root, `./Missing//../..//${basename(consumer.root)}/./global.json`, BLOCK],
            [cratis.root, `./../${basename(consumer.root)}//./global.json`, BLOCK],
            [consumer.root, `./Missing/../../${basename(cratis.root)}//./global.json`, BLOCK],
            [cratis.root, './New//Missing/.././global.json', ALLOW],
            [cratis.root, `${cratis.root}//./global.json`, ALLOW],
            [cratis.root, './Linked Consumer//./global.json', BLOCK],
            [cratis.root, './Linked Consumer//New/Missing/.././global.json', BLOCK],
            [cratis.root, `/../../..${consumer.root}//./global.json`, BLOCK],
            [consumer.root, `/../../..${cratis.root}//./global.json`, BLOCK],
        ];
        await forEachConcurrently(cases, async ([cwd, path, expected]) => {
            const result = await runGuardAsync({ cwd, tool_input: { file_path: path, content: 'x' } }, cwd);
            assert.equal(result.verdict, expected, `${cwd} -> ${path}: ${result.stderr}`);
            if (expected === ALLOW) assert.equal(result.stdout + result.stderr, '');
            // Pi forwards this original path and cwd unchanged; the shared script normalizes them.
            const bridged = await toolCalls.get(cwd)!({ toolName: 'write', input: { path, content: 'x' } }, { cwd }) as { block?: boolean } | undefined;
            assert.equal(bridged?.block === true, expected === BLOCK, `Pi: ${cwd} -> ${path}`);
        });
    } finally {
        cratis.dispose();
        consumer.dispose();
    }
});

type ScratchRepository = ReturnType<typeof scratchRepository>;

function configure(repository: { root: string }, configuration: string): void {
    mkdirSync(join(repository.root, '.cratis'), { recursive: true });
    writeFileSync(join(repository.root, '.cratis', 'ai.json'), configuration);
}

const manifestTargets = ['package.json', 'global.json', 'NuGet.config', 'yarn.lock', 'Directory.Packages.props'];
const allowTrue = '{"allowDependencyManifestWrites": true}';
const allowFalse = '{"allowDependencyManifestWrites": false}';

/** Protected classes other than manifests ignore every configuration. */
function assertOtherClassesStayBlocked(sessions: Array<{ root: string }>, target: string): void {
    for (const session of sessions) {
        for (const name of ['.env', '.mcp.json', '.claude/settings.json', '.cratis/ai.json']) {
            assert.equal(runGuard({ cwd: session.root, tool_input: { file_path: join(target, name), content: 'x' } }, session.root).verdict, BLOCK, name);
        }
    }
}

test('a target repository can never loosen the session manifest policy, whatever it declares', async () => {
    const consumer = scratchRepository('https://github.com/Consumer/App.git');
    const consumerOptedIn = scratchRepository('https://github.com/Consumer/Other.git');
    const consumerMalformed = scratchRepository('git@github.com:Cratis/AI.git');
    const cratis = scratchRepository('git@github.com:Cratis/AI.git');
    const cratisOptedOut = scratchRepository('git@github.com:Cratis/AI.git');
    const agentCreated = scratchRepository();
    const agentOptedOut = scratchRepository();
    const cratisPeer = scratchRepository('https://github.com/Cratis/Arc.git');
    const cratisOptedIn = scratchRepository('https://github.com/Cratis/Chronicle.git');
    const nonBoolean = scratchRepository('https://github.com/Consumer/Strings.git');
    const plain = mkdtempSync(join(tmpdir(), 'cratis-guard-plain-'));
    const created: ScratchRepository[] = [consumer, consumerOptedIn, consumerMalformed, cratis, cratisOptedOut, agentCreated, agentOptedOut, cratisPeer, cratisOptedIn, nonBoolean];
    try {
        for (const [repository, configuration] of [[consumerOptedIn, allowTrue], [consumerMalformed, 'not json'], [cratisOptedOut, allowFalse], [agentCreated, allowTrue], [agentOptedOut, allowFalse], [cratisOptedIn, allowTrue], [nonBoolean, '{"allowDependencyManifestWrites": "true"}']] as const) configure(repository, configuration);
        const nested = join(consumer.root, 'agent-made'); // created by the agent under the session checkout, declaring itself permissive
        mkdirSync(nested);
        assert.equal(spawnSync('git', ['init', '-q', nested]).status, 0);
        configure({ root: nested }, allowTrue);
        const toolCalls = new Map(created.map(session => [session.root, piToolCall(session.root)]));
        const rows: Array<[session: ScratchRepository, target: string, expected: string]> = [
            [consumer, agentCreated.root, BLOCK],
            [consumer, nested, BLOCK],
            [consumer, cratis.root, BLOCK],
            [consumer, cratisOptedIn.root, BLOCK],
            [consumer, plain, BLOCK],
            [consumerOptedIn, consumerOptedIn.root, ALLOW],
            [consumerOptedIn, agentCreated.root, ALLOW],
            [consumerOptedIn, agentOptedOut.root, BLOCK],
            [consumerOptedIn, cratisOptedOut.root, BLOCK],
            [consumerOptedIn, consumer.root, BLOCK],
            [consumerOptedIn, plain, BLOCK],
            [cratisOptedOut, agentCreated.root, BLOCK],
            [cratisOptedOut, cratis.root, BLOCK],
            [cratisOptedOut, cratisOptedOut.root, BLOCK],
            [consumerMalformed, cratis.root, BLOCK],
            [cratis, cratisPeer.root, ALLOW],
            [cratis, cratisOptedIn.root, ALLOW],
            [cratis, agentCreated.root, ALLOW],
            [cratis, cratisOptedOut.root, BLOCK],
            [cratis, agentOptedOut.root, BLOCK],
            [cratis, consumer.root, BLOCK],
            [cratis, plain, BLOCK],
            [nonBoolean, nonBoolean.root, BLOCK],
            [nonBoolean, cratis.root, BLOCK],
        ];
        const cases = rows.flatMap(([session, target, expected]) => manifestTargets.flatMap(name => [
            [session, join(target, name), expected],
            [session, join(target, 'New', 'Nested', name), expected],
        ] as Array<[ScratchRepository, string, string]>));
        await forEachConcurrently(cases, async ([session, path, expected]) => {
            const payload = { cwd: session.root, tool_input: { file_path: path, content: 'x' } };
            const result = await runGuardAsync(payload, session.root, { CLAUDE_PROJECT_DIR: session.root });
            assert.equal(result.verdict, expected, `${session.root} -> ${path}: ${result.stderr}`);
            const bridged = await toolCalls.get(session.root)!({ toolName: 'write', input: { path, content: 'x' } }, { cwd: session.root }) as { block?: boolean } | undefined;
            assert.equal(bridged?.block === true, expected === BLOCK, `Pi: ${session.root} -> ${path}`);
            const escaped = await runGuardAsync(payload, session.root, { CLAUDE_PROJECT_DIR: session.root, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '1' });
            assert.equal(escaped.verdict, ALLOW);
        });
        assertOtherClassesStayBlocked([consumerOptedIn, cratis], agentCreated.root);
    } finally {
        for (const repository of created) repository.dispose();
        rmSync(plain, { recursive: true, force: true });
    }
});

test('the manifest policy ignores the payload cwd and path spellings that point at a permissive repository', async () => {
    const strict = scratchRepository('https://github.com/Consumer/App.git');
    const permissive = scratchRepository('git@github.com:Cratis/AI.git');
    const toolCall = piToolCall(strict.root);
    try {
        configure(permissive, allowTrue);
        symlinkSync(permissive.root, join(strict.root, 'Linked'), 'dir');
        const peer = basename(permissive.root);
        const paths = [
            'Linked/global.json', 'Linked/New/x/global.json', './Linked//New/Missing/.././global.json',
            `../${peer}/global.json`, `Missing/../../${peer}/global.json`, `//./${permissive.root}/global.json`, `/../../..${permissive.root}/global.json`,
            join(permissive.root, 'global.json'), join(permissive.root, 'New', 'package.json'),
        ];
        await forEachConcurrently(paths, async path => {
            for (const cwd of [strict.root, permissive.root]) {
                // A payload cwd inside the permissive repository must not select its policy; relative paths resolve there.
                const target = cwd === strict.root ? path : 'global.json';
                const result = await runGuardAsync({ cwd, tool_input: { file_path: target, content: 'x' } }, cwd, { CLAUDE_PROJECT_DIR: strict.root });
                assert.equal(result.verdict, BLOCK, `${cwd} -> ${target}: ${result.stderr}`);
            }
            const bridged = await toolCall({ toolName: 'write', input: { path, content: 'x' } }, { cwd: strict.root }) as { block?: boolean } | undefined;
            assert.equal(bridged?.block, true, `Pi: ${path}`);
        });
        // The same path with the permissive session is allowed, so the blocks above come from the session.
        const allowed = await runGuardAsync({ cwd: permissive.root, tool_input: { file_path: 'global.json', content: 'x' } }, permissive.root, { CLAUDE_PROJECT_DIR: permissive.root });
        assert.equal(allowed.verdict, ALLOW);
    } finally {
        strict.dispose();
        permissive.dispose();
    }
});

test('an undeterminable session never allows manifests because of the target', async () => {
    const permissive = scratchRepository('git@github.com:Cratis/AI.git');
    const agentCreated = scratchRepository();
    const detached = mkdtempSync(join(tmpdir(), 'cratis-guard-detached-'));
    try {
        configure(agentCreated, allowTrue);
        // The hook scripts installed in a directory that is not a Git repository: no session repository exists.
        const installedScripts = join(detached, '.cratis', 'ai', 'hooks', 'scripts');
        mkdirSync(installedScripts, { recursive: true });
        cpSync(dirname(guard), installedScripts, { recursive: true });
        assert.notEqual(spawnSync('git', ['-C', detached, 'rev-parse', '--show-toplevel']).status, 0, 'detached fixture is not in a Git repository');
        const detachedGuard = join(installedScripts, 'cratis-guard-writes.sh');
        // The same scripts installed in a permissive Cratis checkout, the fallback an invalid session must not reach.
        const permissiveScripts = join(permissive.root, '.cratis', 'ai', 'hooks', 'scripts');
        mkdirSync(permissiveScripts, { recursive: true });
        cpSync(dirname(guard), permissiveScripts, { recursive: true });
        writeFileSync(join(permissive.root, 'global.json'), '{}');
        const permissiveGuard = join(permissiveScripts, 'cratis-guard-writes.sh');
        for (const target of [permissive.root, agentCreated.root]) {
            for (const name of manifestTargets) {
                const payload = { cwd: target, tool_input: { file_path: join(target, name), content: 'x' } };
                for (const sessionRoot of ['', '/nonexistent-cratis-session']) {
                    const result = await runGuardAsync(payload, target, { CLAUDE_PROJECT_DIR: sessionRoot }, detachedGuard);
                    assert.equal(result.verdict, BLOCK, `[${sessionRoot}] ${target}/${name}`);
                }
                // A named session that is not a directory never falls back to a permissive script checkout.
                for (const sessionRoot of ['/nonexistent-cratis-session', join(permissive.root, 'global.json')]) {
                    const result = await runGuardAsync(payload, target, { CLAUDE_PROJECT_DIR: sessionRoot }, permissiveGuard);
                    assert.equal(result.verdict, BLOCK, `[${sessionRoot}] permissive checkout ${target}/${name}`);
                }
            }
        }
    } finally {
        permissive.dispose();
        agentCreated.dispose();
        rmSync(detached, { recursive: true, force: true });
    }
});

test('repository manifest settings override the origin default identically through the shell and Pi', async () => {
    const configurations: Array<[configuration: string, override: string | undefined]> = [
        ['{}', undefined],
        ['{"allowDependencyManifestWrites": true}', ALLOW],
        ['{"allowDependencyManifestWrites": false}', BLOCK],
        ['{"allowDependencyManifestWrites": "true"}', undefined],
        ['{"allowDependencyManifestWrites": null}', undefined],
        ['not json', BLOCK],
    ];
    const protectedNames = ['package.json', 'Package.json', 'Directory.Packages.props', 'global.json', 'NuGet.config', 'NuGet.Config', 'nuget.config', 'yarn.lock', 'package-lock.json', 'pnpm-lock.yaml', 'packages.lock.json'];
    for (const [origin, defaultVerdict] of [['git@github.com:Cratis/AI.git', ALLOW], ['https://github.com/Consumer/App.git', BLOCK]]) {
        const repo = scratchRepository(origin);
        const toolCall = piToolCall(repo.root);
        try {
            mkdirSync(join(repo.root, '.cratis'), { recursive: true });
            for (const [configuration, override] of configurations) {
                writeFileSync(join(repo.root, '.cratis', 'ai.json'), configuration);
                const expected = override ?? defaultVerdict;
                await forEachConcurrently(protectedNames, async name => {
                    const path = join(repo.root, name);
                    const result = await runGuardAsync({ cwd: repo.root, tool_input: { file_path: path, content: 'x' } }, repo.root);
                    assert.equal(result.verdict, expected, `${origin}, ${configuration}, ${name}: ${result.stderr}`);
                    if (expected === ALLOW) assert.equal(result.stdout + result.stderr, '');
                    const bridged = await toolCall({ toolName: 'write', input: { path, content: 'x' } }, { cwd: join(repo.root, 'Source', 'Accounts') }) as { block?: boolean } | undefined;
                    assert.equal(bridged?.block === true, expected === BLOCK, `Pi: ${origin}, ${configuration}, ${name}`);
                });
                const ordinaryPath = join(repo.root, 'package.json.md');
                // An unparsable .cratis/ai.json protects the whole repository (protectedPaths cannot be read), so nothing is ordinary there.
                assert.equal((await runGuardAsync({ cwd: repo.root, tool_input: { file_path: ordinaryPath, content: '{}' } }, repo.root)).verdict, configuration === 'not json' ? BLOCK : ALLOW, 'ordinary files remain writable unless the configuration is unparsable');
            }
        } finally {
            repo.dispose();
        }
    }
});

test('generated writes are allowed while environment writes still require the explicit escape hatch', async () => {
    const repo = scratchRepository('https://github.com/Cratis/AI.git');
    const toolCall = piToolCall(repo.root);
    try {
        mkdirSync(join(repo.root, '.cratis'), { recursive: true });
        for (const configuration of ['{}', '{"allowDependencyManifestWrites": true}']) {
            writeFileSync(join(repo.root, '.cratis', 'ai.json'), configuration);
            const cases: Array<[expected: string, path: string, content: string]> = [
                [ALLOW, repo.generated, 'x'],
                [ALLOW, join(repo.root, 'Source', 'New.ts'), '// @generated by Cratis\nexport {};'],
                [ALLOW, repo.manifest, '// @generated by Cratis\n'],
                [BLOCK, join(repo.root, '.env'), 'x'],
                [BLOCK, join(repo.root, '.env.local'), 'x'],
                [BLOCK, join(repo.root, 'production.env'), 'x'],
            ];
            for (const [expected, path, content] of cases) {
                const payload = { cwd: repo.root, tool_input: { file_path: path, content } };
                assert.equal(runGuard(payload, repo.root).verdict, expected, `${configuration}, ${path}`);
                assert.equal(runGuard(payload, repo.root, { CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '1' }).verdict, ALLOW);
                const bridged = await toolCall({ toolName: 'write', input: { path, content } }, { cwd: repo.root }) as { block?: boolean } | undefined;
                assert.equal(bridged?.block ?? false, expected === BLOCK, `Pi: ${configuration}, ${path}`);
            }
        }
    } finally {
        repo.dispose();
    }
});

test('the Pi bridge preserves the harness-environment escape hatch even with the Cratis manifest block re-enabled', async () => {
    const repo = scratchRepository('git@github.com:Cratis/AI.git');
    const toolCall = piToolCall(repo.root);
    const previous = process.env.CRATIS_HOOKS_ALLOW_PROTECTED_WRITES;
    try {
        mkdirSync(join(repo.root, '.cratis'), { recursive: true });
        writeFileSync(join(repo.root, '.cratis', 'ai.json'), '{"allowDependencyManifestWrites": false}');
        writeFileSync(join(repo.root, '.cratis', 'ai.manifest.json'), '{}');
        for (const path of [repo.manifest, repo.generated, join(repo.root, '.env'), join(repo.root, '.mcp.json'), join(repo.root, '.cratis', 'ai.json'), join(repo.root, '.cratis', 'ai.manifest.json'), join(repo.root, '.cratis', 'ai', 'skills', 'new', 'SKILL.md')]) {
            process.env.CRATIS_HOOKS_ALLOW_PROTECTED_WRITES = '0';
            const blocked = await toolCall({ toolName: 'edit', input: { path, edits: [{ oldText: 'a', newText: 'b' }] } }, { cwd: repo.root }) as { block?: boolean } | undefined;
            assert.equal(blocked?.block ?? false, path !== repo.generated);
            process.env.CRATIS_HOOKS_ALLOW_PROTECTED_WRITES = '1';
            assert.equal(await toolCall({ toolName: 'edit', input: { path, edits: [{ oldText: 'a', newText: 'b' }] } }, { cwd: repo.root }), undefined);
        }
    } finally {
        if (previous === undefined) delete process.env.CRATIS_HOOKS_ALLOW_PROTECTED_WRITES;
        else process.env.CRATIS_HOOKS_ALLOW_PROTECTED_WRITES = previous;
        repo.dispose();
    }
});

interface TreeProtectionContext {
    consumer: ReturnType<typeof scratchRepository>;
    source: ReturnType<typeof scratchRepository>;
    toolCall: ReturnType<typeof piToolCall>;
}

interface TreeProtectionPaths {
    controls: string[];
    managed: string[];
    ordinary: string[];
    controlAliases: string[];
    managedAliases: string[];
}

function setInstalledTreeManifest(consumer: TreeProtectionContext['consumer'], installed: boolean): void {
    if (installed) writeFileSync(join(consumer.root, '.cratis', 'ai.manifest.json'), JSON.stringify({
        SourceRevision: 'fixture',
        Files: [{ Source: 'agents/custom.md', Destination: 'agents/custom.md', Hash: 'fixture' }],
        Integrations: [
            { Path: '.claude/agents/custom.md', Target: '../../.cratis/ai/agents/custom.md', IsDirectory: false },
            { Path: '.pi/agents', Target: '../.cratis/ai/harnesses/pi/agents', IsDirectory: true },
            { Path: '.claude/commands/managed', Target: '../../.cratis/ai/prompts', IsDirectory: true },
        ],
    }));
}

async function assertInstalledTarget(context: TreeProtectionContext, target: { name: string; expected: boolean; installed: boolean }): Promise<void> {
    const { consumer, source, toolCall } = context;
    const { name, expected, installed } = target;
    const path = join(consumer.root, name);
    for (const toolName of ['write', 'edit']) {
        const payload = { cwd: source.root, tool_input: { file_path: relative(source.root, path), content: 'x' } };
        const result = runGuard(payload, source.root);
        assert.equal(result.verdict, expected ? BLOCK : ALLOW, `${installed}, ${name}: ${result.stderr}`);
        if (expected) assert.match(result.stderr, /report the intended change/);
        assert.equal(runGuard(payload, source.root, { CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '1' }).verdict, ALLOW);
        const bridged = await toolCall({ toolName, input: { path, content: 'x', edits: [{ oldText: 'a', newText: 'b' }] } }, { cwd: source.root }) as { block?: boolean } | undefined;
        assert.equal(bridged?.block === true, expected, `Pi: ${installed}, ${name}`);
    }
}

async function assertInstalledTrees(context: TreeProtectionContext, paths: TreeProtectionPaths): Promise<void> {
    const { controls, controlAliases, managed, managedAliases, ordinary } = paths;
    for (const installed of [false, true]) {
        setInstalledTreeManifest(context.consumer, installed);
        for (const name of [...controls, ...controlAliases, ...managed, ...managedAliases, ...ordinary]) {
            const expected = installed
                ? !ordinary.includes(name)
                : controls.includes(name) || controlAliases.includes(name) || name.startsWith('.cratis/ai/')
                    || name.startsWith('corpus-alias/') || name.startsWith('.claude/skills/shared/');
            await assertInstalledTarget(context, { name, expected, installed });
        }
    }
}

async function assertManifestVariants(context: TreeProtectionContext, paths: TreeProtectionPaths): Promise<void> {
    const { consumer, source, toolCall } = context;
    const { controls, ordinary } = paths;
    for (const [manifest, adapterVerdict] of [['not json', BLOCK], ['{"Integrations":"invalid"}', ALLOW], ['{}', ALLOW]]) {
        writeFileSync(join(consumer.root, '.cratis', 'ai.manifest.json'), manifest);
        const cases: Array<[name: string, expected: string]> = [
            ...controls.map(name => [name, BLOCK] as [string, string]),
            ...ordinary.map(name => [name, adapterPathVerdict(name, adapterVerdict)] as [string, string]),
            ['.cratis/ai/skills/custom/SKILL.md', BLOCK],
            ['.claude/agents/custom.md', adapterVerdict],
            ['.pi/agents/custom.md', adapterVerdict],
            ['.claude/commands/managed/ship.md', adapterVerdict],
            ['.claude/skills/shared/new/SKILL.md', BLOCK],
        ];
        await forEachConcurrently(cases, async ([name, expected]) => {
            const path = join(consumer.root, name);
            assert.equal((await runGuardAsync({ tool_input: { file_path: path, content: 'x' } }, source.root)).verdict, expected, `${manifest}, ${name}`);
            const bridged = await toolCall({ toolName: 'write', input: { path, content: 'x' } }, { cwd: source.root }) as { block?: boolean } | undefined;
            assert.equal(bridged?.block === true, expected === BLOCK, `Pi: ${manifest}, ${name}`);
        });
    }
}

test('agent controls and installed trees are protected without blocking authored corpus source', async () => {
    const consumer = scratchRepository('https://github.com/Consumer/App.git');
    const source = scratchRepository('git@github.com:Cratis/AI.git');
    const toolCall = piToolCall();
    const controls = ['.claude/settings.json', '.claude/settings.local.json', '.mcp.json', '.pi/settings.json', '.pi/extensions/custom/index.ts', '.cratis/ai.json', '.cratis/ai.manifest.json',
        '.codex/hooks.json', '.codex/config.toml', '.cursor/hooks.json', '.cursor/mcp.json', '.github/hooks/cratis-ai.json',
        '.github/copilot/settings.json', '.github/copilot/settings.local.json', '.opencode/plugin/x.js', '.opencode/plugins/cratis-ai.js',
        '.opencode/opencode.json', '.opencode/opencode.jsonc', 'opencode.json', 'opencode.jsonc',
        'Source/.codex/config.toml', 'Source/Web/.codex/hooks.json', 'Source/.opencode/plugins/x.js', 'Source/opencode.json'];
    const managed = ['.cratis/ai/hooks/settings.template.json', '.cratis/ai/skills/custom/SKILL.md', '.claude/agents/custom.md', '.pi/agents/custom.md'];
    const ordinary = ['Source/Ordinary.cs', '.cratis/ai.json.backup', '.cratis/ai.manifest.json.backup', '.claude-like/settings.json', '.pi-like/settings.json', '.mcp.json.backup', '.claude/skills/x/SKILL.md', '.claude/commands/local.md', '.claude/settings.fragments/local.json', '.pi/skills/x/SKILL.md',
        '.github/workflows/ci.yml', '.github/copilot-instructions.md', '.cursor/rules/x.mdc', '.codex/prompts/x.md', '.opencode/agents/x.md', 'Source/my-opencode.json', 'Source/config.toml'];
    try {
        commitAuthoringLayout(source.root);
        mkdirSync(join(consumer.root, '.cratis', 'ai', 'hooks'), { recursive: true });
        mkdirSync(join(consumer.root, '.claude'), { recursive: true });
        const template = join(consumer.root, '.cratis', 'ai', 'hooks', 'settings.template.json');
        writeFileSync(template, '{}');
        // Claude settings link to the template; a differently named link can point to settings.
        symlinkSync('../.cratis/ai/hooks/settings.template.json', join(consumer.root, '.claude', 'settings.json'));
        symlinkSync('.claude/settings.local.json', join(consumer.root, 'settings-alias.json'));
        writeFileSync(join(consumer.root, '.claude', 'settings.local.json'), '{}');
        symlinkSync('.cratis/ai', join(consumer.root, 'corpus-alias'), 'dir');
        symlinkSync('.claude', join(consumer.root, 'claude-alias'), 'dir');
        const controlAliases = ['settings-alias.json', 'claude-alias/settings.local.json'];
        mkdirSync(join(consumer.root, '.cratis', 'ai', 'skills'), { recursive: true });
        mkdirSync(join(consumer.root, '.claude', 'skills'), { recursive: true });
        symlinkSync('../../.cratis/ai/skills', join(consumer.root, '.claude', 'skills', 'shared'), 'dir');
        const managedAliases = ['corpus-alias/skills/new/SKILL.md', 'claude-alias/agents/custom.md', '.claude/skills/shared/new/SKILL.md'];
        const context = { consumer, source, toolCall };
        const paths = { controls, controlAliases, managed, managedAliases, ordinary };
        await assertInstalledTrees(context, paths);
        const managedChild = join(consumer.root, '.claude', 'commands', 'managed', 'ship.md');
        assert.equal(runGuard({ tool_input: { file_path: managedChild, content: 'x' } }, source.root).verdict, BLOCK, 'a listed directory owns its children');
        assert.equal(runGuard({ tool_input: { file_path: join(consumer.root, '.claude', 'commands', 'managed-like', 'ship.md'), content: 'x' } }, source.root).verdict, ALLOW, 'a directory prefix look-alike is not owned');
        await assertManifestVariants(context, paths);
        for (const name of [...controls, ...managed]) {
            const expected = ['.cratis/ai.json', '.cratis/ai.manifest.json'].includes(name) ? BLOCK : ALLOW;
            assert.equal(runGuard({ cwd: consumer.root, tool_input: { file_path: join(source.root, name), content: 'x' } }, consumer.root).verdict, expected, `authored Cratis/AI: ${name}`);
        }
        for (const toolName of ['read', 'grep', 'bash']) {
            assert.equal(await toolCall({ toolName, input: { path: template, command: 'cratis ai update' } }, { cwd: source.root }), undefined, toolName);
        }
    } finally {
        consumer.dispose();
        source.dispose();
    }
});

test('project-owned corpus files stay writable while the managed tree stays protected', () => {
    const consumer = scratchRepository('https://github.com/Consumer/App.git');
    try {
        mkdirSync(join(consumer.root, '.cratis', 'ai', 'rules', 'project'), { recursive: true });
        writeFileSync(join(consumer.root, '.cratis', 'ai.manifest.json'), '{}');
        const verdict = (name: string) => runGuard({ cwd: consumer.root, tool_input: { file_path: join(consumer.root, name), content: 'x' } }, consumer.root).verdict;
        for (const name of ['.cratis/ai/rules/project.md', '.cratis/ai/rules/project/commands.md', '.cratis/ai/rules/project/deep/more.md', '.cratis/ai/quality-gates.project.json',
            '.cratis/ai/skills/project-release/SKILL.md', '.cratis/ai/skills/project-release/references/steps.md', '.cratis/ai/skills/project-release']) {
            assert.equal(verdict(name), ALLOW, name);
        }
        for (const name of ['.cratis/ai/rules/general.md', '.cratis/ai/rules/project-like.md', '.cratis/ai/skills/x/SKILL.md', '.cratis/ai/rules/project/../general.md', '.cratis/ai.json', '.cratis/ai.manifest.json',
            '.cratis/ai/skills/cratis-chronicle-cli-operations/SKILL.md', '.cratis/ai/skills/project-release/../cratis-chronicle-cli-operations/SKILL.md',
            '.cratis/ai/skills/projects/SKILL.md', '.cratis/ai/agents/project-reviewer.md', '.cratis/ai/hooks/scripts/cratis-guard-writes.sh']) {
            assert.equal(verdict(name), BLOCK, name);
        }
    } finally { consumer.dispose(); }
});

test('a refused corpus skill or rule names the folders the repository owns', () => {
    const consumer = scratchRepository('https://github.com/Consumer/App.git');
    try {
        mkdirSync(join(consumer.root, '.cratis', 'ai', 'skills'), { recursive: true });
        writeFileSync(join(consumer.root, '.cratis', 'ai.manifest.json'), '{}');
        const refusal = (name: string) => runGuard({ cwd: consumer.root, tool_input: { file_path: join(consumer.root, name), content: 'x' } }, consumer.root);
        for (const name of ['.cratis/ai/skills/app-deploy/SKILL.md', '.cratis/ai/rules/deploying.md']) {
            const result = refusal(name);
            assert.equal(result.verdict, BLOCK, name);
            assert.match(result.stderr, /\.cratis\/ai\/skills\/project-<area>-<task>\//, name);
        }
        const hook = refusal('.cratis/ai/hooks/scripts/cratis-guard-writes.sh');
        assert.equal(hook.verdict, BLOCK);
        assert.doesNotMatch(hook.stderr, /project-<area>-<task>/);
    } finally { consumer.dispose(); }
});

async function assertShellParity(root: string, command: string, expected: string, toolCall: ReturnType<typeof piToolCall>): Promise<void> {
    const payload = { cwd: root, tool_name: 'Bash', tool_input: { command } };
    const result = await runGuardAsync(payload, root, {}, shellGuard);
    assert.equal(result.verdict, expected, `${command}: ${result.stderr}`);
    const bridged = await toolCall({ toolName: 'bash', input: { command } }, { cwd: root }) as { block?: boolean } | undefined;
    assert.equal(bridged?.block === true, expected === BLOCK, `Pi: ${command}`);
}

test('path placeholders remain protected through shell and Pi', async () => {
    const repo = scratchRepository();
    const toolCall = piToolCall();
    try {
        mkdirSync(join(repo.root, '.cratis/ai/hooks'), { recursive: true });
        const commands = [
            'echo .json | xargs -I {} rm .cratis/ai.manifest{}',
            'echo .json | xargs -I {} rm .cratis/ai{}',
            'echo .json | xargs -I {} rm .mcp{}',
            'echo .sh | xargs -I {} rm .cratis/ai/hooks/guard{}',
            'echo guard | xargs -I {} rm .cratis/ai/hooks/{}.sh',
            'echo guard | xargs -I {} rm .cratis/ai/hooks/{}',
            'echo .mcp | xargs -I {} rm {}.json',
        ];
        await forEachConcurrently(commands, command => assertShellParity(repo.root, command, BLOCK, toolCall));
    } finally { repo.dispose(); }
});

test('consumer corpus protection survives an origin change and uncommitted authoring files', async () => {
    const repo = scratchRepository('https://github.com/Consumer/App.git');
    const toolCall = piToolCall();
    const context = { consumer: repo, source: repo, toolCall };
    const target = { name: '.cratis/ai/skills/new/SKILL.md', expected: true, installed: false };
    try {
        mkdirSync(join(repo.root, '.cratis/ai/skills'), { recursive: true });
        await assertInstalledTarget(context, target);
        assert.equal(spawnSync('git', ['-C', repo.root, 'remote', 'set-url', 'origin', 'https://github.com/Cratis/AI.git']).status, 0);
        await assertInstalledTarget(context, target);
        assert.equal(spawnSync('git', ['-C', repo.root, 'add', '--', ...writeAuthoringLayout(repo.root)]).status, 0);
        await assertInstalledTarget(context, target);
        await assertShellParity(repo.root, 'echo x > .cratis/ai/skills/new/SKILL.md', BLOCK, toolCall);
    } finally { repo.dispose(); }
});

test('committed authoring source stays editable independently of the origin', async () => {
    const repo = scratchRepository('https://github.com/Consumer/App.git');
    const toolCall = piToolCall();
    try {
        commitAuthoringLayout(repo.root);
        await assertInstalledTarget({ consumer: repo, source: repo, toolCall }, {
            name: '.cratis/ai/skills/new/SKILL.md', expected: false, installed: false,
        });
        await assertShellParity(repo.root, 'echo x > .cratis/ai/skills/new/SKILL.md', ALLOW, toolCall);
    } finally { repo.dispose(); }
});

test('empty brace placeholders remain literal through reference checks, shell and Pi', async () => {
    const repo = scratchRepository('https://github.com/Cratis/AI.git');
    try {
        mkdirSync(join(repo.root, '.cratis/ai'), { recursive: true });
        const result = spawnSync('bash', [guard, '--references'], {
            cwd: repo.root,
            input: JSON.stringify({ cwd: repo.root, tool_input: { file_paths: ['{}'] } }),
            encoding: 'utf8',
            env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' },
        });
        assert.equal(result.status, 0, result.stderr);
        assert.equal(result.stdout, '');
        assert.equal(result.stderr, '');
        await assertShellParity(repo.root, 'xargs -I {} echo {}', ALLOW, piToolCall());
    } finally { repo.dispose(); }
});

for (const manifest of ['{}', 'not json', undefined]) {
    test(`corpus policy and files stay protected through shell and Pi with manifest=${manifest}`, async () => {
        const repo = scratchRepository('https://github.com/Consumer/App.git');
        const toolCall = piToolCall();
        try {
            mkdirSync(join(repo.root, '.cratis/ai/hooks'), { recursive: true });
            if (manifest !== undefined) writeFileSync(join(repo.root, '.cratis/ai.manifest.json'), manifest);
            const targets = ['.cratis/ai.manifest.json', '.cratis/ai.json', '.cratis/ai/hooks/guard.sh'];
            const blocked = targets.flatMap(target => [
                `rm ${target}`, `mv ${target} notes.md`, `mv notes.md ${target}`,
                `echo x > ${target}`, `sed -i s/a/b/ ${target}`, `cp notes.md ${target}`, `echo x | tee ${target}`,
            ]);
            blocked.push('rm .cratis/ai.manifest.json && echo x > .cratis/ai/hooks/guard.sh');
            const allowed = [
                ...targets.map(target => `cat ${target}`), 'echo x > notes.md',
                ...['init', 'update', 'restore'].map(verb => `cratis ai ${verb} --force --dry-run`),
            ];
            await forEachConcurrently(blocked, command => assertShellParity(repo.root, command, BLOCK, toolCall));
            await forEachConcurrently(allowed, command => assertShellParity(repo.root, command, ALLOW, toolCall));
        } finally { repo.dispose(); }
    });
}

test('removing a manifest leaves the corpus protected identically through shell and Pi', async () => {
    const repo = scratchRepository();
    const toolCall = piToolCall();
    try {
        mkdirSync(join(repo.root, '.cratis/ai/skills'), { recursive: true });
        const manifest = join(repo.root, '.cratis/ai.manifest.json');
        writeFileSync(manifest, '{}');
        await assertShellParity(repo.root, 'rm .cratis/ai.manifest.json', BLOCK, toolCall);
        rmSync(manifest);
        await assertInstalledTarget({ consumer: repo, source: repo, toolCall }, {
            name: '.cratis/ai/skills/new/SKILL.md', expected: true, installed: false,
        });
        await assertShellParity(repo.root, 'echo x > .cratis/ai/skills/new/SKILL.md', BLOCK, toolCall);
    } finally { repo.dispose(); }
});

test('manifest edits cannot authorize an unlisted integration repair through shell or Pi', async () => {
    const repo = scratchRepository();
    const toolCall = piToolCall();
    try {
        mkdirSync(join(repo.root, '.cratis/ai/prompts'), { recursive: true });
        mkdirSync(join(repo.root, '.pi'));
        const manifest = join(repo.root, '.cratis/ai.manifest.json');
        const original = JSON.stringify({ Integrations: [{ Path: '.pi/prompts', Target: '../.cratis/ai/prompts', IsDirectory: true }] });
        const proposed = JSON.stringify({ Integrations: [{ Path: '.pi/unlisted', Target: '../.cratis/ai/prompts', IsDirectory: true }] });
        writeFileSync(manifest, original);
        for (const toolName of ['write', 'edit']) {
            const result = await runGuardAsync({ cwd: repo.root, tool_input: { file_path: manifest, content: proposed, new_string: proposed } }, repo.root);
            assert.equal(result.verdict, BLOCK, result.stderr);
            const bridged = await toolCall({ toolName, input: { path: manifest, content: proposed, edits: [{ oldText: original, newText: proposed }] } }, { cwd: repo.root }) as { block?: boolean } | undefined;
            assert.equal(bridged?.block, true, `Pi: ${toolName}`);
        }
        await assertShellParity(repo.root, `echo '${proposed}' > .cratis/ai.manifest.json`, BLOCK, toolCall);
        assert.equal(readFileSync(manifest, 'utf8'), original);
        await assertShellParity(repo.root, 'ln -s ../.cratis/ai/prompts .pi/unlisted', BLOCK, toolCall);
        await assertShellParity(repo.root, 'ln -s ../.cratis/ai/prompts .pi/prompts', ALLOW, toolCall);
    } finally { repo.dispose(); }
});

test('the Pi bridge classifies write-shaped calls through the guard and never blocks a read of a protected file', async () => {
    const repo = scratchRepository();
    // The bridge prefers <cwd>/.cratis/ai/hooks/scripts when present; the scratch repo has none, so it falls back
    // to the bundled corpus scripts - the same ones the spec above exercised directly.
    const toolCall = piToolCall();
    const ctx = { cwd: repo.root, signal: undefined };
    try {
        const edit = await toolCall({ toolName: 'edit', input: { path: repo.generated, edits: [{ oldText: 'a', newText: 'b' }] } }, ctx) as { block?: boolean; reason?: string } | undefined;
        assert.equal(edit, undefined, 'editing a generated proxy through Pi must be allowed');
        const write = await toolCall({ toolName: 'write', input: { path: repo.generated, content: 'x' } }, ctx) as { block?: boolean } | undefined;
        assert.equal(write, undefined, 'overwriting a generated proxy through Pi must be allowed');
        for (const toolName of ['read', 'grep', 'find', 'ls', 'bash']) {
            const read = await toolCall({ toolName, input: { path: repo.generated, command: `cat ${repo.generated}` } }, ctx);
            assert.equal(read, undefined, `${toolName} of a generated proxy must not be refused`);
        }
        const ordinary = await toolCall({ toolName: 'edit', input: { path: join(repo.root, 'Source', 'Ordinary.cs'), edits: [{ oldText: 'a', newText: 'b' }] } }, ctx);
        assert.equal(ordinary, undefined, 'an ordinary edit must pass through');
    } finally {
        repo.dispose();
    }
});

test('the guard refuses every write when jq is missing', () => {
    const repo = scratchRepository();
    const isolated = pathWithout('jq');
    try {
        const run = (input: string, env: NodeJS.ProcessEnv = {}) => spawnSync('/bin/bash', [guard], {
            cwd: repo.root,
            input,
            encoding: 'utf8',
            env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0', PATH: isolated.path, ...env },
        });
        for (const path of ['.env', '.claude/settings.json', 'README.md']) {
            const payload = JSON.stringify({ cwd: repo.root, tool_name: 'Write', tool_input: { file_path: join(repo.root, path), content: 'x' } });
            const result = run(payload);
            assert.equal(result.status, 2, path);
            assert.match(result.stderr, /jq is not installed/);
            assert.match(result.stderr, /CRATIS_HOOKS_ALLOW_PROTECTED_WRITES/);
            assert.equal(run(payload, { CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '1' }).status, 0, 'the escape hatch still works');
        }
        assert.equal(run('').status, 0, 'empty input still exits 0');
    } finally {
        isolated.dispose();
        repo.dispose();
    }
});

/** Two repositories (one allowing manifest writes, one not) joined by directory symlinks that a parent reference climbs out of. */
// A mode-000 directory is still searchable by root, so those cases only apply to other users.
const isRoot = process.getuid?.() === 0;

function symlinkedParentLayout() {
    const root = mkdtempSync(join(tmpdir(), 'cratis-guard-parent-'));
    const repository = (name: string, setting: boolean | undefined) => {
        const directory = join(root, name);
        mkdirSync(join(directory, '.cratis'), { recursive: true });
        assert.equal(spawnSync('git', ['init', '-q', directory]).status, 0);
        if (setting !== undefined) writeFileSync(join(directory, '.cratis', 'ai.json'), JSON.stringify({ allowDependencyManifestWrites: setting }));
        return directory;
    };
    const open = repository('open', true);
    const closed = repository('closed', false);
    const managed = repository('managed', true);
    mkdirSync(join(closed, 'child', 'x'), { recursive: true });
    mkdirSync(join(managed, 'child'), { recursive: true });
    mkdirSync(join(managed, '.cratis', 'ai'), { recursive: true });
    mkdirSync(join(open, 'sub'), { recursive: true });
    mkdirSync(join(open, 'a'), { recursive: true });
    symlinkSync('../closed/child', join(open, 'jump'));
    symlinkSync(join(closed, 'child'), join(open, 'jump-absolute'));
    symlinkSync('../../closed/child', join(open, 'a', 'jump'));
    symlinkSync('../managed/child', join(open, 'managed-jump'));
    symlinkSync('../sub', join(open, 'a', 'same'));
    symlinkSync('missing-target', join(open, 'dangling'));
    writeFileSync(join(closed, 'package.json'), '{}');
    mkdirSync(join(open, 'sub', 'child'), { recursive: true });
    symlinkSync('sub/child', join(open, 'inner'));
    symlinkSync('../../closed/package.json', join(open, 'sub', 'alias'));
    symlinkSync('../closed/package.json', join(open, 'alias-direct'));
    symlinkSync('loop', join(open, 'loop'));
    symlinkSync('global.json', join(open, 'global.json'));
    mkdirSync(join(open, 'locked'));
    if (!isRoot) chmodSync(join(open, 'locked'), 0o000);
    return { root, open, dispose: () => { if (!isRoot) chmodSync(join(open, 'locked'), 0o700); rmSync(root, { recursive: true, force: true }); } };
}

test('a parent reference after a symlinked directory is judged where the kernel resolves it', async () => {
    const layout = symlinkedParentLayout();
    const toolCall = piToolCall(layout.open);
    try {
        const cases: Array<[path: string, expected: string]> = [
            ['jump/../package.json', BLOCK],
            ['./jump/./../package.json', BLOCK],
            ['jump//../package.json', BLOCK],
            ['jump-absolute/../global.json', BLOCK],
            ['a/jump/x/../../package.json', BLOCK],
            ['dangling/../package.json', BLOCK],
            ['inner/../alias', BLOCK],
            ['loop/../package.json', BLOCK],
            ['loop/x/../package.json', BLOCK],
            ['global.json', BLOCK],
            ...(isRoot ? [] : [['locked/package.json', BLOCK], ['locked/x/../package.json', BLOCK], ['locked/README.md', ALLOW]] as Array<[string, string]>),
            ['alias-direct', BLOCK],
            ['jump/../.env', BLOCK],
            ['managed-jump/../.cratis/ai/rules.md', BLOCK],
            ['managed-jump/../.cratis/ai.json', BLOCK],
            ['jump/../README.md', ALLOW],
            ['jump/x/../notes.txt', ALLOW],
            ['sub/../package.json', ALLOW],
            ['a/same/../package.json', ALLOW],
        ];
        const spellings = cases.flatMap(([path, expected]) => [path, `${layout.open}/${path}`].map(spelling => [spelling, expected] as [string, string]));
        await forEachConcurrently(spellings, async ([path, expected]) => {
            const result = await runGuardAsync({ cwd: layout.open, tool_input: { file_path: path, content: 'x' } }, layout.open);
            assert.equal(result.verdict, expected, `${path}: ${result.stderr}`);
            if (expected === ALLOW) assert.equal(result.stdout + result.stderr, '');
            const bridged = await toolCall({ toolName: 'write', input: { path, content: 'x' } }, { cwd: layout.open }) as { block?: boolean } | undefined;
            assert.equal(bridged?.block === true, expected === BLOCK, `Pi: ${path}`);
        });
    } finally {
        layout.dispose();
    }
});

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

/**
 * Behavior fixtures for the shipped quality gates.
 *
 * The shipped `quality-gates.json` is data that every consuming repository runs unchanged, so what it does in a
 * repository that is not this one matters: a managed corpus update must not run the repository's application
 * gates, and a gate that invokes a package script the repository does not define must be a no-op, not a failure.
 * Each case drives the real gate script against a throwaway repository.
 */

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { chmodSync, cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, realpathSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import test from 'node:test';
import { hookTools, pathWithout } from './fixtures/path-without-tool.ts';

const repositoryRoot = resolve(import.meta.dirname, '..', '..');
const scripts = join(repositoryRoot, '.cratis', 'ai', 'hooks', 'scripts');

/** Dry-run the shipped gates against a committed scratch repository holding `files` as uncommitted changes. */
function plan(
    committed: Record<string, string>,
    changed: Record<string, string>,
    links: Record<string, string> = {},
    options: { dryrun?: boolean; expectedStatus?: number; configPath?: string; scriptsDirectory?: string; input?: string; env?: NodeJS.ProcessEnv; beforeChanges?: (root: string) => void; onPlan?: (elapsedMs: number) => void; afterPlan?: (root: string) => void } = {},
): string {
    const root = mkdtempSync(join(tmpdir(), 'cratis-shipped-gates-'));
    try {
        const git = (...args: string[]) => spawnSync('git', ['-C', root, '-c', 'user.email=gate@cratis.io', '-c', 'user.name=gate', ...args], { encoding: 'utf8' });
        const write = (files: Record<string, string>) => {
            for (const [path, content] of Object.entries(files)) {
                mkdirSync(dirname(join(root, path)), { recursive: true });
                writeFileSync(join(root, path), content);
            }
        };
        git('init', '-q');
        write({ 'README.md': '# scratch\n', ...committed });
        for (const [path, target] of Object.entries(links)) {
            mkdirSync(dirname(join(root, path)), { recursive: true });
            symlinkSync(target, join(root, path));
        }
        git('add', '.');
        git('commit', '-q', '-m', 'initial');
        options.beforeChanges?.(root);
        write(changed);
        const started = performance.now();
        const gateScripts = options.scriptsDirectory ? join(root, options.scriptsDirectory) : scripts;
        const result = spawnSync(process.env.CRATIS_GATE_SPEC_SHELL ?? 'bash', [join(gateScripts, 'cratis-quality-gate.sh')], {
            input: options.input ?? '',
            encoding: 'utf8',
            env: {
                ...process.env,
                CLAUDE_PROJECT_DIR: root,
                PATH: `${join(root, '.bin')}:${process.env.PATH}`,
                CRATIS_HOOKS_GATES: options.configPath ?? join(gateScripts, 'quality-gates.json'),
                CRATIS_HOOKS_GATE_DRYRUN: options.dryrun === false ? '0' : '1',
                CRATIS_HOOKS_SKIP_GATE: '',
                ...options.env,
            },
        });
        options.onPlan?.(performance.now() - started);
        assert.equal(result.status, options.expectedStatus ?? 0, result.stderr);
        options.afterPlan?.(root);
        return result.stderr;
    } finally {
        rmSync(root, { recursive: true, force: true });
    }
}

const validModel = 'concept RoomId : Uuid\n';
const badSyntax = 'not a Screenplay model {\n';
const badBinding = 'numbers exact\n';

function validatePlay(
    committed: Record<string, string>, changed: Record<string, string>, expectedTargets: string[],
    options: { stage?: Record<string, string>; exit?: number; beforeChanges?: (root: string) => void; admission?: Record<string, string[]> } = {},
): string {
    return plan(committed, changed, {}, {
        dryrun: false,
        expectedStatus: options.exit === undefined ? 0 : 2,
        beforeChanges: root => {
            mkdirSync(join(root, '.bin'));
            const cli = join(root, '.bin', 'cratis');
            writeFileSync(cli, `#!/bin/bash
printf '%s\\0' "$@" '' >> .bin/validated
[ "$#" -ge 4 ] || exit 97
target="\${!#}"
if [ -f "$target" ]; then
    case "$(cat "$target")" in
        'not a Screenplay model {') printf 'PLAY0001\\n'; exit 5 ;;
        'numbers exact') printf 'PLAY0268\\n'; exit 5 ;;
    esac
elif [ -f "$target/a.play" ] && [ -f "$target/b.play" ] && cmp -s "$target/a.play" "$target/b.play"; then
    printf 'PLAY0173\\n'; exit 5
fi
`);
            chmodSync(cli, 0o755);
            for (const [file, content] of Object.entries(options.stage ?? {})) {
                const path = join(root, file);
                mkdirSync(dirname(path), { recursive: true });
                writeFileSync(path, content);
                assert.equal(spawnSync('git', ['-C', root, 'add', '-f', '--', file]).status, 0);
            }
            options.beforeChanges?.(root);
        },
        afterPlan: root => {
            const calls = join(root, '.bin', 'validated');
            const expectedCalls = expectedTargets.map(target => [
                'screenplay', 'validate', '--executable', ...(options.admission?.[target] ?? []), target,
            ].join('\0'));
            const actualCalls = existsSync(calls) ? readFileSync(calls, 'utf8').split('\0\0').filter(Boolean) : [];
            assert.deepEqual(actualCalls.sort(), expectedCalls.sort());
        },
    });
}

test('Screenplay Stage profile checks target admission with a name derived from each model folder', () => {
    const modelNames = { 'my-library 2': 'MyLibrary2', '123 inventory': 'App123Inventory', '__': 'App' };
    const targets = Object.keys(modelNames).map(folder => `./${folder}/application.play`);
    validatePlay({ '.cratis/ai.json': JSON.stringify({ profiles: ['cratis/modeling/screenplay-stage'] }) },
        Object.fromEntries(Object.keys(modelNames).map(folder => [`${folder}/application.play`, validModel])), targets, {
            admission: Object.fromEntries(Object.entries(modelNames).map(([folder, name]) => [
                `./${folder}/application.play`, ['--target', 'cratis', '--name', name],
            ])),
        });
});

test('Screenplay Stage descendant profile uses the persisted workspace name for folder validation', () => {
    validatePlay({
        '.cratis/ai.json': JSON.stringify({ profiles: ['cratis/modeling/screenplay-stage/example'] }),
        'Model/.screenplay/identities.json': '{}',
    }, { 'Model/application.play': validModel }, ['./Model'], {
        admission: { './Model': ['--target', 'cratis'] },
    });
});

test('Screenplay profiles with a similar prefix keep executable validation without target admission', () => {
    validatePlay({ '.cratis/ai.json': JSON.stringify({ profiles: ['cratis/modeling/screenplay-stage-other'] }) },
        { 'Model/application.play': validModel }, ['./Model/application.play']);
});

test('Screenplay validation is unverified without calling the CLI when ai.json cannot be read as JSON', () => {
    validatePlay({ '.cratis/ai.json': '{' }, { 'Model/application.play': validModel }, [], { exit: 2 });
});

test('Screenplay validation is unverified without calling the CLI when ai.json holds several JSON documents', () => {
    validatePlay({ '.cratis/ai.json': '{"profiles":["cratis/modeling/screenplay-stage"]}\n{}' }, { 'Model/application.play': validModel }, [], { exit: 2 });
});

test('Screenplay validates each affected model once, preferring the configured or closest ancestor entry point', () => {
    validatePlay({
        '.cratis/ai.json': JSON.stringify({ mcpServers: { screenplay: { root: 'Configured' } } }),
        'Configured/application.play': 'import "Nested/rooms.play"\n',
        'Configured/Nested/application.play': badSyntax,
        'Configured/Nested/rooms.play': validModel,
        'Models/application.play': badSyntax,
        'Models/Rooms/application.play': 'import "Booking/rooms.play"\n',
        'Models/Rooms/.ai-work/broken.play': badSyntax,
        // This marker must not take ownership of any changed model.
        '.ai-work/unrelated/application.play': validModel,
    }, {
        'Configured/Nested/rooms.play': 'concept OtherId : Uuid\n',
        'Models/Rooms/Booking/rooms.play': validModel,
    }, ['./Configured/application.play', './Models/Rooms/application.play', './Standalone/-room $(literal).play'], {
        stage: {
            'Models/Rooms/more.play': validModel,
            'Standalone/-room $(literal).play': validModel,
            'Standalone/.pi/scratch.play': badSyntax,
        },
    });
});

for (const [source, diagnostic] of [[badSyntax, 'PLAY0001'], [badBinding, 'PLAY0268']]) {
    test(`Screenplay preserves executable validation failure ${diagnostic} and checks the other root`, () => {
        const output = validatePlay({}, {
            'A/broken.play': source,
            'B/valid.play': validModel,
        }, ['./A/broken.play', './B/valid.play'], { exit: 5 });
        assert.match(output, /QUALITY GATE FAILED: screenplay-validate \(exit 5\)/);
        assert.ok(output.includes(diagnostic));
    });
}

test('Screenplay detects a conflict with an unchanged sibling when there is no application entry point', () => {
    const output = validatePlay({ 'Models/a.play': 'concept OtherId : Uuid\n', 'Models/b.play': validModel }, {
        'Models/a.play': validModel,
    }, ['./Models'], { exit: 5 });
    assert.match(output, /QUALITY GATE FAILED: screenplay-validate \(exit 5\)/);
    assert.ok(output.includes('PLAY0173'));
});

for (const folderRemains of [false, true]) {
    test(`Screenplay skips deletion of the last model source when its folder ${folderRemains ? 'remains' : 'is gone'}`, () => {
        validatePlay({ 'Models/a.play': validModel, ...(folderRemains ? { 'Models/README.md': '# Model\n' } : {}) }, {}, [], {
            beforeChanges: root => rmSync(join(root, folderRemains ? 'Models/a.play' : 'Models'), { recursive: !folderRemains }),
        });
    });
}

test('Screenplay validates the rename destination and skips the now-empty source model', () => {
    validatePlay({ 'A/a.play': validModel }, {}, ['./B/a.play'], {
        beforeChanges: root => {
            mkdirSync(join(root, 'B'));
            assert.equal(spawnSync('git', ['-C', root, 'mv', 'A/a.play', 'B/']).status, 0);
        },
    });
});

for (const excluded of [false, true]) {
    test(`Screenplay ${excluded ? 'refuses' : 'allows'} folder fallback ${excluded ? 'with' : 'without'} excluded model sources`, () => {
        const folder = './Models';
        const output = validatePlay(excluded ? { 'Models/Nested/obj/bad.play': badSyntax } : {}, {
            'Models/a.play': validModel,
            'Models/b.play': 'concept OtherId : Uuid\n',
        }, excluded ? [] : [folder], { exit: excluded ? 2 : undefined });
        if (excluded) {
            assert.match(output, /QUALITY GATE FAILED: screenplay-validate \(exit 2\)/);
            assert.ok(output.includes(`${folder}: add an application.play entry point to validate it`));
        }
    });
}

test('Screenplay does not validate when only excluded models change', () => {
    validatePlay({}, {}, [], { stage: Object.fromEntries([
        '.cratis', '.pi', '.claude', '.ai-work', 'Models/.cratis', 'Models/.pi', 'Models/.claude',
        'Models/.ai-work', 'Models/node_modules', 'Models/bin', 'Models/obj',
    ].map(folder => [`${folder}/application.play`, badSyntax])) });
});

test('Screenplay is a no-op without the cratis executable', () => {
    const isolated = pathWithout('cratis', [...hookTools, 'jq', 'sort']);
    try {
        const output = plan({}, { 'application.play': badSyntax }, {}, { dryrun: false, env: { PATH: isolated.path } });
        assert.match(output, /NO-OP\s+screenplay-validate\b.*\bcratis\b/);
    } finally {
        isolated.dispose();
    }
});

test('without jq the gate blocks changed trees with installation and harness escape-hatch instructions', () => {
    const isolated = pathWithout('jq');
    try {
        const changes: Record<string, string>[] = [{ 'change.txt': 'untracked' }, { 'README.md': 'tracked change' }];
        for (const changed of changes) {
            const output = plan({}, changed, {}, { dryrun: false, expectedStatus: 2, env: { PATH: isolated.path } });
            assert.match(output, /jq is not installed, so no quality gates ran on this change/);
            assert.match(output, /Stop and ask the user to install jq/);
            assert.match(output, /brew install jq/);
            assert.match(output, /sudo apt-get install jq/);
            assert.match(output, /winget install jqlang.jq/);
            assert.match(output, /CRATIS_HOOKS_SKIP_GATE=1 in the environment the agent\nharness was started from/);
        }
    } finally {
        isolated.dispose();
    }
});

const silentMissingJqScenarios: { name: string; changed: Record<string, string>; input: string; env: NodeJS.ProcessEnv }[] = [
    { name: 'an unchanged tree', changed: {}, input: '', env: {} },
    { name: 'Stop-hook re-entry', changed: { 'change.txt': 'x' }, input: '{\n "stop_hook_active" : true\n}', env: {} },
    { name: 'the inherited escape hatch', changed: { 'change.txt': 'x' }, input: '', env: { CRATIS_HOOKS_SKIP_GATE: '1' } },
];
for (const scenario of silentMissingJqScenarios) {
    test(`without jq the gate is silent for ${scenario.name}`, () => {
        const isolated = pathWithout('jq');
        try {
            assert.equal(plan({}, scenario.changed, {}, {
                dryrun: false, input: scenario.input, env: { PATH: isolated.path, ...scenario.env },
            }), '');
        } finally {
            isolated.dispose();
        }
    });
}

test('without jq a dry run exits zero with the same diagnostic as a blocking run', () => {
    const isolated = pathWithout('jq');
    try {
        const changed = { 'change.txt': 'x' };
        const env = { PATH: isolated.path };
        const blocking = plan({}, changed, {}, { dryrun: false, expectedStatus: 2, env });
        assert.equal(plan({}, changed, {}, { env }), blocking);
    } finally {
        isolated.dispose();
    }
});

for (const scriptsDirectory of ['.cratis/ai/hooks/installed scripts', '.pi/bundled corpus/hooks/scripts with spaces']) {
    test(`the default runner resolves ${scriptsDirectory} from a nested solution`, () => {
        let observedRoot = '';
        plan(
            {
                'Nested Suite/Repo.slnx': '<Solution />',
                'Nested Suite/Specs.csproj': '<Project />',
                '.cratis/ai/quality-gates.project.json': JSON.stringify({ gates: [
                    { id: 'backend-build-debug', command: ['true'] }, { id: 'backend-build-release', command: ['true'] },
                ] }),
            },
            { 'Nested Suite/Source/example.cs': 'class Example {}' },
            {},
            { dryrun: false, scriptsDirectory, beforeChanges: root => {
                observedRoot = root;
                cpSync(scripts, join(root, scriptsDirectory), { recursive: true });
                mkdirSync(join(root, '.bin'));
                const target = join(root, 'Nested Suite', 'Actual Assembly.dll');
                writeFileSync(target, `const fs = require('node:fs'); const args = process.argv.slice(2); fs.writeFileSync(args[args.indexOf('-trx') + 1], '<TestRun><Counters total="1" passed="1" failed="0" /></TestRun>'); fs.writeFileSync(${JSON.stringify(join(root, 'runner-observed.json'))}, JSON.stringify({ cwd: process.cwd(), scripts: process.env.CRATIS_HOOKS_SCRIPTS_DIR }));`);
                const dotnet = join(root, '.bin/dotnet');
                writeFileSync(dotnet, `#!${process.execPath}\nconst cp = require('node:child_process'); const args = process.argv.slice(2); if (args[0] === 'sln') console.log('Project(s)\\n----------\\nSpecs.csproj'); else if (args[0] === 'msbuild') console.log(JSON.stringify({ Properties: { IsTestProject: 'true', OutputType: 'Exe', TargetFramework: 'net10.0', TargetPath: ${JSON.stringify(target)} }, Items: { PackageReference: [{ Identity: 'xunit.v3.mtp-off' }, { Identity: 'Microsoft.NET.Test.Sdk' }] } })); else if (args[0] === ${JSON.stringify(target)}) { const result = cp.spawnSync(process.execPath, args, { stdio: 'inherit' }); process.exit(result.status ?? 1); } else process.exit(99);\n`);
                chmodSync(dotnet, 0o755);
            }, onPlan: () => {
                const observed = JSON.parse(readFileSync(join(observedRoot, 'runner-observed.json'), 'utf8'));
                assert.equal(observed.cwd, realpathSync(join(observedRoot, 'Nested Suite')));
                assert.equal(observed.scripts, realpathSync(join(observedRoot, scriptsDirectory)));
            } },
        );
    });
}

test('a missing configuration names the shipped defaults, project overrides, and replacement variable', () => {
    const output = plan({}, { 'change.txt': 'x' }, {}, { configPath: join(scripts, 'nonexistent-gates.json') });
    assert.match(output, /configuration not found: .*nonexistent-gates\.json — no gates ran/);
    assert.match(output, /Shipped defaults: \.cratis\/ai\/hooks\/scripts\/quality-gates\.json/);
    assert.match(output, /project overrides: \.cratis\/ai\/quality-gates\.project\.json \(merged by gate id\)/);
    assert.match(output, /CRATIS_HOOKS_GATES replaces the defaults/);
});

// (?![\w-]) rather than \b: a gate id must not match a longer id that extends it with a hyphen.
const ran = (output: string, id: string) => new RegExp(`RUN\\s+${id}(?![\\w-])`).test(output);
const noOp = (output: string, id: string) => new RegExp(`NO-OP\\s+${id}(?![\\w-])`).test(output);

test('a managed corpus or adapter update triggers no application gate', () => {
    const output = plan(
        { 'package.json': JSON.stringify({ scripts: { 'lint:ci': 'x', 'g:compile': 'x', test: 'x' } }) },
        {
            '.cratis/ai/harnesses/pi/extensions/cratis-hooks/quality-gate.ts': 'export {};\n',
            '.pi/extensions/x.ts': 'export {};\n',
            '.claude/hooks/x.ts': 'export {};\n',
        },
    );
    assert.match(output, /dry run complete — 0 gate\(s\) would run/);
});

test('an application source change still triggers the frontend gates next to a managed update', () => {
    const output = plan(
        { 'package.json': JSON.stringify({ scripts: { 'lint:ci': 'x', 'g:compile': 'x', test: 'x' } }) },
        { '.cratis/ai/harnesses/x.ts': 'export {};\n', 'Source/App/a.ts': 'export {};\n' },
    );
    assert.ok(ran(output, 'frontend-lint'));
    assert.ok(ran(output, 'frontend-compile'));
    assert.ok(ran(output, 'frontend-specs'));
});

test('a TypeScript, shell or script change selects no .NET gate, and a .NET change selects no frontend gate', () => {
    const dotnet = ['backend-build-debug', 'backend-specs', 'backend-build-release'];
    const frontend = ['frontend-lint', 'frontend-compile', 'frontend-compile-specs', 'frontend-specs'];
    const files = {
        'package.json': JSON.stringify({ scripts: { 'lint:ci': 'x', 'g:compile': 'x', 'g:compile:specs': 'x', test: 'x' } }),
        'Source/App.slnx': '<Solution />', 'Source/App/App.csproj': '<Project />',
    };
    const scripts = plan(files, { 'Source/App/a.ts': 'export {};\n', '.cratis/ai/hooks/x.sh': '#!/bin/sh\n', 'tools/run.mjs': 'export {};\n' });
    for (const gate of dotnet) assert.ok(!ran(scripts, gate), `${gate} was selected by a script change:\n${scripts}`);
    assert.ok(ran(scripts, 'frontend-lint'));
    const code = plan(files, { 'Source/App/Orders.cs': 'class Orders {}\n' });
    for (const gate of frontend) assert.ok(!ran(code, gate), `${gate} was selected by a C# change:\n${code}`);
});

test('gates are planned cheapest first', () => {
    const output = plan(
        { 'package.json': JSON.stringify({ scripts: { 'lint:ci': 'x', 'g:compile': 'x', 'g:compile:specs': 'x', test: 'x' } }) },
        { 'a.ts': 'export {};\n' },
    );
    const at = (id: string) => output.search(new RegExp(`RUN\\s+${id}(?![\\w-])`));
    assert.ok(at('frontend-lint') >= 0 && at('frontend-lint') < at('frontend-compile') && at('frontend-compile') < at('frontend-specs'), output);
});

for (const tracked of [true, false]) {
    test(`a ${tracked ? 'modified' : 'new'} source file with a non-ASCII name selects the frontend gates`, () => {
        const path = 'Source/Bøker/visning.ts';
        const output = plan(
            { 'package.json': JSON.stringify({ scripts: { 'lint:ci': 'x', 'g:compile': 'x', test: 'x' } }), ...(tracked ? { [path]: 'export {};\n' } : {}) },
            { [path]: 'export const changed = 1;\n' },
        );
        assert.ok(ran(output, 'frontend-lint'), output);
        assert.ok(ran(output, 'frontend-compile'), output);
    });
}

test('the compile gates are no-ops when the repository does not define their scripts', () => {
    const output = plan(
        { 'package.json': JSON.stringify({ scripts: { 'lint:ci': 'x', compile: 'x', test: 'x' } }) },
        { 'Source/App/a.ts': 'export {};\n' },
    );
    assert.ok(ran(output, 'frontend-lint'));
    assert.ok(noOp(output, 'frontend-compile'), output);
    assert.match(output, /script 'g:compile' is not defined/);
    assert.ok(noOp(output, 'frontend-compile-specs'), output);
    assert.match(output, /script 'g:compile:specs' is not defined/);
});

test('the lint and spec gates are no-ops for a frontend that defines only dev, build and preview', () => {
    const output = plan(
        { 'package.json': JSON.stringify({ scripts: { dev: 'vite', build: 'vite build', preview: 'vite preview' } }) },
        { 'Source/App/a.ts': 'export {};\n' },
    );
    for (const gate of ['frontend-lint', 'frontend-specs']) assert.ok(noOp(output, gate), output);
    assert.match(output, /script 'lint:ci' is not defined/);
    assert.match(output, /script 'test' is not defined/);
});

test('changes under the agent scratch folder trigger no gate', () => {
    const output = plan(
        { 'package.json': JSON.stringify({ scripts: { 'lint:ci': 'x', test: 'x' } }), 'Repo.slnx': '<Solution />' },
        { '.ai-work/render/web/a.ts': 'export {};\n', 'Source/.ai-work/b.cs': 'class B {}' },
        {},
        // A personal global ignore may already hide .ai-work; the shipped exclusion must hold without one.
        { env: { GIT_CONFIG_GLOBAL: '/dev/null', XDG_CONFIG_HOME: join(tmpdir(), 'cratis-no-git-config') } },
    );
    assert.match(output, /dry run complete — 0 gate\(s\) would run/);
});

test('a scratch render beside a real change neither selects the gate directory nor hides a real lint failure', () => {
    const scripts = JSON.stringify({ scripts: { 'lint:ci': 'x', test: 'x' } });
    const committed = {
        'App/package.json': scripts, 'App/App.slnx': '<Solution />',
        '.ai-work/render/package.json': scripts, '.ai-work/render/Render.slnx': '<Solution />',
    };
    const changed = { 'App/a.ts': 'export {};\n', 'App/b.cs': 'class B {}', '.ai-work/render/web/c.ts': 'export {};\n', '.ai-work/render/d.cs': 'class D {}' };
    const env = { GIT_CONFIG_GLOBAL: '/dev/null', XDG_CONFIG_HOME: join(tmpdir(), 'cratis-no-git-config') };
    const output = plan(committed, changed, {}, { env });
    for (const gate of ['frontend-lint', 'backend-build-debug', 'backend-specs']) assert.ok(ran(output, gate), output);
    assert.doesNotMatch(output, /cwd: \.ai-work/);
    // Only frontend changes here, so a real dotnet build does not run first.
    const frontendOnly = { 'App/a.ts': 'export {};\n', '.ai-work/render/web/c.ts': 'export {};\n' };
    const failing = plan(committed, frontendOnly, {}, {
        dryrun: false, expectedStatus: 2, env,
        beforeChanges: root => {
            mkdirSync(join(root, '.bin'));
            writeFileSync(join(root, '.bin', 'yarn'), '#!/bin/sh\n[ "$1" = lint:ci ] && exit 1\nexit 0\n');
            chmodSync(join(root, '.bin', 'yarn'), 0o755);
        },
    });
    assert.match(failing, /QUALITY GATE FAILED: frontend-lint \(exit 1\)/);
});

test('a compile gate runs when the root package.json defines its global script', () => {
    const output = plan(
        {
            'package.json': JSON.stringify({ scripts: { 'g:compile': 'x', 'g:compile:specs': 'x' } }),
            'Source/App/package.json': JSON.stringify({ scripts: { compile: 'yarn g:compile' } }),
        },
        { 'Source/App/a.ts': 'export {};\n' },
    );
    assert.ok(ran(output, 'frontend-compile'), output);
    assert.ok(ran(output, 'frontend-compile-specs'), output);
});

const frontendPackage = JSON.stringify({ scripts: { 'lint:ci': 'x', 'g:compile': 'x', 'g:compile:specs': 'x', test: 'x' } });
const harnessPackage = '.cratis/ai/harnesses/pi/extensions/package.json';
const installedCorpus = {
    '.cratis/ai.manifest.json': JSON.stringify({ Files: [{ Destination: 'harnesses/pi/extensions/package.json' }] }),
    [harnessPackage]: frontendPackage,
};
const harnessLinks = {
    '.agents/package.json': '../.cratis/ai/harnesses/pi/extensions/package.json',
    '.pi/extensions': '../.cratis/ai/harnesses/pi/extensions',
    '.claude/extensions': '../.cratis/ai/harnesses/pi/extensions',
    '.opencode/extensions': '../.cratis/ai/harnesses/pi/extensions',
    '.codex/extensions': '../.cratis/ai/harnesses/pi/extensions',
    '.cursor/extensions': '../.cratis/ai/harnesses/pi/extensions',
    '.github/agents': '../.cratis/ai/harnesses/pi/extensions',
    'adapter/package.json': '../.pi/extensions/package.json',
};
const frontendGates = ['frontend-lint', 'frontend-compile', 'frontend-compile-specs', 'frontend-specs'];

for (const folder of ['ContractTests/ProxyComparison', 'ContractTests/observables/frontend']) {
    test(`an installed corpus and harness links do not displace the affected authored package in ${folder}`, () => {
        const output = plan(
            {
                ...installedCorpus,
                'ContractTests/ProxyComparison/package.json': frontendPackage,
                'ContractTests/observables/frontend/package.json': frontendPackage,
            },
            { [`${folder}/view.ts`]: 'export {};\n' },
            harnessLinks,
        );
        for (const gate of frontendGates) assert.ok(ran(output, gate), output);
        assert.equal((output.match(new RegExp(`cwd: ${folder}\\)`, 'g')) ?? []).length, 4, output);
        assert.doesNotMatch(output, /cwd: (?:\.cratis|\.agents|adapter)/);
    });
}

test('a consuming library with only installed packages reports an empty frontend plan', () => {
    const output = plan(installedCorpus, { 'ContractTests/fixture.ts': 'export {};\n' }, harnessLinks);
    for (const gate of frontendGates) {
        assert.ok(!ran(output, gate), output);
        assert.ok(noOp(output, gate), output);
    }
    assert.match(output, /dry run complete — 0 gate\(s\) would run/);
    assert.match(output, /no gates selected — product verification was not performed/);
});

test('the owning AI repository can discover its authored harness package without an install manifest', () => {
    const output = plan({ [harnessPackage]: frontendPackage }, { 'Source/Verification/example.ts': 'export {};\n' });
    for (const gate of frontendGates) assert.ok(ran(output, gate), output);
    assert.equal((output.match(/cwd: \.cratis\/ai\/harnesses\/pi\/extensions/g) ?? []).length, 4, output);
});

for (const folder of ['.agents', '.cratis/custom', '.cratis/ai-product', '.codex', 'harnesses/pi/extensions']) {
    test(`an authored package in ${folder} is not excluded by its name`, () => {
        const output = plan(
            { ...installedCorpus, [`${folder}/package.json`]: frontendPackage },
            { 'Source/example.ts': 'export {};\n' },
        );
        for (const gate of frontendGates) assert.ok(ran(output, gate), output);
        assert.ok(output.includes(`cwd: ${folder})`), output);
    });
}

test('a root package symlink into the installed corpus cannot override an authored package', () => {
    const output = plan(
        { ...installedCorpus, 'Source/Client/package.json': frontendPackage },
        { 'Source/Client/view.ts': 'export {};\n' },
        { 'package.json': harnessPackage },
    );
    for (const gate of frontendGates) assert.ok(ran(output, gate), output);
    assert.equal((output.match(/cwd: Source\/Client/g) ?? []).length, 4, output);
});

test('discovery never runs a package reached through a symlink outside the task-owning repository', () => {
    const outside = mkdtempSync(join(tmpdir(), 'cratis-unrelated-package-'));
    try {
        writeFileSync(join(outside, 'package.json'), frontendPackage);
        const output = plan({}, { 'Source/example.ts': 'export {};\n' }, { 'package.json': join(outside, 'package.json') });
        for (const gate of frontendGates) assert.ok(!ran(output, gate), output);
        assert.match(output, /no gates selected — product verification was not performed/);
    } finally {
        rmSync(outside, { recursive: true, force: true });
    }
});

const overrideFile = '.cratis/ai/quality-gates.project.json';
const docsPackage = '.github/scripts/docs-verification/package.json';
const workbenchPackage = 'Source/Workbench/package.json';

test('a project gate without changed globs is reported as ignored, with what a new gate needs', () => {
    const output = plan(
        { [overrideFile]: JSON.stringify({ gates: [{ id: 'upstream-gaps', command: ['node', 'check.mjs'] }] }) },
        { 'Source/a.cs': 'class A {}\n' },
    );
    assert.match(output, /overrides unknown gate\(s\) and they were ignored: upstream-gaps\./);
    assert.match(output, /"changed" array of file globs and a "command" array/);
    assert.doesNotMatch(output, /upstream-gaps \(/);
});

for (const [name, failure, advice] of [
    ['dependencies that are not installed', "Usage Error: Couldn't find the node_modules state file", /dependencies are not installed in this checkout or git worktree[\s\S]*run the verification again/],
    ['an analyzer that crashed', 'CSC : error AD0001: Analyzer X threw an exception of type Y', /An analyzer crashed \(AD0001\); that is a fault of the tooling/],
] as const) {
    test(`a failed gate says what to do about ${name}`, () => {
        const output = plan(
            { [overrideFile]: JSON.stringify({ gates: [{ id: 'scratch', changed: ['**/*.txt'], command: ['bash', '-c', `echo ${JSON.stringify(failure)} >&2; exit 1`] }] }) },
            { 'a.txt': 'x\n' },
            {},
            { dryrun: false, expectedStatus: 2 },
        );
        assert.match(output, /QUALITY GATE FAILED: scratch/);
        assert.match(output, advice);
    });
}

test('a failed gate with an ordinary failure adds no environment advice', () => {
    const output = plan(
        { [overrideFile]: JSON.stringify({ gates: [{ id: 'scratch', changed: ['**/*.txt'], command: ['bash', '-c', 'echo assertion failed >&2; exit 1'] }] }) },
        { 'a.txt': 'x\n' },
        {},
        { dryrun: false, expectedStatus: 2 },
    );
    assert.match(output, /QUALITY GATE FAILED: scratch/);
    assert.doesNotMatch(output, /not installed in this checkout|An analyzer crashed/);
});

test('a README change in one package cannot redirect frontend gates triggered by another', () => {
    const output = plan(
        { [docsPackage]: frontendPackage, [workbenchPackage]: frontendPackage },
        { '.github/scripts/docs-verification/README.md': '# docs\n', 'Source/Workbench/Web/a.ts': 'export {};\n' },
    );
    assert.equal((output.match(/cwd: Source\/Workbench/g) ?? []).length, 4, output);
    assert.doesNotMatch(output, /cwd: \.github/);
});

test('excluded frontend changes never influence package discovery', () => {
    const output = plan(
        { [docsPackage]: frontendPackage, [workbenchPackage]: frontendPackage },
        {
            '.github/scripts/docs-verification/dist/a.ts': 'export {};\n',
            '.github/scripts/docs-verification/bin/b.ts': 'export {};\n',
            '.github/scripts/docs-verification/obj/c.ts': 'export {};\n',
            'Source/Workbench/Web/a.ts': 'export {};\n',
        },
    );
    assert.equal((output.match(/cwd: Source\/Workbench/g) ?? []).length, 4, output);
    assert.doesNotMatch(output, /cwd: \.github/);
});

test('a root workspace retains dispatch across dependent workspaces', () => {
    const output = plan(
        { 'package.json': frontendPackage, 'Source/package.json': frontendPackage, [workbenchPackage]: frontendPackage },
        { 'Source/Workbench/Web/a.ts': 'export {};\n' },
    );
    assert.equal((output.match(/cwd: \.\)/g) ?? []).length, 4, output);
    assert.match(output, /dry run complete — 4 gate\(s\) would run/);
});

test('the dry-run summary counts gates, project directories, and runs separately', () => {
    const output = plan(
        { 'a/package.json': frontendPackage, 'b/package.json': frontendPackage },
        { 'a/view.ts': 'export {};\n', 'b/view.ts': 'export {};\n' },
    );
    assert.match(output, /dry run complete — 4 gate\(s\) would run across 2 project directory\(s\) \(8 run\(s\)\)/);
});

test('ordered project globs retain an explicitly preferred location ahead of a root workspace', () => {
    const output = plan(
        {
            'package.json': frontendPackage,
            [workbenchPackage]: frontendPackage,
            [overrideFile]: JSON.stringify({ gates: frontendGates.map(id => ({
                id, workingDirectoryFrom: ['Source/**/package.json', 'package.json', '**/package.json'],
            })) }),
        },
        { 'Source/Workbench/Web/a.ts': 'export {};\n' },
    );
    assert.equal((output.match(/cwd: Source\/Workbench\)/g) ?? []).length, 4, output);
});

test('stdin-reading commands still execute once for every affected package', () => {
    const outside = mkdtempSync(join(tmpdir(), 'cratis-gate-invocations-'));
    const calls = join(outside, 'calls');
    try {
        plan(
            {
                [docsPackage]: frontendPackage,
                [workbenchPackage]: frontendPackage,
                [overrideFile]: JSON.stringify({ gates: frontendGates.map(id => ({
                    id,
                    command: ['/bin/sh', '-c', 'cat >/dev/null; printf "%s\\n" "$PWD" >> "$1"', 'gate', calls],
                })) }),
            },
            {
                '.github/scripts/docs-verification/a.ts': 'export {};\n',
                'Source/Workbench/Web/a.ts': 'export {};\n',
                'Source/Workbench/Web/b.ts': 'export {};\n',
            },
            {},
            { dryrun: false },
        );
        const invocations = readFileSync(calls, 'utf8').trim().split('\n');
        assert.equal(invocations.length, 8);
        assert.equal(invocations.filter(path => path.endsWith('/.github/scripts/docs-verification')).length, 4);
        assert.equal(invocations.filter(path => path.endsWith('/Source/Workbench')).length, 4);
    } finally {
        rmSync(outside, { recursive: true, force: true });
    }
});

test('a failure in the second affected package remains a blocking gate failure', () => {
    const output = plan(
        {
            [docsPackage]: frontendPackage,
            [workbenchPackage]: frontendPackage,
            [overrideFile]: JSON.stringify({ gates: frontendGates.map(id => ({
                id,
                command: ['/bin/sh', '-c', 'case "$PWD" in */Source/Workbench) exit 17 ;; esac'],
            })) }),
        },
        { '.github/scripts/docs-verification/a.ts': 'export {};\n', 'Source/Workbench/Web/a.ts': 'export {};\n' },
        {},
        { dryrun: false, expectedStatus: 2 },
    );
    assert.match(output, /QUALITY GATE FAILED: frontend-lint \(exit 17\)/);
    assert.match(output, /cwd: Source\/Workbench/);
});

test('multiple packages with no containing project report unverified changes and block', () => {
    const output = plan(
        { [docsPackage]: frontendPackage, [workbenchPackage]: frontendPackage },
        { 'Other/a.ts': 'export {};\n' },
        {},
        { expectedStatus: 2 },
    );
    assert.match(output, /UNVERIFIED — no containing project for Other\/a.ts/);
    assert.ok(!ran(output, 'frontend-lint'), output);
});

test('physical discovery refuses an external target containing a directory symlink followed by dot-dot', () => {
    const outside = mkdtempSync(join(tmpdir(), 'cratis-physical-package-'));
    try {
        mkdirSync(join(outside, 'child'));
        writeFileSync(join(outside, 'payload.json'), frontendPackage);
        const output = plan(
            { 'payload.json': frontendPackage },
            { 'adapter/view.ts': 'export {};\n' },
            { escape: join(outside, 'child'), 'adapter/package.json': '../escape/../payload.json' },
        );
        for (const gate of frontendGates) assert.ok(!ran(output, gate), output);
        assert.match(output, /no gates selected — product verification was not performed/);
    } finally {
        rmSync(outside, { recursive: true, force: true });
    }
});

test('physical discovery refuses a managed target containing a directory symlink followed by dot-dot', () => {
    const output = plan(
        {
            ...installedCorpus,
            'payload.json': frontendPackage,
            '.cratis/ai/payload.json': frontendPackage,
            '.cratis/ai/child/README.md': '# child\n',
        },
        { 'adapter/view.ts': 'export {};\n' },
        { escape: '.cratis/ai/child', 'adapter/package.json': '../escape/../payload.json' },
    );
    for (const gate of frontendGates) assert.ok(!ran(output, gate), output);
    assert.match(output, /no gates selected — product verification was not performed/);
});

for (const dryrun of [true, false]) {
    test(`a partially applicable gate is incomplete in ${dryrun ? 'planning' : 'execution'}`, () => {
        const output = plan(
            {
                'a/package.json': frontendPackage,
                'b/package.json': JSON.stringify({ scripts: { 'lint:ci': 'x', test: 'x' } }),
                [overrideFile]: JSON.stringify({ gates: frontendGates.map(id => ({
                    id,
                    command: ['/bin/sh', '-c', ':'],
                    requires: id === 'frontend-compile' ? { packageScripts: ['g:compile'] } : {},
                })) }),
            },
            { 'a/view.ts': 'export {};\n', 'b/view.ts': 'export {};\n' },
            {},
            { dryrun, expectedStatus: 2 },
        );
        assert.match(output, /NO-OP\s+frontend-compile.*script 'g:compile' is not defined in b\/package.json/);
        assert.match(output, /UNVERIFIED\s+frontend-compile.*1 affected project\(s\).*incomplete/);
    });
}

test('a managed execution directory cannot be admitted by a package file linking to authored content', () => {
    const output = plan(
        { '.cratis/ai.manifest.json': '{}', 'payload.json': frontendPackage },
        { 'Source/view.ts': 'export {};\n' },
        { [harnessPackage]: '../../../../../payload.json' },
    );
    for (const gate of frontendGates) assert.ok(!ran(output, gate), output);
    assert.match(output, /no gates selected — product verification was not performed/);
});

test('an external execution directory cannot be admitted by a package file linking back into the repository', () => {
    const outside = mkdtempSync(join(tmpdir(), 'cratis-external-workdir-'));
    try {
        const output = plan(
            { 'a/package.json': frontendPackage, 'payload.json': frontendPackage },
            { 'Source/view.ts': 'export {};\n' },
            {},
            { beforeChanges: root => {
                rmSync(join(root, 'a'), { recursive: true });
                symlinkSync(join(root, 'payload.json'), join(outside, 'package.json'));
                symlinkSync(outside, join(root, 'a'));
            } },
        );
        for (const gate of frontendGates) assert.ok(!ran(output, gate), output);
        assert.match(output, /no gates selected — product verification was not performed/);
    } finally {
        rmSync(outside, { recursive: true, force: true });
    }
});

test('an explicit execution-directory override cannot escape the task-owning repository', () => {
    const outside = mkdtempSync(join(tmpdir(), 'cratis-explicit-workdir-'));
    try {
        const output = plan(
            { [overrideFile]: JSON.stringify({ gates: [{ id: 'frontend-lint', workingDirectory: 'a', command: ['/bin/true'] }] }) },
            { 'Source/view.ts': 'export {};\n' },
            { a: outside },
            { expectedStatus: 2 },
        );
        assert.match(output, /UNVERIFIED\s+frontend-lint.*execution directory a is outside the repository/);
    } finally {
        rmSync(outside, { recursive: true, force: true });
    }
});

test('large monorepo plans stay comfortably within the Pi planning deadline', context => {
    const gateIds = ['backend-build-debug', 'backend-specs', 'backend-build-release', ...frontendGates];
    for (const rootWorkspace of [true, false]) {
        const packages: Record<string, string> = {};
        const changes: Record<string, string> = {};
        for (let index = 0; index < 16; index++) {
            packages[`packages/p${index}/package.json`] = frontendPackage;
        }
        for (let index = 0; index < 450; index++) changes[`packages/p${index % 16}/f${index}.ts`] = 'export {};\n';
        let elapsed = 0;
        const output = plan(
            {
                ...packages,
                ...(rootWorkspace ? { 'package.json': frontendPackage } : {}),
                [overrideFile]: JSON.stringify({ gates: gateIds.map(id => ({
                    id, changed: ['**/*.ts'], workingDirectoryFrom: ['package.json', '**/package.json'],
                    command: ['/bin/true'], requires: {},
                })) }),
            },
            changes,
            {},
            { onPlan: milliseconds => { elapsed = milliseconds; } },
        );
        context.diagnostic(`450 changes × ${rootWorkspace ? 17 : 16} candidates × 7 gates (${rootWorkspace ? 'root' : 'nested'}): ${elapsed.toFixed(1)}ms`);
        // A plan also keys every gate over its inputs for its receipt, and runs beside the rest of the suite, so a third of the deadline is the bound.
        assert.ok(elapsed < 10_000, `planning took ${elapsed}ms, approaching Pi's 30s deadline`);
        assert.match(output, new RegExp(`dry run complete — 7 gate\\(s\\) would run across ${rootWorkspace ? 1 : 16} project directory\\(s\\) \\(${rootWorkspace ? 7 : 112} run\\(s\\)\\)`));
    }
});

test('a per-gate timeout names the gate, log output, and narrower command without claiming a pass', () => {
    const output = plan(
        { [overrideFile]: JSON.stringify({ gates: [{
            id: 'backend-specs', workingDirectory: '.', requires: {}, timeoutSeconds: 1,
            timeoutHint: './Source/App.Specs/bin/Debug/net10.0/App.Specs',
            command: ['/bin/sh', '-c', 'printf "distinctive-output\\n"; exec sleep 600'],
        }] }) },
        { 'Source/example.cs': 'class Example {}' },
        {},
        { dryrun: false, expectedStatus: 2 },
    );
    assert.match(output, /QUALITY GATE TIMED OUT: backend-specs after 1s \(cwd: \.\) — NOT VERIFIED/);
    assert.match(output, /Run a narrower command instead: \.\/Source\/App\.Specs\/bin\/Debug\/net10\.0\/App\.Specs/);
    assert.match(output, /Configure command\/workingDirectory\/timeoutSeconds in \.cratis\/ai\/quality-gates\.project\.json/);
    assert.match(output, /distinctive-output/);
});

for (const exit of [0, 17, 124]) {
    test(`a configured deadline preserves a command's actual exit ${exit} before the deadline`, () => {
        const output = plan(
            { [overrideFile]: JSON.stringify({ gates: [{
                id: 'backend-specs', workingDirectory: '.', requires: {}, timeoutSeconds: 10,
                command: ['/bin/sh', '-c', `exit ${exit}`],
            }] }) },
            { 'Source/example.cs': 'class Example {}' },
            {},
            { dryrun: false, expectedStatus: exit === 0 ? 0 : 2 },
        );
        assert.doesNotMatch(output, /TIMED OUT/);
        if (exit !== 0) assert.match(output, new RegExp(`QUALITY GATE FAILED: backend-specs \\(exit ${exit}\\)`));
    });
}

test('a deadline timer that fails before the deadline stops the gate as unverified instead of disabling the deadline', () => {
    const output = plan(
        {
            [overrideFile]: JSON.stringify({ gates: [{
                id: 'backend-specs', workingDirectory: '.', requires: {}, timeoutSeconds: 1,
                command: ['/bin/sh', '-c', 'exec /bin/sleep 5'],
            }] }),
            '.bin/sleep': '#!/bin/sh\nexit 127\n',
        },
        { 'Source/example.cs': 'class Example {}' },
        {},
        { dryrun: false, expectedStatus: 2, beforeChanges: root => chmodSync(join(root, '.bin', 'sleep'), 0o755) },
    );
    assert.match(output, /QUALITY GATE TIMED OUT: backend-specs after 1s \(cwd: \.\) — NOT VERIFIED/);
});

test('a timeout remains a failure when failFast is false and later directories still run', () => {
    const output = plan(
        {
            'a/package.json': '{}', 'b/package.json': '{}',
            [overrideFile]: JSON.stringify({ failFast: false, gates: [{
                id: 'backend-specs', workingDirectoryFrom: ['**/package.json'], requires: {}, timeoutSeconds: 1,
                command: ['/bin/sh', '-c', 'case "$PWD" in */a) exec sleep 600 ;; *) exit 17 ;; esac'],
            }] }),
        },
        { 'a/change.cs': 'class A {}', 'b/change.cs': 'class B {}' },
        {}, { dryrun: false, expectedStatus: 2 },
    );
    assert.match(output, /TIMED OUT: backend-specs after 1s \(cwd: a\)/);
    assert.match(output, /QUALITY GATE FAILED: backend-specs \(exit 17\)/);
    assert.match(output, /cwd: b/);
});

for (const timeoutSeconds of [0, -1, 1.5, '', 'soon', false]) {
    test(`an invalid per-gate deadline (${timeoutSeconds}) is unverified rather than silently unbounded`, () => {
        const output = plan(
            { [overrideFile]: JSON.stringify({ gates: [{
                id: 'backend-specs', workingDirectory: '.', requires: {}, timeoutSeconds, command: ['/bin/true'],
            }] }) },
            { 'Source/example.cs': 'class Example {}' }, {}, { expectedStatus: 2 },
        );
        assert.match(output, /UNVERIFIED backend-specs — timeoutSeconds must be an integer/);
    });
}

test('an override that replaces only the command still runs when the repository lacks the managed script', () => {
    const output = plan(
        {
            'package.json': JSON.stringify({ scripts: { 'lint:ci': 'x', compile: 'x', test: 'x' } }),
            [overrideFile]: JSON.stringify({
                gates: [{ id: 'frontend-compile', workingDirectory: '.', command: ['yarn', 'workspace', 'app', 'run', 'check'] }],
            }),
        },
        { 'Source/App/a.ts': 'export {};\n' },
    );
    assert.ok(ran(output, 'frontend-compile'), output);
    assert.match(output, /\$ yarn workspace app run check/);
    assert.ok(!noOp(output, 'frontend-compile'), output);
    // The sibling gate that was not overridden keeps its managed requirement.
    assert.ok(noOp(output, 'frontend-compile-specs'), output);
});

test('an override that states its own requires replaces the managed requirements whole', () => {
    const output = plan(
        {
            'package.json': JSON.stringify({ scripts: { 'lint:ci': 'x', compile: 'x', test: 'x' } }),
            [overrideFile]: JSON.stringify({
                gates: [{ id: 'frontend-compile', workingDirectory: '.', requires: { packageScripts: ['check'] }, command: ['yarn', 'check'] }],
            }),
        },
        { 'Source/App/a.ts': 'export {};\n' },
    );
    assert.ok(noOp(output, 'frontend-compile'), output);
    assert.match(output, /script 'check' is not defined/);
});

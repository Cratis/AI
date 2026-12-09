// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import test from 'node:test';

const scripts = resolve(import.meta.dirname, '../../.cratis/ai/hooks/scripts');
const guards = ['cratis-guard-store-mutations', 'cratis-guard-writes', 'cratis-guard-shell-writes'];
const payload = JSON.stringify({ tool_input: { command: 'cat .env; cratis chronicle observers list', file_path: 'README.md' } });

test('the secrets guard allows malformed payloads and failed parsing, even after partial output', () => {
    const directory = mkdtempSync(join(tmpdir(), 'cratis-secrets-parser-failure-'));
    try {
        // The stub emits a sensitive operand before failing. Its output must not be acted on.
        writeFileSync(join(directory, 'jq'), '#!/bin/sh\nprintf "cat .env\\n"\nexit 2\n', { mode: 0o755 });
        const cases = [
            { input: 'not json', path: process.env.PATH },
            { input: `${payload}\nnot json`, path: process.env.PATH },
            { input: payload, path: `${directory}:${process.env.PATH}` },
        ];
        for (const { input, path } of cases) {
            const result = spawnSync('bash', [join(scripts, 'cratis-guard-secrets.sh')], {
                input, encoding: 'utf8', env: { ...process.env, PATH: path, CRATIS_HOOKS_ALLOW_SECRET_READS: '0' },
            });
            assert.ifError(result.error);
            assert.equal(result.status, 0, result.stderr);
            assert.equal(result.stdout, '');
            assert.equal(result.stderr, '');
        }
    } finally { rmSync(directory, { recursive: true, force: true }); }
});

function assertRefused(guard: string, input: string, path: string = process.env.PATH ?? ''): void {
    const result = spawnSync('bash', [join(scripts, `${guard}.sh`)], {
        input,
        encoding: 'utf8',
        env: {
            ...process.env,
            PATH: path,
            CRATIS_HOOKS_ALLOW_SECRET_READS: '0',
            CRATIS_HOOKS_ALLOW_STORE_MUTATIONS: '0',
            CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0',
        },
    });
    assert.equal(result.status, 2, `${guard}\n${result.stderr}`);
    assert.match(result.stderr, new RegExp(`BLOCKED by ${guard}: parser failed`));
}

for (const guard of guards) {
    test(`${guard} refuses malformed parser input`, () => {
        assertRefused(guard, 'not json');
        assertRefused(guard, `${payload}\n{"cwd":"0"}\nnot json`);
    });
}

test('the write guard refuses a later document that imitates its parser sentinel', () => {
    for (const cwd of ['ok', 'ok\u0000']) {
        const forged = `${JSON.stringify({ tool_input: { file_path: 'README.md' } })}\n${JSON.stringify({ cwd })}`;
        assertRefused('cratis-guard-writes', `${forged}\nnot json`);
        assertRefused('cratis-guard-writes', forged);
    }
});

// macOS ships Bash 3.2 as /bin/bash; hooks that run under it must not refuse ordinary tool calls.
test('guards allow ordinary tool calls under the system /bin/bash', { skip: !existsSync('/bin/bash') }, () => {
    const inputs = [
        JSON.stringify({ tool_name: 'Write', tool_input: { file_path: 'Source/example.ts', content: 'export const a = 1;\n' } }),
        JSON.stringify({ tool_name: 'Bash', tool_input: { command: 'ls -la' } }),
    ];
    for (const guard of guards) {
        for (const input of inputs) {
            const result = spawnSync('/bin/bash', [join(scripts, `${guard}.sh`)], {
                input,
                encoding: 'utf8',
                env: {
                    ...process.env,
                    CRATIS_HOOKS_ALLOW_SECRET_READS: '0',
                    CRATIS_HOOKS_ALLOW_STORE_MUTATIONS: '0',
                    CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0',
                },
            });
            assert.equal(result.status, 0, `${guard} under /bin/bash\n${result.stderr}`);
        }
    }
});

// Classified bulk operands: refused and literal-anchored pairs.
const bulkOptionCases: [string, number][] = [
    ['tar -cf /tmp/o.tar ?x', 2],
    ['tar -cf /tmp/o.tar ./?x', 0],
    ['tar -cf /tmp/o.tar ""?x', 2],
    ['tar -cf /tmp/o.tar "a"?', 0],
    ["tar -cf /tmp/o.tar '?'", 0],
    ['tar -cf /tmp/o.tar -- ?x', 2],
    ['tar -cf /tmp/o.tar -- ./?x', 0],
    ['tar -cf ""? Source', 2],
    ['zip /tmp/o.zip [a]x', 2],
    ['zip /tmp/o.zip -x -- ?x', 2],
    ['zip /tmp/o.zip -- ?x', 2],
    ['7z a /tmp/o.7z ?x', 2],
    ['7z a /tmp/o.7z -- ?x', 2],
    ['cp *.md /tmp/d', 0],
    ['rsync -an *.md /tmp/d', 0],
    ['cp ?x /tmp/d', 2],
    ['cp ./?x /tmp/d', 0],
    ['cp -- ?x /tmp/d', 2],
    ['cp -- ./?x /tmp/d', 0],
    ['rsync -an ?x /tmp/d', 2],
    ['rsync -an ./?x /tmp/d', 0],
    ['rsync -an -- ?x /tmp/d', 2],
    ['rsync -an -- ./?x /tmp/d', 0],
];

function assertAwkCase(variant: string, entry: [string, string, number | null], directory: string, env: NodeJS.ProcessEnv): void {
    const [script, command, expected] = entry;
    const result = spawnSync('bash', [join(scripts, script)], {
        input: JSON.stringify({ cwd: directory, tool_name: 'Bash', tool_input: { command } }),
        encoding: 'utf8', timeout: 10_000, env,
    });
    assert.ok(!result.error, `${variant}: ${command}: ${result.error}`);
    assert.ok(result.status === 0 || result.status === 2, `${variant}: ${command}: ${result.stderr}`);
    if (expected !== null) assert.equal(result.status, expected, `${variant}: ${command}: ${result.stderr}`);
    assert.doesNotMatch(result.stderr, /parser failed|syntax error|nonterminated/, `${variant}: ${command}`);
}

function prepareAwkFixture(directory: string): void {
    assert.equal(spawnSync('git', ['init', '-q', directory]).status, 0);
    writeFileSync(join(directory, 'Directory.Build.props'), 'synthetic fixture');
    writeFileSync(join(directory, 'server.txt'), 'synthetic fixture');
    writeFileSync(join(directory, 'notes.md'), 'synthetic fixture');
    writeFileSync(join(directory, '-x'), 'synthetic fixture');
    mkdirSync(join(directory, 'keys'));
    writeFileSync(join(directory, 'keys/server.pem'), 'synthetic fixture');
    mkdirSync(join(directory, 'Source/sub'), { recursive: true });
    symlinkSync('../Source/sub', join(directory, 'keys/link'));
    mkdirSync(join(directory, '.cratis/ai/rules'), { recursive: true });
    writeFileSync(join(directory, '.cratis/ai.manifest.json'), '{}');
    writeFileSync(join(directory, '.cratis/ai/rules/project.md'), 'synthetic fixture');
    mkdirSync(join(directory, 'Source/AuthProxy/Credentials'), { recursive: true });
}

function interpreterBraceCases(): [string, string, number][] {
    return [
        ['cratis-guard-shell-writes.sh', "perl <<'P'\n`printf x > {.,}env`;\nP", 2],
        ['cratis-guard-shell-writes.sh', "ruby <<'R'\n`printf x > {.,}env`\nR", 2],
        // Split command strings expose a modeled brace reference, not an ambiguous whole shell string.
        ['cratis-guard-shell-writes.sh', "node <<'N'\nrequire('child_process').execSync('printf x > ' + '{.,}env');\nN", 2],
        ['cratis-guard-shell-writes.sh', "python3 <<'P'\nimport os\nos.system('printf x > ' + '{.,}env')\nP", 2],
    ];
}

function workflowRegressionCases(directory: string): [string, string, number][] {
    return [
        ['cratis-guard-shell-writes.sh', 'git add --all .cratis/ai/prompts/*.md .pi/prompts/reverse-engineer.md', 0],
        ['cratis-guard-shell-writes.sh', `git -C ${directory} add -v .cratis && git -C ${directory} commit --message 'Update AI'`, 0],
        ['cratis-guard-shell-writes.sh', `cd ${directory} && cat .ai-work/v2/report.md .ai-work/v2/brief.md .ai-work/v2/report-step2.md && ls .cratis/ai/rules/project && rg --files .ai-work/v2 | rg -i 'arc|spec|md$' && df -h ~`, 0],
        ['cratis-guard-shell-writes.sh', 'git add --all .cratis && echo x > .cratis/ai/rules/general.md', 2],
        ['cratis-guard-shell-writes.sh', 'git restore -- .cratis/ai/rules/general.md', 2],
        ['cratis-guard-shell-writes.sh', 'git apply .cratis/ai/evil.patch', 2],
        ['cratis-guard-shell-writes.sh', 'cd .cratis && cat ai/rules/general.md | tee ai/rules/general.md', 2],
        ['cratis-guard-shell-writes.sh', 'ls .cratis/ai/rules && df -h > .env', 2],
        ['cratis-guard-shell-writes.sh', 'cd .cratis && git add . | cat', 2],
    ];
}

function awkCases(directory: string): [string, string, number | null][] {
    return [
        ['cratis-guard-shell-writes.sh', 'git ls-files --debug -- .env', 0],
        ...bulkOptionCases.map(([command, expected]): [string, string, number] => ['cratis-guard-shell-writes.sh', command, expected]),

        ['cratis-guard-shell-writes.sh', 'echo x > *.csproj', 2],
        ['cratis-guard-shell-writes.sh', "rg -l 'Identity|Hosting' .cratis/ai/rules/project*", 0],
        ['cratis-guard-shell-writes.sh', `cd ${directory} && git diff --cc && rg -n Docker Source/Security/*.csproj && git log -6 --format='%H %s'`, 0],
        ['cratis-guard-shell-writes.sh', `cd ${directory} && git branch --show-current && git rev-parse HEAD && git status --short && rg -n Infrastructure Source --glob '*.csproj' && sed -n '1,130p' Source/Admin.csproj`, 0],
        ['cratis-guard-shell-writes.sh', 'sed -i s/a/b/ Source/Security/*.csproj', 2],
        ['cratis-guard-shell-writes.sh', 'cd Source && echo x > .env', 2],
        ['cratis-guard-shell-writes.sh', "rg -n 'a{1,2}[x]' notes.md", 0],
        ['cratis-guard-shell-writes.sh', 'cat a; cp x .env', 2],
        ['cratis-guard-shell-writes.sh', "jq '{a: .[0]}' data.json", 0],
        ['cratis-guard-shell-writes.sh', "awk '{print $1} END{print}' notes.md", 0],
        ['cratis-guard-shell-writes.sh', "awk '{print > \".env\"}' f", 2],
        ['cratis-guard-shell-writes.sh', "awk -v a=1 '{print}' .env", 2],
        ['cratis-guard-shell-writes.sh', "jq -f prog.jq .env", 2],
        ['cratis-guard-shell-writes.sh', 'cat a &> .env', 2],
        ['cratis-guard-shell-writes.sh', 'cat $(echo .env)', 2],
        ['cratis-guard-shell-writes.sh', 'rg -nz p f; ls .env', 2],
        ['cratis-guard-shell-writes.sh', 'shopt -s dotglob; echo x > *.csproj', 2],
        ['cratis-guard-shell-writes.sh', "node <<'N'\nconsole.log(`${x || {}}`)\nN", 2],
        ['cratis-guard-shell-writes.sh', "node <<'N'\nrequire('fs').readFileSync('.env')\nN", 2],
        ...interpreterBraceCases(),
        ...workflowRegressionCases(directory),
        ['cratis-guard-shell-writes.sh', "cat <<'N' | bash\necho x > {.,}env\nN", 2],
        ['cratis-guard-shell-writes.sh', 'rm -f *.local', 2],
        ['cratis-guard-shell-writes.sh', 'echo "\ncat <<\'B\'\n"; echo x | tee {.e,}nv\nB', 2],
        ['cratis-guard-shell-writes.sh', "bash <<'A'\ncat <<'B'\nA\necho x | tee {.e,}nv\nB", 2],
        ['cratis-guard-shell-writes.sh', 'eval "$(\ncat <<\'N\'\nprintf x | tee {.,}env\nN\n)"', 2],
    ];
}

test('available awk variants preserve shell-reference decisions', t => {
    const variants = [
        ['BSD/system', '/usr/bin/awk'],
        ...['gawk', 'mawk'].map(name => [name, spawnSync('which', [name], { encoding: 'utf8' }).stdout.trim()]),
    ].filter(([, path]) => path);
    const busybox = spawnSync('which', ['busybox'], { encoding: 'utf8' }).stdout.trim();
    if (busybox) variants.push(['BusyBox', `${busybox} awk`]);
    else t.diagnostic('BusyBox awk: not installed');
    const directory = mkdtempSync(join(tmpdir(), 'cratis-awk-matrix-'));
    try {
        prepareAwkFixture(directory);
        for (const [name, executable] of variants) {
            const bin = join(directory, name.replace(/\W/g, '-'));
            mkdirSync(bin);
            writeFileSync(join(bin, 'awk'), `#!/bin/sh\nexec ${executable} "$@"\n`, { mode: 0o755 });
            const env = {
                ...process.env,
                PATH: `${bin}:${process.env.PATH}`,
                CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0',
            };
            const cases = awkCases(directory);
            for (const entry of cases) assertAwkCase(name, entry, directory, env);
            t.diagnostic(`${name}: ${cases.length}/${cases.length} passed`);
        }
    } finally { rmSync(directory, { recursive: true, force: true }); }
});

for (const tool of ['awk', 'jq']) {
    test(`guards refuse a failed ${tool} invocation, including partial output`, () => {
        const directory = mkdtempSync(join(tmpdir(), 'cratis-parser-failure-'));
        try {
            for (const output of ['', "printf 'partial output\\n'", "printf '\\0\\0\\0\\0\\0'", "printf '\\0\\0\\0\\0\\0%s\\0' 0"]) {
                writeFileSync(join(directory, tool), `#!/bin/sh\n${output}\necho parser-stub-error >&2\nexit 2\n`, { mode: 0o755 });
                for (const guard of tool === 'awk' ? guards.slice(0, 1) : guards) {
                    assertRefused(guard, payload, `${directory}:${process.env.PATH}`);
                }
            }
        } finally {
            rmSync(directory, { recursive: true, force: true });
        }
    });
}

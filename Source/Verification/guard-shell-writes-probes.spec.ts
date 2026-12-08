// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawn, spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import test from 'node:test';

const guard = resolve(import.meta.dirname, '../../.cratis/ai/hooks/scripts/cratis-guard-shell-writes.sh');

// A protected read after each probe: shell-writes admits the whole text only when every command is modeled.
const tail = '; cat .mcp.json';
const probes = [
    // Loopback and public GET probes; output only to /dev/null.
    "curl -sS -m 5 -o /dev/null -w '%{http_code}\\n' http://localhost:8090/",
    'curl -sSf --max-time 3 -o /dev/null -w "%{http_code} %{content_type}" https://example.com/a/b',
    "curl -sSL 'http://localhost:5601/stage/status?x=1&y=2'", 'curl -s -I localhost:8090',
    'curl -sSo /dev/null http://localhost:3/ | head -c 100',
    // echo operands, exit-status expansions and grep options.
    'echo ---', 'echo ----', 'echo -n -e text', 'echo "exit=$?"', 'echo "check=${PIPESTATUS[0]}"', 'grep -v "^x$" notes.md',
    'grep -rn --include=*.cs -B2 -A12 -m1 -I needle Source', 'grep -rn needle Source --max-count=3 -o',
    // find without a name predicate, and with pruning.
    'find . -path ./node_modules -prune -o -type f -print', 'find .cratis -type f', 'find Source \\( -name a -o -name b \\) -maxdepth 2',
    "find Source -type f -name '*.ts' | grep -e example",
    // cd followed by reads, including a discarded stderr.
    'cd Source; ls', 'cd Source 2>/dev/null; ls', 'cd Source && ls 2>/dev/null; ls',
    // Small read-only tools and version probes.
    'cut -d: -f1,2 notes.md', 'echo a | cut -c1-30', 'which dotnet node', 'which -a git',
    'node --version', 'npm --version', 'dotnet --list-sdks', 'cratis --version', 'cratis render --help', 'cratis screenplay validate --help',
    'screenplay version', 'docker --version', "docker ps --format '{{.Names}} {{.Ports}}'", 'docker info --format x', 'docker ps -a --filter name=x',
    'lsof -nP -iTCP -sTCP:LISTEN', 'lsof -t -i:8080', 'nc -zv localhost 27017', 'nc -z localhost 5000-5010', 'sleep 10',
    "echo a | tr -d '\\n '", 'strings -a Source/a.dll', 'strings -n 8 Source/a.dll',
    // Dry-run and validate only; render must say --check.
    'cratis screenplay validate Screenplay -o plain', 'cratis screenplay validate Screenplay --executable --target cratis --name App',
    'cratis render Screenplay --name App --destination . --check',
    'cratis screenplay validate ../S 2>&1 | tail -5; echo "e=$?"; cratis render ../S --check 2>&1 | tail -5',
];

const refused = [
    // curl: every writing, uploading, configuring or file-reading option stays refused.
    'curl -X POST http://localhost:1/', 'curl -d x http://localhost:1/', 'curl -F f=@x http://localhost:1/', 'curl -T x http://localhost:1/',
    'curl -H "A: b" http://localhost:1/', 'curl -K cfg', 'curl --config cfg http://localhost:1/', 'curl -O http://localhost:1/a', 'curl -o out http://localhost:1/',
    'curl -sSo out http://localhost:1/', 'curl --output out http://localhost:1/', 'curl --output-dir d http://localhost:1/', 'curl --trace t http://localhost:1/',
    "curl -w '%output{out}' http://localhost:1/", "curl -w '@fmt' http://localhost:1/", "curl -w '%{a' http://localhost:1/", 'curl file:///etc/hosts',
    'curl http://localhost:1/ $U', 'curl -o /dev/null', 'curl -m x http://localhost:1/',
    // echo and the lexer: other expansions, and writes hidden among operands, are still refused.
    'echo $HOME', 'echo ${HOME}', 'echo $(date)', 'echo `date`', 'echo "${PIPESTATUS[x]}"', 'echo -x ok > .mcp.json', 'echo --- > .mcp.json',
    'echo hi | tee .mcp.json', 'grep --max-count=x a b', 'ls --include=*.cs', 'cat --include=*.cs a',
    // find actions that execute or write.
    'find . -exec rm {} \\;', 'find . -delete', 'find . -name x -fprint out', 'find . -ok rm {} \\;', 'find . -newer x',
    'find Source -delete | grep -e example',
    // cd chains: a failed cd must not retarget later writes.
    'cd Source; echo x > out.json', 'cd Source; cp a b', 'cd Source; git add a', 'cd Source & ls', 'cd Source | cat', 'cd Source || ls',
    'echo a > out.json; cd Source; ls', 'cd Source; echo a > /dev/null; cp a b',
    // The /dev/null exemption is exact.
    'echo x > .mcp.json 2>/dev/null',
    // Tools with options or operands that write, signal, kill or listen.
    'cut --output-delimiter=x f', 'cut -f a f', 'which -x git', 'which "$X"', 'which ./git', 'dotnet build', 'dotnet --version x', 'npm run build', 'node script.js',
    'cratis --version x', 'cratis render --help x y z w', 'docker rm x', 'docker ps --format', 'docker run x', 'docker -H h ps',
    'lsof -p 1', 'lsof +D x', 'lsof -F x', 'nc -l 80', 'nc -z localhost', 'nc -zv localhost x', 'nc -e sh localhost 1', 'sleep x', 'sleep 1 2', 'sleep -1',
    'tr a b file', 'tr -d', 'strings -x a', 'strings -n x a',
    // cratis: render without --check publishes; export names an output file; other subcommands are unknown.
    'cratis render Screenplay --name App --destination .', 'cratis screenplay export Screenplay -o plain', 'cratis screenplay export Screenplay',
    'cratis screenplay validate Screenplay --output out.txt', 'cratis screenplay validate Screenplay --target other', 'cratis screenplay validate A B',
    'cratis render A --check --unknown', 'cratis render A --check -o x', 'cratis init', 'cratis screenplay validate $P --executable',
];

function scratchRepository() {
    const root = mkdtempSync(join(tmpdir(), 'cratis-shell-probes-'));
    assert.equal(spawnSync('git', ['init', '-q', root]).status, 0);
    for (const directory of ['.cratis/ai/rules', '.cratis/ai/hooks/scripts', '.ai-work', 'Source']) mkdirSync(join(root, directory), { recursive: true });
    writeFileSync(join(root, '.cratis/ai.manifest.json'), '{}');
    for (const path of ['.mcp.json', 'package.json']) writeFileSync(join(root, path), '{}');
    return { root, dispose: () => rmSync(root, { recursive: true, force: true }) };
}

function runGuard(command: string, cwd: string): Promise<{ status: number | null; stderr: string }> {
    return new Promise((resolveRun, reject) => {
        const child = spawn('bash', [guard], { cwd, env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' } });
        let stderr = '';
        child.stderr.setEncoding('utf8').on('data', chunk => { stderr += chunk; });
        child.on('error', reject);
        child.on('close', status => resolveRun({ status, stderr }));
        child.stdin.on('error', () => { /* A refusal may close stdin early. */ });
        child.stdin.end(JSON.stringify({ cwd, tool_input: { command } }));
    });
}

async function check(commands: string[], status: number, cwd: string) {
    let next = 0;
    const failures: string[] = [];
    const worker = async () => {
        while (next < commands.length) {
            const command = commands[next++];
            const result = await runGuard(command, cwd);
            if (result.status !== status) failures.push(`${command} -> ${result.status}\n${result.stderr}`);
        }
    };
    await Promise.all(Array.from({ length: 8 }, worker));
    assert.equal(failures.join('\n'), '');
}

test('read-only probes are admitted beside a protected read', async () => {
    const repo = scratchRepository();
    try { await check(probes.map(command => `${command}${tail}`), 0, repo.root); } finally { repo.dispose(); }
});

test('probe neighbours that write, upload, execute or retarget stay refused', async () => {
    const repo = scratchRepository();
    try { await check(refused.map(command => `${command}${tail}`), 2, repo.root); } finally { repo.dispose(); }
});

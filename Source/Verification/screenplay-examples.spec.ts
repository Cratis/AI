// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join, relative, resolve } from 'node:path';
import { it, type TestContext } from 'node:test';
import type { Fence } from './play/Fence.ts';
import { parseFences, pinnedVersion } from './play/fences.ts';
import { run } from './play/invoke.ts';
import { fixCommand, repositoryRoot, toolPath } from './screenplay-tool.ts';

/** Node strips types only, so the enum-based classifier under play/ cannot load; this is the same rule for a complete example. */
function isClean(result: { exit: number | null; output: string; unavailable?: string }, expectedCodes: string[]): boolean {
    if (result.unavailable || (result.exit !== 0 && result.exit !== 1)) return false;
    if (expectedCodes.length === 0) return result.exit === 0 && /\b[1-9]\d* file\(s\) compiled - 0 error\(s\), 0 warning\(s\)/.test(result.output);
    const codes = [...new Set([...result.output.matchAll(/\b(?:error|warning|info) (PLAY\d{4}):/g)].map(match => match[1]))].sort();
    return codes.join() === expectedCodes.join();
}

const skills = join(repositoryRoot, '.cratis/ai/skills');

function markdownFiles(directory: string): string[] {
    return readdirSync(directory, { withFileTypes: true })
        .sort((a, b) => a.name.localeCompare(b.name))
        .flatMap(entry => entry.isDirectory() ? markdownFiles(join(directory, entry.name)) : entry.name.endsWith('.md') ? [join(directory, entry.name)] : []);
}

const fences: Fence[] = [];
const problems: string[] = [];
for (const path of markdownFiles(skills)) {
    const parsed = parseFences(relative(repositoryRoot, path), readFileSync(path, 'utf8'));
    fences.push(...parsed.fences);
    problems.push(...parsed.problems);
}
const complete = fences.filter(fence => !fence.excerpt);

function firstFence(file: string): Fence | undefined {
    return fences.find(fence => fence.file === `.cratis/ai/skills/${file}`);
}

it('has no marker problems and keeps the named complete examples compiled', () => {
    assert.deepEqual(problems, []);
    assert.ok(complete.length > 0, 'At least one complete Screenplay example must be compiled.');
    for (const file of ['cratis-screenplay-model-interaction/references/shell-and-data.md', 'cratis-modeling-design-event-model/references/model-only-route.md']) {
        const fence = firstFence(file);
        assert.ok(fence, `${file} must contain a Screenplay fence.`);
        assert.equal(fence.excerpt, false, `${file} fence #1 must be compiled, not an excerpt.`);
    }
});

it('reads play fences, dedents indented ones and honours the excerpt marker', () => {
    const source = ['```play', 'module A', '```', '', '1. item', '', '   ```play', '   module B', '     feature C', '   ```', '', '```play excerpt', 'feature D', '```', ''].join('\n');
    const parsed = parseFences('sample.md', source);
    assert.deepEqual(parsed.problems, []);
    assert.deepEqual(parsed.fences.map(fence => fence.excerpt), [false, false, true]);
    assert.equal(parsed.fences[1].source, 'module B\n  feature C\n');
});

const find = (...lines: string[]) => parseFences('sample.md', lines.join('\n') + '\n');

it('finds fences inside blockquotes and list items with their exact bodies', () => {
    const parsed = find('> ' + '```play', '> module Quoted', '>   feature Q', '> ```', '', '- item', '', '    ```play', '    module Listed', '    ```', '', '> 1. nested', '>', '>    ```play excerpt', '>    module Both', '>    ```');
    assert.deepEqual(parsed.problems, []);
    assert.deepEqual(parsed.fences.map(fence => [fence.line, fence.excerpt, fence.source]), [[1, false, 'module Quoted\n  feature Q\n'], [8, false, 'module Listed\n'], [14, true, 'module Both\n']]);
});

it('reports a quoted fence at its own line, not at an earlier inline example with the same prefix', () => {
    const parsed = find('> ```play module Inline``` shows the shape.', '>', '> ```play', '> module Quoted', '> ```');
    assert.deepEqual(parsed.fences.map(fence => [fence.line, fence.source]), [[3, 'module Quoted\n']]);
});

it('keeps a > inside a literal code body', () => {
    const parsed = find('> ```play', '> module A', '>   note "a > b"', '> ```', '', '```play', 'module B', '  rule x > y', '```');
    assert.deepEqual(parsed.fences.map(fence => fence.source), ['module A\n  note "a > b"\n', 'module B\n  rule x > y\n']);
});

it('does not let a deeply indented closing fence at the root end the fence early', () => {
    const parsed = find('```play', 'module A', '    ```', '! broken', '```');
    assert.deepEqual(parsed.problems, []);
    assert.equal(parsed.fences.length, 1);
    assert.match(parsed.fences[0].source, /! broken/);
});

it('ends a quoted text fence with its quote so the next top-level play fence is found', () => {
    const parsed = find('> ```text', '> not a model', '', '```play', 'module Top', '```');
    assert.deepEqual(parsed.fences.map(fence => fence.source), ['module Top\n']);
});

it('finds a fence opened directly after a list marker and the next top-level fence', () => {
    const parsed = find('- ```play', '  module Item', '  ```', '', '```play', 'module Top', '```');
    assert.deepEqual(parsed.fences.map(fence => fence.source), ['module Item\n', 'module Top\n']);
});

it('ignores backticks inside an indented code block that contains a list-looking line', () => {
    const parsed = find('Paragraph', '', '        - item', '        ```play', '        module Code', '', '```play', 'module Real', '```');
    assert.deepEqual(parsed.fences.map(fence => fence.source), ['module Real\n']);
});

it('never maps a fence onto a literal opener inside another block', () => {
    const parsed = find('````markdown', '```play', 'literal', '````', '', 'text', '```play', 'module A', '```', 'text', '```play', 'module A', '```');
    assert.deepEqual(parsed.fences.map(fence => [fence.line, fence.source]), [[7, 'module A\n'], [11, 'module A\n']]);
});

it('maps two identical fences in one container in order and tolerates CRLF', () => {
    const parsed = parseFences('sample.md', ['> ```play', '> module A', '> ```', '>', '> ```play', '> module A', '> ```', ''].join('\r\n'));
    assert.deepEqual(parsed.fences.map(fence => fence.line), [1, 5]);
});

it('reports an unclosed Screenplay fence', () => {
    assert.equal(find('```play', 'module A').problems.length, 1);
});

async function pinnedTool(context: TestContext) {
    const version = pinnedVersion(readFileSync(join(repositoryRoot, 'Documentation/compatibility.md'), 'utf8'));
    const override = process.env.CRATIS_SCREENPLAY_TOOL;
    const tool = override ? resolve(repositoryRoot, override) : toolPath(repositoryRoot, version);
    if (!existsSync(tool)) {
        const message = `Screenplay ${version} is missing at ${tool}; run ${fixCommand}`;
        assert.ok(!process.env.CI && process.env.CRATIS_REQUIRE_SCREENPLAY !== '1', message);
        context.skip(message);
        return;
    }

    const reported = await run(tool, ['--version'], repositoryRoot);
    assert.ok(reported.exit === 0 && reported.output.trim().replace(/\+.*$/, '') === version, `Screenplay ${version} is required; run ${fixCommand}`);
    return tool;
}

function runExample(tool: string, args: string[]) {
    const scratch = join(repositoryRoot, '.ai-work');
    mkdirSync(scratch, { recursive: true });
    return async (source: string) => {
        const directory = mkdtempSync(join(scratch, 'screenplay-examples-'));
        try {
            writeFileSync(join(directory, 'model.play'), source);
            return await run(tool, args, directory);
        } finally {
            rmSync(directory, { recursive: true, force: true });
        }
    };
}

async function forEachCompleteExample(check: (fence: Fence) => Promise<void>) {
    let next = 0;
    const worker = async () => {
        while (next < complete.length) await check(complete[next++]);
    };
    await Promise.all(Array.from({ length: 4 }, worker));
}

it('compiles every complete Screenplay example in the skills with the pinned tool', async context => {
    const tool = await pinnedTool(context);
    if (!tool) return;
    const compile = runExample(tool, ['model.play', '--warnaserror', '--no-color']);
    const failures: string[] = [];
    await forEachCompleteExample(async fence => {
        const result = await compile(fence.source);
        if (!isClean(result, fence.expectedCodes)) failures.push(`${fence.file}:${fence.line} (fence #${fence.number}): fix the model, or add \`excerpt\` to the fence info string if it is a deliberate fragment.\n${result.output}`);
    });
    console.log(`Compiled ${complete.length} of ${fences.length} Screenplay fences (${fences.length - complete.length} excerpts).`);
    assert.deepEqual(failures.sort(), []);

    const broken = await compile(`${complete[0].source}\n! broken fixture\n`);
    assert.equal(isClean(broken, complete[0].expectedCodes), false, broken.output);
});

it('lays out every complete Screenplay example as screenplay format does', async context => {
    const tool = await pinnedTool(context);
    if (!tool) return;
    const checkFormat = runExample(tool, ['format', '--check', 'model.play']);
    const failures: string[] = [];
    await forEachCompleteExample(async fence => {
        const result = await checkFormat(fence.source);
        if (result.exit !== 0) failures.push(`${fence.file}:${fence.line} (fence #${fence.number}): run screenplay format on the example`);
    });
    assert.deepEqual(failures.sort(), []);

    const misaligned = complete[0].source.replace(/\S(?=\n)/, '$&  ');
    const result = await checkFormat(misaligned);
    assert.equal(result.exit, 1, result.output);
    assert.equal(result.output.trim(), 'model.play');
});

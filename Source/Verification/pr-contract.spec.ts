// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { readFileSync, readdirSync } from 'node:fs';
import { join, relative } from 'node:path';
import { describe, it } from 'node:test';
import { root, scripts } from './guard-pr-body.fixture.ts';

const corpusPath = join(root, '.cratis/ai');
const contractPath = join(corpusPath, 'skills/cratis-commits-and-pull-requests/references/pr-contract.md');
const bundlePath = join(scripts, 'cratis-release-notes-reviewed.cjs');
const contract = readFileSync(contractPath, 'utf8');
const bundle = readFileSync(bundlePath, 'utf8');
const checker = readFileSync(join(scripts, 'cratis-check-pr.mjs'), 'utf8');
const programs = bundle.matchAll(/\nif \(process\.argv\[2\] === "([^"]+)"\) \{\n([\s\S]*?)\n\}(?=\nif \(process\.argv\[2\]|\s*$)/g);
const releaseNotes = [...programs].find(([, name]) => name === 'release-notes')?.[2];
assert.ok(releaseNotes, 'The reviewed bundle must contain the release-notes program');

function capture(text: string, pattern: RegExp, subject: string): string {
    const value = pattern.exec(text)?.[1];
    assert.ok(value, `Missing ${subject}`);
    return value;
}

function strings(json: string, subject: string): string[] {
    const value: unknown = JSON.parse(json);
    assert.ok(Array.isArray(value) && value.every(item => typeof item === 'string'), `${subject} must be a string list`);
    return value;
}

function tokens(line: string): string[] {
    return [...line.matchAll(/`([^`]+)`/g)].map(([, token]) => token);
}

const sections = strings(capture(releaseNotes, /const ALLOWED = (\[[^\]]*\]);/, 'ALLOWED'), 'ALLOWED')
    .map(name => `## ${name}`);
const intents = strings(capture(checker, /const intents = (\[[^\]]*\]);/, 'intents').replaceAll("'", '"'), 'intents');
const keyword = new RegExp(capture(releaseNotes, /^const KEYWORD = \/(.+)\/gi;$/m, 'KEYWORD'), 'i');
const keywordLine = contract.split('\n').find(line => line.includes('closing or linking keyword'));
assert.ok(keywordLine, 'The contract must list the closing or linking keywords');
const listedKeywords = tokens(keywordLine);
const probes = new Set([
    ...listedKeywords,
    'Close', 'Closes', 'Closed', 'Closing', 'Fix', 'Fixes', 'Fixed', 'Fixing', 'Resolve', 'Resolves', 'Resolved',
    'Ref', 'Refs', 'Reference', 'References', 'See', 'Part'
]);
const rejectedKeywords = new Set([...probes].filter(word => keyword.test(`${word} #1`)));

function assertTokenList(expected: string[]): void {
    const fragment = expected.map(token => `\`${token}\``).join(', ');
    const line = contract.split('\n').find(candidate => candidate.includes(fragment));
    assert.ok(line, `Expected this list in the pull request contract: ${fragment}`);
    assert.deepEqual(tokens(capture(line, /(`[^`]+`(?:, `[^`]+`)+)/, fragment)), expected);
}

function assertAccepted(body: string, label: string): void {
    const result = spawnSync(process.execPath, [bundlePath, 'release-notes'], {
        encoding: 'utf8',
        env: {
            PATH: process.env.PATH,
            PR_BODY: body,
            PR_LABELS: JSON.stringify([label]),
            PR_AUTHOR: 'octocat',
            PR_BASE: 'main',
            DEFAULT_BRANCH: 'main',
            GITHUB_REPOSITORY: 'Cratis/Example'
        }
    });
    assert.ifError(result.error);
    const output = `${result.stdout}${result.stderr}`;
    assert.equal(result.status, 0, `${label}: ${output}`);
    assert.doesNotMatch(output, /^::(?:error|warning)\b/m, label);
}

describe('pull request contract', () => {
    it('should stay within 6144 bytes', () => {
        const byteSize = Buffer.byteLength(contract);
        assert.ok(byteSize <= 6144, `Pull request contract is ${byteSize} bytes`);
    });

    it("should list exactly the checker's sections in order", () => {
        assertTokenList(sections);
    });

    it("should list exactly the checker's release labels", () => {
        assertTokenList(intents);
    });

    it('should list exactly the keywords the checker rejects', () => {
        assert.deepEqual(new Set(listedKeywords), rejectedKeywords);
    });

    it('should accept its example under minor and no-release, without warnings', () => {
        const example = capture(contract, /^```markdown\n([\s\S]+?)^```$/m, 'fenced Markdown example');
        for (const label of ['minor', 'no-release']) assertAccepted(example, label);
    });

    it('should accept a delivering (#n) under no-release', () => {
        assertAccepted('## Fixed\n\n- Exported dates retain their time zone (#7)\n', 'no-release');
    });

    it('should be the only corpus file that restates the section or keyword list', () => {
        const restatements: string[] = [];
        for (const entry of readdirSync(corpusPath, { recursive: true, withFileTypes: true })) {
            if (!entry.isFile() || !entry.name.endsWith('.md')) continue;
            const path = join(entry.parentPath, entry.name);
            if (path === contractPath) continue;
            for (const line of readFileSync(path, 'utf8').split('\n')) {
                const listed = new Set(tokens(line));
                if (sections.filter(name => listed.has(name)).length >= 4 ||
                    [...rejectedKeywords].filter(word => listed.has(word)).length >= 4) {
                    restatements.push(relative(root, path));
                    break;
                }
            }
        }
        assert.deepEqual(restatements.sort(), [], 'Point these files to pr-contract.md instead of restating the lists');
    });
});

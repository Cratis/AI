// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import test from 'node:test';
import { withLanguageRouting } from './fix-language-routes.ts';
import { languageLinkProblems } from './installed-links.ts';
import { languageRouteProblems } from './language-references.ts';

const skill = 'skills/demo/SKILL.md';
const targets: Record<string, string> = { 'skills/demo/references/go.md': '# Go\n## Graph projections\n', 'skills/demo/references/csharp.md': '# C#\n## Graph projections\n' };
const fix = (content: string, references: string[], path = skill) => withLanguageRouting(content, { path, references, read: target => targets[target] }).content;
const both = ['references/csharp.md', 'references/go.md'];
const route = 'Read `references/<language>.md` for the project\'s SDK (`.csproj` → csharp, `go.mod` → go); only the languages the project uses are installed.';

test('a per-language link list becomes one routing line', () => {
    const list = '- C# (`.csproj`): [declare the event](references/csharp.md).\n- Go (`go.mod`): [append the event](references/go.md).';
    assert.equal(fix(`---\nname: demo\n---\n\n# Demo\n\n${list}\n\nThen verify.\n`, both), `---\nname: demo\n---\n\n# Demo\n\n${route}\n\nThen verify.\n`);
    assert.equal(fix(`${list}\n- Python: no client; call the owning service.\n`, both), `- ${route}\n- Python: no client; call the owning service.\n`);
});

test('a sentence that lists the languages becomes the routing line', () => {
    const content = 'The artifact selects the reference: `*.csproj` → [C#](references/csharp.md); `go.mod` → [Go](references/go.md). Another reference is not a template.\n';
    assert.equal(fix(content, both), `${route} Another reference is not a template.\n`);
});

test('a link that carries more than a route stays as plain text beside the routing line', () => {
    const cases: Array<[string, string]> = [
        ['- Go: no enrollment; [attach a scope](references/go.md) or delegate.', '- Go: no enrollment; attach a scope (see the Go reference) or delegate.'],
        ['- Go: [append](references/go.md); for limits, read [boundaries](references/boundaries.md).', '- Go: append (see the Go reference); for limits, read [boundaries](references/boundaries.md).'],
        ['For a Go server, read [Go](references/go.md). [C#](references/csharp.md) has no runner.', 'For a Go server, read the Go reference. C# has no runner.'],
        ['| `go.mod` | [references/go.md](references/go.md) |', '| `go.mod` | `references/go.md` |'],
        ['See [streams](references/go-streams.md) and [the other skill](../other/references/go.md).', 'See streams (`references/go-streams.md`) and the other skill (`../other/references/go.md`).'],
    ];
    for (const [before, after] of cases) assert.equal(fix(`${before}\n`, both), `${route}\n\n${after}\n`, before);
});

test('a deep link names its section in plain text', () => {
    assert.equal(fix(`${route}\n\nUse the native [C#](references/csharp.md#graph-projections) or [Go](references/go.md#graph-projections) route, then [check replay](references/go.md#gone).\n`, both),
        `${route}\n\nUse the native C# or Go (see "Graph projections" in the language reference) route, then check replay (see "gone" in the language reference).\n`);
});

test('code, neutral links and language references are left alone', () => {
    const content = `${route}\n\nRead [boundaries](references/boundaries.md) and \`[Go](references/go.md)\`.\n\n\`\`\`md\n[Go](references/go.md)\n\`\`\`\n`;
    assert.equal(fix(content, both), content);
    const reference = '[C#](csharp.md) is not a template.\n';
    assert.equal(fix(reference, both, 'skills/demo/references/go.md'), reference);
});

test('a neutral reference keeps its text and gets no routing line', () => {
    assert.equal(fix('Use [the Go checks](go-checks.md).\n', ['references/go-checks.md'], 'skills/demo/references/scope.md'), 'Use the Go checks (`go-checks.md`).\n');
});

test('the rewrite satisfies the verifier and changes nothing the second time', () => {
    const content = '# Demo\n\n- [C#](references/csharp.md)\n- [Go](references/go.md)\n\nSee [streams](references/go-streams.md#gone) and [more](references/go.md).\n\nEnd.\n';
    const references = [...both, 'references/go-streams.md'];
    const fixed = fix(content, references);
    assert.deepEqual(languageLinkProblems(new Map([[skill, fixed], ...references.map(path => [`skills/demo/${path}`, ''] as const)])), []);
    assert.deepEqual(languageRouteProblems(skill, fixed, references), []);
    assert.equal(fix(fixed, references), fixed);
    assert.equal(fix('# Demo\n\nNo links.\n', ['references/go-streams.md']),
        '# Demo\n\nNo links.\n\nLanguage references are named `references/<language>-<topic>.md` (`go.mod` → go); only the languages the project uses are installed.\n');
});

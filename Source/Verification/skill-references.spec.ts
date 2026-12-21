// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join, resolve } from 'node:path';
import test from 'node:test';
import { installedLinkProblems, languageLinkProblems, referenceLinkProblems } from './installed-links.ts';
import { languageRouteProblems } from './language-references.ts';

import { danglingSkillReferences, skillReferences } from './skill-references.ts';

const corpus = resolve(import.meta.dirname, '../../.cratis/ai');

test('a name followed by the word skill is a reference', () => {
    assert.deepEqual(skillReferences('Invoke the **write-specs** skill and follow the rules.'), ['write-specs']);
    assert.deepEqual(skillReferences('the `cratis-arc-command` skill\'s reference'), ['cratis-arc-command']);
});

test('several names in front of one skill are all references', () => {
    assert.deepEqual(
        skillReferences('the **cratis-a** and **cratis-b** skills, or **cratis-c** / **cratis-d** skill'),
        ['cratis-a', 'cratis-b', 'cratis-c', 'cratis-d']);
});

test('every name on a skills list line is a reference', () => {
    assert.deepEqual(skillReferences('- skills: **cratis-a**, **cratis-b**.'), ['cratis-a', 'cratis-b']);
    assert.deepEqual(skillReferences('- skill: **cratis-a** — the workflow.'), ['cratis-a']);
});

test('a path into the skill directory is a reference', () => {
    assert.deepEqual(skillReferences('- `.cratis/ai/skills/cratis-chronicle-event-modeling/SKILL.md` — vocabulary'), ['cratis-chronicle-event-modeling']);
});

test('a bold word that is not used as a skill is not a reference', () => {
    assert.deepEqual(skillReferences('See the **add-reactor** prompt, the `read-model-injection` reference and **git-commits**.'), []);
    assert.deepEqual(skillReferences('The skills live in `.cratis/ai/skills/`.'), []);
});

test('the check names a planted reference to a skill that does not exist', () => {
    const problems = danglingSkillReferences([
        { path: 'rules/planted.md', content: 'Invoke the **write-specs** skill and the **cratis-real** skill.' },
    ], ['cratis-real']);
    assert.deepEqual(problems, ["rules/planted.md names skill 'write-specs', which has no directory in .cratis/ai/skills."]);
});

test('every skill named in a rule resolves to a skill directory', () => {
    const skillNames = readdirSync(join(corpus, 'skills'), { withFileTypes: true }).filter(entry => entry.isDirectory()).map(entry => entry.name);
    const entries = ['rules'].flatMap(directory => readdirSync(join(corpus, directory))
        .filter(name => name.endsWith('.md'))
        .map(name => ({ path: `${directory}/${name}`, content: readFileSync(join(corpus, directory, name), 'utf8') })));
    assert.deepEqual(danglingSkillReferences(entries, skillNames), []);
});

test('installed links use exact names and anchors', () => {
    const files = new Map([
        ['skills/demo/SKILL.md', '# Demo\n## Local target\n'],
        ['skills/demo/references/Detail.md', '# Example\n## Read next\n~~~text\n## Fiction\n~~~'],
    ]);
    const check = (links: string) => installedLinkProblems(new Map([...files, ['skills/demo/SKILL.md', `${files.get('skills/demo/SKILL.md')}\n${links}`]]));
    assert.deepEqual(check('[read](./references/Detail.md#read-next) [local](#local-target) [online](https://example.invalid)'), []);
    for (const target of ['references/detail.md', 'references/Detail.md#Read-Next', 'references/Detail.md#fiction', '../uninstalled/SKILL.md', 'verification.json']) {
        assert.equal(check(`[read](${target})`).length, 1, target);
    }
});

test('an installed asset under references is not reachable through a mention alone', () => {
    const assets = ['references/diagram.svg'];
    assert.deepEqual(referenceLinkProblems('skills/demo/SKILL.md', 'For shape, read [the diagram](references/diagram.svg).', assets), []);
    assert.equal(referenceLinkProblems('skills/demo/SKILL.md', 'Read `references/diagram.svg`.', assets).length, 1);
});

test('a language reference is routed by pattern and never has to be linked', () => {
    const assets = ['SKILL.md', 'references/csharp.md', 'references/go-streams.md', 'references/boundaries.md'];
    const problems = referenceLinkProblems('skills/demo/SKILL.md', 'Read `references/<language>.md`.', assets);
    assert.deepEqual(problems, ["skills/demo/SKILL.md must link to 'references/boundaries.md' from its main body."]);
});

test('a skill with language references names the base or topic pattern', () => {
    const route = 'Read `references/<language>.md` for the project\'s SDK (`.csproj` → csharp); only the languages the project uses are installed.';
    const check = (body: string, ...paths: string[]) => languageRouteProblems('SKILL.md', body, paths);
    assert.deepEqual(check('Read [boundaries](references/boundaries.md).', 'references/boundaries.md', 'references/golang.md'), []);
    assert.deepEqual(check(route, 'references/csharp.md'), []);
    assert.deepEqual(check(`${route} Then \`go.mod\` → go.`, 'references/csharp.md', 'references/go.md'), []);
    assert.deepEqual(check('Read `references/<language>-streams.md` (`go.mod` → go).', 'references/go-streams.md'), []);
    assert.deepEqual(check(`${route} Then \`go.mod\` → go; for streams, read \`references/go-streams.md\`.`, 'references/csharp.md', 'references/go.md', 'references/go-streams.md'), []);
    assert.match(check('Read `references/csharp.md`.', 'references/csharp.md')[0], /never names the pattern.*references\/<language>\.md/);
    assert.match(check('See `other-skill/references/<language>.md`.', 'references/csharp.md')[0], /never names the pattern/);
    assert.match(check(route, 'references/csharp.md', 'references/go.md')[0], /omits the installed language go/);
    assert.match(check(route, 'references/go.md', 'references/go-streams.md')[0], /omits the installed language go/);
    assert.match(check(route.replace('csharp)', 'csharp, `go.mod` → go)'), 'references/csharp.md')[0], /maps go, but the skill ships no reference/);
    assert.match(check(route, 'references/boundaries.md')[0], /ships no language references; remove the routing line/);
});

test('only a reference of the same language may link a language reference', () => {
    const files = (path: string, content: string) => new Map([
        ['skills/demo/SKILL.md', ''], ['skills/demo/references/boundaries.md', ''], ['skills/demo/references/csharp.md', ''],
        ['skills/demo/references/csharp-hosting.md', '## Ports\n'], ['skills/demo/references/go.md', ''], ['skills/other/references/csharp.md', ''],
        [path, content],
    ]);
    const check = (path: string, content: string) => languageLinkProblems(files(path, content));
    for (const [path, content] of [
        ['skills/demo/SKILL.md', 'Read `references/<language>.md`, `references/csharp.md` or [boundaries](references/boundaries.md).\n```md\n[C#](references/csharp.md)\n```'],
        ['skills/demo/references/csharp.md', '[Hosting](csharp-hosting.md#ports), [other](../../other/references/csharp.md) and [boundaries](boundaries.md).'],
        ['skills/demo/references/go.md', '[The router](../SKILL.md).'],
    ]) assert.deepEqual(check(path, content), [], path);
    assert.match(check('skills/demo/SKILL.md', '[C#](references/csharp.md#ports)')[0], /^skills\/demo\/SKILL\.md: 'references\/csharp\.md#ports' links a csharp reference, which is installed only when csharp is selected/);
    assert.match(check('skills/demo/SKILL.md', '[C#](../other/references/csharp.md)')[0], /installed only when csharp is selected/);
    assert.match(check('skills/demo/references/boundaries.md', '[Hosting](csharp-hosting.md)')[0], /installed only when csharp is selected/);
    assert.match(check('skills/demo/references/go.md', '[C#](csharp.md)')[0], /links a csharp reference from a go reference/);
});

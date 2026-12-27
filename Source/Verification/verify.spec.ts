// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { mkdir, mkdtemp, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { afterEach, beforeEach, describe, it } from 'node:test';
import { packageProblems, retiredSkills } from './corpus-shape.ts';
import { verifyCorpus } from './verify.ts';

const marketplace = { plugins: [{ name: 'cratis', version: '1.0.0', source: { path: '.cratis/ai' }, skills: './skills' }] };
const skill = (name: string, description = 'Use when adding a demo.', body = 'Body.') => `---\nname: ${name}\ndescription: ${description}\n---\n\n# ${name}\n\n${body}\n`;

/** A complete, valid repository: one profile, one skill, one rule, one install fixture. */
function validRepository(): Record<string, string> {
    const json = (value: unknown) => JSON.stringify(value);
    return {
        '.cratis/ai/manifest.json': json({ profiles: ['cratis/application'], profileCatalog: 'profile-catalog.json' }),
        '.cratis/ai/profile-catalog.json': json({ publicProfiles: [{ id: 'cratis/application', availableTargets: ['demo-skill'] }] }),
        '.cratis/ai/mcp-servers.json': json({ schemaVersion: '1.0', servers: [{ id: 'demo', profiles: ['cratis/application'], transport: 'stdio', command: 'demo', args: [], description: 'Demo.' }] }),
        '.cratis/ai/plugin.json': json({ name: 'cratis', description: 'Demo.', version: '1.0.0', author: { name: 'Cratis' }, homepage: 'https://www.cratis.io', repository: 'https://github.com/Cratis/AI', license: 'MIT', keywords: ['cratis'], skills: './skills' }),
        '.cratis/ai/rules/general.md': 'Choose the **demo-skill** skill.\n',
        '.cratis/ai/skills/demo-skill/SKILL.md': skill('demo-skill'),
        '.claude-plugin/marketplace.json': json(marketplace),
        '.cursor-plugin/marketplace.json': json(marketplace),
        '.agents/plugins/marketplace.json': json(marketplace),
        '.github/plugin/marketplace.json': json(marketplace),
        'Evaluations/conformance/demo/fixture.json': json({ name: 'demo', profiles: ['cratis/application'], checks: [{ type: 'file_exists', phase: 'install', path: '.cratis/ai/rules/general.md' }] }),
    };
}

describe('verify corpus', () => {
    let root: string;
    beforeEach(async () => { root = await mkdtemp(join(tmpdir(), 'verify-corpus-')); });
    afterEach(async () => { await rm(root, { recursive: true, force: true }); });

    async function failuresFor(change: (files: Record<string, string | undefined>) => void): Promise<string[]> {
        const files: Record<string, string | undefined> = validRepository();
        change(files);
        for (const [path, content] of Object.entries(files)) {
            if (content === undefined) continue;
            await mkdir(dirname(join(root, path)), { recursive: true });
            await writeFile(join(root, path), content);
        }
        return (await verifyCorpus(root)).failures;
    }

    it('should pass a complete corpus', async () => {
        assert.deepEqual(await failuresFor(() => undefined), []);
    });

    it('should accept a marked public rule', async () => {
        assert.deepEqual(await failuresFor(files => {
            files['.cratis/ai/rules/demo.md'] = '---\naudience: public\n---\n\nRule.\n';
        }), []);
    });

    const handoffs = [
        { name: 'is present in every selection', composed: true, supported: undefined, filters: ['csharp', 'go'], failures: 0 },
        { name: 'is present in the only supported language', composed: true, supported: ['csharp'], filters: ['csharp'], failures: 0 },
        { name: 'exists only in another profile', composed: false, supported: undefined, filters: ['csharp', 'go'], failures: 1 },
        { name: 'is filtered out under Go', composed: true, supported: ['csharp'], filters: ['csharp', 'go'], failures: 1 },
        { name: 'is composed by Pi but not by the CLI', composed: true, supported: [], filters: ['csharp', 'go'], failures: 1 },
    ];

    for (const { name, composed, supported, filters, failures: expected } of handoffs) {
        it(`checks a cross-skill link whose target ${name}`, async () => {
            const failures = await failuresFor(files => {
                const ids = ['cratis/application', 'cratis/follow-up'];
                files['.cratis/ai/manifest.json'] = JSON.stringify({ profiles: ids, languages: filters });
                files['.cratis/ai/profile-catalog.json'] = JSON.stringify({ publicProfiles: [
                    { id: ids[0], composes: composed ? [ids[1]] : [], availableTargets: ['demo-skill'] },
                    { id: ids[1], languages: supported, availableTargets: ['follow-up'] },
                ] });
                files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'Read [the follow-up](../follow-up/SKILL.md).');
                files['.cratis/ai/skills/follow-up/SKILL.md'] = skill('follow-up', 'Use when completing a follow-up.');
            });
            assert.equal(failures.length, expected, failures.join('\n'));
        });
    }

    for (const [name, agents, failures] of [['an existing agent', ['reviewer'], 0], ['no agents', [], 0], ['an unknown agent', ['reveiwer'], 1]] as const) {
        it(`checks a profile's agents list naming ${name}`, async () => {
            const result = await failuresFor(files => {
                files['.cratis/ai/profile-catalog.json'] = JSON.stringify({ publicProfiles: [{ id: 'cratis/application', availableTargets: ['demo-skill'], agents }] });
                files['.cratis/ai/agents/reviewer.md'] = '# Reviewer\n';
            });
            assert.equal(result.length, failures, result.join('\n'));
        });
    }

    it('should accept an unpinned module and unlabelled authoring cases', async () => {
        assert.deepEqual(await failuresFor(files => {
            files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'Run `go get github.com/cratis/arc.go@latest`.');
            files['Evaluations/corpus-v2/skills/demo-skill/trigger.json'] = JSON.stringify([{ query: 'Add a demo.', shouldTrigger: true }]);
        }), []);
    });

    it('should accept language references routed by pattern', async () => {
        assert.deepEqual(await failuresFor(files => {
            files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'Read `references/<language>.md` for the project\'s SDK (`.csproj` → csharp, `go.mod` → go); only the languages the project uses are installed.');
            files['.cratis/ai/skills/demo-skill/references/csharp.md'] = '# C#\n';
            files['.cratis/ai/skills/demo-skill/references/go.md'] = '# Go\n';
        }), []);
    });

    it('should fail when the corpus directory is missing', async () => {
        assert.match((await verifyCorpus(root)).failures[0], /\.cratis\/ai is missing/);
    });

    it('measures the general cap in UTF-8 bytes', async () => {
        const general = '.cratis/ai/rules/general.md';
        const atCap = 'é'.repeat(2650);
        assert.deepEqual(await failuresFor(files => { files[general] = atCap; }), []);
        assert.equal((await failuresFor(files => { files[general] = atCap + '!'; })).length, 1);
    });

    const catalog = (profile: object) => JSON.stringify({ publicProfiles: [{ id: 'cratis/application', availableTargets: ['demo-skill'], ...profile }] });
    const defects: Array<[string, (files: Record<string, string | undefined>) => void, RegExp]> = [
        ['an empty skill tree', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = undefined; files['.cratis/ai/profile-catalog.json'] = catalog({ availableTargets: [] }); files['.cratis/ai/rules/general.md'] = 'Rule.\n'; }, /contains no skills/],
        ['a profile edge to an unknown profile', files => { files['.cratis/ai/profile-catalog.json'] = catalog({ composes: ['cratis/gone'] }); }, /composes unknown profile 'cratis\/gone'/],
        ['a profile target without a skill', files => { files['.cratis/ai/profile-catalog.json'] = catalog({ availableTargets: ['demo-skill', 'gone'] }); }, /targets missing skill 'gone'/],
        ['a skill no profile installs', files => { files['.cratis/ai/skills/other-skill/SKILL.md'] = skill('other-skill'); }, /'other-skill' is not reachable from any profile/],
        ['a manifest that omits a catalog profile', files => { files['.cratis/ai/manifest.json'] = JSON.stringify({ profiles: [] }); }, /manifest\.profiles is missing catalog profile/],
        ['a corpus skill in the prefix reserved for a repository\'s own skills', files => { files['.cratis/ai/skills/project-demo/SKILL.md'] = skill('project-demo'); files['.cratis/ai/profile-catalog.json'] = catalog({ availableTargets: ['demo-skill', 'project-demo'] }); }, /uses the 'project-' prefix, which is reserved/],
        ['a corpus rule in the name space the CLI reserves for a repository\'s own rules', files => { files['.cratis/ai/rules/project-notes.md'] = '---\naudience: public\n---\n\nNotes.\n'; }, /starts with 'project', which the CLI reserves/],
        ['a skill file that ends with a blank line', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill') + '\n'; }, /SKILL\.md: file ends with a blank line/],
        ['a skill named differently from its directory', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('other-name'); }, /name must match its directory/],
        ['a description without an invocation condition', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', 'Adds a demo.'); }, /must start with 'Use when' or 'Use before'/],
        ['a broken relative link', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'See [next](../gone/SKILL.md).'); }, /links to '\.\.\/gone\/SKILL\.md', which does not exist/],
        ['a reference the skill never names', files => { files['.cratis/ai/skills/demo-skill/references/detail.md'] = '# Detail\n'; }, /must directly reference 'references\/detail\.md'/],
        ['a linked language reference', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'Read `references/<language>.md` (`go.mod` → go) or [Go](references/go.md).'); files['.cratis/ai/skills/demo-skill/references/go.md'] = '# Go\n'; }, /SKILL\.md: 'references\/go\.md' links a go reference/],
        ['language references without a routing line', files => { files['.cratis/ai/skills/demo-skill/references/go.md'] = '# Go\n'; }, /has language references but never names the pattern/],
        ['a checkout-only path in skill content', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'Run the example in `Evaluations/corpus-v2/examples/demo/`.'); }, /SKILL\.md:\d+: skill content contains a checkout-only path/],
        ['a file-and-line citation in skill content', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'See Handler.cs:12 for proof.'); }, /SKILL\.md:\d+: skill content contains a source citation/],
        ['a product version citation in skill content', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'Verified against Arc@v20.65.0.'); }, /skill content contains a source citation/],
        ['a Cratis package version in skill content', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'Requires Chronicle 19.195 or later.'); }, /skill content contains a Cratis package version/],
        ['a backticked Cratis package version in skill content', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'Needs `Cratis.Arc` 25.62.0 or later.'); }, /skill content contains a Cratis package version/],
        ['a lower-case Cratis package version in skill content', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'Needs `cratis-arc` 1.7.0 or `arc.go` 0.8.0.'); }, /skill content contains a Cratis package version/],
        ['a Cratis CLI version in skill content', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'Run `cratis screenplay guide` (CLI 3.171.0+).'); }, /skill content contains a Cratis package version/],
        ['a pinned Cratis install command', files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'Run `npm install @cratis/arc@24.9.0`.'); }, /skill content contains a Cratis package version/],
        ['a Cratis package version in a rule', files => { files['.cratis/ai/rules/general.md'] = 'Use Arc v25.3 for this.\n'; }, /rule contains a Cratis package version/],
        ['a rule naming a skill that does not exist', files => { files['.cratis/ai/rules/general.md'] = 'Choose the **gone-skill** skill.\n'; }, /gone-skill/],
        ['an unmarked rule', files => { files['.cratis/ai/rules/demo.md'] = '---\napplyTo: "**/*.cs"\n---\n\nRule.\n'; }, /demo\.md: rule declares no audience/],
        ['an engineering rule in public profiles', files => { files['.cratis/ai/rules/demo.md'] = '---\naudience: engineering\n---\n\nRule.\n'; }, /engineering rule reaches public profiles/],
        ['a missing general rule', files => { files['.cratis/ai/rules/general.md'] = undefined; files['.cratis/ai/rules/framework.md'] = 'Rule.\n'; }, /rules\/general\.md is missing/],
        ['an MCP server for an unknown profile', files => { files['.cratis/ai/mcp-servers.json'] = files['.cratis/ai/mcp-servers.json']!.replace('cratis/application', 'cratis/gone'); }, /must select known profiles/],
        ['a marketplace pointing outside the corpus', files => { files['.claude-plugin/marketplace.json'] = JSON.stringify({ plugins: [{ source: { path: 'elsewhere' }, skills: './skills' }] }); }, /\.claude-plugin\/marketplace\.json must expose the canonical/],
        ['no install fixture', files => { files['Evaluations/conformance/demo/fixture.json'] = undefined; }, /requires at least one install fixture/],
        ['fixtures without an install-phase check', files => { files['Evaluations/conformance/demo/fixture.json'] = JSON.stringify({ name: 'demo', checks: [{ type: 'file_exists', phase: 'result', path: 'a' }] }); }, /requires at least one install-phase check/],
        ['an install fixture for an unknown profile', files => { files['Evaluations/conformance/demo/fixture.json'] = files['Evaluations/conformance/demo/fixture.json']!.replace('cratis/application', 'cratis/gone'); }, /selects unknown profile 'cratis\/gone'/],
        ['an example for a skill that does not exist', files => { files['Evaluations/corpus-v2/examples/gone-skill/README.md'] = 'Example.\n'; }, /examples\/gone-skill names no skill/],
        ['authoring cases naming another skill', files => { files['Evaluations/corpus-v2/skills/demo-skill/trigger.json'] = JSON.stringify({ skill: 'other', queries: [] }); }, /trigger\.json must name the skill 'demo-skill'/],
    ];

    const migrationId = 'cratis/migrate/arc-24-to-25';
    const migrationSkill = 'cratis-migrate-arc-24-to-25';
    const migrationProfile = (profile: object = {}) => ({ id: migrationId, description: 'Temporary.', composes: [], availableTargets: [migrationSkill], migration: { product: 'arc', from: 24, to: 25 }, ...profile });
    /** The valid repository plus a migration profile and its skill; `catalog` rewrites the catalog around them. */
    const withMigration = (files: Record<string, string | undefined>, catalogChange: (catalog: { publicProfiles: Array<Record<string, unknown>>; engineeringProfiles?: Array<Record<string, unknown>> }) => void = () => undefined, body = 'Move from Arc 24 to Arc 25.') => {
        const document: { publicProfiles: Array<Record<string, unknown>>; engineeringProfiles?: Array<Record<string, unknown>> } = { publicProfiles: [{ id: 'cratis/application', availableTargets: ['demo-skill'] }, migrationProfile()] };
        catalogChange(document);
        files['.cratis/ai/manifest.json'] = JSON.stringify({ profiles: [...document.publicProfiles, ...document.engineeringProfiles ?? []].map(profile => profile.id), profileCatalog: 'profile-catalog.json' });
        files['.cratis/ai/profile-catalog.json'] = JSON.stringify(document);
        files[`.cratis/ai/skills/${migrationSkill}/SKILL.md`] = skill(migrationSkill, 'Use when upgrading from Arc 24 to Arc 25.', body);
    };
    const editMigration = (profile: object) => (files: Record<string, string | undefined>) => withMigration(files, document => { document.publicProfiles[1] = migrationProfile(profile); });

    it('should accept a migration profile with a versioned Cratis package in its skill', async () => {
        assert.deepEqual(await failuresFor(files => withMigration(files, undefined, 'Raise Cratis.Arc 25.0 together with its siblings.')), []);
    });

    it('should reject a Cratis package version in an ordinary skill', async () => {
        const failures = await failuresFor(files => { files['.cratis/ai/skills/demo-skill/SKILL.md'] = skill('demo-skill', undefined, 'Raise Cratis.Arc 25.0 together with its siblings.'); });
        assert.ok(failures.some(failure => /Cratis package version/.test(failure)), failures.join('\n'));
    });

    it('should still reject a source citation in a migration skill', async () => {
        const failures = await failuresFor(files => withMigration(files, undefined, 'See Handler.cs:12 and Arc@v25.0.0.'));
        assert.ok(failures.some(failure => /source citation/.test(failure)), failures.join('\n'));
    });

    const migrationDefects: Array<[string, (files: Record<string, string | undefined>) => void, RegExp]> = [
        ['a malformed migration profile id', editMigration({ id: 'cratis/migrate/arc-24' }), /must be named cratis\/migrate/],
        ['null migration metadata', editMigration({ migration: null }), /requires migration metadata/],
        ['migration metadata that disagrees with the id', editMigration({ migration: { product: 'arc', from: 23, to: 25 } }), /metadata that disagrees with its id/],
        ['a migration that does not move to a later major', editMigration({ id: 'cratis/migrate/arc-25-to-25', availableTargets: ['cratis-migrate-arc-25-to-25'], migration: { product: 'arc', from: 25, to: 25 } }), /later major/],
        ['a migration profile that composes another profile', editMigration({ composes: ['cratis/application'] }), /must not compose/],
        ['a profile that composes a migration profile', files => withMigration(files, document => { document.publicProfiles[0].composes = [migrationId]; }), /composes migration profile/],
        ['a featured migration profile', editMigration({ featured: true }), /must not be featured/],
        ['a migration profile with another target', editMigration({ availableTargets: ['demo-skill'] }), /must target exactly 'cratis-migrate-arc-24-to-25'/],
        ['a migration skill targeted by an ordinary profile', files => withMigration(files, document => { document.publicProfiles[0].availableTargets = ['demo-skill', migrationSkill]; }), /targets migration skill/],
        ['migration metadata on an ordinary profile', files => withMigration(files, document => { document.publicProfiles[0].migration = { product: 'arc', from: 24, to: 25 }; }), /has migration metadata but is not named/],
        ['a migration profile outside publicProfiles', files => withMigration(files, document => { document.engineeringProfiles = [document.publicProfiles.pop()!]; }), /must be defined in publicProfiles/],
    ];

    for (const [name, change, expected] of migrationDefects) {
        it(`should reject ${name}`, async () => {
            const failures = await failuresFor(change);
            assert.ok(failures.some(failure => expected.test(failure)), failures.join('\n') || 'no failures');
        });
    }

    it('should accept a valid migration profile', async () => {
        assert.deepEqual(await failuresFor(files => withMigration(files)), []);
    });

    for (const [name, change, expected] of defects) {
        it(`should reject ${name}`, async () => {
            const failures = await failuresFor(change);
            assert.ok(failures.some(failure => expected.test(failure)), failures.join('\n') || 'no failures');
        });
    }
});

it('rejects an installed retired skill and an otherwise valid competing description', () => {
    const files = new Map([['skills/demo/SKILL.md', skill('demo')]]);
    assert.deepEqual(packageProblems(files, retiredSkills), []);
    const retired = retiredSkills.values().next().value!;
    assert.equal(packageProblems(new Map([...files, [`skills/${retired}/LICENSE`, 'text']]), retiredSkills).length, 1);
    assert.equal(packageProblems(new Map([...files, ['skills/another/SKILL.md', skill('another')]]), retiredSkills).length, 1);
});

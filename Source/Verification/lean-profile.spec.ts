// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { describe, it } from 'node:test';
import { universalRules } from '../../.cratis/ai/harnesses/pi/extensions/shared/rules.ts';
import { type Profile, type Selector, skillClosure } from './profile-closure.ts';
import { backtickedSkillProblems } from './profile-links.ts';

const root = resolve(import.meta.dirname, '../..');
const corpus = join(root, '.cratis/ai');
const leanProfile = 'cratis/modeling/screenplay-stage';
const genericSkills = ['cratis-arc-write-localized-text', 'cratis-code-review', 'cratis-commits-and-pull-requests', 'cratis-performance-review', 'cratis-rtk', 'cratis-security-review'];
/** The commit before the lean profile, whose catalog the profiles people select are compared with. */
const baseCommit = 'b3d4dd9e9';

const profilesOf = (catalog: string): Profile[] => {
    const parsed = JSON.parse(catalog) as { publicProfiles?: Profile[]; engineeringProfiles?: Profile[] };
    return [...parsed.publicProfiles ?? [], ...parsed.engineeringProfiles ?? []];
};
const byId = (profiles: Profile[]) => new Map(profiles.map(profile => [profile.id, profile]));
const closure = (profiles: Profile[], id: string, languages: string[], selector: Selector) => skillClosure(byId(profiles), { profiles: [id], languages }, selector);
const current = profilesOf(readFileSync(join(corpus, 'profile-catalog.json'), 'utf8'));

describe('the model-only profile', () => {
    it('installs no generic engineering skill, whichever channel resolves it', () => {
        for (const selector of ['cli', 'pi'] as const) {
            const skills = closure(current, leanProfile, [], selector);
            assert.ok(skills.includes('cratis-modeling-design-event-model') && skills.includes('cratis-stage-run-sandbox'), selector);
            assert.deepEqual(skills.filter(skill => genericSkills.includes(skill)), [], selector);
        }
    });

    it('asks the installer for no agent', () => {
        assert.deepEqual((current.find(profile => profile.id === leanProfile) as { agents?: string[] }).agents, []);
    });

    const baseline = spawnSync('git', ['show', `${baseCommit}:.cratis/ai/profile-catalog.json`], { cwd: root, encoding: 'utf8' });
    it('retains existing profile skills except the generic skills removed from standalone Screenplay and Stage', { skip: baseline.status !== 0 && `${baseCommit} is not in this clone` }, () => {
        const before = profilesOf(baseline.stdout);
        const own = (profile: Profile) => (profile.languages ?? []).filter(language => language !== 'language-agnostic');
        const selections = (profile: Profile) => own(profile).length ? [[], own(profile)] : [[], ['csharp'], ['typescript'], ['csharp', 'typescript'], ['python'], ['go']];
        const lost = before.filter(profile => profile.id !== leanProfile).flatMap(profile => selections(profile).flatMap(selection => (['cli', 'pi'] as const).flatMap(selector => {
            const after = new Set(closure(current, profile.id, selection, selector));
            const allowedLosses = profile.id === 'cratis/screenplay' ? genericSkills
                : profile.id === 'cratis/stage' ? genericSkills.filter(skill => skill !== 'cratis-arc-write-localized-text') : [];
            return closure(before, profile.id, selection, selector).filter(skill => !after.has(skill) && !allowedLosses.includes(skill))
                .map(skill => `${profile.id} [${selection}] ${selector}: ${skill}`);
        })));
        assert.deepEqual(lost, []);
    });
});

describe('the dangling skill name check', () => {
    const profiles: Profile[] = [{ id: 'lean', availableTargets: ['cratis-alpha'] }, { id: 'cratis/other', availableTargets: ['cratis-beta-one'] }, { id: 'cratis/third', availableTargets: [] }];
    const check = (line: string) => backtickedSkillProblems(new Map([
        ['skills/cratis-alpha/SKILL.md', `# Alpha\n\n${line}\n`], ['skills/cratis-beta-one/SKILL.md', '# Beta\n'],
    ]), profiles, ['lean']);

    for (const [name, line] of [
        ['a skill the profile does not install', 'Continue with `cratis-beta-one`.'],
        ['a skill that names a profile that does not exist', 'Continue with `cratis-beta-one` (profile `cratis/typo`).'],
        ['a skill that names a profile that does not install it', 'Continue with `cratis-beta-one` (profile `cratis/third`).'],
        ['a skill under a prefix line that names the wrong profile', '`cratis-beta-*` skills are in profile `cratis/third`.\n\nContinue with `cratis-beta-one`.'],
    ] as const) {
        it(`fails ${name}`, () => {
            assert.equal(check(line).length, 1);
        });
    }

    for (const [name, line] of [
        ['an installed skill', 'Continue with `cratis-alpha`.'],
        ['a skill that names the profile installing it', 'Continue with `cratis-beta-one` (profile `cratis/other`).'],
        ['a skill used only where installed', 'Use `cratis-beta-one` where installed.'],
        ['a skill under a prefix line that names the profile installing it', '`cratis-beta-*` skills are in profile `cratis/other`.\n\nContinue with `cratis-beta-one`.'],
        ['a table row under a header that names the profile installing it', '| Skill (profile `cratis/other`) |\n| --- |\n| `cratis-beta-one` |'],
    ] as const) {
        it(`passes ${name}`, () => {
            assert.deepEqual(check(line), []);
        });
    }
});

/** Count the profile's universal rules and one index line per skill, plus agents for installers that load them all. */
function alwaysLoadedBytes(profile: string, languages: string[], includeAgents: boolean): number {
    const field = (content: string, name: string) => new RegExp(`^${name}:\\s*(.*)$`, 'm').exec(/^---\r?\n([\s\S]*?)\r?\n---/.exec(content)?.[1] ?? '')?.[1].trim().replace(/^"|"$/g, '') ?? '';
    const bytes = (text: string) => Buffer.byteLength(text, 'utf8');
    const work = join(root, '.ai-work');
    mkdirSync(work, { recursive: true });
    const project = mkdtempSync(join(work, 'lean-profile-'));
    let universal: string[];
    try {
        mkdirSync(join(project, '.cratis'));
        writeFileSync(join(project, '.cratis', 'ai.json'), JSON.stringify({ profiles: [profile], languages }));
        symlinkSync(corpus, join(project, '.cratis', 'ai'), 'dir');
        universal = universalRules(project).map(rule => rule.content);
    } finally {
        rmSync(project, { recursive: true });
    }
    const entry = (path: string, fallback: string) => {
        const content = readFileSync(path, 'utf8');
        return `- ${field(content, 'name') || fallback}: ${field(content, 'description')}\n`;
    };
    const skills = closure(current, profile, languages, 'cli').map(skill => entry(join(corpus, 'skills', skill, 'SKILL.md'), skill));
    const agents = includeAgents ? readdirSync(join(corpus, 'agents')).filter(name => name.endsWith('.md')).map(name => entry(join(corpus, 'agents', name), name.slice(0, -3))) : [];
    return [...universal, ...skills, ...agents].reduce((total, text) => total + bytes(text), 0);
}

/** Model-only install size, rounded up to the next 100 bytes. Re-measure before raising. */
const alwaysLoadedCeilingBytes = 12400;

it('keeps the model-only install within its always-loaded budget', () => {
    const bytes = alwaysLoadedBytes(leanProfile, [], true);
    assert.ok(bytes <= alwaysLoadedCeilingBytes, `${bytes} bytes of always-loaded content exceed ${alwaysLoadedCeilingBytes}.`);
});

const leanApplication = 'cratis/application/csharp-react';
const applicationLanguages = ['csharp', 'react', 'typescript'];
const applicationRoute = [
    'cratis-arc-declare-command',
    'cratis-arc-expose-query',
    'cratis-arc-react-bind-slice',
    'cratis-arc-validate-command',
    'cratis-chronicle-constrain-append',
    'cratis-chronicle-project-view',
    'cratis-chronicle-protect-decision',
    'cratis-chronicle-react-to-fact',
    'cratis-components-display-list',
    'cratis-components-submit-form',
    'cratis-fundamentals-concept',
    'cratis-platform-deliver-slice',
    'cratis-platform-diagnose-slice',
    'cratis-platform-start-application',
    'cratis-specifications-exercise-backend',
];
const selectors = ['cli', 'pi'] as const;

/** The catalog before the lean application profile was added. */
const applicationBase = '8846bd4589bce3073d3413cf8c147ae6c55fdc1f';

/** All language-filter combinations, including the unfiltered selection and a filter matching only language-agnostic. */
function languageSelections(profiles: Profile[]): string[][] {
    const languages = new Set(profiles.flatMap(profile => profile.languages ?? []));
    return [...languages].reduce<string[][]>((filters, language) => [...filters, ...filters.map(filter => [...filter, language])], [[]]);
}

function lostSkills(before: Profile[], after: Profile[], selector: Selector): string[] {
    const baseline = byId(before);
    const currentProfiles = byId(after);
    const lost = new Set<string>();
    for (const languages of languageSelections([...before, ...after])) {
        for (const { id } of before) {
            const selection = { profiles: [id], languages };
            const kept = new Set(skillClosure(currentProfiles, selection, selector));
            const missing = skillClosure(baseline, selection, selector).filter(skill => !kept.has(skill));
            missing.forEach(skill => lost.add(`${id} ${selector}: ${skill}`));
        }
    }
    return [...lost];
}

describe('the lean C# and React application profile', () => {
    it('installs exactly the code-first route in CLI and Pi without requesting agents', () => {
        for (const selector of selectors) {
            assert.deepEqual(closure(current, leanApplication, applicationLanguages, selector), applicationRoute, selector);
        }
        assert.deepEqual((current.find(profile => profile.id === leanApplication) as { agents?: string[] })?.agents, []);
    });

    // Round the measured UTF-8 sizes to the next 100. Recalibrate against 2,500 cl100k tokens before raising either ceiling.
    for (const [install, includeAgents, ceiling] of [
        ['without agents', false, 11800],
        ['with legacy installers that include all agents', true, 12600],
    ] as const) {
        it(`keeps the always-loaded text within budget ${install}`, () => {
            const bytes = alwaysLoadedBytes(leanApplication, applicationLanguages, includeAgents);
            assert.ok(bytes <= ceiling, `${bytes} bytes of always-loaded content exceed ${ceiling}.`);
        });
    }

    const baseline = spawnSync('git', ['show', `${applicationBase}:.cratis/ai/profile-catalog.json`], { cwd: root, encoding: 'utf8' });
    it('retains every skill existing profiles installed before this profile was added', { skip: baseline.status !== 0 && `${applicationBase} is not in this clone` }, () => {
        const before = profilesOf(baseline.stdout);
        assert.deepEqual(selectors.flatMap(selector => lostSkills(before, current, selector)), []);
    });
});

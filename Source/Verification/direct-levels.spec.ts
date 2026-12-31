// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { describe, it } from 'node:test';
import { type Profile, skillClosure } from './profile-closure.ts';
import { frontmatterValue } from './profile-links.ts';
import { publiclyDelivered } from './rule-audience.ts';

const root = resolve(import.meta.dirname, '../..');
const corpus = join(root, '.cratis/ai');
const holdoutPath = 'Evaluations/corpus-v2/skills/cratis-direct-start-work/holdout.json';
/** The install the scenarios are graded against, and the clean control that keeps the shared workflow skill but not the level guidance. */
const candidateProfile = 'cratis/direct';
const controlProfile = 'cratis/engineering/core';
const owningSkill = 'cratis-direct-start-work';
const catalogReference = '.cratis/ai/skills/cratis-engineering-work-in-direct/references/direct-tools.md';

type Arm = 'candidate-only' | 'control' | 'both';

interface Assertion { decision: string; arm: Arm; reachedBy?: string[]; forbidden?: string[] }
interface Scenario { id: number; name: string; dimension: string; prompt: string; expected_output: string; assertions: Assertion[] }
interface RoutingCase { request: string; expectedSkill: string | null }
interface Holdout { skill_name: string; scenarios: Scenario[]; routing: RoutingCase[] }

interface Guidance { profile: string; files: Array<{ path: string; content: string }>; skills: string[]; text: string }

const catalog = JSON.parse(readFileSync(join(corpus, 'profile-catalog.json'), 'utf8')) as { publicProfiles?: Profile[]; engineeringProfiles?: Profile[] };
const profiles = [...catalog.publicProfiles ?? [], ...catalog.engineeringProfiles ?? []];
const byId = new Map(profiles.map(profile => [profile.id, profile]));
const holdout = JSON.parse(readFileSync(join(root, holdoutPath), 'utf8')) as Holdout;

/** Markdown emphasis and code ticks carry no decision, so the scenarios can be written as prose. */
const readable = (content: string) => content.replace(/[*`]/g, '').replace(/\s+/g, ' ');

function profileClosure(id: string): Set<string> {
    const reached = new Set([id]);
    for (const current of reached) for (const child of byId.get(current)?.composes ?? []) if (byId.has(child)) reached.add(child);
    return reached;
}

function markdownUnder(directory: string): Array<{ path: string; content: string }> {
    if (!existsSync(directory)) return [];
    return readdirSync(directory, { withFileTypes: true }).flatMap(entry => {
        const path = join(directory, entry.name);
        if (entry.isDirectory()) return markdownUnder(path);
        return entry.isFile() && entry.name.endsWith('.md') ? [{ path, content: readFileSync(path, 'utf8') }] : [];
    });
}

/** Everything an install of one profile delivers as guidance: its rules, its skills and the references they carry. */
function installedGuidance(profile: string): Guidance {
    const reachedProfiles = profileClosure(profile);
    const skills = skillClosure(byId, { profiles: [profile], languages: [] }, 'cli');
    const rules = markdownUnder(join(corpus, 'rules'))
        .filter(({ content }) => publiclyDelivered(frontmatterValue(content, 'profile'), reachedProfiles));
    const files = [...rules, ...skills.flatMap(skill => markdownUnder(join(corpus, 'skills', skill)))]
        .map(({ path, content }) => ({ path: path.slice(root.length + 1), content }));
    return { profile, files, skills, text: readable(files.map(file => file.content).join('\n\n')) };
}

const candidate = installedGuidance(candidateProfile);
const control = installedGuidance(controlProfile);

const reaches = (guidance: Guidance, patterns: string[]) => patterns.some(pattern => new RegExp(pattern, 'i').test(guidance.text));
const names = (guidance: Guidance, patterns: string[]) => patterns.filter(pattern => new RegExp(pattern, 'i').test(guidance.text));

describe('the arms the held-out scenarios are graded against', () => {
    it('resolves a candidate that installs the level guidance and a control that does not', () => {
        assert.ok(candidate.skills.includes(owningSkill), `${candidateProfile} must install ${owningSkill}`);
        assert.ok(!control.skills.includes(owningSkill), `${controlProfile} must not install ${owningSkill}`);
        assert.ok(control.skills.includes('cratis-engineering-work-in-direct'), 'the control keeps the shared Direct workflow skill');
        assert.ok(candidate.files.some(file => file.path === '.cratis/ai/rules/direct.md'), 'the candidate delivers the Direct profile rule');
        assert.ok(!control.files.some(file => file.path === '.cratis/ai/rules/direct.md'), 'the control does not deliver the Direct profile rule');
    });

    it('covers every dimension the request named', () => {
        const required = ['level-story', 'level-issue', 'level-task', 'search-before-creating', 'filtered-install', 'must-not-have'];
        const covered = new Set(holdout.scenarios.map(scenario => scenario.dimension));
        assert.deepEqual(required.filter(dimension => !covered.has(dimension)), []);
        assert.equal(holdout.skill_name, owningSkill);
        for (const scenario of holdout.scenarios) assert.ok(scenario.prompt.length > 0 && scenario.expected_output.length > 0 && scenario.assertions.length > 0, scenario.name);
    });
});

describe('the held-out level scenarios, graded against the candidate install', () => {
    for (const scenario of holdout.scenarios) {
        for (const assertion of scenario.assertions) {
            it(`${scenario.name}: ${assertion.decision}`, () => {
                if (assertion.reachedBy) {
                    const expected = assertion.arm === 'control' ? control : candidate;
                    assert.ok(reaches(expected, assertion.reachedBy), `no form of this decision is reachable in the ${expected.profile} install`);
                    if (assertion.arm === 'candidate-only') {
                        assert.deepEqual(names(control, assertion.reachedBy), [], `the clean control already decides this, so the scenario does not measure the change`);
                    }
                    if (assertion.arm === 'both') assert.ok(reaches(control, assertion.reachedBy), `the decision is missing from the ${control.profile} install`);
                }
                for (const guidance of [candidate, control]) {
                    assert.deepEqual(names(guidance, assertion.forbidden ?? []), [], `${guidance.profile} names something the scenario forbids`);
                }
            });
        }
    }

    it('states the denominator it was graded over', () => {
        const assertions = holdout.scenarios.flatMap(scenario => scenario.assertions);
        const graded = assertions.filter(assertion => assertion.reachedBy || assertion.forbidden);
        assert.equal(graded.length, assertions.length, 'every held-out assertion must be gradable');
        assert.ok(assertions.filter(assertion => assertion.arm === 'candidate-only').length >= holdout.scenarios.length - 2,
            'most decisions must be ones the clean control does not already make');
    });
});

describe('the routing cases of the held-out set', () => {
    for (const route of holdout.routing) {
        it(`routes to ${route.expectedSkill ?? 'no Cratis skill'}: ${route.request.slice(0, 60)}...`, () => {
            if (route.expectedSkill === null) return;
            assert.ok(existsSync(join(corpus, 'skills', route.expectedSkill, 'SKILL.md')), `${route.expectedSkill} is not a skill in the corpus, so the case is invalid`);
            assert.ok(candidate.skills.includes(route.expectedSkill), `${candidateProfile} does not install ${route.expectedSkill}, so the case is invalid rather than a routing miss`);
        });
    }
});

describe('the level guidance the install delivers', () => {
    const tableHeader = /\|\s*Level\s*\|\s*Choose it when\s*\|/i;

    it('holds one decision table, in the skill that owns it', () => {
        const carrying = candidate.files.filter(file => tableHeader.test(file.content)).map(file => file.path);
        assert.deepEqual(carrying, [`.cratis/ai/skills/${owningSkill}/SKILL.md`]);
    });

    it('states each level with the condition that chooses it, and keeps the profile rule agreeing without a second table', () => {
        const skill = candidate.files.find(file => file.path === `.cratis/ai/skills/${owningSkill}/SKILL.md`)?.content ?? '';
        const rows = skill.split('\n').filter(line => tableHeader.test(line) || /^\|\s*\*\*(Story|Issue|Task on an issue)\*\*\s*\|/.test(line));
        assert.equal(rows.length, 4, 'the table must carry exactly the three levels');
        const rule = readable(candidate.files.find(file => file.path === '.cratis/ai/rules/direct.md')?.content ?? '');
        for (const condition of ['several independently shippable slices', 'more than one repository', 'one clear shippable change', 'a step inside that issue']) {
            assert.ok(rule.includes(condition), `the profile rule must state '${condition}'`);
        }
        assert.ok(!/\|\s*---/.test(rule), 'the profile rule must carry no second table');
    });

    it('names no Direct tool the installed catalog does not document', () => {
        const documented = new Set(readFileSync(join(root, catalogReference), 'utf8').match(/direct_[a-z_]+/g) ?? []);
        const used = candidate.files
            .filter(file => file.path === '.cratis/ai/rules/direct.md' || file.path.startsWith(`.cratis/ai/skills/${owningSkill}/`))
            .flatMap(file => file.content.match(/direct_[a-z_]+/g) ?? []);
        assert.deepEqual([...new Set(used)].filter(name => !documented.has(name)), []);
    });
});

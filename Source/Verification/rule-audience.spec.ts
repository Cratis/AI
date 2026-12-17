// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import type { Profile } from './profile-closure.ts';
import { publiclyDelivered, ruleAudienceProblems } from './rule-audience.ts';

const profiles: Profile[] = [
    { id: 'cratis/application' },
    { id: 'cratis/codescene' },
    { id: 'cratis/engineering', composes: ['cratis/engineering/core'] },
    { id: 'cratis/engineering/core' },
];
const publicProfileIds = new Set(['cratis/application', 'cratis/codescene']);
const rule = (frontmatter: string) => [{ path: 'rules/demo.md', content: `---\n${frontmatter}\n---\n\nRule.\n` }];
const problemsFor = (frontmatter: string) => ruleAudienceProblems(rule(frontmatter), profiles, publicProfileIds);

function assertProblem(problems: string[], expected: RegExp): void {
    assert.equal(problems.length, 1, problems.join('\n'));
    assert.match(problems[0], expected);
}

describe('rule audience', () => {
    it('should accept a public rule without a profile', () => {
        assert.deepEqual(problemsFor('audience: public'), []);
    });

    it('should accept an engineering rule behind framework', () => {
        assert.deepEqual(problemsFor('profile: framework\naudience: engineering'), []);
    });

    it('should accept general.md without frontmatter', () => {
        assert.deepEqual(ruleAudienceProblems([{ path: 'rules/general.md', content: 'Rule.\n' }], profiles, publicProfileIds), []);
    });

    it('should reject a rule without an audience', () => {
        assertProblem(problemsFor('applyTo: "**/*.cs"'), /declares no audience/);
    });

    it('should reject an unknown audience', () => {
        assertProblem(problemsFor('audience: internal'), /audience 'internal' is not/);
    });

    it('should reject an engineering rule without a profile', () => {
        assertProblem(problemsFor('audience: engineering'), /engineering rule reaches public profiles \(profile: none\)/);
    });

    it('should reject an engineering rule behind a public profile', () => {
        assertProblem(problemsFor('profile: cratis/codescene\naudience: engineering'), /reaches public profiles/);
    });

    it('should reject an engineering rule a public profile reaches by composition', () => {
        const composedProfiles = [{ id: 'cratis/application', composes: ['cratis/x'] }, { id: 'cratis/x' }, ...profiles.slice(1)];
        const problems = ruleAudienceProblems(rule('profile: cratis/x\naudience: engineering'), composedProfiles, publicProfileIds);
        assertProblem(problems, /reaches public profiles/);
    });

    it('should reject a public rule only engineering profiles install', () => {
        assertProblem(problemsFor('profile: framework\naudience: public'), /mark it 'audience: engineering'/);
    });

    const selectors = [
        [undefined, true],
        ['application', true],
        ['framework', false],
        ['cratis/codescene', true],
        ['cratis/engineering/core', false],
        ['cratis/codescene/child', false],
    ] as const;

    for (const [selector, expected] of selectors) {
        it(`should ${expected ? '' : 'not '}deliver profile ${selector ?? 'none'} publicly`, () => {
            assert.equal(publiclyDelivered(selector, publicProfileIds), expected);
        });
    }
});

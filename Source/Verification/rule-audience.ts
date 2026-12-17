// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { basename } from 'node:path';
import type { Profile } from './profile-closure.ts';
import { frontmatterValue } from './profile-links.ts';

export const ruleAudiences = ['public', 'engineering'] as const;

// The always-loaded root instructions do not have frontmatter.
const implicitlyPublic = new Set(['general.md']);

export function publiclyDelivered(selector: string | undefined, publicClosure: ReadonlySet<string>): boolean {
    if (selector === 'application') return [...publicClosure].some(id => id.startsWith('cratis/application'));
    if (selector === 'framework') return [...publicClosure].some(id => id.startsWith('cratis/engineering'));
    if (selector?.startsWith('cratis/')) return [...publicClosure].some(id => id === selector || id.startsWith(`${selector}/`));
    return true;
}

function publicProfileClosure(profiles: ReadonlyArray<Profile>, publicProfileIds: ReadonlySet<string>): ReadonlySet<string> {
    const byId = new Map(profiles.map(profile => [profile.id, profile]));
    const reached = new Set([...publicProfileIds].filter(id => byId.has(id)));
    for (const id of reached) {
        for (const child of byId.get(id)?.composes ?? []) {
            if (byId.has(child)) reached.add(child);
        }
    }
    return reached;
}

function deliveryProblem(audience: typeof ruleAudiences[number], selector: string | undefined, publicClosure: ReadonlySet<string>): string | undefined {
    const reachesPublic = publiclyDelivered(selector, publicClosure);
    if (audience === 'engineering' && reachesPublic) return `engineering rule reaches public profiles (profile: ${selector ?? 'none'}); give it an engineering-only profile such as 'framework'.`;
    if (audience === 'public' && !reachesPublic) return `public rule installs only with engineering profiles (profile: ${selector}); mark it 'audience: engineering'.`;
}

export function ruleAudienceProblems(rules: ReadonlyArray<{ path: string; content: string }>, profiles: ReadonlyArray<Profile>, publicProfileIds: ReadonlySet<string>): string[] {
    const publicClosure = publicProfileClosure(profiles, publicProfileIds);
    const [publicAudience, engineeringAudience] = ruleAudiences;
    return rules.flatMap(({ path, content }) => {
        if (implicitlyPublic.has(basename(path))) return [];
        const audience = frontmatterValue(content, 'audience');
        if (!audience) return [`${path}: rule declares no audience; add 'audience: public' or 'audience: engineering' to its frontmatter.`];
        if (audience !== publicAudience && audience !== engineeringAudience) return [`${path}: audience '${audience}' is not 'public' or 'engineering'.`];
        const problem = deliveryProblem(audience, frontmatterValue(content, 'profile'), publicClosure);
        return problem ? [`${path}: ${problem}`] : [];
    });
}

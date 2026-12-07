// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { type InstalledFiles, localLinks } from './installed-links.ts';
import { type Profile, skillClosure } from './profile-closure.ts';

interface Handoff { path: string; link: string; source: string; destination: string }

function skillOf(path: string): string | undefined {
    return /^skills\/([^/]+)\//.exec(path)?.[1];
}

function crossSkillHandoffs(files: InstalledFiles): Handoff[] {
    return [...files].flatMap(([path, content]) => {
        const source = skillOf(path);
        if (!source || !path.endsWith('.md')) return [];
        return localLinks(path, content).flatMap(({ link, target }) => {
            if (!target || !files.has(target)) return []; // The whole-package check reports missing paths.
            const destination = skillOf(target);
            return destination && destination !== source ? [{ path, link, source, destination }] : [];
        });
    });
}

function* profileClosures(profiles: Profile[], languages: string[]) {
    const byId = new Map(profiles.map(profile => [profile.id, profile]));
    // Each profile that contributes a source is also tested as an explicit root. It keeps its source
    // under a singleton filter; any target reached there remains reachable as more languages are added.
    const filters = [[], ...languages.map(language => [language])];
    for (const { id } of profiles) {
        for (const languages of filters) {
            for (const selector of ['cli', 'pi'] as const) {
                const installed = new Set(skillClosure(byId, { profiles: [id], languages }, selector));
                yield { id, languages, selector, installed };
            }
        }
    }
}

/** A relative handoff is valid only when every selection containing its source also contains its destination. */
export function profileLinkProblems(files: InstalledFiles, profiles: Profile[], languages: string[]): string[] {
    const handoffs = crossSkillHandoffs(files);
    if (!handoffs.length) return [];
    const selections = [...profileClosures(profiles, languages)];
    return handoffs.flatMap(({ path, link, source, destination }) => {
        const witness = selections.find(({ installed }) => installed.has(source) && !installed.has(destination));
        if (!witness) return [];
        const { id, selector, languages } = witness;
        return [`${path}: '${link}' leaves the ${selector} selection '${id}' with languages [${languages.join(', ')}].`];
    }).sort();
}

/** The profiles whose installed text must name only skills they install. #1471 extends this to the application profiles. */
export const leanProfileIds = ['cratis/modeling/screenplay-stage'];

/** A mention is allowed when its own line says which profile installs the skill, or that it is only used where installed. */
const marked = /\bprofile `cratis\/[^`]+`|\b(?:where|if) installed/i;
const backticked = /`(cratis-[a-z0-9]+(?:-[a-z0-9]+)*)`/g;
const extension = (pattern: string) => /\.([^./]+)$/.exec(pattern.slice(pattern.lastIndexOf('/') + 1))?.[1];
const guardedExtensions = new Set(['cs', 'csproj', 'csx', 'ts', 'tsx', 'mts', 'cts', 'ex', 'exs', 'py', 'go', 'kt', 'kts', 'java', 'md', 'mdx']);

function expandBraces(glob: string): string[] {
    const open = glob.indexOf('{');
    const close = glob.indexOf('}', open);
    if (open < 0 || close < 0) return [glob];
    return glob.slice(open + 1, close).split(',').flatMap(option => expandBraces(glob.slice(0, open) + option + glob.slice(close + 1)));
}

function frontmatterValue(content: string, name: string): string | undefined {
    const end = content.startsWith('---\n') ? content.indexOf('\n---\n', 4) : -1;
    const line = end < 0 ? undefined : content.slice(4, end).split('\n').find(candidate => candidate.startsWith(`${name}:`));
    return line?.slice(name.length + 1).trim().replace(/^"|"$/g, '');
}

/**
 * Whether a rule installs for a selection of `profileId` alone with no language, mirroring the CLI's rule filter: a
 * `profile:` value needs the profile it names, and a glob that targets no language or documentation file is universal.
 */
function installsForProfile(content: string, profileId: string): boolean {
    const profile = frontmatterValue(content, 'profile');
    if (profile === 'application' || profile === 'framework') return false;
    if (profile?.startsWith('cratis/') && profileId !== profile && !profileId.startsWith(`${profile}/`)) return false;
    const patterns = (frontmatterValue(content, 'applyTo') ?? '').split(/,(?![^{]*\})/).flatMap(glob => expandBraces(glob.trim()));
    return patterns.some(pattern => !guardedExtensions.has(extension(pattern) ?? ''));
}

/** A line such as "`cratis-chronicle-*` skills are in profile `cratis/application`" marks every skill with that prefix in the file. */
const prefixPattern = /`(cratis-[a-z0-9]+(?:-[a-z0-9]+)*-)\*`/g;
const markedPrefixes = (content: string) => content.split(/\r?\n/).filter(line => marked.test(line)).flatMap(line => [...line.matchAll(prefixPattern)].map(match => match[1]));

/** The lines with no profile marker of their own, where a Markdown table's header row marks every row below it. */
function unmarkedLines(content: string): string[] {
    let headerMarked = false;
    return content.split(/\r?\n/).filter((line, index, lines) => {
        if (!line.startsWith('|')) return !marked.test(line);
        if (!lines[index - 1]?.startsWith('|')) headerMarked = marked.test(line);
        return !headerMarked && !marked.test(line);
    });
}

/** A backticked skill name in the text a lean profile installs is valid only when that profile installs the skill or the line says which profile does. */
export function backtickedSkillProblems(files: InstalledFiles, profiles: Profile[], profileIds: string[]): string[] {
    const byId = new Map(profiles.map(profile => [profile.id, profile]));
    const known = new Set([...files.keys()].flatMap(path => /^skills\/([^/]+)\/SKILL\.md$/.exec(path)?.[1] ?? []));
    const problems = new Set<string>();
    for (const id of profileIds) {
        for (const selector of ['cli', 'pi'] as const) {
            const installed = new Set(skillClosure(byId, { profiles: [id], languages: [] }, selector));
            for (const [path, content] of files) {
                const skill = skillOf(path);
                const included = skill ? installed.has(skill) : path.startsWith('rules/') && installsForProfile(content, id);
                if (!included || !path.endsWith('.md')) continue;
                const prefixes = markedPrefixes(content);
                for (const line of unmarkedLines(content)) {
                    for (const [, name] of line.matchAll(backticked)) {
                        if (known.has(name) && !installed.has(name) && !prefixes.some(prefix => name.startsWith(prefix))) problems.add(`${path}: '${name}' is not installed by '${id}'; remove it or mark the profile that installs it.`);
                    }
                }
            }
        }
    }
    return [...problems].sort();
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { dirname, join, normalize } from 'node:path/posix';
import { referenceLanguage } from './language-references.ts';
import { markdownHeadings, markdownLinkDestinations } from './skill-structure.ts';

export type InstalledFiles = ReadonlyMap<string, string>;

export function localLinks(path: string, content: string) {
    return markdownLinkDestinations(content).filter(link => !/^(?:[a-z][a-z0-9+.-]*:|\/\/)/i.test(link)).map(link => {
        const [file, anchor] = link.split('#', 2);
        try {
            return { link, target: file ? (file.startsWith('/') ? file : normalize(join(dirname(path), decodeURIComponent(file)))) : path, anchor: anchor && decodeURIComponent(anchor) };
        } catch {
            return { link, target: undefined, anchor };
        }
    });
}

/** The anchor of each heading, as an installed link has to spell it, with the heading text it names. */
export function headingAnchors(content: string): Map<string, string> {
    const seen = new Map<string, string>();
    for (const { text } of markdownHeadings(content)) {
        const base = text.toLowerCase().replace(/<[^>]+>/g, '').replace(/\[([^\]]+)\]\([^)]+\)/g, '$1')
            .replace(/[^\p{L}\p{M}\p{N}\s_-]/gu, '').replace(/\s/g, '-');
        let slug = base;
        for (let i = 1; seen.has(slug); i++) slug = `${base}-${i}`;
        seen.set(slug, text);
    }
    return seen;
}

export function installedLinkProblems(files: InstalledFiles): string[] {
    return [...files].filter(([path]) => path.endsWith('.md')).flatMap(([path, content]) => localLinks(path, content).flatMap(({ link, target, anchor }) => {
        const destination = target === undefined ? undefined : files.get(target);
        if (destination === undefined) return [`${path}: '${link}' has no exact installed path.`];
        if (!anchor || !target?.endsWith('.md')) return [];
        return headingAnchors(destination).has(anchor) ? [] : [`${path}: '${link}' has no exact installed anchor.`];
    }));
}

/**
 * A language reference is installed only when its language is selected. A link to one from a file that is installed
 * without that language dangles, so only a reference of the same language may link it.
 */
export function languageLinkProblems(files: InstalledFiles): string[] {
    return [...files].filter(([path]) => path.endsWith('.md')).flatMap(([path, content]) => {
        const own = referenceLanguage(path);
        return localLinks(path, content).flatMap(({ link, target }) => {
            const language = target === undefined ? undefined : referenceLanguage(target);
            if (!language || language === own) return [];
            return own
                ? [`${path}: '${link}' links a ${language} reference from a ${own} reference; a language reference may link only neutral files and references of its own language.`]
                : [`${path}: '${link}' links a ${language} reference, which is installed only when ${language} is selected; name it in plain text (\`references/<language>.md\` and the section) instead of linking it.`];
        });
    });
}

/** Neutral references are linked from the main body. Language references are routed by pattern, never linked. */
export function referenceLinkProblems(subject: string, body: string, files: string[]): string[] {
    const links = new Set(localLinks(subject, body).map(({ target }) => target));
    return files.filter(path => path.startsWith('references/') && !referenceLanguage(path) && !links.has(join(dirname(subject), path)))
        .map(path => `${subject} must link to '${path}' from its main body.`);
}

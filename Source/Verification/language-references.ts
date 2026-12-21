// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { referencesPath } from './skill-structure.ts';

/** The languages `cratis ai` filters skill references by. React selects the typescript references. */
export const referenceLanguages = ['csharp', 'typescript', 'kotlin', 'java', 'go', 'elixir', 'python'] as const;

const languageReference = new RegExp(`^(?:skills/[^/]+/)?references/(${referenceLanguages.join('|')})(?:-([^/]+))?\\.md$`);

/** `references/<language>.md` and `references/<language>-<topic>.md` are installed only when that language is selected. */
export function languageReferenceParts(path: string): { language: string; topic?: string } | undefined {
    const match = languageReference.exec(path);
    return match ? { language: match[1], topic: match[2] } : undefined;
}

/** The language a skill-relative or installed reference path is filtered by, or undefined for a neutral file. */
export function referenceLanguage(path: string): string | undefined {
    return languageReferenceParts(path)?.language;
}

export const languagePattern = 'references/<language>.md';
const routingExample = `Read \`${languagePattern}\` for the project's SDK (\`.csproj\` → csharp, \`go.mod\` → go); only the languages the project uses are installed.`;

const routesLanguages = (line: string) => referencesPath(line, languagePattern) || /(?<![\w./-])(?:\.\/)?references\/<language>-/.test(line);
const namesLanguage = (line: string, language: string) => new RegExp(`(?<![\\w-])${language}(?![\\w-]|\\.\\w)`).test(line);

/** The languages a routing line maps a project artifact to, such as `go` in `` `go.mod` → go``. */
const routedLanguages = (line: string) => [...line.matchAll(new RegExp(`→\\s*(${referenceLanguages.join('|')})(?![\\w-])`, 'g'))].map(match => match[1]);

/**
 * A router names the pattern instead of enumerating links to filtered files, its routing lines name every installed
 * language, and they map no language that has no reference, which would send the reader to a file that does not exist.
 */
export function languageRouteProblems(subject: string, body: string, paths: string[]): string[] {
    const languages = [...new Set(paths.map(referenceLanguage).filter((language): language is string => !!language))];
    const routing = body.split('\n').filter(routesLanguages);
    if (!languages.length) {
        const mapped = [...new Set(routing.flatMap(routedLanguages))];
        return mapped.length ? [`${subject} routing line maps ${mapped.join(', ')}, but the skill ships no language references; remove the routing line.`] : [];
    }
    if (!routing.length) return [`${subject} has language references but never names the pattern; add one routing line such as: ${routingExample}`];
    const missing = languages.filter(language => !routing.some(line => namesLanguage(line, language)));
    const absent = [...new Set(routing.flatMap(routedLanguages))].filter(language => !languages.includes(language));
    return [
        ...missing.length ? [`${subject} routing line names the pattern but omits the installed ${missing.length > 1 ? 'languages' : 'language'} ${missing.join(', ')}; name every installed language on a routing line, such as: ${routingExample}`] : [],
        ...absent.length ? [`${subject} routing line maps ${absent.join(', ')}, but the skill ships no ${absent.length > 1 ? 'references' : 'reference'} for ${absent.length > 1 ? 'them' : 'it'}; map only the languages whose \`references/<language>.md\` exists.`] : [],
    ];
}

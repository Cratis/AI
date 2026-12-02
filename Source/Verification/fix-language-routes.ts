// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { existsSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { dirname, join as joinPath, normalize } from 'node:path/posix';
import { fileURLToPath } from 'node:url';
import { headingAnchors } from './installed-links.ts';
import { languagePattern, languageReferenceParts, languageRouteProblems, referenceLanguages } from './language-references.ts';

/** The project artifact that selects each language, as the routing line spells it. */
const artifacts: Record<string, string> = {
    csharp: '`.csproj`', typescript: 'Node server `package.json`', kotlin: '`*.kt`', java: '`*.java`', go: '`go.mod`', elixir: '`mix.exs`', python: 'Python caller',
};
const displayNames: Record<string, string> = { csharp: 'C#', typescript: 'TypeScript', kotlin: 'Kotlin', java: 'Java', go: 'Go', elixir: 'Elixir', python: 'Python' };
/** Link text that only names the SDK, so the link carried no description of its own. */
const sdkName = /^(?:C#|\.NET|TypeScript|Node|Node\.js|Kotlin|Java|Go|Elixir|Python)$/i;

/** The single line a router carries instead of one link per language. */
export function routingLine(references: string[]): string {
    const parts = references.flatMap(path => languageReferenceParts(path) ?? []);
    const routed = (languages: string[]) => referenceLanguages.filter(language => languages.includes(language)).map(language => `${artifacts[language]} → ${language}`).join(', ');
    const bases = parts.filter(({ topic }) => !topic).map(({ language }) => language);
    if (bases.length) return `Read \`${languagePattern}\` for the project's SDK (${routed(bases)}); only the languages the project uses are installed.`;
    return `Language references are named \`references/<language>-<topic>.md\` (${routed(parts.map(({ language }) => language))}); only the languages the project uses are installed.`;
}

export interface RoutedDocument { content: string; notes: string[] }

/** What the fixer knows about the file: its installed path, the skill's reference paths and how to read a link target. */
export interface RoutingSource {
    /** Installed path, such as `skills/<skill>/SKILL.md`. */
    path: string;
    /** Skill-relative paths of the skill's files; only a SKILL.md gets a routing line. */
    references: string[];
    /** Content of an installed path, to turn an anchor into its section name. */
    read(path: string): string | undefined;
}

interface Link { start: number; end: number; text: string; destination: string; language: string; topic?: string; own: boolean; section?: string }

const token = /(`+)[^`\n]*?\1|\[([^\]\n]*)\]\(<?([^\s)>]+)>?(?:\s+"[^"]*")?\)/g;

function linksOf(line: string, source: RoutingSource): Link[] {
    const found: Link[] = [];
    for (const match of line.matchAll(token)) {
        if (match[3] === undefined || /^(?:[a-z][a-z0-9+.-]*:|\/)/i.test(match[3])) continue;
        const [file, anchor] = match[3].split('#', 2);
        if (!file) continue;
        const target = normalize(joinPath(dirname(source.path), file));
        const parts = languageReferenceParts(target);
        if (!parts) continue;
        const content = anchor ? source.read(target) : undefined;
        const section = anchor ? (content && headingAnchors(content).get(anchor)) ?? anchor.replaceAll('-', ' ') : undefined;
        found.push({ start: match.index, end: match.index + match[0].length, text: match[2], destination: file, ...parts, own: dirname(target) === joinPath(dirname(source.path), 'references'), section });
    }
    return found;
}

/** A link with no anchor to `references/<language>.md` of the skill itself: what the routing line replaces. */
const isRoute = (link: Link) => link.own && !link.topic && !link.section;

const isBase = (link: Link) => link.own && !link.topic;
const sameSectionFollows = (line: string, link: Link, next: Link | undefined) =>
    next !== undefined && next.section === link.section && sdkName.test(next.text) && /^,?\s*(?:(?:or|and)\s+)?$/.test(line.slice(link.end, next.start));

/** A deep link keeps its words and names the section; a run of SDK names to one section names it once, at the end. */
function sectionPointer(line: string, link: Link, next: Link | undefined): string {
    if (sdkName.test(link.text) && sameSectionFollows(line, link, next)) return link.text;
    return `${link.text} (see "${link.section}" in ${isBase(link) ? 'the language reference' : `\`${link.destination}\``})`;
}

function plainLink(line: string, link: Link, next: Link | undefined): string {
    if (link.section) return sectionPointer(line, link, next);
    if ([link.destination, link.destination.split('/').at(-1)].includes(link.text)) return `\`${link.destination}\``;
    if (!isRoute(link)) return `${link.text} (\`${link.destination}\`)`;
    const reference = `the ${displayNames[link.language]} reference`;
    if (!sdkName.test(link.text)) return `${link.text} (see ${reference})`;
    return /\bread\s+$/i.test(line.slice(0, link.start)) ? reference : link.text;
}

function plainLine(line: string, source: RoutingSource): string {
    const links = linksOf(line, source);
    let result = '';
    let position = 0;
    links.forEach((link, index) => {
        result += line.slice(position, link.start) + plainLink(line, link, links[index + 1]);
        position = link.end;
    });
    return result + line.slice(position);
}

const listItem = /^(\s*(?:[-*+]|\d+[.)])\s+)/;
const onlyRoutes = (line: string, source: RoutingSource) => {
    const links = linksOf(line, source);
    const all = [...line.matchAll(token)].filter(match => match[3] !== undefined).length;
    return links.length > 0 && links.length === all && links.every(isRoute) ? links : undefined;
};

/** A list item that only routes to language references and says nothing after its last link. */
function isRouteItem(line: string, source: RoutingSource): boolean {
    const links = listItem.test(line) ? onlyRoutes(line, source) : undefined;
    return links !== undefined && /^[\s.)]*$/.test(line.slice(links.at(-1)!.end));
}

/** The sentences of a paragraph line; a sentence ends at a full stop that is followed by a new sentence. */
function sentences(line: string): string[] {
    return line.split(/(?<=[.!?])(\s+)(?=[A-Z[`])/).reduce<string[]>((parts, part, index) => {
        if (index % 2) parts[parts.length - 1] += part; else parts.push(part);
        return parts;
    }, []);
}

/** A sentence that lists two or more languages, each clause ending in its link: `*.csproj` → [C#](references/csharp.md); ... */
function isRouteSentence(sentence: string, source: RoutingSource): boolean {
    const clauses = sentence.trim().replace(/[.:]$/, '').split(/;\s*/);
    return clauses.length > 1 && clauses.every(clause => {
        const links = onlyRoutes(clause, source);
        return links?.length === 1 && links[0].end === clause.trimEnd().length;
    });
}

interface Lines { lines: string[]; prose: boolean[] }

/** Tells, line by line, whether the line is inside or delimits a fenced code block. */
function fenceTracker(): (line: string) => boolean {
    let fence: string | undefined;
    return line => {
        const marker = /^ {0,3}(`{3,}|~{3,})/.exec(line)?.[1];
        if (!fence) { fence = marker; return marker !== undefined; }
        if (marker?.startsWith(fence) && line.trim() === marker) fence = undefined;
        return true;
    };
}

/** Body lines with frontmatter and fenced code marked as not prose. */
function proseLines(content: string): Lines {
    const lines = content.split('\n');
    const closing = lines[0]?.trim() === '---' ? lines.findIndex((line, index) => index > 0 && line.trim() === '---') : -1;
    const fenced = fenceTracker();
    return { lines, prose: lines.map((line, index) => index > closing && !fenced(line)) };
}

interface Rewrite extends Lines { source: RoutingSource; route: string; notes: string[]; removed: Set<number>; routed: boolean; firstChange?: number }

const isProseAt = ({ lines, prose }: Lines, index: number) => index >= 0 && index < lines.length && prose[index];

/** The first run of list items that only route becomes the routing line; neighbouring items keep it in their list. */
function collapseRouteItems(rewrite: Rewrite): void {
    const { lines, source } = rewrite;
    const routes = (index: number) => isProseAt(rewrite, index) && isRouteItem(lines[index], source);
    const inList = (index: number) => isProseAt(rewrite, index) && listItem.test(lines[index]);
    const start = lines.findIndex((_, index) => routes(index));
    if (start < 0) return;
    let end = start;
    while (routes(end + 1)) end++;
    const marker = inList(start - 1) || inList(end + 1) ? listItem.exec(lines[start])![1] : '';
    rewrite.notes.push(`${source.path}:${start + 1}: replaced ${end - start + 1} language items with the routing line:`, ...lines.slice(start, end + 1).map(line => `    ${line.trim()}`));
    lines[start] = marker + rewrite.route;
    for (let index = start + 1; index <= end; index++) rewrite.removed.add(index);
    rewrite.routed = true;
    rewrite.firstChange = start;
}

const isParagraph = (lines: Lines, index: number) => isProseAt(lines, index) && !listItem.test(lines.lines[index]) && !lines.lines[index].trimStart().startsWith('|');

/** Without a list to collapse, the first sentence that lists the languages becomes the routing line. */
function collapseRouteSentence(rewrite: Rewrite): void {
    const { lines, source } = rewrite;
    for (const [index, line] of lines.entries()) {
        if (!isParagraph(rewrite, index)) continue;
        const parts = sentences(line);
        const found = parts.findIndex(sentence => isRouteSentence(sentence, source));
        if (found < 0) continue;
        rewrite.notes.push(`${source.path}:${index + 1}: replaced a language sentence with the routing line:`, `    ${parts[found].trim()}`);
        parts[found] = rewrite.route + (/\s+$/.exec(parts[found])?.[0] ?? '');
        lines[index] = parts.join('');
        rewrite.routed = true;
        rewrite.firstChange = index;
        return;
    }
}

function unlinkRemaining(rewrite: Rewrite): void {
    const { lines, prose, source } = rewrite;
    lines.forEach((line, index) => {
        if (!prose[index] || rewrite.removed.has(index)) return;
        const plain = plainLine(line, source);
        if (plain === line) return;
        rewrite.notes.push(`${source.path}:${index + 1}: turned language links into plain text; review the wording.`);
        lines[index] = plain;
        rewrite.firstChange = Math.min(rewrite.firstChange ?? index, index);
    });
}

/** A skill that names no pattern after the rewrite gets the routing line ahead of the first block that changed. */
function insertRoute(rewrite: Rewrite): string[] {
    const { lines, prose } = rewrite;
    const kept = lines.filter((_, index) => !rewrite.removed.has(index));
    const body = lines.filter((_, index) => prose[index] && !rewrite.removed.has(index)).join('\n');
    if (!languageRouteProblems('', body, rewrite.source.references).some(problem => problem.includes('never names the pattern'))) return kept;
    if (rewrite.firstChange === undefined) {
        rewrite.notes.push(`${rewrite.source.path}: appended the routing line; no language link showed where it belongs.`);
        while (kept.at(-1) === '') kept.pop();
        return [...kept, '', rewrite.route, ''];
    }
    let block = rewrite.firstChange;
    while (isProseAt(rewrite, block - 1) && lines[block - 1].trim() !== '') block--;
    const position = block - [...rewrite.removed].filter(index => index < block).length;
    rewrite.notes.push(`${rewrite.source.path}:${block + 1}: inserted the routing line before the block that named a language reference.`);
    return [...kept.slice(0, position), rewrite.route, '', ...kept.slice(position)];
}

/**
 * Rewrites a SKILL.md or a neutral reference so that it links no language reference. In a SKILL.md the per-language
 * link list becomes one routing line; every other language link becomes plain text that names the section or file.
 */
export function withLanguageRouting(content: string, source: RoutingSource): RoutedDocument {
    if (languageReferenceParts(source.path)) return { content, notes: [] };
    const router = source.path.endsWith('/SKILL.md');
    const rewrite: Rewrite = { ...proseLines(content), source, route: routingLine(source.references), notes: [], removed: new Set(), routed: false };
    if (router) collapseRouteItems(rewrite);
    if (router && !rewrite.routed) collapseRouteSentence(rewrite);
    unlinkRemaining(rewrite);
    const lines = router ? insertRoute(rewrite) : rewrite.lines;
    return { content: lines.join('\n'), notes: rewrite.notes };
}

function markdownUnder(directory: string, prefix: string): string[] {
    return readdirSync(directory, { withFileTypes: true }).flatMap(entry => entry.isDirectory()
        ? markdownUnder(join(directory, entry.name), `${prefix}${entry.name}/`)
        : entry.isFile() ? [`${prefix}${entry.name}`] : []).sort();
}

/** Rewrites every skill under `<corpus>/skills`; with `write` false it only reports what would change. */
export function fixLanguageRoutes(corpus: string, write: boolean): { changed: string[]; notes: string[] } {
    const read = (path: string) => existsSync(join(corpus, path)) ? readFileSync(join(corpus, path), 'utf8') : undefined;
    const changed: string[] = [];
    const notes: string[] = [];
    for (const skill of readdirSync(join(corpus, 'skills'), { withFileTypes: true }).filter(entry => entry.isDirectory()).map(entry => entry.name).sort()) {
        const files = markdownUnder(join(corpus, 'skills', skill), '');
        const references = files.filter(path => path.startsWith('references/'));
        for (const file of files.filter(path => path === 'SKILL.md' || path.startsWith('references/'))) {
            const path = `skills/${skill}/${file}`;
            const content = read(path)!;
            const fixed = withLanguageRouting(content, { path, references, read });
            notes.push(...fixed.notes);
            if (fixed.content === content) continue;
            changed.push(path);
            if (write) writeFileSync(join(corpus, path), fixed.content);
        }
    }
    return { changed, notes };
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    const options = process.argv.slice(2);
    const check = options.includes('--check');
    const corpus = join(resolve(options.find(option => !option.startsWith('--')) ?? '../..'), '.cratis/ai');
    const { changed, notes } = fixLanguageRoutes(corpus, !check);
    for (const note of notes) console.log(note);
    console.log(`${check ? 'Would rewrite' : 'Rewrote'} ${changed.length} files under ${corpus}.`);
    if (check && changed.length) process.exitCode = 1;
}

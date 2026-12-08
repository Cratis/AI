// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import type { Fence } from './Fence.ts';
import { skillAssertionFileProblem } from '../skill-structure.ts';

const quotePrefix = /^(?: {0,3}> ?)+/;
const listItem = /^( *)(?:[-*+]|\d{1,9}[.)])( +)\S/;

/** Removes blockquote markers, leaving the container-relative text of a line. */
function unquote(line: string): string {
    return line.replace(quotePrefix, '');
}

export function parseFences(file: string, content: string): { fences: Fence[]; problems: string[] } {
    const fences: Fence[] = [];
    const problems: string[] = [];
    const lines = content.split(/\r?\n/);
    let opening: { character: string; length: number; line: number; information: string; indent: number } | undefined;
    let number = 0;
    let listContent = 0;
    for (let index = 0; index < lines.length; index++) {
        const text = unquote(lines[index]);
        if (opening) {
            const closing = new RegExp(`^ {0,${opening.indent + 3}}(\`{3,}|~{3,})\\s*$`).exec(text);
            if (!closing || closing[1][0] !== opening.character || closing[1].length < opening.length) continue;
            if (/^(?:screenplay|play)(?:\s|$)/.test(opening.information)) {
                number++;
                const fence: Fence = { file, line: opening.line + 1, number, source: lines.slice(opening.line + 1, index).map(line => unquote(line)).map(line => line.slice(Math.min(opening!.indent, /^ */.exec(line)![0].length))).join('\n') + '\n', excerpt: false, expectedCodes: [], unbound: false };
                const tokens = opening.information.split(/\s+/).slice(1);
                const seen = new Set<string>();
                for (let tokenIndex = 0; tokenIndex < tokens.length; tokenIndex++) {
                    const token = tokens[tokenIndex];
                    const key = token.split('=')[0];
                    if (seen.has(key)) problems.push(`${file}:${fence.line} duplicate marker '${key}'.`);
                    seen.add(key);
                    if (token === 'excerpt') fence.excerpt = true;
                    else if (token === 'expect') {
                        const codes = tokens[++tokenIndex] ?? '';
                        if (!/^PLAY\d{4}(?:,PLAY\d{4})*$/.test(codes)) problems.push(`${file}:${fence.line} expect requires comma-separated PLAY codes.`);
                        else fence.expectedCodes = [...new Set(codes.split(','))].sort();
                    } else if (token === 'test=unbound') fence.unbound = true;
                    else if (token.startsWith('parent=')) fence.parent = token.slice('parent='.length);
                    else problems.push(`${file}:${fence.line} unknown Screenplay fence marker '${token}'.`);
                }
                if (fence.parent !== undefined && (!fence.excerpt || skillAssertionFileProblem(fence.parent.split('#')[0]) || !/^[^#]+(?:#[1-9]\d*)?$/.test(fence.parent))) {
                    problems.push(`${file}:${fence.line} parent requires an excerpt and a safe skill-relative asset path (optional #fence-number).`);
                }
                if (fence.excerpt && !fence.parent && (fence.expectedCodes.length > 0 || fence.unbound)) problems.push(`${file}:${fence.line} an unparented excerpt cannot assert diagnostics or execution.`);
                if (fence.unbound && !/^[ \t]*specification\s/m.test(fence.source) && !fence.parent) problems.push(`${file}:${fence.line} test=unbound requires specifications.`);
                fences.push(fence);
            }
            opening = undefined;
            continue;
        }
        const item = listItem.exec(text);
        const leading = /^ */.exec(text)![0].length;
        if (item) listContent = item[0].length - 1;
        else if (text.trim() !== '' && leading < listContent) listContent = 0;
        const match = new RegExp(`^( {0,${listContent + 3}})(\`{3,}|~{3,})(.*)$`).exec(text);
        if (match && (match[2][0] !== '`' || !match[3].includes('`'))) opening = { character: match[2][0], length: match[2].length, line: index, information: match[3].trim(), indent: match[1].length };
    }
    if (opening && /^(?:screenplay|play)(?:\s|$)/.test(opening.information)) problems.push(`${file}:${opening.line + 1} unclosed Screenplay fence.`);
    return { fences, problems };
}

export function pinnedVersion(content: string): string {
    const match = /^\| Screenplay language, standalone tool and MCP \| \*\*(\d+\.\d+\.\d+)\*\*/m.exec(content);
    if (!match) throw new Error('Standalone Screenplay pin is missing from Documentation/compatibility.md.');
    return match[1];
}

/** Markdown parents prove a verbatim excerpt belongs to the compiled model; .play templates insert it. */
export function insideParent(source: string, parent: string): string {
    const excerpt = source.replace(/^(?:\s*\/\/[^\n]*\n)+/, '').trimEnd();
    const placeholder = /^([ \t]*)\/\/ @excerpt[ \t]*$/gm;
    const placeholders = [...parent.matchAll(placeholder)];
    if (placeholders.length > 1) throw new Error('Parent must have exactly one // @excerpt placeholder.');
    if (placeholders.length === 1) return parent.replace(placeholder, (_match, indentation: string) => excerpt.split('\n').map(line => indentation + line).join('\n'));
    // Adjacent specification excerpts can come from different slices in the same parent.
    const declarations = excerpt.split(/\n(?=specification\s)/).map(declaration => declaration.trimEnd());
    const contained = declarations.every(declaration => {
        for (let indentation = 0; indentation <= 24; indentation += 2) {
            const indented = declaration.split('\n').map(line => line ? ' '.repeat(indentation) + line : '').join('\n');
            if (`\n${parent.trimEnd()}\n`.includes(`\n${indented}\n`)) return true;
        }
        return false;
    });
    if (contained) return parent;
    throw new Error('Excerpt is not verbatim in its parent; use a .play parent with one // @excerpt placeholder for an insertion.');
}

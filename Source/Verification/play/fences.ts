// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { Lexer, type Token, type Tokens } from 'marked';
import type { Fence } from './Fence.ts';
import { skillAssertionFileProblem } from '../skill-structure.ts';

interface CodeBlock {
    information: string;
    text: string;
    line: number;
    closed: boolean;
}

const containerPrefix = /^[\s>]*(?:(?:[-*+]|\d{1,9}[.)])\s+)*/;

/**
 * Collects fenced code blocks from a Markdown lexer tree, whatever container (blockquote, list, nested) holds them.
 * A top-level block's line comes from the lexer's token spans; a block nested in a container is searched for only inside
 * that container's span, in document order, and the search skips past each block's whole body, so a literal fence line
 * inside another block is never mistaken for an opener.
 */
function codeBlocks(content: string): CodeBlock[] {
    const source = content.replace(/\r\n|\r/g, '\n');
    const tokens = new Lexer().lex(source);
    if (tokens.map(token => token.raw).join('') !== source) throw new Error('The Markdown lexer did not account for the whole document, so fence positions cannot be trusted.');
    const lines = source.split('\n');
    const blocks: CodeBlock[] = [];

    const describe = (code: Tokens.Code, line: number): CodeBlock | undefined => {
        const opening = /^ *(`{3,}|~{3,})(.*)$/.exec(code.raw.split('\n')[0]);
        if (code.codeBlockStyle === 'indented' || !opening) return undefined;
        const last = code.raw.replace(/\n+$/, '').split('\n').pop() ?? '';
        const closing = /^ {0,3}(`{3,}|~{3,})\s*$/.exec(last);
        return { information: opening[2].trim(), text: code.text, line, closed: code.raw.includes('\n') && !!closing && closing[1][0] === opening[1][0] && closing[1].length >= opening[1].length };
    };

    let offset = 0;
    for (const token of tokens) {
        const startLine = source.slice(0, offset).split('\n').length - 1;
        const endLine = startLine + token.raw.replace(/\n+$/, '').split('\n').length;
        offset += token.raw.length;
        if (token.type === 'code') {
            const block = describe(token as Tokens.Code, startLine + 1);
            if (block) blocks.push(block);
            continue;
        }
        let cursor = startLine;
        const visit = (children: Token[]): void => {
            for (const child of children) {
                if (child.type === 'code') {
                    const code = child as Tokens.Code;
                    const fenceLine = code.raw.split('\n')[0].trim();
                    let index = cursor;
                    while (index < endLine && !lines[index].replace(containerPrefix, '').startsWith(fenceLine)) index++;
                    if (index >= endLine) throw new Error('A fenced code block was not found inside the container the lexer reported it in.');
                    const block = describe(code, index + 1);
                    if (block) blocks.push(block);
                    cursor = index + code.raw.replace(/\n+$/, '').split('\n').length;
                    continue;
                }
                const container = child as { tokens?: Token[]; items?: Token[] };
                if (container.items) visit(container.items);
                if (container.tokens) visit(container.tokens);
            }
        };
        visit([token]);
    }
    return blocks;
}

export function parseFences(file: string, content: string): { fences: Fence[]; problems: string[] } {
    const fences: Fence[] = [];
    const problems: string[] = [];
    let number = 0;
    for (const { information, text, line, closed } of codeBlocks(content)) {
        if (!/^(?:screenplay|play)(?:\s|$)/.test(information)) continue;
        if (!closed) problems.push(`${file}:${line} unclosed Screenplay fence.`);
        number++;
        const fence: Fence = { file, line, number, source: text + '\n', excerpt: false, expectedCodes: [], unbound: false };
        const tokens = information.split(/\s+/).slice(1);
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

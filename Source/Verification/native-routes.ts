// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { markdownBlocks } from './skill-structure.ts';

// A route names the language, its stack or its project artifact.
const artifact = {
    csharp: /\.csproj\b|C#|\.NET\b/i, typescript: /package\.json\b|\bTypeScript\b|\bNode\b/i, kotlin: /\.kts?\b|\bKotlin\b/i,
    java: /\.java\b|\bJava\b/i, go: /go\.mod\b|\bGo\b/i, elixir: /mix\.exs\b|\bElixir\b|\bOTP\b/i, python: /\bPython\b/i,
};

const hostTags = new Set('c# cs csharp dotnet ts typescript tsx js javascript jsx mjs cjs mts cts kt kotlin kts java go golang ex exs elixir py python'.split(' '));
const importLine = /^\s*(?:import\s+(?=[\w{*"'])|from\s+[\w.]+\s+import\s|(?:global\s+)?using\s+(?:static\s+)?[\w.]+\s*;)/m;
const boundary = /\b(?:unsupported|unavailable|no|not|doesn['’]t|cannot|can['’]t|boundary|only)\b/i;
const alternative = /\b(?:use|instead|via|through|call|keep|inspect|choose|run|ask|consume)\b/i;

function hasHostCode({ prose, code }: ReturnType<typeof markdownBlocks>): boolean {
    return prose.some(line => importLine.test(line)) || code.some(({ tag, lines }) => hostTags.has(tag) || lines.some(line => importLine.test(line)));
}

/** The line that routes by pattern: it names `references/<language>.md` or a `references/<language>-` topic form. */
const routes = /(?<![\w./-])(?:\.\/)?references\/<language>(?:\.md|-)/;
export function nativeRouteProblems(subject: string, body: string, files: string[]): string[] {
    const blocks = markdownBlocks(body);
    const routing = blocks.prose.filter(line => routes.test(line));
    const problems = Object.entries(artifact).flatMap(([language, selects]) => {
        const path = `references/${language}.md`;
        if (files.includes(path)) {
            return routing.length ? []
                : [`${subject} needs a read condition for '${path}': route by the pattern \`references/<language>.md\`.`];
        }
        const stack = new RegExp(language === 'csharp' ? 'C#|\\.NET' : `\\b${language}\\b`, 'i');
        const gap = blocks.prose.filter(line => !routes.test(line) && (selects.test(line) || stack.test(line))).some(line => boundary.test(line) && alternative.test(line));
        return gap ? [] : [`${subject} needs '${path}' or a ${language} gap and alternative.`];
    });
    if (hasHostCode(blocks)) problems.push(`${subject} contains host code in a shared router.`);
    return problems;
}

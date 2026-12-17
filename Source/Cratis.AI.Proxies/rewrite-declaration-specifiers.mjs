// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { existsSync, globSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { decode, encode } from '@jridgewell/sourcemap-codec';
import ts from 'typescript-for-eslint';

function moduleSpecifier(node) {
    if (ts.isImportDeclaration(node) || ts.isExportDeclaration(node)) return node.moduleSpecifier;
    if (ts.isImportTypeNode(node) && ts.isLiteralTypeNode(node.argument)) return node.argument.literal;
    if (ts.isExternalModuleReference(node)) return node.expression;
    if (ts.isModuleDeclaration(node)) return node.name;
}

function explicitExtension(specifier, directory, declarations) {
    if (!/^\.\.?($|\/)/u.test(specifier) || /\.[cm]?js$/u.test(specifier)) return;
    const target = resolve(directory, specifier);
    if (!specifier.endsWith('/') && declarations.has(`${target}.d.ts`)) return '.js';
    if (declarations.has(join(target, 'index.d.ts'))) return specifier.endsWith('/') ? 'index.js' : '/index.js';
}

function findEdits(source, declarations) {
    const directory = dirname(source.fileName);
    const edits = [];

    function visit(node) {
        const specifier = moduleSpecifier(node);
        if (specifier && ts.isStringLiteral(specifier)) {
            const suffix = explicitExtension(specifier.text, directory, declarations);
            if (suffix) edits.push({ position: specifier.getEnd() - 1, suffix });
        }
        ts.forEachChild(node, visit);
    }
    visit(source);
    return edits;
}

function rewriteDeclaration(file, declarations) {
    const text = readFileSync(file, 'utf8');
    const source = ts.createSourceFile(file, text, ts.ScriptTarget.Latest);
    const edits = findEdits(source, declarations);
    if (!edits.length) return;

    const mapFile = `${file}.map`;
    const map = existsSync(mapFile) ? JSON.parse(readFileSync(mapFile, 'utf8')) : undefined;
    const mappings = map && decode(map.mappings);
    let rewritten = text;
    // Work backwards so both edits and declaration maps use the original positions.
    for (const { position, suffix } of edits.reverse()) {
        rewritten = rewritten.slice(0, position) + suffix + rewritten.slice(position);
        const { line, character } = source.getLineAndCharacterOfPosition(position);
        for (const segment of mappings?.[line] ?? []) {
            if (segment[0] >= character) segment[0] += suffix.length;
        }
    }
    writeFileSync(file, rewritten);
    if (map) {
        map.mappings = encode(mappings);
        writeFileSync(mapFile, JSON.stringify(map));
    }
}

export function rewriteDeclarationSpecifiers() {
    return {
        name: 'rewrite-declaration-specifiers',
        writeBundle({ dir }) {
            const declarations = new Set(globSync('**/*.d.ts', { cwd: dir }).map(file => resolve(dir, file)));
            for (const file of declarations) rewriteDeclaration(file, declarations);
        }
    };
}

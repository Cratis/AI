// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

// `tsc -b` emits declarations with the specifiers the sources wrote: extensionless files and bare
// directories. dist/esm is an ES module scope, where TypeScript under moduleResolution node16/nodenext
// resolves relative specifiers literally, so those declarations resolve to nothing there (TS2305/TS2834).
// Rewrites every relative specifier in the emitted declarations to the explicit `.js` or `/index.js` form
// that resolves under bundler, node16 and nodenext alike.

import { existsSync, readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';

const specifier = /(\bfrom\s*|\bimport\s*\(\s*|\bimport\s*)(['"])(\.{1,2}(?:\/[^'"]*)?)\2/g;

/**
 * Gets the explicit specifier for a relative one.
 * @param {string} file The declaration file holding the specifier.
 * @param {string} target The relative specifier as emitted.
 * @returns {string} The specifier to write, unchanged when it is already explicit or does not resolve.
 */
export function explicit(file, target) {
    if (/\.(m|c)?js$|\.json$/.test(target)) return target;
    const path = resolve(dirname(file), target);
    if (existsSync(`${path}.d.ts`)) return `${target}.js`;
    if (existsSync(join(path, 'index.d.ts'))) return `${target.replace(/\/$/, '')}/index.js`;
    return target;
}

/**
 * Rewrites the relative specifiers of one declaration's text.
 * @param {string} file The declaration file.
 * @param {string} text Its text.
 * @returns {string} The rewritten text.
 */
export function rewrite(file, text) {
    return text.replace(specifier, (_, lead, quote, target) => `${lead}${quote}${explicit(file, target)}${quote}`);
}

function declarations(directory) {
    return readdirSync(directory).flatMap(name => {
        const path = join(directory, name);
        if (statSync(path).isDirectory()) return declarations(path);
        return name.endsWith('.d.ts') ? [path] : [];
    });
}

export function fix(directory) {
    let changed = 0;
    for (const file of declarations(directory)) {
        const text = readFileSync(file, 'utf-8');
        const fixed = rewrite(file, text);
        if (fixed !== text) {
            writeFileSync(file, fixed, 'utf-8');
            changed++;
        }
    }
    return changed;
}

if (import.meta.url === `file://${process.argv[1]}`) {
    const directory = resolve(process.argv[2] ?? 'dist/esm');
    if (!existsSync(directory)) {
        console.error(`No declarations to fix: ${directory} does not exist`);
        process.exit(1);
    }
    console.log(`Made the relative specifiers explicit in ${fix(directory)} declaration files`);
}

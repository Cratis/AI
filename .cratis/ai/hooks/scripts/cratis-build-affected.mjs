#!/usr/bin/env node
// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

// Builds the projects of the solution in the working directory that a change can affect.
//
// Usage: node .cratis/ai/hooks/scripts/cratis-build-affected.mjs <arguments for dotnet build>

import { spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, readdirSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, relative } from 'node:path';
import { affectedProjects, comparisonBase, named, solutionProjects, Undecided, usesContainers } from './cratis-affected-projects.mjs';

const arguments_ = process.argv.slice(2);
const configuration = /(?:^|\0)(?:-c|--configuration|[-/]p:Configuration)[\0=:]([^\0]+)/i.exec(arguments_.join('\0'))?.[1] ?? 'Debug';
const directory = realpathSync('.');

/** MSBuild looks for this file from the folder of what it builds, and the filter lies in another one. */
function hasResponseFile() {
    for (let folder = directory; ; folder = dirname(folder)) {
        if (existsSync(join(folder, 'Directory.Build.rsp'))) return true;
        if (folder === dirname(folder)) return false;
    }
}

/** Specs that start containers are left to CI whole: building them can need containers too. What ships is always built. */
function leftToCi(project) {
    if (!usesContainers(project)) return false;
    const result = spawnSync('dotnet', ['msbuild', project, '-nologo', `-p:Configuration=${configuration}`, '-getProperty:IsTestProject,IsTestingPlatformApplication'], { encoding: 'utf8' });
    return result.status === 0 && /"(?:IsTestProject|IsTestingPlatformApplication)"\s*:\s*"true"/i.test(result.stdout);
}

/** What to build; refuses when only a plain build of the solution will do. */
function selection() {
    const solutions = readdirSync(directory).filter(name => /\.slnx?$/i.test(name));
    if (solutions.length !== 1) throw new Undecided('there is not exactly one solution');
    if (hasResponseFile()) throw new Undecided('Directory.Build.rsp holds arguments for it');
    const solution = join(directory, solutions[0]);
    const all = solutionProjects(solution);
    const containers = all.filter(project => existsSync(project) && leftToCi(project));
    const projects = all.filter(project => !containers.includes(project));
    if (containers.length) console.log(`cratis-build-affected: leaving to CI ${named(containers, directory)}`);
    try { return { solution, affected: affectedProjects(solution, projects, { base: comparisonBase(), configuration }) }; }
    catch (error) {
        if (!containers.length) throw error;
        console.log(`cratis-build-affected: building every other project: ${error.message}.`);
        return { solution, affected: projects };
    }
}

function build(target) {
    const result = spawnSync('dotnet', ['build', ...target, ...arguments_], { cwd: directory, stdio: 'inherit' });
    if (result.error) console.error(`cratis-build-affected: ${result.error.message}`);
    return result.status ?? 1;
}

let selected;
try { selected = selection(); }
catch (error) { console.log(`cratis-build-affected: building the whole solution: ${error.message}.`); }

if (!selected) process.exitCode = build([]);
else if (!selected.affected.length) console.log('cratis-build-affected: the change affects only projects left to CI; nothing was built here.');
else {
    const { solution, affected } = selected;
    console.log(`cratis-build-affected: building ${named(affected, directory)}`);
    const folder = realpathSync(mkdtempSync(join(tmpdir(), 'cratis-build-')));
    try {
        const filter = join(folder, 'Affected.slnf');
        writeFileSync(filter, JSON.stringify({ solution: { path: relative(folder, solution), projects: affected.map(project => relative(directory, project)) } }));
        process.exitCode = build([filter]);
    } finally { rmSync(folder, { recursive: true, force: true }); }
}

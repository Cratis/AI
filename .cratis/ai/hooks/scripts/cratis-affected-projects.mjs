// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

// Finds the .NET projects a change can affect: those holding a changed file and everything that references them.
// Whatever cannot be decided means every project, so a wrong guess costs time and never a missed check.

import { spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, realpathSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, relative, resolve, sep } from 'node:path';

const projectFile = /\.(?:cs|fs|vb)proj$/i;
// MSBuild and the compiler find these by folder, so they steer what is below them. Any other build file reaches whatever imports it.
const foundByFolder = /(?:^|\/)(?:Directory\.(?:Build|Packages|Solution)\.(?:props|targets)|[^/]*\.globalconfig|global\.json|nuget\.config|\.editorconfig)$/i;
const buildFile = /\.(?:props|targets|slnx?|slnf|ruleset|rsp)$/i;
const importable = /\.(?:props|targets)$/i;
const importedByFolder = /(?:^|\/)Directory\.(?:Build|Packages)\.(?:props|targets)$/i;
const ignored = /(?:^|\/)(?:node_modules|bin|obj)\/|^(?:\.cratis|\.pi|\.claude|\.ai-work)\//;
// Outside every project, these are not part of a .NET build. Any other file there might be.
const harmless = /\.(?:md|mdx|tsx?|jsx?|mjs|cjs|s?css|html|png|jpe?g|gif|svg|ico|ya?ml|sh|ps1|play)$|(?:^|\/)(?:package\.json|yarn\.lock|package-lock\.json|tsconfig[^/]*\.json|LICENSE|CODEOWNERS|\.git(?:ignore|attributes))$/i;
const linkingItems = ['Compile', 'EmbeddedResource', 'Content', 'None', 'AdditionalFiles', 'Protobuf'];

export class Undecided extends Error {}

function run(command, arguments_, cwd) {
    const result = spawnSync(command, arguments_, { cwd, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 });
    if (result.error || result.status !== 0) throw new Undecided(`${command} ${arguments_[0]} did not succeed`);
    return result.stdout;
}

const inside = (path, folder) => path === folder || path.startsWith(folder.endsWith(sep) ? folder : folder + sep);

/** The projects a solution lists, as absolute paths in the order it lists them. */
export function solutionProjects(solution) {
    // Localized headings are ignored: only project entries count, relative to the solution.
    return run('dotnet', ['sln', solution, 'list'], dirname(solution)).split(/\r?\n/).map(line => line.trim())
        .filter(line => projectFile.test(line)).map(line => resolve(dirname(solution), line.replaceAll('\\', '/')));
}

function changedFiles(directory, base) {
    const root = realpathSync(run('git', ['rev-parse', '--show-toplevel'], directory).trim());
    const names = [
        // Without rename detection a moved file counts in the project it left as well as the one it entered.
        ...run('git', ['diff', '--name-only', '--no-renames', '-z', base, '--'], root).split('\0'),
        ...run('git', ['ls-files', '-z', '--others', '--exclude-standard'], root).split('\0'),
    ];
    return { root, files: [...new Set(names)].filter(name => name && !ignored.test(name)) };
}

/** Everything a project or build file includes with an item, as a test for whether an absolute path is one of them. */
function inclusions(file, item) {
    const imported = importable.test(file);
    return [...readFileSync(file, 'utf8').matchAll(new RegExp(`<${item}\\b[^>]*?\\bInclude\\s*=\\s*(["'])(.*?)\\1`, 'gs'))]
        .flatMap(match => match[2].split(';')).map(path => path.trim().replaceAll('\\', '/')).filter(Boolean)
        .map(path => path.replace(/^\$\(MSBuildThisFileDirectory\)\/?/i, './').replace(/^\$\(MSBuildProjectDirectory\)\/?/i, imported ? '' : './'))
        // In an imported file, a path without a folder of its own belongs to whichever project imports it.
        .map(path => path.includes('$(') || (imported && !path.startsWith('./')) ? endingWith(path) : resolvedFrom(dirname(file), path));
}

const beforeWildcard = path => path.replace(/[^/]*[*?].*$/, '');

function resolvedFrom(folder, path) {
    const target = resolve(folder, beforeWildcard(path));
    return { matches: candidate => inside(candidate, target) };
}

/** A path that starts with a property or in an unknown folder is recognized by the part that is certain. */
function endingWith(path) {
    if (!path.includes('$(') && !path.startsWith('../')) return { matches: () => false };
    const certain = beforeWildcard(path.replace(/^.*\$\([^)]*\)/, '').replace(/^(?:\.{0,2}\/)+/, '')).replace(/\/$/, '');
    return { matches: candidate => !certain || `${candidate}/`.includes(`/${certain}/`) };
}

/** Who references whom, over every project the solution reaches, also those it does not list. */
function references(solution, projects, configuration) {
    const folder = mkdtempSync(join(tmpdir(), 'cratis-graph-'));
    try {
        const file = join(folder, 'graph.json');
        run('dotnet', ['msbuild', solution, '-nologo', '-v:q', '-t:GenerateRestoreGraphFile', `-p:Configuration=${configuration}`,
            `-p:RestoreGraphOutputPath=${file}`], dirname(solution));
        if (!existsSync(file)) throw new Undecided('the project graph is not available');
        const graph = JSON.parse(readFileSync(file, 'utf8')).projects ?? {};
        const known = Object.keys(graph);
        const missing = projects.find(project => !graph[project]);
        if (missing) throw new Undecided(`${missing} is not in the project graph`);
        return new Map(known.map(project => {
            const found = new Set(Object.values(graph[project].restore?.frameworks ?? {}).flatMap(framework => Object.keys(framework.projectReferences ?? {})));
            // The graph leaves out references that add no assembly, such as analyzers, which still decide whether a project builds.
            const stated = inclusions(project, 'ProjectReference');
            for (const path of known) if (path !== project && stated.some(reference => reference.matches(path))) found.add(path);
            const unknown = [...found].find(path => !graph[path]);
            if (unknown) throw new Undecided(`${unknown} is not in the project graph`);
            return [project, found];
        }));
    } finally { rmSync(folder, { recursive: true, force: true }); }
}

/** The files a project may import, which can add to it without its own file saying so. */
function importableFiles(root) {
    return run('git', ['ls-files', '-z', '--cached', '--others', '--exclude-standard'], root).split('\0')
        .filter(name => importable.test(name) && !ignored.test(name) && existsSync(join(root, name)))
        .map(name => join(root, name));
}

/**
 * Finds the affected projects of a solution.
 * @param {string} solution The absolute path of the solution.
 * @param {string[]} projects The absolute paths of its projects.
 * @param {{ base: string, configuration: string }} options What to compare with, and the configuration to evaluate.
 * @returns {string[]} The affected projects, in the order of the solution.
 * @throws {Undecided} When every project has to be taken as affected.
 */
export function affectedProjects(solution, projects, { base, configuration }) {
    const { root, files } = changedFiles(dirname(solution), base);
    const absent = projects.find(project => !existsSync(project));
    if (absent) throw new Undecided(`${absent} does not exist`);
    const graph = references(solution, projects, configuration);
    const known = [...graph.keys()];
    const linked = known.map(project => ({ project, items: linkingItems.flatMap(item => inclusions(project, item)) }));
    const imported = importableFiles(root);
    // A Directory.Build file adds what it includes to the projects below it; who imports any other one is not known.
    const reach = file => importedByFolder.test(file) ? known.filter(project => inside(project, dirname(file))) : undefined;
    const importedItems = imported.map(file => ({ projects: reach(file), items: linkingItems.flatMap(item => inclusions(file, item)) }));
    const affected = new Set();
    for (const name of files) {
        const path = join(root, name);
        if (buildFile.test(name) && !foundByFolder.test(name)) throw new Undecided(`${name} can affect every project`);
        for (const { projects: below } of importedItems.filter(({ items }) => items.some(item => item.matches(path)))) {
            if (!below) throw new Undecided(`a shared build file includes ${name}`);
            for (const project of below) affected.add(project);
        }
        const linking = linked.filter(({ items }) => items.some(item => item.matches(path)));
        for (const { project } of linking) affected.add(project);
        if (foundByFolder.test(name)) {
            const below = known.filter(project => inside(project, dirname(path)));
            if (!below.length) throw new Undecided(`${name} can affect every project`);
            for (const project of below) affected.add(project);
            continue;
        }
        // Projects can share a folder, and each of them then compiles what is in it.
        const owning = known.filter(project => inside(path, dirname(project)));
        const deepest = Math.max(...owning.map(project => dirname(project).length));
        for (const project of owning) if (dirname(project).length === deepest) affected.add(project);
        if (!owning.length && !linking.length && !harmless.test(name)) throw new Undecided(`${name} belongs to no project`);
    }
    if (!affected.size) throw new Undecided('no changed file belongs to a project');
    for (const project of known) if (statement(project, 'CratisAlwaysAffected')) affected.add(project);
    const importedReferences = imported.map(file => ({ projects: reach(file), items: inclusions(file, 'ProjectReference') }));
    for (const { projects: below = [], items } of importedReferences) {
        for (const used of known.filter(project => items.some(item => item.matches(project)))) for (const project of below) graph.get(project).add(used);
    }
    for (let size = 0; size !== affected.size;) {
        size = affected.size;
        for (const [project, used] of graph) if ([...used].some(path => affected.has(path))) affected.add(project);
    }
    const referencedByImport = importedReferences.filter(({ projects: below }) => !below).flatMap(({ items }) => items);
    const shared = [...affected].find(project => referencedByImport.some(item => item.matches(project)));
    if (shared) throw new Undecided(`a shared build file references ${shared}`);
    return projects.filter(project => affected.has(project));
}

/** What a property says in the project or in the nearest Directory.Build.props that states it; undefined when none does. */
function statement(project, property) {
    const text = [readFileSync(project, 'utf8'), ...sharedAbove(project)].find(content => new RegExp(`<${property}>`, 'i').test(content));
    return text && new RegExp(`<${property}>\\s*true\\s*<`, 'i').test(text);
}

/** The text of every Directory.Build.props above a project in its repository, nearest first. */
function sharedAbove(project) {
    const shared = [];
    for (let folder = dirname(project); ; folder = dirname(folder)) {
        const file = join(folder, 'Directory.Build.props');
        if (existsSync(file)) shared.push(readFileSync(file, 'utf8'));
        if (existsSync(join(folder, '.git')) || folder === dirname(folder)) return shared;
    }
}

const containerPackages = /<PackageReference\b[^>]*\bInclude="(?:[\w.]+\.)?Testcontainers(?:\.[\w.]+)?"/i;
const integrationHarness = /<PackageReference\b[^>]*\bInclude="Cratis\.Chronicle\.XUnit\.Integration(?:\.[\w.]+)?"|<ProjectReference\b[^>]*\bInclude="[^"]*\bXUnit\.Integration(?:\.v\d+)?\.csproj"/i;

/**
 * Whether what a project holds starts containers, which only CI is sure to be able to run. CratisContainerSpecs in the
 * project or in the nearest Directory.Build.props decides it. Otherwise its references do. A Testcontainers package counts
 * only in the project's own file: a shared one can add it to projects that never start a container.
 */
export function usesContainers(project) {
    const stated = statement(project, 'CratisContainerSpecs');
    if (stated !== undefined) return stated;
    const own = readFileSync(project, 'utf8');
    return containerPackages.test(own) || [own, ...sharedAbove(project)].some(text => integrationHarness.test(text));
}

/** The commit a gate compares with: the start of the branch when it is verified for delivery, otherwise the last commit. */
export const comparisonBase = () => process.env.CRATIS_GATE_DELIVERY_BASE || 'HEAD';

/** Describes projects relative to a folder. */
export const named = (projects, folder) => projects.map(project => relative(folder, project)).join(', ');

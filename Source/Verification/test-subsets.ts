// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { spawnSync } from 'node:child_process';
import { existsSync, readdirSync } from 'node:fs';
import { basename, dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));

/** Named, fast subsets for iteration; full on push/dispatch; PRs run `affected`. */
export const subsets: Record<string, string[]> = {
    hooks: ['guard-delivery', 'guard-delivery-harnesses', 'guard-pr-body', 'guard-pr-body-hook', 'guard-pr-body-policy', 'guard-secrets', 'guard-routine-corpus', 'guard-store-mutations', 'guard-writes', 'guard-protected-paths', 'guard-shell-writes', 'guard-shell-writes-reads', 'guard-shell-writes-probes', 'guard-shell-writes-destructive', 'guard-shell-writes-repair', 'guard-shell-writes-verify', 'hook-wiring', 'codex-hooks', 'copilot-hooks', 'cursor-hooks', 'opencode-hooks', 'pi-hook-corpus-selection', 'pi-mcp-bridge', 'pi-quality-gate', 'pi-quality-gate-lifecycle', 'pi-quality-gate-bounded', 'pi-quality-gate-fingerprint', 'quality-gates', 'affected-projects', 'spec-runner', 'cleanup-worktrees', 'check-pr-callers', 'hook-pipefail-grep'],
    adapters: ['harness-setup', 'harness-loading', 'pi-plugin', 'plugin-manifest', 'pi-mcp-configuration', 'pi-mcp-servers', 'pi-mcp-transport', 'mcp-servers'],
    corpus: ['verify', 'skill-structure', 'skill-paths', 'skill-references', 'fix-language-routes', 'profile-applicability', 'lean-profile', 'screenplay-tool', 'model-only-route', 'application-route', 'screenplay-examples', 'autonomy-default', 'pr-contract']
};

/** Spec files that may be absent on a branch; they are skipped when missing. */
const optionalSpecs = new Set(['check-pr-callers.spec.ts']);

export type Mapping = { pattern: RegExp; subsets: string[]; specs?: string[] };

/**
 * Deny-by-default allowlist. A path narrows the suite only when all specs that read it are selected
 * (verified by grepping the specs for the path); unmapped paths need the full suite unless unread.
 */
export const mappings: Mapping[] = [
    // The PR contract spec reads the checker's release labels.
    { pattern: /^\.cratis\/ai\/hooks\/scripts\/cratis-check-pr\.mjs$/, subsets: ['hooks'], specs: ['pr-contract.spec.ts'] },
    { pattern: /^\.cratis\/ai\/hooks\/scripts\/cratis-((guard-|verify-)?delivery|shell-commands)\.mjs$/, subsets: ['hooks'] },
    // Read only by guard-*, codex-hooks, hook-wiring, cleanup-worktrees specs, all in `hooks`.
    { pattern: /^\.cratis\/ai\/hooks\/scripts\/(cratis-guard-(writes|shell-writes|secrets|pr-body|delivery|store-mutations)\.sh|cratis-store-mutations\.json|cratis-cleanup-worktrees\.sh)$/, subsets: ['hooks'] },
    // Imported only by harness-loading and harness-setup specs, all in `adapters`.
    { pattern: /^Source\/Harness\.Setup\/[^/]+\.ts$/, subsets: ['adapters'] },
    { pattern: /^\.cratis\/ai\/skills\/[^/]+\/(SKILL\.md|references\/[^/]+\.md)$/, subsets: ['corpus', 'adapters'] },
    // profile-catalog.json stays unmapped: pi-mcp-bridge in `hooks` reads it.
    { pattern: /^\.cratis\/ai\/manifest\.json$/, subsets: ['corpus', 'adapters'] },
    {
        pattern: /^\.cratis\/ai\/(rules|harnesses\/copilot\/instructions)\/[^/]+\.md$/,
        subsets: ['corpus', 'adapters'],
        specs: ['pi-path-guidance.spec.ts', 'pi-rules-context.spec.ts']
    },
    { pattern: /^Evaluations\/corpus-v2\/skills\/[^/]+\/[^/]+\.json$/, subsets: ['corpus'] }
];

/**
 * Unread paths are not read, imported or executed by any verification spec. Add a path only
 * after proving it has no reader by grepping the specs and their dependencies.
 */
export const unreadPatterns: RegExp[] = [
    /^Source\/(Cratis\.AI|Cratis\.AI\.ReverseProxy|Cratis\.AI\.Specs|Cratis\.AI\.ReverseProxy\.Specs|WorkerCacheFixture|DecisionEngine|AgentHarnesses)\/.+/
];

const packageManifestsAndLocks = new Set(['package.json', 'package-lock.json', 'yarn.lock']);

export function isUnreadByVerification(path: string): boolean {
    if (packageManifestsAndLocks.has(basename(path))) return false;
    return unreadPatterns.some(pattern => pattern.test(path));
}

/** A changed spec runs itself; paths neither mapped nor unread mean the full suite. */
export function affectedSubsets(paths: string[]): { subsets: string[]; specs: string[]; full: boolean } {
    const names = new Set<string>();
    const specs = new Set<string>();
    let full = false;
    for (const path of paths) {
        const spec = /^Source\/Verification\/([^/]+\.spec\.ts)$/.exec(path);
        if (spec) {
            // A deleted spec has nothing left to run; passing its path to the runner would fail the whole run.
            if (existsSync(resolve(repositoryRoot, path))) specs.add(spec[1]);
            continue;
        }
        if (isUnreadByVerification(path)) continue;
        const mapping = mappings.find(candidate => candidate.pattern.test(path));
        if (mapping) {
            mapping.subsets.forEach(name => names.add(name));
            mapping.specs?.forEach(file => specs.add(file));
        } else full = true;
    }
    return { subsets: [...names].sort(), specs: [...specs].sort(), full };
}

export function subsetFiles(name: string): string[] {
    const bases = subsets[name];
    if (!bases) throw new Error(`Unknown subset '${name}'. Known: ${Object.keys(subsets).join(', ')}, affected, full.`);
    // check-pr-callers.spec.ts arrives on another branch; tolerate it being absent until both merge.
    return bases.map(base => `${base}.spec.ts`).filter(file => !optionalSpecs.has(file) || existsSync(resolve(here, file)));
}

/** Specs that belong to no named subset; they run only in the full suite. */
export function unassignedSpecs(files: string[]): string[] {
    const assigned = new Set(Object.keys(subsets).flatMap(subsetFiles));
    return files.filter(file => file.endsWith('.spec.ts') && !assigned.has(file)).sort();
}

/** Default wall-time budget of the full suite, in seconds. Measured at 884 s on a heavily loaded machine; override with CRATIS_TEST_BUDGET_SECONDS. */
export const defaultFullSuiteBudgetSeconds = 1200;

export interface BudgetVerdict { exceeded: boolean; fail: boolean; message: string }

/**
 * Judges a full-suite run against its wall-time budget. Wall time depends on machine load, so an overrun is a
 * loud warning locally and fails the run only when CI is set. An unparsable or non-positive override is ignored.
 */
export function judgeBudget(elapsedSeconds: number, env: NodeJS.ProcessEnv): BudgetVerdict {
    const configured = Number(env.CRATIS_TEST_BUDGET_SECONDS);
    const budget = Number.isFinite(configured) && configured > 0 ? configured : defaultFullSuiteBudgetSeconds;
    const exceeded = elapsedSeconds > budget;
    const fail = exceeded && Boolean(env.CI);
    const message = exceeded
        ? `${fail ? 'FAILED' : 'WARNING'}: the full suite took ${elapsedSeconds.toFixed(0)} s, over its ${budget} s budget. Find the slowest specs above and speed them up, or raise CRATIS_TEST_BUDGET_SECONDS for a slower runner.`
        : `Full suite took ${elapsedSeconds.toFixed(0)} s of its ${budget} s budget.`;
    return { exceeded, fail, message };
}

function runFiles(files: string[]): number {
    const result = spawnSync(process.execPath, ['--import', 'tsx', '--test', '--test-reporter=spec', '--test-reporter-destination=stdout', '--test-reporter=./slowest-reporter.ts', '--test-reporter-destination=stdout', ...files], { cwd: here, stdio: 'inherit' });
    return result.status ?? 1;
}

export interface Dependencies {
    changedPaths(base: string): string[];
    allSpecs(): string[];
    run(files: string[]): number;
    log(message: string): void;
    /** Milliseconds clock for suite timings; defaults to Date.now. */
    now?(): number;
    /** Environment for the budget (CRATIS_TEST_BUDGET_SECONDS, CI); defaults to process.env. */
    env?: NodeJS.ProcessEnv;
}

function runFullSuite(dependencies: Dependencies): number {
    const now = dependencies.now ?? Date.now;
    const started = now();
    const status = dependencies.run(dependencies.allSpecs());
    const verdict = judgeBudget((now() - started) / 1000, dependencies.env ?? process.env);
    dependencies.log(verdict.message);
    return status === 0 && verdict.fail ? 1 : status;
}

function runTimed(label: string, files: string[], dependencies: Dependencies): number {
    const now = dependencies.now ?? Date.now;
    const started = now();
    const status = dependencies.run(files);
    const seconds = (now() - started) / 1000;
    dependencies.log(`${label} took ${seconds.toFixed(0)} s (${files.length} spec files).`);
    return status;
}

type Git = (arguments_: string[]) => string;

const repositoryRoot = resolve(here, '..', '..');

function runGit(arguments_: string[]): string {
    // Run from the repository root: `git ls-files` only lists paths under its working directory.
    const result = spawnSync('git', arguments_, { cwd: repositoryRoot, encoding: 'utf8' });
    if (result.status !== 0) throw new Error(`git ${arguments_.join(' ')} failed: ${result.stderr}`);
    return result.stdout;
}

/** Committed, staged and unstaged paths since the merge base with `base`. Untracked files prevent narrowing. */
export function collectChangedPaths(base: string, git: Git): string[] {
    const mergeBase = git(['merge-base', base, 'HEAD']).trim();
    if (!mergeBase) throw new Error('No merge base found.');
    const tracked = git(['diff', '--name-only', '--no-renames', mergeBase, '--']).split('\n');
    const [untracked] = git(['ls-files', '--others', '--exclude-standard']).split('\n');
    if (untracked) throw new Error(`Untracked file: ${untracked}`);
    return [...new Set(tracked.filter(Boolean))].sort();
}

const systemDependencies: Dependencies = {
    changedPaths: base => collectChangedPaths(base, runGit),
    allSpecs: () => readdirSync(here).filter(file => file.endsWith('.spec.ts')).sort(),
    run: runFiles,
    log: message => console.log(message)
};

function runAffectedSuite(base: string, dependencies: Dependencies): number {
    let paths: string[];
    try {
        paths = dependencies.changedPaths(base);
    } catch (error) {
        const reason = error instanceof Error ? error.message : String(error);
        dependencies.log(`Could not narrow the affected suite: ${reason} Running the full suite.`);
        return runFullSuite(dependencies);
    }
    if (!paths.length) { dependencies.log('No changed paths; running the full suite.'); return runFullSuite(dependencies); }
    if (paths.every(isUnreadByVerification)) {
        dependencies.log(`No verification spec reads the ${paths.length} changed path(s); skipping the Pi behaviour suite. Push and manual runs still run the full suite.`);
        return 0;
    }
    const affected = affectedSubsets(paths);
    if (affected.full) { dependencies.log('A changed path is not on the narrow subset allowlist; running the full suite.'); return runFullSuite(dependencies); }
    if (!affected.subsets.length && !affected.specs.length) { dependencies.log('No runnable spec is affected by the changed paths; running the full suite.'); return runFullSuite(dependencies); }
    dependencies.log(`Affected subsets: ${affected.subsets.join(', ') || '(none)'}${affected.specs.length ? `; changed specs: ${affected.specs.join(', ')}` : ''}`);
    return runTimed('Affected suite', [...new Set([...affected.subsets.flatMap(subsetFiles), ...affected.specs])], dependencies);
}

/** Returns the process exit status. `affected` runs full unless a narrower run or skip is proven. */
export function main(arguments_: string[], dependencies: Dependencies = systemDependencies): number {
    const [mode, base = 'origin/main'] = arguments_;
    try {
        if (mode === 'affected') return runAffectedSuite(base, dependencies);
        if (mode === 'full') return runFullSuite(dependencies);
        if (mode === 'unassigned') { dependencies.log(unassignedSpecs(dependencies.allSpecs()).join('\n')); return 0; }
        return runTimed(`Subset '${mode}'`, subsetFiles(mode ?? ''), dependencies);
    } catch (error) {
        console.error(error instanceof Error ? error.message : String(error));
        return 2;
    }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) process.exit(main(process.argv.slice(2)));

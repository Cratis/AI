#!/usr/bin/env node
// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

// Runs the quality gates over everything a branch would deliver, committed work included, and records a receipt for
// the exact Git tree that passed. The delivery guard refuses to open a pull request without that receipt.
//
// Usage: node .cratis/ai/hooks/scripts/cratis-verify-delivery.mjs [--base <ref>] [--directory <repository>]

import { spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, extname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { defaultBranch, git, hasReceipt, repositoryRoot, requiredGit, treeOf, writeReceipt } from './cratis-delivery.mjs';

const gateScript = join(dirname(fileURLToPath(import.meta.url)), 'cratis-quality-gate.sh');
// A change in one of these languages is never delivered on the strength of another language's gate.
const compiledSources = new Set(['.cs', '.fs', '.vb', '.ts', '.tsx', '.go', '.py', '.kt', '.kts', '.java', '.scala', '.ex', '.exs', '.rs', '.swift', '.rb', '.php',
    '.c', '.cc', '.cpp', '.h', '.hpp', '.dart', '.play']);
// These sit beside every kind of project, so they need some gate to have run, not one of their own.
const supportingSources = new Set(['.js', '.jsx', '.mjs', '.cjs', '.sh', '.ps1', '.razor', '.cshtml', '.vue', '.svelte', '.css', '.scss', '.html', '.sql', '.proto']);
const dependencyManifests = new Set(['package.json', 'yarn.lock', 'package-lock.json', 'pnpm-lock.yaml', 'global.json', 'packages.lock.json', 'go.mod', 'go.sum',
    'pyproject.toml', 'uv.lock', 'requirements.txt', 'Cargo.toml', 'Cargo.lock', 'mix.lock', 'pom.xml', 'build.gradle', 'gradle.lockfile']);
const managedTrees = /^\.(?:cratis|claude|codex|copilot|cursor|opencode|pi|agents)\//;
const generatedTrees = /(?:^|\/)(?:node_modules|dist|obj|wwwroot|\.ai-work)\//;

class Refusal extends Error {}

function options() {
    const { values } = parseArgs({ options: { base: { type: 'string' }, directory: { type: 'string' } } });
    return values;
}

const uncommitted = root => requiredGit(['status', '--porcelain', '--untracked-files=normal', '--', ':/', ':(top,exclude).ai-work'], root);

function mergeBase(root, requested) {
    const delivered = defaultBranch(root);
    const target = requested ?? delivered;
    if (!target) throw new Refusal('No origin default branch is known. Fetch it, or name the target with --base <ref>.');
    const base = git(['merge-base', target, 'HEAD'], root);
    if (!base) throw new Refusal(`HEAD shares no history with ${target}.`);
    // A receipt speaks for the whole branch, so a base may widen what is checked and never narrow it.
    const whole = delivered ? git(['merge-base', delivered, 'HEAD'], root) : '';
    if (whole && git(['merge-base', base, whole], root) !== base) {
        throw new Refusal(`--base ${requested} would leave earlier commits of this branch unchecked. Verify without --base.`);
    }
    return base;
}

function runGates(root, base, tree) {
    const directory = mkdtempSync(join(tmpdir(), 'cratis-delivery-'));
    const report = join(directory, 'report');
    try {
        const env = { ...process.env, CLAUDE_PROJECT_DIR: root, CRATIS_HOOKS_GATE_BASE: base, CRATIS_HOOKS_GATE_REPORT: report };
        // A skipped gate or a dry run verifies nothing, so neither can produce a receipt.
        delete env.CRATIS_HOOKS_SKIP_GATE;
        delete env.CRATIS_HOOKS_GATE_DRYRUN;
        const result = spawnSync('bash', [gateScript], {
            cwd: root, env, input: JSON.stringify({ session_id: `delivery-${tree.slice(0, 12)}` }), stdio: ['pipe', 'inherit', 'inherit'],
        });
        if (result.status !== 0) throw new Refusal('A quality gate failed or could not verify the change.');
        const lines = existsSync(report) ? readFileSync(report, 'utf8').split('\n').filter(Boolean) : [];
        return lines.map(line => {
            const [status, gate, ...path] = line.split('\t');
            return { status, gate, path: path.join('\t') };
        });
    } finally { rmSync(directory, { recursive: true, force: true }); }
}

const listed = paths => paths.slice(0, 5).join(', ') + (paths.length > 5 ? ` and ${paths.length - 5} more` : '');

/** The gates that ran, or a refusal when changed source was checked by none of them. */
function coverage(root, base, results) {
    const checked = new Set(results.filter(result => result.status === 'RUN').map(result => result.path));
    const exists = path => existsSync(join(root, path));
    // A deleted file whose project went with it leaves nothing to build.
    const skipped = results.filter(result => !checked.has(result.path) && (result.status === 'NOOP' || (result.status === 'NOPROJECT' && exists(result.path))));
    if (skipped.length) {
        throw new Refusal(`No gate could check ${listed([...new Set(skipped.map(result => result.path))])} (not runnable: `
            + `${[...new Set(skipped.map(result => result.gate))].join(', ')}). Install what the gate needs or configure it.`);
    }
    const managed = existsSync(join(root, '.cratis/ai.manifest.json'));
    const tracked = requiredGit(['ls-files', '-z'], root).split('\0');
    const kind = path => dependencyManifests.has(basename(path)) ? basename(path) : extname(path);
    const removedLast = path => !exists(path) && !tracked.some(other => kind(other) === kind(path));
    const unchecked = requiredGit(['diff', '--name-only', '-z', base, 'HEAD', '--'], root).split('\0')
        .filter(path => path && !checked.has(path) && !generatedTrees.test(path) && !(managed && managedTrees.test(path)) && !removedLast(path));
    const supporting = path => supportingSources.has(extname(path)) || dependencyManifests.has(basename(path));
    const sources = unchecked.filter(path => compiledSources.has(extname(path)) || (!checked.size && supporting(path)));
    if (sources.length) {
        throw new Refusal(`No quality gate covers ${listed(sources)}. In .cratis/ai/quality-gates.project.json, add a gate with "id", "changed" and "command" for it, `
            + 'or restate the "changed" globs of the gate that should cover it.');
    }
    return [...new Set(results.filter(result => result.status === 'RUN').map(result => result.gate))];
}

function verify({ base: requested, directory }) {
    const root = repositoryRoot(resolve(directory ?? '.'));
    if (!root) throw new Refusal('Not in a Git repository.');
    if (uncommitted(root)) throw new Refusal('The working tree has uncommitted changes. Commit everything the pull request should contain first.');
    const base = mergeBase(root, requested);
    const commit = requiredGit(['rev-parse', 'HEAD'], root);
    const tree = treeOf(root, 'HEAD');
    if (tree === treeOf(root, base)) throw new Refusal('The branch changes nothing, so there is nothing to deliver.');
    if (hasReceipt(root, tree)) return `${commit.slice(0, 12)} is already verified; its content has not changed since.`;
    const gates = coverage(root, base, runGates(root, base, tree));
    if (requiredGit(['rev-parse', 'HEAD'], root) !== commit || uncommitted(root)) {
        throw new Refusal('The repository changed while the gates ran, for example regenerated files. Commit the changes and verify again.');
    }
    writeReceipt(root, { tree, commit, base, gates, verifiedAt: new Date().toISOString() });
    return gates.length
        ? `${commit.slice(0, 12)} passed ${gates.join(', ')}.`
        : `${commit.slice(0, 12)} changes nothing that a quality gate checks; no build or specs ran.`;
}

try {
    console.log(`cratis-verify-delivery: ${verify(options())}`);
    console.log('If the request includes delivery and you are not a sub-agent, push the branch once and open its one pull request now. '
        + 'A sub-agent reports its verified commit to the orchestrator instead.');
} catch (error) {
    console.error(`cratis-verify-delivery: NOT VERIFIED. ${error.message}`);
    process.exitCode = error instanceof Refusal ? 2 : 1;
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

// Delivery receipts: proof that the quality gates passed for one exact Git tree. `cratis-verify-delivery.mjs`
// writes them and `cratis-guard-delivery.mjs` reads them. They live in the Git directory, which every worktree of a
// clone shares and which never enters history. A receipt names a tree, not a commit or branch, so any content change
// invalidates it while an unchanged tree keeps it.

import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, renameSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

export const receiptDirectoryName = 'cratis-delivery-receipts';
const verifyScript = '.cratis/ai/hooks/scripts/cratis-verify-delivery.mjs';
const receiptVersion = 1;

/** The command that verifies a repository. A harness package can hold the scripts instead of the repository. */
export const verifyCommand = root => existsSync(join(root, verifyScript))
    ? `node ${verifyScript}`
    : `node '${join(dirname(fileURLToPath(import.meta.url)), 'cratis-verify-delivery.mjs')}'`;

/** Output of a Git command whose failure must never read as "nothing there". */
export function requiredGit(args, cwd) {
    const result = spawnSync('git', args, { cwd, encoding: 'utf8', timeout: 300_000, maxBuffer: 256 * 1024 * 1024 });
    if (result.status !== 0) throw new Error(`git ${args[0]} failed: ${result.error?.message ?? result.stderr.trim()}`);
    return result.stdout.trim();
}

/** Output of an optional Git lookup, or an empty string when it finds nothing or fails. */
export function git(args, cwd) {
    const result = spawnSync('git', args, { cwd, encoding: 'utf8', timeout: 10_000, maxBuffer: 32 * 1024 * 1024 });
    return result.status === 0 ? result.stdout.trim() : '';
}

export const repositoryRoot = cwd => existsSync(cwd) ? git(['rev-parse', '--show-toplevel'], cwd) : '';

/** Delivery is enforced only where the corpus is installed or authored. */
export const usesCorpus = root => existsSync(join(root, '.cratis/ai')) || existsSync(join(root, '.cratis/ai.json'));

export const treeOf = (root, ref) => git(['rev-parse', '--verify', '--quiet', `${ref}^{tree}`], root);

/** The remote branch that work is delivered to, as a tracking ref. */
export function defaultBranch(root) {
    const head = git(['symbolic-ref', '--quiet', 'refs/remotes/origin/HEAD'], root);
    return [head, 'refs/remotes/origin/main', 'refs/remotes/origin/master'].find(ref => ref && treeOf(root, ref)) ?? '';
}

function receiptPath(root, name) {
    return join(resolve(root, git(['rev-parse', '--git-common-dir'], root)), receiptDirectoryName, `${name}.json`);
}

function readState(root, name) {
    try { return JSON.parse(readFileSync(receiptPath(root, name), 'utf8')); } catch { return undefined; }
}

function writeState(root, name, value) {
    const path = receiptPath(root, name);
    mkdirSync(resolve(path, '..'), { recursive: true });
    const temporary = `${path}.${process.pid}.tmp`;
    writeFileSync(temporary, `${JSON.stringify(value, undefined, 2)}\n`);
    renameSync(temporary, path);
}

export function hasReceipt(root, tree) {
    const receipt = tree && readState(root, tree);
    return receipt?.version === receiptVersion && receipt.tree === tree;
}

export function writeReceipt(root, receipt) {
    writeState(root, receipt.tree, { version: receiptVersion, ...receipt });
}

const sessionName = session => `session-${session.replace(/[^\w.-]/g, '_').slice(0, 100)}`;

/** Branches this agent session was already allowed to open a pull request for in this repository. */
export const sessionBranches = (root, session) => readState(root, sessionName(session))?.branches ?? [];

export function recordSessionBranch(root, session, branch) {
    writeState(root, sessionName(session), { branches: [...new Set([...sessionBranches(root, session), branch])] });
}

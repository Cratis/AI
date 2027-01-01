// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

// Running the delivery verifier is the one thing every delivery depends on, so how it is spelled must not decide whether it runs.
// This admits the verifier however a session wraps it: behind the `export RTK_…=…;` line an RTK hook adds, an `rtk` wrapper,
// a `timeout` or `nice`, a `cd <checkout> &&`, a relative, `./` or absolute path, and an output pipe to `tail` or `head`.
// It runs nothing and writes nothing. The one thing it insists on is that the script is the verifier of a checkout that belongs to
// the repository the session works in (its own work tree or one of its `git worktree`s), so a copy placed anywhere else is not run.
// Exit 0 admits, 1 is not a verifier invocation (ordinary reference checks apply), so nothing here can refuse a command.
import { execFileSync } from 'node:child_process';
import { existsSync, realpathSync, statSync } from 'node:fs';
import { isAbsolute, resolve } from 'node:path';

const script = '.cratis/ai/hooks/scripts/cratis-verify-delivery.mjs';
const characters = String.raw`[A-Za-z0-9_./:=@%+,-]`;
const literal = `${characters}+`;
const quoted = String.raw`(?:${literal}|'[A-Za-z0-9_./:=@%+, -]*')`;

/** What may stand before a command: an RTK setting, in the form the RTK hook writes it or as an assignment. */
const settings = new RegExp(String.raw`^(?:export +)?RTK_[A-Z0-9_]+=${quoted}$`);
const directory = new RegExp(String.raw`^cd +(${quoted})$`);
const wrappers = [/^rtk(?: +(?:proxy|bypass))?(?= )/, /^timeout +[0-9]+(?:s|m|h)?(?= )/, /^nice(?: +-n +[0-9]+)?(?= )/];
const invocation = new RegExp(String.raw`^node +(${characters}*${script.replaceAll('.', String.raw`\.`)})((?: +--(?:base|directory) +${quoted})*)$`);
const tail = /^(?: +2>&1)?(?: *\| *(?:tail|head)(?: +-n)? +-?[0-9]+)?$/;

function unquote(word) {
    return word.startsWith("'") ? word.slice(1, -1) : word;
}

function physical(path) {
    try { return realpathSync(path); } catch { return undefined; }
}

function worktrees(cwd) {
    try {
        const listing = execFileSync('git', ['-C', cwd, 'worktree', 'list', '--porcelain'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] });
        return listing.split('\n').filter(line => line.startsWith('worktree ')).map(line => physical(line.slice(9))).filter(Boolean);
    } catch { return []; }
}

/** Whether the script is the verifier of a checkout of the repository the session is in. */
function ownScript(path, cwd) {
    const file = physical(path);
    if (!file || !file.endsWith(`/${script}`) || !statSync(file).isFile()) return false;
    const checkout = file.slice(0, -script.length - 1);
    return worktrees(cwd).includes(checkout);
}

function admitted(command, cwd) {
    // No expansion, substitution, glob, redirection other than 2>&1, grouping or line break can reach the command.
    if (/[\x00-\x1f\x7f$`\\<>(){}*?!#~\[\]\n]/.test(command.replace(/ 2>&1(?= *(?:\||$))/, ''))) return false;
    // Everything before the last `&&` or `;` is a setting or a directory change; the rest is the verifier.
    const parts = command.split(/ *(?:&&|;) */).map(part => part.trim()).filter(Boolean);
    let last = parts.pop() ?? '';
    let where = cwd;
    for (const part of parts) {
        const change = directory.exec(part);
        if (change) {
            const target = resolve(where, unquote(change[1]));
            if (!existsSync(target) || !statSync(target).isDirectory()) return false;
            where = target;
        } else if (!settings.test(part)) return false;
    }
    while (true) {
        const assignment = /^RTK_[A-Z0-9_]+=\S+ +/.exec(last);
        if (assignment) { last = last.slice(assignment[0].length); continue; }
        const wrapper = wrappers.map(pattern => pattern.exec(last)).find(Boolean);
        if (!wrapper) break;
        last = last.slice(wrapper[0].length).trimStart();
    }
    const end = last.search(/ +2>&1| *\|/);
    const head = end < 0 ? last : last.slice(0, end);
    const rest = end < 0 ? '' : last.slice(end);
    const call = invocation.exec(head.trim());
    if (!call || !tail.test(rest)) return false;
    const path = unquote(call[1]);
    return ownScript(isAbsolute(path) ? path : resolve(where, path), where);
}

const [cwd, command] = process.argv.slice(2);
process.exit(cwd && command && command.includes(script) && admitted(command, cwd) ? 0 : 1);

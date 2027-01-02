// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

// Running the delivery verifier and the pull-request checker is what every delivery depends on, so how they are spelled must not decide
// whether they run. This admits either however a session wraps it: behind the `export RTK_…=…;` line an RTK hook adds, an `rtk` wrapper,
// a `timeout` or `nice`, a `cd <checkout> &&`, a relative, `./` or absolute path, and an output pipe to `tail` or `head`.
// It runs nothing and writes nothing. The one thing it insists on is that the script is that script of a checkout that belongs to
// the repository the session works in (its own work tree or one of its `git worktree`s), so a copy placed anywhere else is not run.
// Exit 0 admits, 1 is not a verifier invocation (ordinary reference checks apply), so nothing here can refuse a command.
import { execFileSync } from 'node:child_process';
import { existsSync, realpathSync, statSync } from 'node:fs';
import { isAbsolute, resolve } from 'node:path';

const directoryOf = '.cratis/ai/hooks/scripts/';
/** The admitted scripts and the options each takes: a value option is followed by one word, a flag stands alone. */
const scripts = {
    'cratis-verify-delivery.mjs': { values: ['base', 'directory'], flags: [], files: ['directory'] },
    'cratis-check-pr.mjs': { values: ['body-file', 'label', 'add-label', 'remove-label', 'pr', 'base', 'repo'], flags: ['strict'], files: ['body-file'] },
};
const characters = String.raw`[A-Za-z0-9_./:=@%+,-]`;
const literal = `${characters}+`;
const quoted = String.raw`(?:${literal}|'[A-Za-z0-9_./:=@%+, -]*')`;

/** What may stand before a command: an RTK setting, in the form the RTK hook writes it or as an assignment. */
const settings = new RegExp(String.raw`^(?:export +)?RTK_[A-Z0-9_]+=${quoted}$`);
const directory = new RegExp(String.raw`^cd +(${quoted})$`);
const wrappers = [/^rtk(?: +(?:proxy|bypass))?(?= )/, /^timeout +[0-9]+(?:s|m|h)?(?= )/, /^nice(?: +-n +[0-9]+)?(?= )/];
const names = Object.keys(scripts).map(name => name.replaceAll('.', String.raw`\.`)).join('|');
const invocation = new RegExp(String.raw`^node +(${characters}*${directoryOf.replaceAll('.', String.raw`\.`)}(?:${names}))((?: +--[a-z-]+(?: +${quoted})?)*)$`);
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
    const name = file && Object.keys(scripts).find(candidate => file.endsWith(`/${directoryOf}${candidate}`));
    if (!name || !statSync(file).isFile()) return undefined;
    const checkout = file.slice(0, -(directoryOf.length + name.length) - 1);
    return worktrees(cwd).includes(checkout) ? { name, checkout } : undefined;
}

/** Only the options the script documents, each with a value where it takes one, and no file that is not in one of the repository's checkouts. */
function optionsAllowed(name, text, where, cwd) {
    const allowed = scripts[name];
    const words = text.trim() === '' ? [] : text.trim().split(/ +/);
    const roots = worktrees(cwd);
    for (let index = 0; index < words.length; index++) {
        const option = /^--([a-z-]+)$/.exec(words[index])?.[1];
        if (option === undefined) return false;
        if (allowed.flags.includes(option)) continue;
        if (!allowed.values.includes(option)) return false;
        const value = words[++index];
        if (value === undefined || value.startsWith('-')) return false;
        if (allowed.files.includes(option)) {
            const file = physical(resolve(where, unquote(value)));
            if (!file || !roots.some(root => file === root || file.startsWith(`${root}/`)) || /\/\.git(?:\/|$)|(?:^|\/)(?:\.env|[^/]*(?:secret|credential|\.pem|\.key|id_rsa))[^/]*$/i.test(file)) return false;
        }
    }
    return true;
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
    const own = ownScript(isAbsolute(path) ? path : resolve(where, path), where);
    return own !== undefined && optionsAllowed(own.name, call[2], where, cwd);
}

const [cwd, command] = process.argv.slice(2);
process.exit(cwd && command && Object.keys(scripts).some(name => command.includes(name)) && admitted(command, cwd) ? 0 : 1);

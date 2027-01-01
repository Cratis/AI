// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

// Decides whether a pending tool call may open a pull request, or push to one that is already open. It reads the
// command text; it never runs it. Like the other guards it stops mistakes, not deliberate evasion.

import { spawnSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { basename, resolve } from 'node:path';
import {
    defaultBranch, git, hasReceipt, receiptDirectoryName, recordSessionBranch, repositoryRoot, sessionBranches, treeOf, usesCorpus, verifyCommand,
} from './cratis-delivery.mjs';
import { describeMissing, verification } from './cratis-delivery-plan.mjs';
import { commands } from './cratis-shell-commands.mjs';
import { opensPullRequest } from './cratis-shell-guards.mjs';

const override = 'CRATIS_HOOKS_ALLOW_UNVERIFIED_PR';
const relevant = /\bpush\b|\bpulls\b|\bcreatePullRequest\b|\bgh\b[\s\S]*\bpr\b|cratis-delivery-receipts/;
const treeChangingCommands = new Set(['am', 'checkout', 'cherry-pick', 'commit', 'merge', 'pull', 'rebase', 'reset', 'revert', 'switch']);
const shells = new Set(['bash', 'dash', 'sh', 'zsh']);
const keywords = new Set(['if', 'then', 'else', 'elif', 'while', 'until', 'do', '!', '{', '(', '--']);
// Commands that run their operands, each with its short options that take a separate value.
const wrappers = new Map(Object.entries({
    command: '', env: 'uCS', exec: 'a', nice: 'n', nohup: '', rtk: '', stdbuf: 'ioe', sudo: 'CDRTUghprtu', time: 'fo', timeout: 'ks', xargs: 'EILPadns',
}));
const valuedWrapperOptions = new Set(['--chdir', '--group', '--kill-after', '--max-args', '--max-procs', '--signal', '--unset', '--user']);
const receiptReaders = new Set(['cat', 'grep', 'head', 'jq', 'ls', 'rg', 'tail']);
// Adapters send these when the harness names no session, so they do not identify one.
const anonymousSessions = new Set(['codex', 'copilot', 'cursor', 'opencode', 'pi']);
const warnings = [];

class Refusal extends Error {}

// ── Reading the command ─────────────────────────────────────────────────────

/** Removes a wrapper, its options and its own operands from the front, leaving the command it runs. */
function skipWrapper(rest) {
    const name = basename(rest.shift());
    while (/^-./.test(rest[0] ?? '')) {
        const option = rest.shift();
        if (option === '--') break;
        if (valuedWrapperOptions.has(option) || (option.length === 2 && wrappers.get(name).includes(option[1]))) rest.shift();
    }
    if (name === 'timeout' || (name === 'rtk' && ['bypass', 'proxy'].includes(rest[0]))) rest.shift();
}

/** The words that run, without assignments, wrappers and shell keywords; `url=$(gh …)` starts at `gh`. */
function invocation(words) {
    const rest = [...words];
    while (rest.length) {
        const substitution = /^(?:[A-Za-z_]\w*=)?["']?(?:.*\$\(|`|\()(.*)$/s.exec(rest[0]);
        if (substitution) {
            if (substitution[1]) rest[0] = substitution[1]; else rest.shift();
        } else if (/^[A-Za-z_]\w*=/.test(rest[0]) || keywords.has(rest[0])) rest.shift();
        else if (wrappers.has(basename(rest[0]))) skipWrapper(rest);
        else break;
    }
    // A closing parenthesis or backtick belongs to a word only when that word also opened it.
    return rest.map(word => /[(`].*[)`]$/s.test(word) ? word : word.replace(/[)`]+$/, ''));
}

/** Command text carried inside one word: `bash -c "…"`, `eval "…"` and a quoted `$(…)`. */
function nestedTexts(words, live) {
    const nested = live.flatMap(word => /\s/.test(word) ? [...word.matchAll(/\$\((.+)\)|`(.+?)`/gs)].map(match => match[1] ?? match[2]) : []);
    if (shells.has(basename(words[0] ?? ''))) {
        const flag = words.findIndex(word => /^-[a-z]*c$/.test(word));
        if (flag > 0 && words[flag + 1]) nested.push(words[flag + 1]);
    }
    if (words[0] === 'eval') nested.push(words.slice(1).join(' '));
    return nested.filter(text => relevant.test(text));
}

/** The commands one parsed command runs: itself, and each unquoted substitution among its later words. */
function invocations(words, live) {
    const substitutions = live.flatMap((word, index) => index > 0 && /(?:\$\(|`)[^)`\s]*$/.test(word) ? [words.slice(index)] : []);
    return [words, ...substitutions].map(invocation);
}

function changeDirectory(state, target = '~') {
    if (target === '-') return { ...state, cwd: state.previous, previous: state.cwd };
    const toplevel = /^(?:\$\(|`)git rev-parse --show-toplevel[)`]?(\/.*)?$/.exec(target);
    const path = toplevel && state.cwd ? repositoryRoot(state.cwd) + (toplevel[1] ?? '') : target.replace(/^~(?=\/|$)/, homedir());
    const known = path && !/[$`]/.test(path) && (state.cwd !== undefined || path.startsWith('/'));
    return { ...state, cwd: known ? resolve(state.cwd ?? '/', path) : undefined, previous: state.cwd };
}

/** The state after `cd`, `pushd` or `popd`. */
function visitDirectory(state, [executable, ...args]) {
    if (executable === 'popd') return changeDirectory(state, '-');
    const operands = args.filter(word => word === '-' || !word.startsWith('-') || word === '--show-toplevel');
    return changeDirectory(state, operands.length ? operands.join(' ') : undefined);
}

/** Splits options from operands. `valued` options take the next word unless a value is attached. */
function parseOptions(words, valued) {
    const options = [];
    const operands = [];
    for (let index = 0; index < words.length; index++) {
        const word = words[index];
        const long = /^(--[^=]+)=(.*)$/s.exec(word);
        if (long) options.push([long[1], long[2]]);
        else if (valued.has(word)) options.push([word, words[++index] ?? '']);
        else if (/^-[A-Za-z]/.test(word)) {
            // Short options combine: `-fd` is `-f -d`, and `-ft x` gives `-t` the value `x`.
            for (let letter = 1; letter < word.length; letter++) {
                const name = `-${word[letter]}`;
                if (!valued.has(name)) { options.push([name, '']); continue; }
                options.push([name, word.slice(letter + 1) || (words[++index] ?? '')]);
                break;
            }
        } else if (word.startsWith('-') && word !== '-') options.push([word, '']);
        else operands.push(word);
    }
    const values = (...names) => options.filter(([name]) => names.includes(name)).map(([, value]) => value);
    return { operands, values, has: (...names) => values(...names).length > 0 };
}

const fieldValue = (fields, name) => fields.find(field => field.startsWith(`${name}=`))?.slice(name.length + 1);
// One variable may stand for both the owner and the name.
const pullsEndpoint = /(?:^|\/)repos\/(?:([^/\s]+)\/([^/\s]+)|\$\{?\w+\}?)\/pulls\/?$/;

function endpointRepository(endpoint) {
    const match = pullsEndpoint.exec(endpoint);
    return match?.[1] && !/[{:$]/.test(match[1] + match[2]) ? `${match[1]}/${match[2]}` : undefined;
}

function githubApi(words) {
    const { operands: [endpoint = ''], values } = parseOptions(words, new Set(['-X', '--method', '-f', '-F', '--raw-field', '--field', '-H', '--header',
        '--input', '-q', '--jq', '-t', '--template', '--cache', '--hostname', '-p', '--preview']));
    const fields = values('-f', '-F', '--raw-field', '--field');
    const method = values('-X', '--method').at(-1)?.toUpperCase() ?? (fields.length || values('--input').length ? 'POST' : 'GET');
    if (endpoint === 'graphql') return fields.some(field => /\bcreatePullRequest\b/.test(field)) ? { opaque: true } : undefined;
    if (method !== 'POST' || !pullsEndpoint.test(endpoint)) return undefined;
    return {
        repository: endpointRepository(endpoint), head: fieldValue(fields, 'head'), draft: fieldValue(fields, 'draft') === 'true', opaque: values('--input').length > 0,
    };
}

function githubCli(words) {
    const args = words.slice(1);
    let repository;
    while (args[0]?.startsWith('-')) {
        const [option, value] = args.shift().split('=');
        if (option === '-R' || option === '--repo') repository = value ?? args.shift();
    }
    if (args[0] === 'api') return githubApi(args.slice(1));
    if (args[0] !== 'pr' || !['create', 'new'].includes(args[1])) return undefined;
    const { values, has } = parseOptions(args.slice(2), new Set(['-R', '--repo', '-H', '--head', '-B', '--base', '-t', '--title', '-b', '--body', '-F',
        '--body-file', '-l', '--label', '-a', '--assignee', '-r', '--reviewer', '-m', '--milestone', '-p', '--project', '-T', '--template', '--recover']));
    if (has('--help', '-h', '--dry-run')) return undefined;
    return { repository: values('-R', '--repo').at(-1) ?? repository, head: values('-H', '--head').at(-1), draft: values('--draft', '-d').some(value => value !== 'false') };
}

function curlCreation(words) {
    const endpoint = words.find(word => /^https:\/\/api\.github\.com\//.test(word) && pullsEndpoint.test(word));
    const writes = words.some((word, index) => /^(?:-d|--data|--json)/.test(word) || /^(?:-XPOST|--request=POST)$/.test(word)
        || (/^(?:-X|--request)$/.test(word) && words[index + 1] === 'POST'));
    return endpoint && writes ? { repository: endpointRepository(endpoint), opaque: true } : undefined;
}

function gitCommand(words, state) {
    let index = 1;
    let location = state;
    while (words[index]?.startsWith('-')) {
        const option = words[index++];
        if (option === '-C') location = changeDirectory(location, words[index++]);
        else if (['-c', '--git-dir', '--work-tree', '--namespace'].includes(option)) index++;
    }
    return { name: words[index], args: words.slice(index + 1), state: location };
}

/** What one invocation delivers, and the state it leaves for the next. */
function inspect(words, state) {
    const executable = basename(words[0] ?? '');
    if (['cd', 'pushd', 'popd'].includes(executable)) return { found: [], state: visitDirectory(state, words) };
    if (executable === 'gh' || executable === 'curl') {
        const creation = executable === 'gh' ? githubCli(words) : curlCreation(words);
        return { found: creation ? [{ kind: 'create', ...creation, ...state }] : [], state };
    }
    if (executable !== 'git') return { found: [], state };
    const command = gitCommand(words, state);
    if (command.name === 'push') return { found: [{ kind: 'push', args: command.args, ...command.state }], state: { ...state, pushed: true } };
    return { found: [], state: treeChangingCommands.has(command.name) ? { ...state, treeChanged: true } : state };
}

/** Parentheses a command leaves open, or a negative number of those it closes. */
const openParentheses = live => live.join('').split('(').length - live.join('').split(')').length;

/** Every pull-request creation and push in the text, with the directory it runs in and what precedes it. */
function deliveries(text, start) {
    const found = [];
    const subshells = [];
    let state = start;
    for (const { words: raw, live, writes } of commands(text)) {
        const balance = openParentheses(live);
        for (let open = 0; open < balance; open++) subshells.push(state.cwd);
        const [words, ...substitutions] = invocations(raw, live);
        const touched = [...writes, ...(receiptReaders.has(basename(words[0] ?? '')) ? [] : words.slice(1))];
        if (touched.some(word => word.split('/').includes(receiptDirectoryName))) {
            throw new Refusal('Delivery receipts are written only by cratis-verify-delivery.mjs.');
        }
        for (const nested of nestedTexts(words, live)) {
            const inner = deliveries(nested, state);
            found.push(...inner.found);
            state = { ...state, treeChanged: inner.state.treeChanged, pushed: inner.state.pushed };
        }
        for (const substitution of substitutions) found.push(...inspect(substitution, state).found);
        const own = inspect(words, state);
        found.push(...own.found);
        ({ state } = own);
        // A directory change inside a subshell ends with it.
        for (let close = 0; close < -balance && subshells.length; close++) state = { ...state, cwd: subshells.pop() };
    }
    return { found, state };
}

// ── Deciding ────────────────────────────────────────────────────────────────

function repositoryName(url) {
    const match = /[/:]([^/:]+)\/([^/]+?)(?:\.git)?\/?$/.exec(url);
    return match ? `${match[1]}/${match[2]}` : undefined;
}

const originRepository = root => repositoryName(git(['remote', 'get-url', 'origin'], root));
const sameName = (left, right) => left?.toLowerCase() === right?.toLowerCase();

/** Open pull requests from branches of the repository itself, or undefined when GitHub cannot be asked. */
function openPullRequests(repository, root) {
    const result = spawnSync('gh', ['api', `repos/${repository}/pulls?state=open&per_page=100`], { cwd: root, encoding: 'utf8', timeout: 6_000, maxBuffer: 32 * 1024 * 1024 });
    try {
        if (result.status !== 0) throw new Error();
        return JSON.parse(result.stdout).filter(pull => sameName(pull.head.repo?.full_name, repository)).map(pull => ({ number: pull.number, branch: pull.head.ref }));
    } catch {
        warnings.push(`Could not list the open pull requests of ${repository}, so the one-pull-request rule was not checked.`);
        return undefined;
    }
}

function localRef(root, branch) {
    return [`refs/heads/${branch}`, `refs/remotes/origin/${branch}`].find(ref => treeOf(root, ref));
}

/** The verdict on a commit, cached for the one call: it may be asked twice, and a plan is not free. */
const verdicts = new Map();
function verdict(root, ref) {
    const key = `${root}\0${ref}`;
    if (!verdicts.has(key)) verdicts.set(key, verification(root, ref, tree => hasReceipt(root, tree)));
    return verdicts.get(key);
}

function requireVerified(root, ref, action) {
    const { ok, missing, reason } = verdict(root, ref);
    if (ok) return;
    const detail = missing.length ? `${describeMissing(root, missing)} ` : reason && !['checkout', 'uncommitted', 'nothing', 'unplanned'].includes(reason) ? `${reason} ` : '';
    throw new Refusal(`${action} needs a verified commit, and this one has not passed the local gates. ${detail}Do this, in order: (1) finish and commit all work; `
        + `(2) run \`${verifyCommand(root)}\`; `
        + `the command may carry an rtk wrapper or RTK_ setting, a timeout, a \`cd\` into the checkout, an absolute path or a pipe to tail, and it may run from any directory, so how it is spelled does not matter, only that it runs; `
        + `when the work is in another checkout or worktree, give it \`--directory '${root}'\` (or \`cd\` there first); `
        + `(3) fix what it reports, commit, and run it again until it prints "passed"; (4) then retry this command on its own. `
        + `It runs only the gates whose inputs changed since they last passed, so a rerun after a small change is short; a build that regenerates a tracked file has to be committed and verified again. `
        + 'CI confirms finished work; it is not the build loop.');
}

function refuseChainedChange(delivery, action) {
    if (delivery.treeChanged) throw new Refusal(`${action} cannot share a command with a commit, merge or checkout, because that changes what was verified. Verify first, then run it on its own.`);
}

function refuseSecondPullRequest(delivery, root, branch, session) {
    const repository = delivery.repository ?? originRepository(root);
    const opened = session ? sessionBranches(root, session) : [];
    const pulls = repository ? openPullRequests(repository, root) ?? [] : [];
    const own = pulls.find(pull => pull.branch === branch);
    if (own) throw new Refusal(`Pull request #${own.number} is already open for ${branch}. Verify and push to it instead.`);
    const other = pulls.find(pull => opened.includes(pull.branch));
    if (other) {
        throw new Refusal(`This session already opened #${other.number} in ${repository}. Work gets one pull request per repository: merge this branch into `
            + `${other.branch}, verify the combination and push it. If a person wants a separate one, they can open it themselves.`);
    }
}

const isKnownDirectory = cwd => cwd !== undefined && existsSync(cwd);

function guardCreation(delivery, { agent, session }) {
    if (!isKnownDirectory(delivery.cwd)) throw new Refusal('Open the pull request from a literal directory that already exists, in a command of its own, so its commit can be checked.');
    const root = repositoryRoot(delivery.cwd);
    if (!root || !usesCorpus(root)) return;
    if (agent) throw new Refusal('A sub-agent does not open pull requests. Commit the verified work to your branch and report the branch and commit to the orchestrator, which delivers everything in one pull request.');
    if (delivery.draft) throw new Refusal('A draft pull request uses CI as the build loop. Finish and verify locally, then open it ready for review.');
    refuseChainedChange(delivery, 'Opening a pull request');
    const current = git(['branch', '--show-current'], root);
    const branch = delivery.head?.replace(/^[^:]*:/, '') || current;
    if (/[$`]/.test(branch)) throw new Refusal('Use a literal head branch, so its commit can be checked.');
    const ref = branch === current ? 'HEAD' : localRef(root, branch);
    if (!ref) throw new Refusal(`Branch ${branch} is not in this checkout, so nothing shows it was verified. Open the pull request from the checkout that holds it.`);
    requireVerified(root, ref, 'A pull request');
    if (delivery.opaque) {
        throw new Refusal('This form hides the head branch and draft state. Use `gh pr create`, or `gh api repos/<owner>/<repository>/pulls` with `-f head=`, `-f base=`, `-f title=` and `-F body=@<file>`.');
    }
    const pushed = treeOf(root, `refs/remotes/origin/${branch}`);
    if (!delivery.pushed && pushed && pushed !== treeOf(root, ref)) throw new Refusal(`origin/${branch} is not the verified commit. Push the branch first, then open the pull request.`);
    refuseSecondPullRequest(delivery, root, branch, session);
    if (session) recordSessionBranch(root, session, branch);
}

/** Source and destination of each branch a push updates; deletions and tags deliver no branch content. */
function pushedBranches(root, args) {
    const { operands: [, ...refspecs], has } = parseOptions(args, new Set(['-o', '--push-option', '--repo', '--receive-pack', '--exec']));
    if (has('-d', '--delete', '-n', '--dry-run') || (has('--tags') && !refspecs.length)) return [];
    const current = git(['branch', '--show-current'], root);
    if (!refspecs.length) return [{ source: 'HEAD', branch: current }];
    return refspecs.map(refspec => {
        const [source, target = source] = refspec.replace(/^\+/, '').split(':');
        const branch = target.replace(/^refs\/heads\//, '');
        return { source, branch: ['HEAD', '@'].includes(branch) ? current : branch };
    }).filter(({ source, branch }) => source && branch !== 'tag' && !branch.startsWith('refs/'));
}

function guardPush(delivery) {
    if (!isKnownDirectory(delivery.cwd)) {
        warnings.push('The directory of this push could not be read, so it was not checked. A push to an open pull request needs a verified commit.');
        return;
    }
    const root = repositoryRoot(delivery.cwd);
    if (!root || !usesCorpus(root)) return;
    const unverified = pushedBranches(root, delivery.args).filter(({ source }) => delivery.treeChanged || !verdict(root, source).ok);
    const repository = unverified.length ? originRepository(root) : undefined;
    // Without a repository on GitHub there is no pull request, and a branch without one may be pushed freely.
    if (!repository || defaultBranch(root) === '') return;
    const pulls = openPullRequests(repository, root) ?? [];
    for (const { source, branch } of unverified) {
        const pull = pulls.find(candidate => candidate.branch === branch);
        if (!pull) continue;
        const action = `Pushing to open pull request #${pull.number}`;
        refuseChainedChange(delivery, action);
        requireVerified(root, source, action);
    }
}

/** An MCP or built-in tool that opens a pull request names its repository and branch in its arguments. */
function toolCreation(payload) {
    const { owner, repo, head, draft } = payload.tool_input ?? {};
    const repository = typeof repo === 'string' ? (repo.includes('/') || !owner ? repo : `${owner}/${repo}`) : undefined;
    const root = repositoryRoot(payload.cwd);
    if (root && usesCorpus(root) && repository?.includes('/') && !sameName(repository, originRepository(root))) {
        throw new Refusal(`This session runs in ${originRepository(root)}, so the commit for ${repository} cannot be checked here. Open it with \`gh pr create\` from that repository's checkout.`);
    }
    return { kind: 'create', repository: repository?.includes('/') ? repository : undefined, head: typeof head === 'string' ? head : undefined, draft: draft === true || draft === 'true', cwd: payload.cwd };
}

function pendingDeliveries(payload) {
    const command = payload.tool_input?.command;
    const isShell = payload.tool_name === undefined || payload.tool_name === 'Bash';
    if (!isShell) return opensPullRequest(payload.tool_name) ? [toolCreation(payload)] : [];
    if (typeof command !== 'string' || !relevant.test(command)) return [];
    try {
        return deliveries(command, { cwd: payload.cwd, treeChanged: false, pushed: false }).found;
    } catch (error) {
        if (error instanceof Refusal) throw error;
        // Text the bounded parser cannot read is refused only when it looks like it opens a pull request.
        if (/\bgh\b[^\n]*\bpr\s+(?:create|new)\b|\bcreatePullRequest\b/.test(command)) throw new Refusal('This command could not be read. Open the pull request with a simple `gh pr create` on its own.');
        return [];
    }
}

function guard() {
    if (process.env[override] === '1') return;
    const payload = JSON.parse(readFileSync(0, 'utf8'));
    payload.cwd ??= process.cwd();
    const session = typeof payload.session_id === 'string' && !anonymousSessions.has(payload.session_id) ? payload.session_id : undefined;
    const agent = typeof payload.agent_id === 'string' && payload.agent_id !== '';
    for (const delivery of pendingDeliveries(payload)) {
        if (delivery.kind === 'create') guardCreation(delivery, { agent, session });
        else guardPush(delivery);
    }
    if (!warnings.length) return;
    const message = `Warning: ${[...new Set(warnings)].join(' ')}`;
    if (payload.hook_event_name === 'PreToolUse') console.log(JSON.stringify({ systemMessage: message, hookSpecificOutput: { hookEventName: 'PreToolUse', additionalContext: message } }));
    else console.error(message);
}

try {
    guard();
} catch (error) {
    const reason = error instanceof Refusal ? error.message : `the call could not be checked (${error.message}).`;
    console.error(`BLOCKED by cratis-guard-delivery: ${reason}`);
    process.exitCode = 2;
}

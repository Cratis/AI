// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { statSync } from 'node:fs';
import { dirname, isAbsolute, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { opensPullRequest, patchTargets, runDeliveryGuard, runShellGuards, runWriteGuard } from '../../hooks/scripts/cratis-shell-guards.mjs';

const scripts = resolve(dirname(fileURLToPath(import.meta.url)), '../../hooks/scripts');

function deny(reason) {
    return { code: 2, output: { hookSpecificOutput: {
        hookEventName: 'PreToolUse', permissionDecision: 'deny', permissionDecisionReason: reason,
    } }, reason };
}

const isPullRequestTool = name => typeof name === 'string' && name.startsWith('mcp__') && opensPullRequest(name);

function hasReadableInput({ tool_name: tool, tool_input: input }) {
    if (isPullRequestTool(tool)) return typeof input === 'object' && input !== null;
    return ['Bash', 'apply_patch'].includes(tool) && typeof input?.command === 'string' && input.command.trim() !== '' && !input.command.includes('\0');
}

function runGuards(payload, options) {
    if (payload.tool_name === 'Bash') return runShellGuards(payload, options);
    return payload.tool_name === 'apply_patch' ? guardPatch(payload, options) : runDeliveryGuard(payload, options);
}

/** Options are for isolated tests; the native entrypoint always uses the managed scripts and deadline. */
export async function shellGuard(input, { scriptsDirectory = scripts, executable = 'bash', timeoutMs = 10_000 } = {}) {
    try {
        const payload = JSON.parse(input);
        // The matcher selects by name; a selected tool that opens no pull request needs no check.
        if (payload?.hook_event_name === 'PreToolUse' && /^mcp__/.test(payload.tool_name) && !isPullRequestTool(payload.tool_name)) return { code: 0 };
        if (!payload || payload.hook_event_name !== 'PreToolUse' ||
            typeof payload.session_id !== 'string' || !payload.session_id.trim() ||
            typeof payload.cwd !== 'string' || !isAbsolute(payload.cwd) || !statSync(payload.cwd).isDirectory() ||
            !hasReadableInput(payload)) return deny('Malformed Codex shell-hook payload.');
        const { denied, context } = await runGuards(payload, { scriptsDirectory, executable, timeoutMs });
        if (denied !== undefined) return deny(denied);
        return { code: 0, output: context.length ? { hookSpecificOutput: {
            hookEventName: 'PreToolUse', additionalContext: [...new Set(context)].join('\n'),
        } } : undefined };
    } catch {
        return deny('Codex shell guard could not validate its input or run the managed guards.');
    }
}

async function guardPatch(payload, options) {
    const paths = patchTargets(payload.tool_input.command);
    if (!paths.length) return { denied: 'Codex patch has no file header.' };
    return runWriteGuard(payload, paths, { ...options, totalBudgetMs: 20_000 });
}

function readInput() {
    return new Promise((accept, reject) => {
        let input = '';
        const timer = setTimeout(() => { process.stdin.destroy(); reject(new Error('Input deadline exceeded.')); }, 2000);
        process.stdin.setEncoding('utf8');
        process.stdin.on('data', chunk => {
            input += chunk;
            if (Buffer.byteLength(input) > 16 * 1024 * 1024) {
                process.stdin.destroy(); clearTimeout(timer); reject(new Error('Input too large.'));
            }
        });
        process.stdin.on('end', () => { clearTimeout(timer); accept(input); });
        process.stdin.on('error', error => { clearTimeout(timer); reject(error); });
    });
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    const result = await readInput().then(input => shellGuard(input), () => deny('Malformed or incomplete Codex hook input.'));
    if (result.output) process.stdout.write(`${JSON.stringify(result.output)}\n`);
    if (result.reason) process.stderr.write(`${result.reason}\n`);
    process.exitCode = result.code;
}

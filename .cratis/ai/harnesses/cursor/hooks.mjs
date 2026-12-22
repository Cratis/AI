// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { statSync } from 'node:fs';
import { dirname, isAbsolute, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { readHookInput, runShellGuards } from '../../hooks/scripts/cratis-shell-guards.mjs';

const scripts = resolve(dirname(fileURLToPath(import.meta.url)), '../../hooks/scripts');
const inputLimit = 16 * 1024 * 1024;
const inputDeadlineMs = 2_000;

// The hook is registered fail-closed, where an empty response counts as a failure, so allowing is explicit.
// A denial from any other hook still wins over this answer.
function allow(context = []) {
    return { code: 0, output: { permission: 'allow' }, context };
}

function deny(reason) {
    return { code: 2, output: { permission: 'deny', user_message: reason, agent_message: reason }, context: [reason] };
}

function isDirectory(path) {
    try {
        return isAbsolute(path) && statSync(path).isDirectory();
    } catch {
        return false;
    }
}

function normalizeShellPayload(payload) {
    if (payload?.hook_event_name !== 'beforeShellExecution') return;
    const { command } = payload;
    if (typeof command !== 'string' || !command.trim() || command.includes('\0')) return;
    // Cursor can send a blank cwd. Project hooks run from the project root, so check the command there instead of refusing it.
    return {
        hook_event_name: 'PreToolUse', tool_name: 'Bash', tool_input: { command }, cwd: isDirectory(payload.cwd) ? payload.cwd : process.cwd(),
        session_id: payload.conversation_id || 'cursor',
    };
}

/** Options are for isolated tests; the native entrypoint uses the managed scripts and deadlines. */
export async function cursorGuard(input, { scriptsDirectory = scripts, executable = 'bash', timeoutMs = 10_000, totalBudgetMs = 20_000, platform = process.platform } = {}) {
    // The guards parse POSIX shell text and Windows sessions run PowerShell, so nothing can be checked there.
    if (platform === 'win32') return allow(['The Cratis shell guards are not enforced on Windows.']);
    const notes = [];
    const withNotes = result => ({ ...result, context: [...notes, ...result.context] });
    try {
        const payload = JSON.parse(input);
        const canonical = normalizeShellPayload(payload);
        if (!canonical) return deny('Malformed Cursor shell-hook payload.');
        if (canonical.cwd !== payload.cwd) notes.push('Cursor sent no usable working directory; the Cratis guards used the project folder.');
        const { denied, context } = await runShellGuards(canonical, { scriptsDirectory, executable, timeoutMs, totalBudgetMs });
        return withNotes(denied === undefined ? allow(context) : deny(denied));
    } catch {
        return withNotes(deny('Cursor shell guard could not validate its input or run the managed guards.'));
    }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    const result = await readHookInput({ limit: inputLimit, deadlineMs: inputDeadlineMs })
        .then(input => cursorGuard(input), () => deny('Malformed or incomplete Cursor hook input.'));
    process.stdout.write(`${JSON.stringify(result.output)}\n`);
    if (result.context.length) process.stderr.write(`${result.context.join('\n')}\n`);
    process.exitCode = result.code;
}

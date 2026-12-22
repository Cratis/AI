// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { statSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { runShellGuards } from '../../hooks/scripts/cratis-shell-guards.mjs';

const scripts = resolve(dirname(fileURLToPath(import.meta.url)), '../../hooks/scripts');

function normalizeShellPayload(sessionID, args, directory) {
    const { command, workdir } = args ?? {};
    if (typeof command !== 'string' || !command.trim() || command.includes('\0')) return;
    if (workdir !== undefined && typeof workdir !== 'string') return;
    // OpenCode resolves a relative workdir against the instance directory.
    const cwd = workdir ? resolve(directory, workdir) : directory;
    if (!statSync(cwd).isDirectory()) return;
    return {
        hook_event_name: 'PreToolUse', tool_name: 'Bash', tool_input: { command }, cwd,
        session_id: sessionID || 'opencode',
    };
}

/**
 * Returns guard warnings, or throws the denial: a rejected `tool.execute.before` hook is what stops the tool.
 * Options are for isolated tests; the plugin uses the managed scripts and deadlines.
 */
export async function opencodeGuard({ sessionID, args, directory }, { scriptsDirectory = scripts, executable = 'bash', timeoutMs = 10_000, totalBudgetMs = 20_000 } = {}) {
    let result;
    try {
        const canonical = normalizeShellPayload(sessionID, args, directory);
        result = canonical
            ? await runShellGuards(canonical, { scriptsDirectory, executable, timeoutMs, totalBudgetMs })
            : { denied: 'Malformed OpenCode shell-tool arguments.' };
    } catch {
        result = { denied: 'OpenCode shell guard could not validate its input or run the managed guards.' };
    }
    if (result.denied !== undefined) throw new Error(result.denied);
    return result.context;
}

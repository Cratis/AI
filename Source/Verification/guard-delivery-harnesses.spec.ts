// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

/** Every harness adapter must reach the shared delivery guard for shell commands and for pull-request tools. */

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import test from 'node:test';
import type { ExtensionAPI } from '@earendil-works/pi-coding-agent';
import registerCratisHooks from '../../.cratis/ai/harnesses/pi/extensions/cratis-hooks/index.ts';
import { corpus, deliveryRepository } from './guard-delivery.fixture.ts';

type Repository = ReturnType<typeof deliveryRepository>;
/** Runs one call through a harness and returns the reason it was refused, or an empty string. */
type Call = (repository: Repository, worker: boolean) => Promise<string>;

const command = 'gh pr create --title x --body-file body.md --label patch --repo Cratis/Example';
const args = { owner: 'Cratis', repo: 'Example', head: 'feature', base: 'main', title: 'x' };

function native(harness: string, payload: (root: string, worker: boolean) => object): Call {
    return async ({ root, env }, worker) => {
        const result = spawnSync(process.execPath, [join(corpus, 'harnesses', harness, 'hooks.mjs')], {
            cwd: root, env, encoding: 'utf8', input: JSON.stringify(payload(root, worker)),
        });
        assert.ok(result.status === 0 || result.status === 2, result.stderr);
        return result.status === 2 ? result.stderr : '';
    };
}

const codex = (tool_name: string, tool_input: object) => native('codex', (cwd, worker) => ({
    hook_event_name: 'PreToolUse', session_id: 'codex-session', cwd, tool_name, tool_input, ...(worker && { agent_id: 'worker' }),
}));
const copilot = (toolName: string, toolArgs: object) => native('copilot', (cwd, worker) => ({
    sessionId: 'copilot-session', cwd, toolName, toolArgs: JSON.stringify(toolArgs), ...(worker && { agentId: 'worker' }),
}));

/** Spawned processes inherit this environment, so in-process adapters see the stand-in `gh` too. */
async function withEnvironment<T>(env: NodeJS.ProcessEnv, action: () => Promise<T>): Promise<T> {
    const saved = { ...process.env };
    Object.assign(process.env, env);
    try { return await action(); } finally {
        for (const name of Object.keys(process.env)) if (!(name in saved)) delete process.env[name];
        Object.assign(process.env, saved);
    }
}

const reasonOf = (action: Promise<unknown>) => action.then(() => '', error => (error as Error).message);

function openCode(version: 'V1' | 'V2', tool: string, input: object): Call {
    return ({ root, env }, worker) => withEnvironment(env, async () => {
        const { default: plugin } = await import(pathToFileURL(join(corpus, 'harnesses/opencode/plugins/cratis-ai.js')).href);
        const session = { location: { directory: root }, ...(worker && { parentID: 'main' }) };
        if (version === 'V1') {
            const hooks = await plugin.server({ directory: root, client: { session: { get: async () => ({ data: session }) }, app: { log: async () => { /* Not observed. */ } } } });
            return reasonOf(hooks['tool.execute.before']({ tool, sessionID: 'opencode-session', callID: 'call' }, { args: input }));
        }
        let before: ((event: object) => Promise<void>) | undefined;
        await plugin.setup({ session: { get: async () => session }, tool: { hook: (_: string, callback: typeof before) => { before = callback; } } });
        assert.ok(before);
        return reasonOf(before({ tool, sessionID: 'opencode-session', input }));
    });
}

function pi(toolName: string, input: object): Call {
    return ({ root, env }, worker) => withEnvironment(env, async () => {
        const handlers = new Map<string, (event: object, ctx: object) => Promise<{ reason?: string } | undefined>>();
        registerCratisHooks({ on: (name: string, handler: never) => handlers.set(name, handler), registerTool: () => { /* Not needed. */ }, sendMessage: () => { /* Not observed. */ } } as unknown as ExtensionAPI);
        const ctx = { cwd: root, sessionManager: { getSessionId: () => 'pi-session' }, getSystemPrompt: () => worker ? '<active_agent name="Explore"/>' : 'You are Pi.' };
        const result = await handlers.get('tool_call')?.({ toolName, input }, ctx);
        return result?.reason ?? '';
    });
}

// Cursor names no subagent in its tool hooks, so that one rule cannot be enforced there.
const harnesses: Record<string, { call: Call; seesWorkers?: false }> = {
    'Codex shell': { call: codex('Bash', { command }) },
    'Codex MCP': { call: codex('mcp__github__create_pull_request', args) },
    'Copilot shell': { call: copilot('bash', { command }) },
    'Copilot MCP': { call: copilot('github-mcp-server-create_pull_request', args) },
    'Cursor shell': { call: native('cursor', cwd => ({ hook_event_name: 'beforeShellExecution', conversation_id: 'cursor-session', cwd, command })), seesWorkers: false },
    'Cursor MCP': { call: native('cursor', cwd => ({ hook_event_name: 'preToolUse', conversation_id: 'cursor-session', cwd, tool_name: 'MCP:create_pull_request', tool_input: args })), seesWorkers: false },
    'OpenCode V1 shell': { call: openCode('V1', 'bash', { command }) },
    'OpenCode V1 MCP': { call: openCode('V1', 'github_create_pull_request', args) },
    'OpenCode V2 shell': { call: openCode('V2', 'shell', { command }) },
    'OpenCode V2 MCP': { call: openCode('V2', 'github_create_pull_request', args) },
    'Pi shell': { call: pi('bash', { command }) },
    'Pi MCP': { call: pi('github_create_pull_request', args) },
};

for (const [name, { call, seesWorkers = true }] of Object.entries(harnesses)) {
    test(`${name} opens a pull request only from a verified commit${seesWorkers ? ' in the main session' : ''}`, async t => {
        const repository = deliveryRepository(t);
        assert.match(await call(repository, false), /needs a verified commit/);
        assert.equal(repository.verify().status, 0);
        if (seesWorkers) assert.match(await call(repository, true), /sub-agent/);
        // The shell form also reaches the pull-request body guard, which asks for a body file this repository lacks.
        assert.doesNotMatch(await call(repository, false), /cratis-guard-delivery/);
    });
}

test('the native configurations select pull-request tools for the guard, and no review tools', () => {
    const matcherFor = (path: string, event: string, probe: string) => {
        const entries = JSON.parse(readFileSync(join(corpus, path), 'utf8')).hooks[event] as { matcher: string }[];
        return entries.map(({ matcher }) => new RegExp(`^(?:${matcher})$`)).filter(matcher => matcher.test(probe)).length;
    };
    for (const [path, event, prefix] of [
        ['hooks/settings.template.json', 'PreToolUse', 'mcp__github__'], ['harnesses/codex/hooks.json', 'PreToolUse', 'mcp__github__'],
        ['harnesses/cursor/hooks.json', 'preToolUse', 'MCP:'],
    ]) {
        assert.equal(matcherFor(path, event, `${prefix}create_pull_request`), 1, path);
        if (prefix !== 'MCP:') assert.equal(matcherFor(path, event, `${prefix}create_pull_request_review`), 0, path);
    }
});

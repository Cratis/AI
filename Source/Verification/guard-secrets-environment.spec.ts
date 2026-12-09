// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import type { ExtensionAPI } from '@earendil-works/pi-coding-agent';
import registerCratisHooks from '../../.cratis/ai/harnesses/pi/extensions/cratis-hooks/index.ts';

const rows = [
    { command: 'env', blocked: true },
    { command: "env | grep -i '^PI_'", blocked: true },
    { command: 'env | cut -d= -f1', blocked: true },
    { command: 'compgen -e | sort', blocked: false },
    { command: 'printenv API_TOKEN', blocked: true },
    { command: 'printenv PI_MODEL', blocked: false },
    { command: 'printenv NAME >/dev/null', blocked: false },
    { command: 'gh api user --jq env', blocked: false },
];

// Pass each command through the real Pi adapter; the pending shell text is never run.
test('Pi preserves explicit environment output decisions', async () => {
    const project = mkdtempSync(join(tmpdir(), 'cratis-guard-environment-'));
    const saved = process.env.CRATIS_HOOKS_ALLOW_SECRET_READS;
    process.env.CRATIS_HOOKS_ALLOW_SECRET_READS = '0';
    try {
        const handlers = new Map<string, (event: unknown, ctx: unknown) => unknown>();
        registerCratisHooks({ on: (name: string, handler: (event: unknown, ctx: unknown) => unknown) => handlers.set(name, handler), registerTool: () => {} } as unknown as ExtensionAPI);
        const call = handlers.get('tool_call');
        assert.ok(call);
        for (const { command, blocked } of rows) {
            const result = await call({ toolName: 'bash', input: { command } }, { cwd: project }) as { block?: boolean; reason?: string } | undefined;
            if (blocked) {
                assert.equal(result?.block, true, command);
                assert.match(result.reason ?? '', /^BLOCKED by cratis-guard-secrets:/, command);
            } else assert.equal(result, undefined, command);
        }
    } finally {
        if (saved === undefined) delete process.env.CRATIS_HOOKS_ALLOW_SECRET_READS;
        else process.env.CRATIS_HOOKS_ALLOW_SECRET_READS = saved;
        rmSync(project, { recursive: true, force: true });
    }
});

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { evidenceEnvelope, readClaudeStream } from './contracts/execution-evidence.mjs';

const readContract = name => JSON.parse(readFileSync(new URL(`./contracts/${name}`, import.meta.url), 'utf8'));
const schema = readContract('execution-evidence.schema.json');
const cli = fileURLToPath(new URL('./contracts/execution-evidence.mjs', import.meta.url));
const init = (tools, model = 'claude-sonnet-4-6') => ({ type: 'system', subtype: 'init', tools, model });
const use = (name, id) => ({ type: 'tool_use', name, id });
const assistant = (id, content, parent_tool_use_id) => ({ type: 'assistant', parent_tool_use_id, message: { id, content } });
const user = (...content) => ({ type: 'user', message: { content } });
const toolError = (tool_use_id, content) => ({ type: 'tool_result', tool_use_id, is_error: true, content });
const result = (extra = {}) => ({ type: 'result', subtype: 'success', is_error: false, ...extra });
const lines = events => events.map(event => JSON.stringify(event));
const normalize = events => readClaudeStream(lines(events));

function envelope(summary, overrides = {}) {
    return evidenceEnvelope({
        ...summary, harness: 'claude-code', exitCode: 0, cpuSeconds: 0.125, memoryBytes: 4096,
        runId: 'run-1', correlation: {}, sequence: 1, ...overrides,
    });
}

const session = [
    init(['Bash', 'Read', 'Task']),
    assistant('main-1', [use('Bash', 'tool-1')]),
    assistant('main-1', [{ type: 'text', text: 'working' }]),
    user(toolError('tool-1', 'failed')),
    assistant('sub-1', [use('Read', 'tool-2')], 'parent-1'),
    assistant(undefined, []),
    result({
        duration_ms: 3000, duration_api_ms: 1200, num_turns: 3, total_cost_usd: 0.042,
        usage: { input_tokens: 11, output_tokens: 7, cache_creation_input_tokens: 13, cache_read_input_tokens: 17 },
        permission_denials: [{ tool_name: 'Read' }],
        modelUsage: { 'claude-haiku-4-5': {} },
    }),
];

test('normalizes a Claude session into turns, tool calls, tool errors and usage', () => {
    const { payload, capabilities } = envelope(normalize(session));
    assert.deepEqual(payload.turns, { main: 2, subagent: 1 });
    assert.deepEqual(payload.tools, [
        { tool: 'Bash', calls: 1, errors: 1, subagentCalls: 0 },
        { tool: 'Read', calls: 1, errors: 0, subagentCalls: 1 },
    ]);
    assert.deepEqual(payload.usage, {
        inputTokens: 11, outputTokens: 7, cacheCreationInputTokens: 13, cacheReadInputTokens: 17, costUsd: 0.042,
    });
    assert.deepEqual(payload.models, ['claude-sonnet-4-6', 'claude-haiku-4-5']);
    assert.deepEqual(payload.systemEvents, { init: 1 });
    assert.equal(payload.permissionDenials, 1);
    assert.equal(payload.durationMs, 3000);
    assert.equal(payload.apiDurationMs, 1200);
    assert.equal(payload.reportedTurns, 3);
    assert.equal(payload.resultSubtype, 'success');
    assert.equal(payload.outcome, 'completed');
    assert.equal(payload.cpuSeconds, 0.125);
    assert.equal(payload.memoryBytes, 4096);
    assert.deepEqual(capabilities, {
        turns: true, tools: true, toolErrors: true, subagents: true, toolDurations: false,
        tokens: true, cacheTokens: true, cost: true, resources: true,
    });
});

test("counts a subagent's tool calls separately and counts distinct subagents", () => {
    const { payload } = normalize([
        init(['Read']), assistant('a', [use('Read', '1')]), assistant('a', [use('Read', '2')], 'parent-1'),
        assistant('a', [use('Read', '3')], 'parent-1'), assistant('b', [], 'parent-2'),
    ]);
    assert.equal(payload.subagents, 2);
    assert.deepEqual(payload.turns, { main: 1, subagent: 2 });
    assert.deepEqual(payload.tools, [{ tool: 'Read', calls: 3, errors: 0, subagentCalls: 2 }]);
});

test('reports a tool the session did not register as "other"', () => {
    const { payload } = normalize([
        assistant('a', [use('Bash', '1')]), init(['Bash', 'Untrusted\n']),
        assistant('b', [use('Unknown', '2'), use('Untrusted\n', '3')]),
        user(toolError('2'), toolError('missing')),
    ]);
    assert.deepEqual(payload.tools, [{ tool: 'other', calls: 3, errors: 2, subagentCalls: 0 }]);
});

function* stringLeaves(value) {
    if (typeof value === 'string') yield value;
    else if (value && typeof value === 'object') {
        for (const child of Object.values(value)) yield* stringLeaves(child);
    }
}

test('never copies prompt, tool input, tool output, file contents or credentials', () => {
    const canary = 'CANARY-431';
    const token = 'ghp_' + 'x'.repeat(36); // Synthetic credential-shaped value.
    const file = 'private file body';
    const output = envelope(normalize([
        { ...init(['Bash', `${canary} invalid`], canary), session_id: token },
        { type: 'system', subtype: canary, details: token },
        { type: 'system', subtype: `${canary} ${file}` },
        { type: 'system', subtype: 'init\n' },
        user({ type: 'text', text: canary }),
        assistant(canary, [
            { type: 'text', text: file }, { type: 'thinking', thinking: token, signature: canary },
            { ...use('Bash', token), input: { command: canary, environment: { token }, content: file } },
            use(canary, file), use(`${canary} invalid`, '3'),
        ], token),
        user(toolError(token, [{ type: 'text', text: file }]), toolError(file, token)),
        result({
            subtype: canary, session_id: token, result: canary,
            permission_denials: [{ tool_input: { content: file, token } }],
            modelUsage: { [canary]: {}, [`claude-valid\n`]: {}, [token]: {}, 'claude-haiku-4-5': { content: file } },
        }),
    ]));
    for (const text of [canary, token, file]) assert.ok(!JSON.stringify(output).includes(text));
    assert.deepEqual(output.payload.systemEvents, { init: 1, other: 3 });
    assert.equal(output.payload.resultSubtype, 'other');
    assert.deepEqual(output.payload.models, ['other', 'claude-haiku-4-5']);
    assert.deepEqual(output.payload.tools, [
        { tool: 'other', calls: 2, errors: 1, subagentCalls: 2 },
        { tool: 'Bash', calls: 1, errors: 1, subagentCalls: 1 },
    ]);
    assert.deepEqual(new Set(stringLeaves(output)), new Set([
        'session', output.timestamp, 'claude-code', 'run-1', 'completed', 'other', 'Bash', 'claude-haiku-4-5',
    ]));
});

test('counts malformed lines and still produces evidence', () => {
    const { payload } = readClaudeStream([
        'garbage', 'null', '[]', 'false', '"text"', ' ', ...lines([init([])]),
        '{"type":"result","usage":{"input_tokens":-3,"output_tokens":"5","cache_read_input_tokens":1e999},"total_cost_usd":null}',
    ]);
    assert.deepEqual(payload.stream, { lines: 8, malformedLines: 5 });
    assert.deepEqual(payload.usage, { inputTokens: 0, outputTokens: 0, cacheCreationInputTokens: 0, cacheReadInputTokens: 0, costUsd: 0 });
    assert.equal(payload.outcome, 'completed');
});

test('reports failed when the CLI exits non-zero or the result is an error, and incomplete without a result', () => {
    const error = result({ subtype: 'error_max_turns', is_error: true });
    for (const { events, exitCode, expected } of [
        { events: [result()], exitCode: 1, expected: 'failed' },
        { events: [result(), error], exitCode: 0, expected: 'failed' },
        { events: [], exitCode: 0, expected: 'incomplete' },
        { events: [], exitCode: 127, expected: 'failed' },
        { events: [error, result()], exitCode: 0, expected: 'completed' },
    ]) {
        const { payload } = envelope(normalize(events), { exitCode });
        assert.equal(payload.exitCode, exitCode);
        assert.equal(payload.outcome, expected);
    }
});

test('caps tool entries and model names and folds the rest into other', () => {
    const names = Array.from({ length: 67 }, (_, index) => `Tool${String(index).padStart(2, '0')}`);
    const models = Array.from({ length: 10 }, (_, index) => `claude-model-${index}`);
    const { payload } = normalize([
        init(names, 'glm-5'),
        assistant('a', names.map(name => use(name, name)), 'parent'),
        assistant('b', [use('Unknown', 'extra')]),
        user(toolError('Tool63'), toolError('extra')),
        result({ modelUsage: { 'claude-replaced': {} } }),
        result({ modelUsage: Object.fromEntries(models.map(model => [model, {}])) }),
    ]);
    assert.deepEqual(payload.tools, [
        { tool: 'other', calls: 5, errors: 2, subagentCalls: 4 },
        ...names.slice(0, 63).map(tool => ({ tool, calls: 1, errors: 0, subagentCalls: 1 })),
    ]);
    assert.deepEqual(payload.models, ['glm-5', ...models.slice(0, 6), 'other']);
});

test('stays within 16384 bytes without changing caller-owned correlation', () => {
    const names = Array.from({ length: 64 }, (_, index) => `tool${index}`.padEnd(128, 'x'));
    const summary = normalize([init(names), assistant('a', names.map(name => use(name, name)))]);
    const correlation = { opaque: 'é'.repeat(3200) };
    const output = envelope(summary, { correlation });
    assert.ok(Buffer.byteLength(`${JSON.stringify(output)}\n`) <= 16384);
    assert.deepEqual(output.correlation, correlation);
    assert.equal(output.capabilities.tools, false);
    assert.ok(!Object.hasOwn(output.payload, 'tools'));
    assert.throws(() => envelope(summary, { correlation: { opaque: 'é'.repeat(9000) } }));
});

// Execute the published property allowlist with the sample and real normalized evidence.
function assertContract(value, spec, path = '$') {
    if (spec.$ref) return assertContract(value, schema.$defs[spec.$ref.split('/').at(-1)], path);
    if (spec.oneOf) {
        const branches = spec.oneOf.filter(branch => branch.properties.kind.const === value.kind);
        assert.equal(branches.length, 1, path);
        return assertContract(value, branches[0], path);
    }
    if ('const' in spec) assert.equal(value, spec.const, path);
    if (spec.enum) assert.ok(spec.enum.includes(value), path);
    if (spec.type === 'object') {
        assert.ok(value !== null && typeof value === 'object' && !Array.isArray(value), path);
        for (const key of spec.required ?? []) assert.ok(Object.hasOwn(value, key), `${path}.${key} is required`);
        for (const [key, child] of Object.entries(value)) {
            if (spec.propertyNames) assertContract(key, spec.propertyNames, `${path} key`);
            const childSpec = Object.hasOwn(spec.properties ?? {}, key) ? spec.properties[key] : spec.additionalProperties;
            assert.notEqual(childSpec, false, `${path}.${key} is not allowed`);
            if (childSpec && childSpec !== true) assertContract(child, childSpec, `${path}.${key}`);
        }
        if (spec.maxProperties) assert.ok(Object.keys(value).length <= spec.maxProperties, path);
    } else if (spec.type === 'array') {
        assert.ok(Array.isArray(value), path);
        if (spec.maxItems) assert.ok(value.length <= spec.maxItems, path);
        if (spec.uniqueItems) assert.equal(new Set(value).size, value.length, path);
        value.forEach((child, index) => assertContract(child, spec.items, `${path}[${index}]`));
    } else if (spec.type === 'integer' || spec.type === 'number') {
        assert.ok(spec.type === 'integer' ? Number.isInteger(value) : Number.isFinite(value), path);
        if (spec.minimum !== undefined) assert.ok(value >= spec.minimum, path);
        if (spec.maximum !== undefined) assert.ok(value <= spec.maximum, path);
    } else if (spec.type) {
        assert.equal(typeof value, spec.type, path);
    }
    if (spec.pattern) assert.match(value, new RegExp(spec.pattern), path);
}

test("publishes a sample that the schema's property allowlist accepts", () => {
    assertContract(readContract('execution-evidence.sample.json'), schema);
});

test("produces output that the schema's property allowlist accepts", () => {
    assertContract(envelope(normalize(session)), schema);
});

function cliFiles(t) {
    const dir = mkdtempSync(join(tmpdir(), 'execution-evidence-'));
    t.after(() => rmSync(dir, { recursive: true, force: true }));
    const stream = join(dir, 'stream.jsonl');
    const correlation = join(dir, 'correlation.json');
    const metadata = { nested: { session: 'session-1' } };
    writeFileSync(correlation, JSON.stringify(metadata));
    return { stream, correlation, metadata };
}

function runCli({ stream, correlation }, overrides = {}) {
    const options = {
        harness: 'claude-code', stream, 'exit-code': '0', 'cpu-seconds': '0.5', 'memory-bytes': '4096',
        'run-id': '-run-1', correlation, sequence: '2', ...overrides,
    };
    const args = Object.entries(options).map(([name, value]) => `--${name}=${value}`);
    return spawnSync(process.execPath, [cli, ...args], { encoding: 'utf8', timeout: 5000 });
}

test("prints one envelope with the phase envelope's common fields", t => {
    const input = cliFiles(t);
    writeFileSync(input.stream, `${lines(session).join('\r\n')}\r\n`);
    const { status, stdout, stderr } = runCli(input);
    assert.equal(status, 0, stderr);
    assert.equal(stderr, '');
    assert.equal(stdout.split('\n').length, 2);
    const output = JSON.parse(stdout);
    assertContract(output, schema);
    assert.equal(output.schemaVersion, 1);
    assert.equal(output.kind, 'session');
    assert.equal(output.eventId, 'session');
    assert.equal(output.harness, 'claude-code');
    assert.equal(output.sequence, 2);
    assert.match(output.timestamp, /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$/);
    assert.equal(output.runId, '-run-1');
    assert.deepEqual(output.correlation, input.metadata);
    assert.equal(output.payload.outcome, 'completed');
    assert.equal(output.payload.stream.lines, session.length);
    assert.equal(output.payload.cpuSeconds, 0.5);
    assert.equal(output.payload.memoryBytes, 4096);
});

test('treats a missing stream file as an empty stream', t => {
    const { status, stdout, stderr } = runCli(cliFiles(t));
    assert.equal(status, 0, stderr);
    const { payload } = JSON.parse(stdout);
    assert.equal(payload.outcome, 'incomplete');
    assert.deepEqual(payload.stream, { lines: 0, malformedLines: 0 });
});

test('exits 2 without echoing input for an unknown harness or invalid argument', t => {
    const input = cliFiles(t);
    for (const overrides of [{ harness: 'CANARY-431' }, { 'exit-code': 'CANARY-431' }]) {
        const { status, stdout, stderr } = runCli(input, overrides);
        assert.equal(status, 2);
        assert.equal(stdout, '');
        assert.ok(stderr.trim());
        assert.ok(!stderr.includes('CANARY-431'));
    }
});

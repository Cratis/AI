// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// Never copy stream objects or free text. Only typed metrics and explicitly allowed names leave this reader.

import { realpathSync } from 'node:fs';
import { open, readFile } from 'node:fs/promises';
import { createInterface } from 'node:readline';
import { finished } from 'node:stream/promises';
import { pathToFileURL } from 'node:url';
import { parseArgs } from 'node:util';

const OTHER = 'other';
const MAX_TOOLS = 64;
const MAX_MODELS = 8;
const MAX_BYTES = 16384;
const TOOL_NAME = /^[A-Za-z0-9_.:-]{1,128}(?![\s\S])/;
const MODEL_NAME = /^(?:claude|glm)-[a-z0-9][a-z0-9.-]{0,63}(?![\s\S])/;
// This enum also bounds systemEvents (at most 32 keys, including 'other').
const SYSTEM_SUBTYPES = new Set([
    'init', 'compact_boundary', 'status', 'hook_started', 'hook_progress', 'hook_response',
    'task_started', 'task_progress', 'task_notification', 'files_persisted', 'api_retry',
]);
const RESULT_SUBTYPES = new Set([
    'success', 'error_during_execution', 'error_max_turns', 'error_max_budget_usd',
    'error_max_structured_output_retries',
]);

const isObject = value => value !== null && typeof value === 'object' && !Array.isArray(value);
const isToolName = value => typeof value === 'string' && TOOL_NAME.test(value);
const enumName = (value, allowed) => allowed.has(value) ? value : OTHER;
const modelName = value => typeof value === 'string' && MODEL_NAME.test(value) ? value : OTHER;
const num = value => Number.isFinite(value) && value >= 0 ? value : 0;
const array = value => Array.isArray(value) ? value : [];

function parseObject(line) {
    try {
        const event = JSON.parse(line);
        return isObject(event) ? event : undefined;
    } catch (error) {
        if (!(error instanceof SyntaxError)) throw error;
    }
}

function addModel(models, name) {
    if (models.has(name)) return;
    if (models.size === MAX_MODELS) {
        if (models.has(OTHER)) return;
        models.delete([...models].at(-1));
        models.add(OTHER);
        return;
    }
    models.add(name);
}

function resultMetrics(event) {
    return {
        resultSubtype: enumName(event.subtype, RESULT_SUBTYPES),
        isError: event.is_error === true,
        durationMs: num(event.duration_ms),
        apiDurationMs: num(event.duration_api_ms),
        reportedTurns: num(event.num_turns),
        usage: {
            inputTokens: num(event.usage?.input_tokens),
            outputTokens: num(event.usage?.output_tokens),
            cacheCreationInputTokens: num(event.usage?.cache_creation_input_tokens),
            cacheReadInputTokens: num(event.usage?.cache_read_input_tokens),
            costUsd: num(event.total_cost_usd),
        },
        permissionDenials: array(event.permission_denials).length,
    };
}

const newTool = tool => ({ tool, calls: 0, errors: 0, subagentCalls: 0 });
const compareTools = (a, b) => b.calls - a.calls || (a.tool < b.tool ? -1 : a.tool > b.tool ? 1 : 0);

function summarizeTools(tools) {
    const sorted = [...tools.values()].sort(compareTools);
    if (sorted.length <= MAX_TOOLS) return sorted;

    const named = sorted.filter(entry => entry.tool !== OTHER);
    const kept = named.slice(0, MAX_TOOLS - 1);
    const other = newTool(OTHER);
    for (const entry of [...named.slice(MAX_TOOLS - 1), tools.get(OTHER) ?? newTool(OTHER)]) {
        other.calls += entry.calls;
        other.errors += entry.errors;
        other.subagentCalls += entry.subagentCalls;
    }
    return [...kept, other].sort(compareTools);
}

function claudeStreamReader() {
    let registered = new Set();
    const initModels = new Set();
    const resultModels = new Set();
    const systemEvents = {};
    const subagents = new Set();
    const mainTurns = new Set();
    const subagentTurns = new Set();
    const turnsWithoutId = { main: 0, subagent: 0 };
    const toolUses = new Map();
    const tools = new Map();
    const stream = { lines: 0, malformedLines: 0 };
    let result;

    function toolEntry(name) {
        if (!tools.has(name)) tools.set(name, newTool(name));
        return tools.get(name);
    }

    function readSystem(event) {
        const subtype = enumName(event.subtype, SYSTEM_SUBTYPES);
        systemEvents[subtype] = (systemEvents[subtype] ?? 0) + 1;
        if (subtype === 'init') {
            registered = new Set(array(event.tools).filter(isToolName));
            addModel(initModels, modelName(event.model));
        }
    }

    function countTurn(id, isSubagent) {
        if (typeof id === 'string') (isSubagent ? subagentTurns : mainTurns).add(id);
        else turnsWithoutId[isSubagent ? 'subagent' : 'main']++;
    }

    function countToolUse(block, isSubagent) {
        if (block?.type !== 'tool_use') return;
        const name = registered.has(block.name) && isToolName(block.name) ? block.name : OTHER;
        if (typeof block.id === 'string') toolUses.set(block.id, name);
        const entry = toolEntry(name);
        entry.calls++;
        if (isSubagent) entry.subagentCalls++;
    }

    function readAssistant(event) {
        const isSubagent = typeof event.parent_tool_use_id === 'string';
        if (isSubagent) subagents.add(event.parent_tool_use_id);
        countTurn(event.message?.id, isSubagent);
        for (const block of array(event.message?.content)) countToolUse(block, isSubagent);
    }

    function readUser(event) {
        for (const block of array(event.message?.content)) {
            if (block?.type === 'tool_result' && block.is_error === true) {
                toolEntry(toolUses.get(block.tool_use_id) ?? OTHER).errors++;
            }
        }
    }

    function readResult(event) {
        result = resultMetrics(event);
        resultModels.clear();
        if (isObject(event.modelUsage)) {
            for (const name of Object.keys(event.modelUsage)) addModel(resultModels, modelName(name));
        }
    }

    function readLine(line) {
        stream.lines++;
        if (!line.trim()) return;
        const event = parseObject(line);
        if (!event) {
            stream.malformedLines++;
            return;
        }
        switch (event.type) {
            case 'system': readSystem(event); break;
            case 'assistant': readAssistant(event); break;
            case 'user': readUser(event); break;
            case 'result': readResult(event); break;
        }
    }

    function summary() {
        const models = new Set(initModels);
        for (const name of resultModels) addModel(models, name);
        const outcome = result ? (result.isError ? 'failed' : 'completed') : 'incomplete';
        return {
            payload: {
                outcome,
                ...(result ?? resultMetrics({})),
                turns: {
                    main: mainTurns.size + turnsWithoutId.main,
                    subagent: subagentTurns.size + turnsWithoutId.subagent,
                },
                subagents: subagents.size,
                tools: summarizeTools(tools),
                systemEvents,
                models: [...models],
                stream,
            },
            capabilities: {
                turns: true, tools: true, toolErrors: true, subagents: true, toolDurations: false,
                tokens: true, cacheTokens: true, cost: true, resources: true,
            },
        };
    }

    return { readLine, summary };
}

export function readClaudeStream(lines) {
    const reader = claudeStreamReader();
    for (const line of lines) reader.readLine(line);
    return reader.summary();
}

export function evidenceEnvelope({ payload, capabilities, harness, exitCode, cpuSeconds, memoryBytes, runId, correlation, sequence }) {
    const envelope = {
        schemaVersion: 1,
        kind: 'session',
        sequence,
        timestamp: new Date().toISOString().replace(/\.\d{3}Z$/, 'Z'),
        harness,
        runId,
        correlation,
        eventId: 'session',
        capabilities: { ...capabilities },
        payload: {
            ...payload,
            outcome: exitCode === 0 ? payload.outcome : 'failed',
            exitCode,
            cpuSeconds,
            memoryBytes,
        },
    };
    const fits = () => Buffer.byteLength(JSON.stringify(envelope)) + 1 <= MAX_BYTES;
    if (!fits()) {
        delete envelope.payload.tools;
        envelope.capabilities.tools = false;
        // Caller metadata is opaque; do not truncate or rewrite it to fit the budget.
        if (!fits()) throw new Error('Execution evidence exceeds byte budget');
    }
    return envelope;
}

async function readStreamFile(path) {
    let file;
    try {
        file = await open(path);
    } catch (error) {
        if (error.code === 'ENOENT') return readClaudeStream([]);
        throw error;
    }
    const input = file.createReadStream();
    const lines = createInterface({ input, crlfDelay: Infinity });
    const reader = claudeStreamReader();
    async function consume() {
        for await (const line of lines) reader.readLine(line);
    }
    try {
        await Promise.all([finished(input, { cleanup: true }), consume()]);
        return reader.summary();
    } finally {
        lines.close();
        input.destroy();
    }
}

function cliNumber(text, isValid) {
    if (!/^\d+(?:\.\d+)?(?![\s\S])/.test(text)) throw new Error('Invalid execution evidence argument');
    const value = Number(text);
    if (!isValid(value)) throw new Error('Invalid execution evidence argument');
    return value;
}

function readArguments() {
    const names = ['harness', 'stream', 'exit-code', 'cpu-seconds', 'memory-bytes', 'run-id', 'correlation', 'sequence'];
    const options = Object.fromEntries(names.map(name => [name, { type: 'string' }]));
    const { values, tokens } = parseArgs({ options, tokens: true });
    if (tokens.length !== names.length || names.some(name => !Object.hasOwn(values, name))) {
        throw new Error('Invalid execution evidence arguments');
    }
    if (values.harness !== 'claude-code') throw new Error('Unknown evidence harness');
    return values;
}

function readMetrics(values) {
    return {
        exitCode: cliNumber(values['exit-code'], value => Number.isSafeInteger(value) && value <= 255),
        cpuSeconds: cliNumber(values['cpu-seconds'], Number.isFinite),
        memoryBytes: cliNumber(values['memory-bytes'], Number.isSafeInteger),
        sequence: cliNumber(values.sequence, value => Number.isSafeInteger(value) && value > 0),
    };
}

async function main() {
    const values = readArguments();
    if (!values.stream || !values.correlation) throw new Error('Missing execution evidence path');
    const metrics = readMetrics(values);
    const correlation = JSON.parse(await readFile(values.correlation, 'utf8'));
    if (!isObject(correlation)) throw new Error('Invalid execution evidence correlation');
    const summary = await readStreamFile(values.stream);
    const envelope = evidenceEnvelope({ ...summary, ...metrics, harness: values.harness, runId: values['run-id'], correlation });
    console.log(JSON.stringify(envelope));
}

// import.meta.url has symbolic links resolved and argv[1] does not, so compare the real paths.
if (process.argv[1] && import.meta.url === pathToFileURL(realpathSync(process.argv[1])).href) {
    try {
        await main();
    } catch {
        console.error('Could not generate execution evidence');
        process.exitCode = 2;
    }
}

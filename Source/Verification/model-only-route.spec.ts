// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { it } from 'node:test';
import { parseFences, pinnedVersion } from './play/fences.ts';
import { fixCommand, repositoryRoot, toolPath } from './screenplay-tool.ts';

it('compiles the model-only route example and passes all its specifications', context => {
    const card = join(repositoryRoot, '.cratis/ai/skills/cratis-modeling-design-event-model/references/model-only-route.md');
    const { fences, problems } = parseFences(card, readFileSync(card, 'utf8'));
    assert.deepEqual(problems, []);
    assert.equal(fences.length, 1, 'The route must teach one complete model.');
    const [{ source }] = fences;
    for (const construct of ['reads', 'require', 'produces', 'constraint', 'projection', 'query', 'populate from item', 'choose from query', 'then error']) {
        assert.match(source, new RegExp(`^ +${construct}\\b`, 'm'), `The example must teach ${construct}.`);
    }

    const version = pinnedVersion(readFileSync(join(repositoryRoot, 'Documentation/compatibility.md'), 'utf8'));
    const override = process.env.CRATIS_SCREENPLAY_TOOL;
    const compiler = override ? resolve(repositoryRoot, override) : toolPath(repositoryRoot, version);
    if (!existsSync(compiler)) {
        const message = `Screenplay ${version} is missing at ${compiler}; run ${fixCommand}`;
        assert.ok(!process.env.CI && process.env.CRATIS_REQUIRE_SCREENPLAY !== '1', message);
        context.skip(message);
        return;
    }

    const scratch = join(repositoryRoot, '.ai-work');
    mkdirSync(scratch, { recursive: true });
    const directory = mkdtempSync(join(scratch, 'model-only-route-'));
    try {
        const model = join(directory, 'rooms.play');
        writeFileSync(model, source);
        const compile = spawnSync(compiler, [model, '--warnaserror', '--no-color'], { encoding: 'utf8', timeout: 120_000 });
        assert.ifError(compile.error);
        assert.equal(compile.status, 0, `${compile.stdout}${compile.stderr}`);

        const run = spawnSync(compiler, ['test', model], { encoding: 'utf8', timeout: 120_000 });
        assert.ifError(run.error);
        assert.equal(run.status, 0, `${run.stdout}${run.stderr}`);
        const summary = /passed: (\d+) discovered, \1 selected, \1 executed; \1 passed, 0 failed, 0 unsupported/.exec(run.stdout);
        assert.ok(summary && Number(summary[1]) >= 3, run.stdout);
    } finally {
        rmSync(directory, { recursive: true, force: true });
    }
});

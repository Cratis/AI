// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import { describe, it } from 'node:test';
import { fileURLToPath } from 'node:url';
import { slowestReport } from './slowest-reporter.ts';
import { affectedSubsets, defaultFullSuiteBudgetSeconds, judgeBudget, collectChangedPaths, main, mappings, subsetFiles, subsets } from './test-subsets.ts';

describe('test subsets', () => {
    it('should name only spec files that exist, each in one subset', () => {
        const seen = new Set<string>();
        for (const name of Object.keys(subsets)) {
            for (const file of subsetFiles(name)) {
                assert.ok(existsSync(fileURLToPath(new URL(file, import.meta.url))), `${file} does not exist`);
                assert.ok(!seen.has(file), `${file} is in more than one subset`);
                seen.add(file);
            }
        }
        for (const { specs } of mappings) {
            for (const file of specs ?? []) assert.ok(existsSync(fileURLToPath(new URL(file, import.meta.url))), `${file} does not exist`);
        }
    });

    it('should reject an unknown subset', () => {
        assert.throws(() => subsetFiles('nope'), /Unknown subset/);
    });

    it('should select a subset only for allowlisted paths', () => {
        assert.deepEqual(affectedSubsets(['.cratis/ai/hooks/scripts/cratis-guard-writes.sh']), { subsets: ['hooks'], specs: [], full: false });
        assert.deepEqual(affectedSubsets(['.cratis/ai/hooks/scripts/cratis-check-pr.mjs']), { subsets: ['hooks'], specs: ['pr-contract.spec.ts'], full: false });
        assert.deepEqual(affectedSubsets(['Source/Harness.Setup/setup.ts']).subsets, ['adapters']);
        assert.deepEqual(affectedSubsets(['Source/Verification/test-subsets.spec.ts']), { subsets: [], specs: ['test-subsets.spec.ts'], full: false });
    });

    it('should require the full suite for any other path, even beside a mapped one', () => {
        for (const path of ['Evaluations/skills/x/SKILL.md', '.cratis/ai/profile-catalog.json', '.cratis/ai/skills/x/scripts/a.sh', '.cratis/ai/hooks/scripts/hook-lib.sh', 'Source/Verification/verify.ts', 'README.md', 'package.json', '.cratis/ai/agents/a.md']) {
            assert.equal(affectedSubsets([path]).full, true, path);
        }
        assert.equal(affectedSubsets(['.cratis/ai/skills/x/SKILL.md', 'Source/Verification/verify.ts']).full, true);
    });

    function harness(paths: string[], status = 0, now?: () => number) {
        const runs: string[][] = [];
        const logs: string[] = [];
        const dependencies = {
            changedPaths: () => paths,
            allSpecs: () => ['a.spec.ts', 'b.spec.ts', 'c.spec.ts'],
            run: (files: string[]) => { runs.push(files); return status; },
            log: (message: string) => { logs.push(message); },
            now
        };
        return { runs, logs, dependencies };
    }

    const unreadPaths = ['Source/Cratis.AI/Agents/Agent.cs', 'Source/DecisionEngine/server.py', 'Source/AgentHarnesses/entrypoint.sh'];

    it('should skip the Pi suite when every changed path is unread by verification', () => {
        const { runs, logs, dependencies } = harness(unreadPaths);
        assert.equal(main(['affected'], dependencies), 0);
        assert.deepEqual(runs, []);
        assert.match(logs.join('\n'), /skipping the Pi behaviour suite/);
    });

    it('should run only the mapped subset when an unread path sits beside it', () => {
        const { runs, dependencies } = harness(['Source/Cratis.AI/x.cs', '.cratis/ai/hooks/scripts/cratis-guard-secrets.sh']);
        main(['affected'], dependencies);
        assert.deepEqual(runs, [subsetFiles('hooks')]);
    });

    it('should run the full suite for an unread path beside an unmapped one', () => {
        const { runs, dependencies } = harness(['Source/Cratis.AI/x.cs', 'package.json']);
        main(['affected'], dependencies);
        assert.deepEqual(runs, [['a.spec.ts', 'b.spec.ts', 'c.spec.ts']]);
    });

    it('should never treat manifests, root build files or documentation as unread', () => {
        for (const path of [
            'Source/AgentHarnesses/package.json',
            'Source/AgentHarnesses/package-lock.json',
            'Source/Cratis.AI.Proxies/index.ts',
            'Cratis.AI.slnx',
            'global.json',
            'Directory.Packages.props',
            'Documentation/guide.md',
            'Source/Shared/Egress/x.cs'
        ]) {
            assert.equal(affectedSubsets([path]).full, true, path);
        }
    });

    it('should run every spec in full mode whatever changed', () => {
        const { runs, dependencies } = harness(unreadPaths);
        main(['full'], dependencies);
        assert.deepEqual(runs, [['a.spec.ts', 'b.spec.ts', 'c.spec.ts']]);
    });

    it('should report the duration of a narrowed run', () => {
        const clock = [0, 3000];
        const { logs, dependencies } = harness(['.cratis/ai/hooks/scripts/cratis-guard-secrets.sh'], 3, () => clock.shift() ?? 0);
        assert.equal(main(['affected'], dependencies), 3);
        assert.ok(logs.some(message => /^Affected suite took 3 s \(\d+ spec files\)\.$/.test(message)));
    });

    it('should execute every spec and propagate the exit status for an unmapped path', () => {
        const { runs, dependencies } = harness(['.cratis/ai/profile-catalog.json'], 1);
        assert.equal(main(['affected'], dependencies), 1);
        assert.deepEqual(runs, [['a.spec.ts', 'b.spec.ts', 'c.spec.ts']]);
    });

    it('should not pass a deleted spec to the runner and should fall back to the full suite when nothing runnable remains', () => {
        const deleted = 'Source/Verification/removed-long-ago.spec.ts';
        assert.deepEqual(affectedSubsets([deleted]), { subsets: [], specs: [], full: false });
        const { runs, dependencies } = harness([deleted]);
        assert.equal(main(['affected'], dependencies), 0);
        assert.deepEqual(runs, [['a.spec.ts', 'b.spec.ts', 'c.spec.ts']]);
        const beside = harness([deleted, 'Source/Verification/test-subsets.spec.ts']);
        main(['affected'], beside.dependencies);
        assert.deepEqual(beside.runs, [['test-subsets.spec.ts']]);
    });

    const ruleReaders = ['pi-path-guidance.spec.ts', 'pi-rules-context.spec.ts'];
    const corpusAndAdapters = ['adapters', 'corpus'];
    for (const { path, subsets, specs = [] } of [
        { path: '.cratis/ai/skills/x/SKILL.md', subsets: corpusAndAdapters },
        { path: '.cratis/ai/skills/x/references/usage.md', subsets: corpusAndAdapters },
        { path: '.cratis/ai/manifest.json', subsets: corpusAndAdapters },
        { path: '.cratis/ai/rules/general.md', subsets: corpusAndAdapters, specs: ruleReaders },
        { path: '.cratis/ai/harnesses/copilot/instructions/general.instructions.md', subsets: corpusAndAdapters, specs: ruleReaders },
        { path: 'Evaluations/corpus-v2/skills/x/trigger.json', subsets: ['corpus'] },
    ]) {
        it(`should run only the relevant suites and readers for ${path}`, () => {
            const { runs, dependencies } = harness([path]);
            assert.equal(main(['affected'], dependencies), 0);
            assert.deepEqual(runs, [[...subsets.flatMap(subsetFiles), ...specs]]);
        });
    }

    it('should run only the hooks subset for a hook-script-only change', () => {
        const { runs, dependencies } = harness(['.cratis/ai/hooks/scripts/cratis-guard-secrets.sh']);
        assert.equal(main(['affected'], dependencies), 0);
        assert.deepEqual(runs, [subsetFiles('hooks')]);
    });

    function fakeGit(diff = '', untracked = '', failingCommand?: string) {
        const output: Record<string, string> = { 'merge-base': 'abc123\n', diff, 'ls-files': untracked };
        return ([command]: string[]) => {
            if (command === failingCommand) throw new Error(`git ${command} failed`);
            return output[command];
        };
    }

    it('should collect committed, staged and unstaged paths, deduplicated', () => {
        assert.deepEqual(collectChangedPaths('origin/main', fakeGit('b.md\na.md\nb.md\n')), ['a.md', 'b.md']);
    });

    function affectedWithGit(git: (arguments_: string[]) => string, status = 0) {
        const { runs, dependencies } = harness([], status);
        const exit = main(['affected'], { ...dependencies, changedPaths: base => collectChangedPaths(base, git) });
        return { runs, exit };
    }

    it('should force the full suite for an uncommitted unmapped change', () => {
        const result = affectedWithGit(fakeGit('.cratis/ai/hooks/scripts/cratis-guard-secrets.sh\nRules/x.md\n'));
        assert.deepEqual(result, { runs: [['a.spec.ts', 'b.spec.ts', 'c.spec.ts']], exit: 0 });
    });

    for (const path of ['.cratis/ai/skills/x/SKILL.md', 'Source/example.ts']) {
        it(`should force the full suite when ${path} is untracked`, () => {
            const result = affectedWithGit(fakeGit('', `${path}\n`));
            assert.deepEqual(result, { runs: [['a.spec.ts', 'b.spec.ts', 'c.spec.ts']], exit: 0 });
        });
    }

    for (const command of ['merge-base', 'diff', 'ls-files']) {
        it(`should run the full suite and return its status when git ${command} fails`, () => {
            const result = affectedWithGit(fakeGit('.cratis/ai/skills/x/SKILL.md\n', '', command), 1);
            assert.deepEqual(result, { runs: [['a.spec.ts', 'b.spec.ts', 'c.spec.ts']], exit: 1 });
        });
    }

    it('should run the full suite and return its status when the diff is empty', () => {
        assert.deepEqual(affectedWithGit(fakeGit(), 1), { runs: [['a.spec.ts', 'b.spec.ts', 'c.spec.ts']], exit: 1 });
    });

    it('should print the slowest specs first, capped at ten', () => {
        const timings = Array.from({ length: 12 }, (_, index) => ({ name: `t${index}`, file: `/a/f${index}.spec.ts`, milliseconds: index * 1000 }));
        const lines = slowestReport(timings).trim().split('\n');
        assert.equal(lines.length, 11);
        assert.match(lines[1], / 1\. +11\.00 s +f11\.spec\.ts +t11/);
    });

    describe('full-suite wall-time budget', () => {
        it('should pass quietly within the default budget', () => {
            const verdict = judgeBudget(884, {});
            assert.deepEqual([verdict.exceeded, verdict.fail], [false, false]);
            assert.match(verdict.message, new RegExp(`of its ${defaultFullSuiteBudgetSeconds} s budget`));
        });

        it('should only warn when over budget locally', () => {
            const verdict = judgeBudget(defaultFullSuiteBudgetSeconds + 1, {});
            assert.deepEqual([verdict.exceeded, verdict.fail], [true, false]);
            assert.match(verdict.message, /^WARNING/);
        });

        it('should fail when over budget and CI is set', () => {
            const verdict = judgeBudget(defaultFullSuiteBudgetSeconds + 1, { CI: 'true' });
            assert.deepEqual([verdict.exceeded, verdict.fail], [true, true]);
            assert.match(verdict.message, /^FAILED.*CRATIS_TEST_BUDGET_SECONDS/);
        });

        it('should honour a valid override and ignore an invalid one', () => {
            assert.equal(judgeBudget(500, { CRATIS_TEST_BUDGET_SECONDS: '400', CI: '1' }).fail, true);
            assert.equal(judgeBudget(500, { CRATIS_TEST_BUDGET_SECONDS: '2000', CI: '1' }).exceeded, false);
            for (const invalid of ['abc', '0', '-5', '']) assert.equal(judgeBudget(1100, { CRATIS_TEST_BUDGET_SECONDS: invalid, CI: '1' }).exceeded, false, invalid);
        });

        function timedRun(elapsedMilliseconds: number, status: number, env: NodeJS.ProcessEnv) {
            const clock = [0, elapsedMilliseconds];
            const logs: string[] = [];
            const dependencies = { changedPaths: () => [], allSpecs: () => ['a.spec.ts'], run: () => status, log: (message: string) => { logs.push(message); }, now: () => clock.shift() ?? 0, env };
            return { exit: main(['full'], dependencies), logs };
        }

        it('should keep the exit status of a passing run within budget', () => {
            assert.equal(timedRun(10_000, 0, { CI: '1' }).exit, 0);
        });

        it('should fail the full run over budget only under CI', () => {
            assert.equal(timedRun(1_300_000, 0, { CI: '1' }).exit, 1);
            const local = timedRun(1_300_000, 0, {});
            assert.equal(local.exit, 0);
            assert.match(local.logs.join('\n'), /WARNING/);
        });

        it('should never mask a failing run', () => {
            assert.equal(timedRun(10_000, 3, {}).exit, 3);
        });
    });
});

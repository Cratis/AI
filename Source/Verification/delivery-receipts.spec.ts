// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

/** A gate passes once per content: the receipt is keyed by the gate and the files it reads, not by the tree. */

import assert from 'node:assert/strict';
import { spawnSync, type SpawnSyncReturns } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import test, { type TestContext } from 'node:test';
import { deliveryRepository } from './guard-delivery.fixture.ts';

const create = 'gh pr create --title x --body-file body.md --label patch';
const shellGuard = join(import.meta.dirname, '../../.cratis/ai/hooks/scripts/cratis-guard-shell-writes.sh');

function refused(result: SpawnSyncReturns<string>, reason: RegExp) {
    assert.equal(result.status, 2, `expected a refusal: ${result.stdout}${result.stderr}`);
    assert.match(result.stderr, reason);
}

function allowed(result: SpawnSyncReturns<string>) {
    assert.equal(result.status, 0, `${result.stdout}${result.stderr}`);
}

/** A repository with a Go gate and a TypeScript gate, each of which appends its own name to `runs` when it runs. */
function twoGates(t: TestContext) {
    const repository = deliveryRepository(t);
    const runs = join(repository.directory, 'runs');
    const count = (gate: string) => (existsSync(runs) ? readFileSync(runs, 'utf8') : '').split('\n').filter(line => line === gate).length;
    const configure = (gates: object[]) => repository.commit('.cratis/ai/quality-gates.project.json', JSON.stringify({ gates }));
    configure([
        { id: 'go-specs', changed: ['**/*.go'], command: ['sh', '-c', `echo go-specs >> '${runs}'`] },
        { id: 'ts-lint', changed: ['**/*.ts'], command: ['sh', '-c', `echo ts-lint >> '${runs}'`] },
    ]);
    repository.commit('app.ts', 'export {};');
    return { ...repository, runs, count, configure };
}

test('a receipt is reused after a change no gate reads', t => {
    const { verify, commit, count } = twoGates(t);
    allowed(verify());
    assert.deepEqual([count('go-specs'), count('ts-lint')], [1, 1]);

    commit('notes.md', '# Notes');
    commit('docs/guide.txt', 'text');
    const again = verify();
    allowed(again);
    assert.deepEqual([count('go-specs'), count('ts-lint')], [1, 1]);
    assert.match(again.stdout, /ran no gate; every receipt was current/);
});

test('a change to one input invalidates only the gates that read it', t => {
    const { verify, commit, count } = twoGates(t);
    allowed(verify());

    commit('main.go', 'package main\n\nfunc main() {}');
    const result = verify();
    allowed(result);
    assert.deepEqual([count('go-specs'), count('ts-lint')], [2, 1]);
    assert.match(result.stdout, /2 gate run\(s\) needed: 1 already have a receipt for this content \(ts-lint\); 1 to run \(go-specs\)/);
});

test('a gate that names an extra input is invalidated by it, and one that does not read it is not', t => {
    const { verify, commit, count, configure, runs } = twoGates(t);
    configure([
        { id: 'go-specs', changed: ['**/*.go'], inputs: ['fixtures/**'], command: ['sh', '-c', `echo go-specs >> '${runs}'`] },
        { id: 'ts-lint', changed: ['**/*.ts'], command: ['sh', '-c', `echo ts-lint >> '${runs}'`] },
    ]);
    allowed(verify());
    assert.deepEqual([count('go-specs'), count('ts-lint')], [1, 1]);
    commit('fixtures/data.json', '{}');
    allowed(verify());
    assert.deepEqual([count('go-specs'), count('ts-lint')], [2, 1]);
    commit('fixtures/more.json', '{}');
    commit('other/data.json', '{}');
    allowed(verify());
    assert.deepEqual([count('go-specs'), count('ts-lint')], [3, 1]);
});

test('merging the default branch invalidates only the gates whose inputs it changed', t => {
    const { verify, git, commit, count } = twoGates(t);
    allowed(verify());
    assert.deepEqual([count('go-specs'), count('ts-lint')], [1, 1]);

    git('switch', '-q', 'main');
    commit('other.ts', 'export const other = 1;');
    git('push', '-q', 'origin', 'main');
    git('switch', '-q', 'feature');
    git('merge', '-q', '--no-edit', 'main');

    allowed(verify());
    assert.deepEqual([count('go-specs'), count('ts-lint')], [1, 2]);
});

test('the guard names each gate with no receipt and runs none of them', t => {
    const { shell, verify, commit, count } = twoGates(t);
    allowed(verify());
    commit('main.go', 'package main\n\nfunc main() {}');

    const result = shell(create);
    refused(result, /needs a verified commit/);
    refused(result, /No receipt covers the current content for go-specs \(`sh -c echo go-specs/);
    assert.doesNotMatch(result.stderr, /ts-lint \(/);
    assert.match(result.stderr, /cratis-verify-delivery\.mjs/);
    assert.deepEqual([count('go-specs'), count('ts-lint')], [1, 1], 'the guard must not run a gate');

    allowed(verify());
    allowed(shell(create));
});

test('the guard lets a branch deliver whose gates all hold a receipt, without a second verification', t => {
    const { shell, verify, git, commit, count } = twoGates(t);
    allowed(verify());
    // A merge commit and a change in a file no gate reads make a new tree; the receipts of the gates still hold.
    git('switch', '-q', 'main');
    commit('CHANGELOG.md', '# Changes');
    git('push', '-q', 'origin', 'main');
    git('switch', '-q', 'feature');
    git('merge', '-q', '--no-edit', 'main');
    allowed(shell(create));
    assert.deepEqual([count('go-specs'), count('ts-lint')], [1, 1]);
});

test('a gate whose command carries options of its own is keyed and reused like any other', t => {
    const { verify, commit, count, configure, runs } = twoGates(t);
    configure([{ id: 'go-specs', changed: ['**/*.go', '**/*.ts'], command: ['node', '--no-warnings', '-e', `require('node:fs').appendFileSync('${runs}', 'go-specs\\n')`, '--', '--all'] }]);
    allowed(verify());
    commit('notes.md', 'x');
    allowed(verify());
    assert.equal(count('go-specs'), 1);
});

test('gates run cheapest first and a failure stops the run before the expensive ones', t => {
    const { verify, count, configure, runs } = twoGates(t);
    configure([
        { id: 'slow', cost: 90, changed: ['**/*.go', '**/*.ts'], command: ['sh', '-c', `echo slow >> '${runs}'`] },
        { id: 'quick', cost: 5, changed: ['**/*.go', '**/*.ts'], command: ['false'] },
    ]);
    refused(verify(), /A quality gate failed/);
    assert.equal(count('slow'), 0);
});

test('a gate that failed leaves no receipt, so it runs again on the same content', t => {
    const { verify, count, configure, runs } = twoGates(t);
    configure([{ id: 'flaky', changed: ['**/*.go', '**/*.ts'], command: ['sh', '-c', `echo flaky >> '${runs}'; exit 1`] }]);
    refused(verify(), /A quality gate failed/);
    refused(verify(), /A quality gate failed/);
    assert.equal(count('flaky'), 2);
});

test('an agent can neither write a receipt nor run the tool that records one', t => {
    const { root, verify, shell } = twoGates(t);
    allowed(verify());
    for (const command of [
        'echo {} > .git/cratis-delivery-receipts/gates/forged.json', 'cp a.json .git/cratis-delivery-receipts/gates/', 'touch .git/cratis-delivery-receipts/gates/x.json',
        'rm -rf .git/cratis-delivery-receipts/gates',
    ]) refused(shell(command), /written only by/);

    const recorder = (command: string) => spawnSync('bash', [shellGuard], {
        cwd: root, encoding: 'utf8', input: JSON.stringify({ tool_name: 'Bash', cwd: root, tool_input: { command } }),
    });
    for (const command of [
        `node .cratis/ai/hooks/scripts/cratis-receipts.mjs record '{"key":"x"}'`, `cd ${root} && node .cratis/ai/hooks/scripts/cratis-receipts.mjs keys '{}'`,
        `CRATIS_HOOKS_RECEIPTS=1 bash .cratis/ai/hooks/scripts/cratis-quality-gate.sh`,
    ]) assert.equal(recorder(command).status, 2, `expected a refusal of: ${command}`);
});

test('a receipt forged beside the real ones does not stand in for a gate', t => {
    const { root, verify, commit, shell, git, count } = twoGates(t);
    allowed(verify());
    commit('main.go', 'package main\n\nfunc main() {}');
    // What an agent that got past the guards would have to produce: a receipt under the right key. Anything else is ignored.
    const directory = join(root, git('rev-parse', '--git-common-dir'), 'cratis-delivery-receipts/gates');
    spawnSync('sh', ['-c', `printf '{"version":1,"key":"0","gate":"go-specs"}' > '${join(directory, 'forged.json')}'`]);
    refused(shell(create), /No receipt covers the current content for go-specs/);
    allowed(verify());
    assert.equal(count('go-specs'), 2);
});

test('receipts can be switched off, and then every selected gate runs again', t => {
    const { env, root, verify, commit, count } = twoGates(t);
    allowed(verify());
    commit('notes.md', 'x');
    const off = spawnSync(process.execPath, [join(import.meta.dirname, '../../.cratis/ai/hooks/scripts/cratis-verify-delivery.mjs')], {
        cwd: root, env: { ...env, CRATIS_HOOKS_RECEIPTS: '0' }, encoding: 'utf8',
    });
    allowed(off);
    assert.deepEqual([count('go-specs'), count('ts-lint')], [2, 2]);
});

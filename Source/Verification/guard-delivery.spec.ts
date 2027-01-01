// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

/** A pull request is opened once, last, by the main session, from a tree that passed the local gates. */

import assert from 'node:assert/strict';
import { spawnSync, type SpawnSyncReturns } from 'node:child_process';
import { existsSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import test from 'node:test';
import { deliveryRepository } from './guard-delivery.fixture.ts';

const create = 'gh pr create --title x --body-file body.md --label patch';

function refused(result: SpawnSyncReturns<string>, reason: RegExp) {
    assert.equal(result.status, 2, `expected a refusal: ${result.stdout}${result.stderr}`);
    assert.match(result.stderr, reason);
}

function allowed(result: SpawnSyncReturns<string>) {
    assert.equal(result.status, 0, result.stderr);
}

test('an unverified commit cannot become a pull request, however the command is written', t => {
    const { root, shell } = deliveryRepository(t);
    for (const command of [
        create, 'gh pr new -t x -F body.md', 'gh -R Cratis/Example pr create -t x', `url=$(${create})`, `echo "url: $(${create})"`, `bash -lc '${create}'`, `eval "${create}"`, `${create} --draft=false`,
        `GH_REPO=Cratis/Example timeout 60 ${create}`, `if ${create}; then echo ok; fi`, `cd /tmp && cd ${root} && ${create}`, `git push -u origin feature && ${create}`,
        'gh api repos/Cratis/Example/pulls -f title=x -f head=feature -f base=main', "gh api 'repos/{owner}/{repo}/pulls' -X POST --input body.json",
        "gh api graphql -f query='mutation { createPullRequest(input: {}) { clientMutationId } }'",
        "curl -X POST https://api.github.com/repos/Cratis/Example/pulls -d '{}'", 'gh api "repos/$REPO/pulls" -f title=x -f head=feature -f base=main',
        `env -u GITHUB_TOKEN ${create}`, `rtk proxy ${create}`, `sudo -u me ${create}`, `time -p ${create}`, `/usr/bin/env ${create}`, `xargs -I {} ${create}`,
        `echo $(${create})`, `cd .cratis && ls; cd - && ${create}`, `(cd /tmp && ls) && ${create}`, `cd "$(git rev-parse --show-toplevel)" && ${create}`,
    ]) {
        const result = shell(command);
        assert.equal(result.status, 2, `expected a refusal of: ${command}`);
        refused(result, /needs a verified commit/);
    }
});

test('the refusal says exactly how to verify, including from another checkout or worktree', t => {
    const { root, shell } = deliveryRepository(t);
    const result = shell(create);
    refused(result, /so how it is spelled does not matter, only that it runs/);
    refused(result, new RegExp(`--directory '${root.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}'`));
    refused(result, /commit it and run it again until it prints "passed"|run it again until it prints "passed"/);
});

test('reading pull requests, writing about them and pushing a branch without one stay free', t => {
    const { shell } = deliveryRepository(t);
    for (const command of [
        'gh pr view 1', 'gh pr create --help', 'gh api repos/Cratis/Example/pulls', `echo '${create}'`, `git commit -m "Explain ${create}"`,
        'git push -u origin feature', 'git commit -am x && git push', `cat > notes.md <<'EOF'\n${create}\nEOF`,
        `git commit -m 'Explain \`${create}\` rules'`, `rg 'run \`${create}\`' docs`, `git commit -m "Explain \\\`${create}\\\`"`,
    ]) allowed(shell(command));
});

test('a directory the guard cannot check stops a pull request and only warns about a push', t => {
    const { shell, verify } = deliveryRepository(t);
    allowed(verify());
    for (const directory of ['../not-there-yet', '"$WORKTREE"']) {
        refused(shell(`cd ${directory} && ${create}`), /literal directory/);
        const push = shell(`cd ${directory} && git push`);
        allowed(push);
        assert.match(push.stderr, /was not checked/);
    }
});

test('a verified commit is deliverable until its content changes', t => {
    const { shell, verify, commit, git } = deliveryRepository(t);
    allowed(verify());
    allowed(shell(`git push -u origin feature && ${create}`));
    git('commit', '-q', '--allow-empty', '-m', 'same content');
    allowed(shell(create));
    commit('main.go', 'package changed');
    refused(shell(create), /needs a verified commit/);
});

test('a verified commit is still refused as a draft, from a sub-agent, after a chained change or before it is pushed', t => {
    const { shell, verify, commit, git } = deliveryRepository(t);
    git('push', '-q', '-u', 'origin', 'feature');
    commit('main.go', 'package second');
    allowed(verify());
    refused(shell(create), /Push the branch first/);
    git('push', '-q');
    refused(shell(`${create} --draft`), /draft/);
    refused(shell('gh pr create -fd'), /draft/);
    refused(shell('gh api repos/Cratis/Example/pulls --input body.json'), /hides the head branch/);
    refused(shell('gh api repos/Cratis/Example/pulls -f head=feature -F draft=true'), /draft/);
    refused(shell(create, { agent_id: 'worker' }), /sub-agent/);
    refused(shell(`git commit -am more && ${create}`), /cannot share a command/);
    refused(shell('gh pr create --head elsewhere'), /not in this checkout/);
    allowed(shell(create));
});

test('one session opens one pull request per repository, and pushes to it only verified commits', t => {
    const { shell, verify, open, commit, git } = deliveryRepository(t);
    allowed(verify());
    allowed(shell(create));
    open({ number: 7, branch: 'feature' });
    refused(shell(create), /#7 is already open/);

    commit('main.go', 'package fix');
    for (const command of ['git push', 'git push origin HEAD:feature', 'git push origin feature', 'git commit -am x && git push']) refused(shell(command), /open pull request #7/);
    allowed(shell('git push origin feature:other'));
    allowed(verify());
    allowed(shell('git push'));

    git('switch', '-q', '-c', 'second');
    commit('other.go', 'package other');
    allowed(verify());
    refused(shell(create), /already opened #7/);
    allowed(shell(create, { session_id: 'unrelated' }));
    open();
    allowed(shell(create));
});

test('an MCP tool that opens a pull request is held to the same rules, and other tools are not', t => {
    const { guard, verify } = deliveryRepository(t);
    const tool_input = { owner: 'Cratis', repo: 'Example', head: 'feature', base: 'main', title: 'x' };
    const names = ['mcp__github__create_pull_request', 'github-mcp-server-create_pull_request', 'MCP:create_pull_request', 'createPullRequest'];
    for (const tool_name of names) refused(guard({ tool_name, tool_input }), /needs a verified commit/);
    for (const tool_name of ['mcp__github__create_pull_request_review', 'mcp__github__update_pull_request']) allowed(guard({ tool_name, tool_input }));
    allowed(verify());
    allowed(guard({ tool_name: names[0], tool_input }));
    refused(guard({ tool_name: names[0], tool_input: { ...tool_input, draft: true } }), /draft/);
    refused(guard({ tool_name: names[0], tool_input: { ...tool_input, repo: 'Other' } }), /from that repository's checkout/);
});

test('a receipt cannot be written by hand, and only a person can switch the guard off', t => {
    const { shell } = deliveryRepository(t);
    refused(shell('echo {} > .git/cratis-delivery-receipts/x.json'), /written only by/);
    refused(shell('cp a.json .git/cratis-delivery-receipts/'), /written only by/);
    refused(shell(`CRATIS_HOOKS_ALLOW_UNVERIFIED_PR=1 ${create}`), /needs a verified commit/);
    allowed(shell(create, {}, { CRATIS_HOOKS_ALLOW_UNVERIFIED_PR: '1' }));
});

test('a repository without the corpus is left alone', t => {
    const { root, shell } = deliveryRepository(t);
    rmSync(join(root, '.cratis'), { recursive: true });
    allowed(shell(create));
});

test('verification refuses uncommitted work, a failing gate and source no gate covers', t => {
    const { shell, verify, write, commit, git } = deliveryRepository(t);
    write('main.go', 'package uncommitted');
    refused(verify(), /uncommitted changes/);
    git('checkout', '-q', '--', 'main.go');
    commit('gate', 'broken');
    refused(verify(), /A quality gate failed/);
    commit('gate', 'pass again');
    commit('worker.py', 'pass');
    refused(verify(), /No quality gate covers worker\.py/);
    refused(shell(create), /needs a verified commit/);
});

test('verification refuses source whose only gate could not run', t => {
    const { verify, commit } = deliveryRepository(t);
    commit('App.cs', 'class App;');
    refused(verify(), /No gate could check App\.cs/);
});

test('verification refuses a base that skips earlier commits of the branch', t => {
    const { verify, commit } = deliveryRepository(t);
    commit('guide.md', '# Guide');
    refused(verify('--base', 'HEAD~1'), /earlier commits of this branch unchecked/);
    allowed(verify('--base', 'main'));
});

test('verification refuses a dependency change that no gate saw', t => {
    const { verify, git, commit } = deliveryRepository(t);
    git('switch', '-q', '-c', 'dependencies', 'main');
    commit('yarn.lock', 'changed');
    refused(verify(), /No quality gate covers yarn\.lock/);
});

test('verification refuses when Git cannot report the state of the working tree', t => {
    const { directory, verify } = deliveryRepository(t);
    const git = spawnSync('which', ['git'], { encoding: 'utf8' }).stdout.trim();
    writeFileSync(join(directory, 'bin/git'), `#!/usr/bin/env bash\n[ "$1" = status ] && exit 1\nexec '${git}' "$@"\n`, { mode: 0o755 });
    const result = verify();
    assert.equal(result.status, 1);
    assert.match(result.stderr, /NOT VERIFIED\. git status failed/);
});

test('a project can be deleted: the surviving ones are checked, and none is needed when it was the last', t => {
    const { root, directory, verify, git, commit } = deliveryRepository(t);
    writeFileSync(join(directory, 'bin/yarn'), '#!/usr/bin/env bash\necho "$PWD" >> "$(git rev-parse --git-dir)/checked"\n', { mode: 0o755 });
    for (const name of ['One', 'Two', 'Three']) {
        commit(`${name}/package.json`, '{"scripts":{"test":"x"}}');
        commit(`${name}/index.ts`, 'export {};');
    }
    git('push', '-q', 'origin', 'HEAD:main');
    git('fetch', '-q');
    git('switch', '-q', '-c', 'removal');
    git('rm', '-q', '-r', 'One');
    git('commit', '-q', '-m', 'remove one');
    const survivors = verify();
    allowed(survivors);
    assert.match(survivors.stdout, /frontend-specs/);
    git('rm', '-q', '-r', 'Two', 'Three');
    git('commit', '-q', '-m', 'remove all');
    assert.equal(git('ls-files', '*.ts'), '', root);
    allowed(verify());
});

test('verification refuses when a gate leaves the repository changed', t => {
    const { verify, commit } = deliveryRepository(t);
    commit('.cratis/ai/quality-gates.project.json', JSON.stringify({ gates: [{ id: 'generate', changed: ['**/*.go'], command: ['touch', 'generated.go'] }] }));
    refused(verify(), /changed while the gates ran/);
});

test('a deadline that keeps turn ends short does not stop a slower suite from being verified', t => {
    const { verify, commit } = deliveryRepository(t);
    commit('.cratis/ai/quality-gates.project.json', JSON.stringify({ gates: [{ id: 'slow', changed: ['**/*.go'], command: ['sleep', '2'], timeoutSeconds: 1 }] }));
    allowed(verify());
});

test('documentation alone needs no gate, and says that none ran', t => {
    const { verify, git, commit, shell } = deliveryRepository(t);
    git('switch', '-q', '-c', 'documentation', 'main');
    commit('guide.md', '# Guide');
    const result = verify();
    allowed(result);
    assert.match(result.stdout, /no build or specs ran/);
    allowed(shell(create));
});

test('a repository whose harness package holds the scripts is told the command that exists', t => {
    const { shell } = deliveryRepository(t);
    const command = /`node '([^']+)'`/.exec(shell(create).stderr)?.[1];
    assert.ok(command && existsSync(command), command);
    const admitted = spawnSync('bash', [join(import.meta.dirname, '../../.cratis/ai/hooks/scripts/cratis-guard-shell-writes.sh')], {
        encoding: 'utf8', input: JSON.stringify({ tool_name: 'Bash', cwd: import.meta.dirname, tool_input: { command: "node '/opt/node_modules/@cratis/pi/hooks/scripts/cratis-verify-delivery.mjs'" } }),
    });
    allowed(admitted);
});

test('one session verifies another repository by directory', t => {
    const { root, directory, env, shell } = deliveryRepository(t);
    const script = join(import.meta.dirname, '../../.cratis/ai/hooks/scripts/cratis-verify-delivery.mjs');
    allowed(spawnSync(process.execPath, [script, '--directory', root], { cwd: directory, env, encoding: 'utf8' }));
    allowed(shell(`cd ${root} && ${create}`, { cwd: directory }));
});

test('a committed Screenplay model is validated, not only an uncommitted one', t => {
    const { directory, verify, commit } = deliveryRepository(t);
    writeFileSync(join(directory, 'bin/cratis'), '#!/usr/bin/env bash\n! grep -q broken "${@: -1}"\n', { mode: 0o755 });
    commit('Model/application.play', 'broken');
    refused(verify(), /A quality gate failed/);
    commit('Model/application.play', 'module Orders');
    allowed(verify());
});

test('a build that only restamps generated proxies leaves the work verified; any other change it makes does not', t => {
    const { root, verify, write, commit, git } = deliveryRepository(t);
    const proxy = (time: string, hash: string, body: string) =>
        `// @generated by Cratis. Source: Example.Orders.Listing. Time: ${time}. Hash: ${hash}\n${body}\n`;
    const original = proxy('2026-01-01T00:00:00.0000000Z', 'AAAA', 'export class Listing {}');
    const gate = (content: string) => commit('.cratis/ai/quality-gates.project.json', JSON.stringify({ gates: [
        { id: 'go-specs', changed: ['**/*.go'], command: ['node', '-e', `require('node:fs').writeFileSync('Listing.ts', ${JSON.stringify(content)})`] },
        { id: 'proxies', changed: ['Listing.ts'], command: ['true'] },
    ] }));
    git('switch', '-q', 'main');
    commit('Listing.ts', original);
    git('push', '-q', 'origin', 'main');
    git('switch', '-q', 'feature');
    git('merge', '-q', '--no-edit', 'main');

    for (const changed of [
        proxy('2026-02-02T00:00:00.0000000Z', 'BBBB', 'export class Listing {}'),
        proxy('2026-02-02T00:00:00.0000000Z', 'AAAA', 'export class Renamed {}'),
        `${original}export class Added {}\n`,
    ]) {
        gate(changed);
        refused(verify(), /The repository changed while the gates ran/);
        git('checkout', '-q', '--', 'Listing.ts');
    }

    const restamped = proxy('2026-02-02T00:00:00.0000000Z', 'AAAA', 'export class Listing {}');
    gate(restamped);
    allowed(verify());
    assert.equal(readFileSync(join(root, 'Listing.ts'), 'utf8'), restamped);

    git('checkout', '-q', '--', 'Listing.ts');
    commit('second.go', 'package second');
    write('Listing.ts', proxy('2026-03-03T00:00:00.0000000Z', 'AAAA', 'export class Listing {}'));
    allowed(verify());
    git('checkout', '-q', '--', 'Listing.ts');
    commit('third.go', 'package third');
    write('untracked.txt', 'left behind');
    refused(verify(), /uncommitted changes/);
});

test('a gate does not inherit what configured the verification that started it', t => {
    const { verify, commit } = deliveryRepository(t);
    commit('.cratis/ai/quality-gates.project.json', JSON.stringify({ gates: [
        { id: 'go-specs', changed: ['**/*.go'], command: ['bash', '-c', '! env | grep -q "^CRATIS_HOOKS_GATE_"'] },
    ] }));
    allowed(verify());
});

test('verification names the specs a gate left to CI, in its verdict and in the receipt', t => {
    const { verify, commit, git, root } = deliveryRepository(t);
    commit('.cratis/ai/quality-gates.project.json', JSON.stringify({ gates: [{ id: 'go-specs', changed: ['**/*.go'], command: ['cat', 'gate'] }] }));
    commit('gate', 'cratis-run-specs: LEFT TO CI Containers.Specs.csproj: its specs start containers.\n');
    const result = verify();
    allowed(result);
    assert.match(result.stdout, /passed go-specs\.\nNot checked here:\n {2}LEFT TO CI Containers\.Specs\.csproj/);
    const receipt = spawnSync('grep', ['-rl', 'LEFT TO CI Containers.Specs.csproj', join(root, git('rev-parse', '--git-common-dir'))], { encoding: 'utf8' });
    assert.notEqual(receipt.stdout, '');
});

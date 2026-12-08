// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawn, spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import test from 'node:test';

const guard = resolve(import.meta.dirname, '../../.cratis/ai/hooks/scripts/cratis-guard-shell-writes.sh');
const P = '.cratis/ai/rules/glossary.md';
const S = '.cratis/ai/hooks/scripts/cratis-guard-writes.sh';
const K = '.cratis/ai/skills/s/SKILL.md';
const M = '.mcp.json';
const checker = '.cratis/ai/hooks/scripts/cratis-check-pr.mjs';
const handoff = '.cratis/ai/hooks/scripts/cratis-guard-writes-descendants.mjs';

// Explicit read/run/data-only admissions. The fail-open comparison also uses this list.
export const allowCommands = [
    `git diff origin/main...HEAD -- ${P}`,
    // #1255 case 1: new rg options require config-supplied helpers to be disabled.
    "rg --no-config -S -o 'foo.*' Source | sort",
    "rg --no-config -n -C 2 'a]*b' .cratis",
    "rg --no-config -A 2 -B 1 -m 3 'foo]*' Source | sort",
    `rg --no-config -t md -T ts foo ${P}`,
    `rg --no-config -nSosIN foo ${P}`,
    `rg -S foo ${P} --no-config`, `rg -S --no-config -- foo ${P}`,
    `rg --no-config -A 0 -B 0 -C 0 -m 0 foo ${P}`,
    ...['-A 1', '-B 1', '-C 1', '-m 1', '-t md', '-T ts', '-S', '-o', '-s', '-I', '-N'].map(option => `rg --no-config ${option} foo ${P}`),
    `git show HEAD -- ${P}`,
    // #1255 case 2: only these two named corpus scripts are admitted.
    `node ${checker} --body-file .ai-work/b.md --label patch`,
    // #1479 (pi-setup#211): the reported pre-push check and jq object filter, verbatim in shape.
    `node ${checker} --body-file .ai-work/b.md --label no-release; echo exit=$?; git fetch -q; git rev-list --count HEAD..origin/main`,
    "gh pr view 1 --repo o/r --json mergedAt,labels,body --jq '{m:.mergedAt,l:[.labels[].name],b:.body}' | head -c 2500",
    "gh pr list --jq '{c: .[0].number}'",
    "git log --format='%h%x09%s' | awk -F'\\t' '{print $1}'",
    'bash .cratis/ai/hooks/scripts/cratis-cleanup-worktrees.sh --dry-run',
    // #1255 case 4: quoted search patterns are data, including beside a stdin filter.
    "rg 'a]*b' .cratis", "rg 'a]*b' .cratis | sort",
    "rg -n '^[a-z-]*' Source", "rg -n '^[a-z-]*' Source | sort",
    "rg -n 'foo]*' Source",
    'ls -d Arc*', "dotnet test --filter 'FullyQualifiedName~Foo'",
    // #1255 case 5: staging a protected path is not a content write.
    `git add ${K}`, `git add -- ${K}`, `git add -u ${K}`, `git add -A ${K}`,
    `git add ${K} && git commit -m "touch ${P}"`,
    'ls -d Arc*/ | sort', 'ls Arc* | sort -u', 'ls -d Arc* | sort | uniq',
    "rg -n 'foo]*' Source | sort",
    `cat ${P} | sort -nrufb -- | uniq -cdui --`,
    `cat ${P} | sort --numeric-sort --reverse --unique --ignore-case --ignore-leading-blanks | uniq --count --repeated --unique --ignore-case`,
    `cat <<'EOF'\n${S}\nEOF`,
    `cat <<EOF\n${S}\nEOF`,
    `cat <<"EOF"\n${S}\nEOF`,
    // Verbatim reproduction 5; reproduction 4 is refused after security review.

    'cd /Volumes/sourcecode/repos/cratis/.worktrees/l124-ai-1245 && git status -s && git add .cratis/ai/skills/cratis-chronicle-decision-reads/SKILL.md && git commit -q -m "Scope the read protection default to Cratis.Arc.Chronicle" && git log --oneline -2',
];

export const blockCommands = [
    // Security review R1: bodies remain references even if the reduced text has none.
    `cat > .ai-work/x.sh <<'EOF'\necho x > ${P}\nEOF\nbash .ai-work/x.sh`,
    `cat > .ai-work/x.sh <<'EOF'\necho x > ${P}\nEOF\n. .ai-work/x.sh`,
    `(\ncat <<'EOF'\necho x > ${P}\nEOF\n) | sh`,
    `hash -p /bin/bash cat\ncat <<'EOF'\necho x > ${P}\nEOF`,
    `alias cat=bash\ncat <<'EOF'\necho x > ${P}\nEOF`,
    `hash -p /bin/bash cat\ncat > .ai-work/x.sh <<'EOF'\necho x > ${P}\nEOF`,
    `alias cat=bash\ncat > .ai-work/x.sh <<'EOF'\necho x > ${P}\nEOF`,
    `cat > .ai-work/x.md <<'EOF'\necho x > ${P}\nEOF`,
    // #1255 case 3: scratch writes retain body references, unlike stdout-only cat above.
    `cat > .ai-work/x.md <<'EOF'\n${S}\nEOF`,
    `cat > .ai-work/x.md <<EOF\n${S}\nEOF`,
    `cat >> .ai-work/x.md <<"EOF"\n${S}\nEOF`,
    `cat >> .ai-work/x.md <<EOF\n${S}\nEOF`,
    `cat > .ai-work/x.md <<EOF\n$(cat ${S})\nEOF`,
    ...["'EOF'", '"EOF"', 'EOF'].map(delimiter => `cat >> ${P} <<${delimiter}\nbody\nEOF`),
    // #1255 cases 2/4/5: accepted readers/staging cannot hide a writer or another script.
    `cd . && node ${checker} --body-file .ai-work/b.md --label patch`,
    `node ${handoff}`,
    `node ${checker} --body-file .ai-work/b.md --label patch && echo x > ${P}`,
    `node ${checker} --body-file .ai-work/b.md --label patch --unknown`,
    "rg 'a]*b' --glob *.md .cratis", "rg -n '^[a-z-]*' Source --glob *.md | sort",
    `rg 'a]*b' .cratis | tee ${P}`, `rg -n 'foo]*' Source > ${P}`,
    `ls -d Arc* > ${P}`,
    "dotnet test --filter 'FullyQualifiedName~Foo*'",
    `dotnet test --filter 'FullyQualifiedName~Foo' && echo x > ${P}`,
    `git add ${K} && echo x > ${P}`, `git add -- ${K} && cp a ${P}`,
    `git add -u ${K} && sed -i '' s/a/b/ ${P}`,
    `git add --pathspec-from-file=${K}`,
    `cat > .ai-work/x.md <<'EOF'\nsee ${S} and ${P}\nEOF`,
    `cat > .ai-work/x.md <<EOF\nsee ${S} and ${P}\nEOF`,
    `cat >> .ai-work/x.md <<'EOF'\n${S}\nEOF`,
    `cat <<'EOF' > .ai-work/x.md\n${S}\nEOF`,
    `cat > .ai-work/x.md <<'EOF'\n${S}\nEOF\nnode ${checker} --body-file .ai-work/x.md --label patch`,
    `cat > .ai-work/x.md <<"EOF"\n${S}\nEOF`,
    `node ${handoff} --json --strict --repo . --state-note .ai-work/n.md .ai-work/handoff.md`,
    // #1255 case 1: diff flags retain the security-review refusals.
    `git diff -w origin/main...HEAD -- ${P}`,
    `git diff -M --stat origin/main...HEAD -- ${P}`,
    `git diff --unified=2 origin/main...HEAD -- ${P}`,
    `git diff --no-ext-diff origin/main...HEAD -- ${P}`,
    'git diff --diff-filter=M --name-only origin/main...HEAD -- .cratis',
    `git diff --shortstat --summary --no-renames --color=never -- ${P}`,
    `git diff -b -- ${P}`, `git diff -M50% -- ${P}`, `git diff --ignore-all-space -- ${P}`,
    `git diff --ignore-space-change -- ${P}`, `git diff --find-renames -- ${P}`,
    // New rg options without a literal --no-config, and all unreviewed options, stay refused.
    "rg -S -o 'foo.*' Source | sort",
    "rg -n -C 2 'a]*b' .cratis",
    "rg -A 2 -B 1 -m 3 --hidden --no-heading --smart-case 'foo]*' Source | sort",
    `rg --context=2 foo ${P}`, `rg --type md foo ${P}`, `rg --type-not ts foo ${P}`,
    `rg --iglob '*.md' foo ${P}`,
    ...['-A 1', '-B 1', '-C 1', '-m 1', '-t md', '-T ts', '-S', '-o', '-s', '-I', '-N', '-nS'].map(option => `rg ${option} foo ${P}`),
    ...['--hidden', '--no-ignore', '--iglob "*.md"', '--no-heading', '--smart-case', '--heading', '--line-number', '--count', '--files-with-matches', '--context=2', '--type md', '--type-not ts', '--regexp foo', '-z', '-nz', '--pre ./x', '-f x', '--type-add "mine:*.md"', '-C x', '-C -1', '-m +1', '-t "a b"', '-T "md*"'].map(option => `rg --no-config ${option} foo ${P}`),
    `rg -S -- foo ${P} --no-config`, `rg -S --glob --no-config foo ${P}`,
    `rg -S -g --no-config foo ${P}`, `rg -S --no-config --pre ./x foo ${P}`,
    `rg --no-con -S foo ${P}`, `rg --no-config= -S foo ${P}`,
    `rg --no-config -nP foo ${P}`, `rg -nP foo ${P}`,
    `rg --no-config -S foo ${P} > ${P}`, `rg --no-config -S foo ${P} | tee ${P}`,
    `git diff --output=${P}`, `git diff --output=.ai-work/diff -- ${P}`,
    `git diff --diff-filter=Z -- ${P}`, `git diff --diff-filter= -- ${P}`,
    `git diff -Mwat -- ${P}`, `git diff -M50x -- ${P}`, `git diff -pwO -- ${P}`,
    `git diff -w --ext-diff -- ${P}`, `git diff -w --textconv -- ${P}`,
    `git diff -w -- ${P} > ${P}`, `git diff -w -- ${P} | tee ${P}`,
    `rg --regexp foo ${P}`, `rg --context=x foo ${P}`, `rg --context= foo ${P}`,
    `rg --after-context=x foo ${P}`, `rg --before-context=x foo ${P}`, `rg --max-count=x foo ${P}`,
    `rg -t 'a b' foo ${P}`, `rg -t 'md*' foo ${P}`, `rg -t md* foo ${P}`,
    `rg --type-add 'mine:*.md' foo ${P}`, `rg --config x foo ${P}`,
    `rg --hostname-bin ./x foo ${P}`, `rg -nz foo ${P}`, `rg -nS -f x foo ${P}`,
    `rg -nS --pre ./x foo ${P}`, `rg -nS --iglob *.md foo ${P}`,
    `rg -nS foo ${P} > ${P}`, `rg -nS foo ${P} | tee ${P}`,
    `echo x > ${P}`, `cat > ${P} <<'EOF'\nbody\nEOF`,
    `cat > .ai-work/x.md <<'EOF'\n${S}\nEOF\necho x > ${M}`,
    `cat > .ai-work/x.md <<'EOF'\n${S}\nEOF\ncp a ${P}`,
    `cat > a <<EOF\n$(echo x > ${M})\nEOF`,
    `cat > a <<EOF\n\`echo x > ${M}\`\nEOF`,
    `cat > a <<EOF\n\\\n${S}\nEOF`,
    `cat > a <<'EOF'\n${S}`,
    `cat > a <<'EOF'\n${S}\nEOF \necho x > ${M}`,
    `echo '\ncat > a <<'EOF'\n'; echo x > ${M}; echo '\nEOF`,
    `echo "\ncat > a <<'EOF'\n"; echo x > ${M}; echo "\nEOF`,
    `x='1'\ncat > a <<'EOF'\n${S}\nEOF`,
    `tee .ai-work/x.md <<'EOF'\n${S}\nEOF`,
    `bash <<'EOF'\necho x > ${M}\nEOF`, `sh <<'EOF'\n${S}\nEOF`,
    `node - <<'EOF'\n${S}\nEOF`, `cat <<-'EOF'\n${S}\nEOF`, `cat <<<"${S}"`,
    `cat > a <<'A' <<'B'\n${S}\nA\nB`,
    `git commit -m "$(cat <<'EOF'\n${S}\nEOF\n)"`,
    `git add -f ${K}`, `git add -N ${K}`, `git add --intent-to-add ${K}`,
    `git add ${K} && git commit -m x && git push -u origin HEAD`,
    `cd /tmp/other && node ${checker}`, `node ${checker} --label-file x`,
    `node ${handoff} --file b.md`, `cd /tmp/other && node ${handoff} .ai-work/handoff.md`,
    `node ${handoff} --repo`, `node ${handoff} --state-note ${P} > ${M}`,
    `git diff --output=${P} origin/main -- ${K}`, `git diff --ext-diff -- ${P}`,
    `git diff -O ${P}`, `git diff --no-index a b -- ${P}`, `git diff --unified=x -- ${P}`,
    `sort ${P}`, `uniq ${P}`, `sort -- ${P}`, `uniq -- ${P}`,
    `cat ${P} | sort .ai-work/input`, `cat ${P} | uniq .ai-work/input`,
    `cat ${P} | sort -- .ai-work/input`, `cat ${P} | uniq -- .ai-work/input`,
    `cat ${P} | sort -`, `cat ${P} | uniq -`,
    `cat ${P} | sort -- --`, `cat ${P} | uniq -- --`,
    `ls Arc* | sort -o ${P}`, `ls Arc* | sort --output=${P}`, 'ls Arc* | sort -T /tmp',
    'ls .e* | xargs rm', 'for d in Arc*; do echo x > $d; done', 'echo .env | xargs touch',
    `rg -z foo ${P}`, `rg --pre ./x foo ${P}`, `rg foo ${P} -f ${P}`,
    `rg -C x 'foo]*' Source`, `uniq in ${P}`, `uniq -- in ${P}`, `ls Arc* | uniq - ${P}`,
    'ls Arc* | tee .env', `ls Arc* | sort > ${M}`,
    // Verbatim reproductions 1, 2, 3, 4, 6 and 7: never execute these commands.
    "cat >> /Volumes/sourcecode/repos/cratis/.worktrees/l124-ai-1114/.ai-work/1114/plan.md <<'EOF'\n... 1. Pre-existing exception: `.cratis/ai/hooks/scripts/cratis-guard-writes.sh:393-403` resolves ...\nEOF\necho ok",
    'cd /Volumes/sourcecode/repos/cratis && ls -d Arc* 2>/dev/null; cd Arc 2>/dev/null && git fetch -q origin && git show origin/main:Source/DotNET/Chronicle/build/Cratis.Arc.Chronicle.props | grep -n ReadProtection; git -C /Volumes/sourcecode/repos/cratis/Arc show origin/main:Documentation/backend/csharp/chronicle/consistency/faq.md | grep -n -i "default"; cd ../AI && rg -n -i "(off|on)\\`? \\(the default|\\(default\\)|default when nothing|start new code with|read protection.*default|default.*read protection" --glob \'!*.ai-work*\' | grep -v node_modules | head -40',
    'cd /Volumes/sourcecode/repos/cratis/AI && git worktree add -q -b l124/1245-read-protection-default ../.worktrees/l124-ai-1245 origin/main && cd ../.worktrees/l124-ai-1245 && rg -n --hidden -i "default" --glob \'!.git/**\' --glob \'!node_modules/**\' $(git ls-files | rg "\\.(md|json|mdc|txt)$" ) 2>/dev/null | rg -i "read.?protection|CratisReadProtection|\\`?Off\\`? \\(|new code with \\`?On" | cut -d: -f1 | sort | uniq -c; ls; cat package.json | rg -n \'"(build|generate|check|test)[^"]*"\' | head',
    'cd /Volumes/sourcecode/repos/cratis/.worktrees/l124-ai-1245 && node .cratis/ai/hooks/scripts/cratis-check-pr.mjs --body-file .ai-work/1245/pr-body.md --label patch; echo exit=$?',
    'cd /Volumes/sourcecode/repos/cratis/.worktrees/l124-direct-2783-2699 && node -e \'const m=require("./.cratis/ai.manifest.json");console.log(m.version||m.Version||"",m.sourceCommit||m.SourceCommit||m.source||"")\' 2>&1 | head -3; git log -1 --format=%cs -- .cratis/ai/hooks/scripts | head -1',
];

function scratchRepository(present: boolean) {
    const root = mkdtempSync(join(tmpdir(), 'cratis-shell-reads-'));
    assert.equal(spawnSync('git', ['init', '-q', root]).status, 0);
    assert.equal(spawnSync('git', ['-C', root, 'remote', 'add', 'origin', 'https://github.com/example/app.git']).status, 0);
    for (const directory of ['.cratis/ai/rules', '.cratis/ai/hooks/scripts', '.cratis/ai/skills/s', '.ai-work', 'Source', 'Arc1']) {
        mkdirSync(join(root, directory), { recursive: true });
    }
    writeFileSync(join(root, '.cratis/ai.manifest.json'), '{}');
    if (present) for (const path of [P, S, K, M, '.env', 'package.json']) writeFileSync(join(root, path), '{}');
    return { root, dispose: () => rmSync(root, { recursive: true, force: true }) };
}

function runGuard(command: string, cwd: string): Promise<{ status: number | null; stdout: string; stderr: string }> {
    return new Promise((resolveRun, reject) => {
        const child = spawn('bash', [guard], { cwd, env: { ...process.env, CRATIS_HOOKS_ALLOW_PROTECTED_WRITES: '0' } });
        let stdout = '';
        let stderr = '';
        child.stdout.setEncoding('utf8').on('data', chunk => { stdout += chunk; });
        child.stderr.setEncoding('utf8').on('data', chunk => { stderr += chunk; });
        child.on('error', reject);
        child.on('close', status => resolveRun({ status, stdout, stderr }));
        child.stdin.on('error', () => { /* A refusal may close stdin before its writer. */ });
        child.stdin.end(JSON.stringify({ cwd, tool_input: { command } }));
    });
}

async function checkCases(commands: string[], status: number, cwd: string) {
    let next = 0;
    const failures: string[] = [];
    const worker = async () => {
        while (next < commands.length) {
            const command = commands[next++];
            const result = await runGuard(command, cwd);
            try {
                assert.equal(result.status, status, `${command}\n${result.stderr}`);
                assert.equal(result.stdout, '', command);
                if (status === 2) assert.match(result.stderr, /BLOCKED by cratis-guard-shell-writes/, command);
                else assert.equal(result.stderr, '', command);
            } catch (error) { failures.push((error as Error).message); }
        }
    };
    await Promise.all(Array.from({ length: Math.min(8, commands.length) }, worker));
    assert.equal(failures.join('\n'), '');
}

for (const present of [false, true]) {
    test(`read/run/data-only commands are admitted with protected fixture files ${present ? 'present' : 'absent'}`, async () => {
        const repo = scratchRepository(present);
        try {
            await checkCases(allowCommands, 0, repo.root);
        } finally { repo.dispose(); }
    });
    test(`write and ambiguous neighbours remain refused with protected fixture files ${present ? 'present' : 'absent'}`, async () => {
        const repo = scratchRepository(present);
        try {
            await checkCases([
                ...blockCommands,
                `node ${checker} --body-file .ai-work/b.md --label no-release; git fetch -q > ${M}`,
                `node ${checker} --body-file .ai-work/b.md --label no-release; git fetch origin main:main`,
                `node ${checker} --body-file .ai-work/b.md --label no-release; git fetch -q; echo x > ${M}`,
                // #1480: check-pr's own option values must not disappear from reference classification.
                ...['', '; echo x', '; git fetch -q'].map(suffix => `node ${checker} --body-file .env --label patch${suffix}`),
                `node ${checker} --body-file './.env' --label patch`,
                `node ${checker} --body-file .ai-work/b.md --label patch --repo ${M}`,
                `cd ${repo.root} && node ${checker} --body-file .ai-work/b.md --label patch`,
                `cd ${repo.root} && node ${handoff} --json .ai-work/handoff.md`,
                `cd ${repo.root} && node ${checker}; echo $?`,
                `cd ${repo.root} && node ${checker} && echo x > ${M}`,
                `cd ${repo.root} && cd /tmp/other && node ${checker}`,
                `cd ${repo.root} && bash .cratis/ai/hooks/scripts/cratis-cleanup-worktrees.sh`,
            ], 2, repo.root);
        } finally { repo.dispose(); }
    });
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { resolve } from 'node:path';
import test from 'node:test';

const guard = resolve(import.meta.dirname, '../../.cratis/ai/hooks/scripts/cratis-guard-secrets.sh');
const blocked = [
    'cat config/.env', 'head -n 1 .env.local', "cat .e''nv", 'cat -- .env',
    'less ~/.ssh/id_ed25519', 'more ~/.netrc', 'tail ~/.pgpass', 'bat ~/.git-credentials',
    'base64 ~/.kube/config', 'xxd ~/.docker/config.json', 'od /proc/123/environ',
    'strings tls/server.pem', 'nl tls/server.key', 'cp cert.p12 /dev/stdout',
    'cat cert.pfx', 'cat cert.jks', 'cat cert.keystore', 'cat secrets.yaml secrets.yml',
    'rg -n p .env', 'rg -L p .env', "grep -n 'password' -- .env", 'git -C repo grep -n x -- .env', "awk '{print}' .env", "sed -n '1p' .env",
    'env', 'printenv', 'export -p', 'set',
    "env | grep -i '^PI_'", 'env | grep TOKEN', "printenv | sed -n '1p'", "env | awk '/TOKEN/{print $0}'",
    "docker inspect image --format '{{.Config.Env}}'", 'docker inspect container', 'docker compose config',
    'kubectl get secrets -o yaml', 'kubectl get secret sample --output=json', 'kubectl get secret sample -o=json', "kubectl get secret/sample -o jsonpath='{.data}'", 'kubectl config view --raw',
    'op read op://x/y/z', 'op item get sample --reveal', 'az keyvault secret show --vault-name vault --name sample', 'gh auth token',
    'kubectl run x --image=i --command -- printenv', 'kubectl debug p -it --image=i -- env',
    'gcloud compute ssh h --command printenv', 'nsenter -t 1 -a printenv', "ssh host 'p'rintenv", 'ssh host -- env',
    'docker run --pid host img printenv', 'docker exec c sh -c set', 'podman exec c env', 'nerdctl exec c printenv',
    'compose run app printenv', 'oc attach app -- env', 'rsh host env', 'mosh host -- printenv', 'vagrant ssh -c printenv',
    'multipass exec vm -- env', 'limactl shell vm printenv', 'chroot /target env', 'systemd-run printenv', 'srun env',
    'sudo -u app printenv', 'command ssh host env', 'env MODE=test docker exec app printenv', "eval 'declare -p'", "sh -lc 'typeset -p'", 'zsh -c "compgen -v"',
    `python3 -c 'import subprocess; subprocess.run(["printenv"])'`, `node -e 'require("node:child_process").execSync("env")'`, String.raw`ssh host pr\intenv`,
    'declare -p', 'typeset -p', 'compgen -v', 'compgen -v PI_', 'printenv API_TOKEN', 'printenv SIGNING_KEY',
    'printenv APP_SECRET', 'printenv DB_PASSWORD', 'printenv GH_PAT', 'printenv APP_CREDENTIAL', 'printenv "$NAME"',
    'env | cut -d= -f1', 'env | grep TOKEN < README.md', 'env | grep TOKEN README.md',
    "env | awk -F= '{print $1}'", "env | sed 's/=.*//'", "env | sed -n 's/=.*//p'", 'env | sed d', "env | awk '{}'",
    'T=$(printenv APP_SECRET); echo $T', 'printenv PI_MODEL | sort', 'printenv | grep -q TOKEN', 'env | wc -c', 'env -0 | cut -d= -f1',
    'docker inspect -f json app', 'docker --context test container inspect -f json app', "docker inspect --format '{{json .Config}}' app", "docker inspect -f '{{json .}}' app",
    'kubectl get secrets -o name', 'kubectl -n app get secret item', 'kubectl get -n app secret item',
    'vault kv get secret/item', 'vault read secret/item', 'vault kv read secret/item',
    'aws secretsmanager get-secret-value --secret-id sample', 'gcloud secrets versions access latest --secret=sample',
    'T=$(command gh auth token)', 'T=$(gh auth token); echo $T', 'T=$(gh auth token) X=${Y:?$T}', 'git commit -m "$(gh auth token)"',
    'TOKEN=$(op read op://x/y/z)', 'TOKEN=`op read op://x/y/z`', 'use "$(gh auth token)"', 'op read op://x/y/z >/dev/null',
    'az keyvault secret show --vault-name vault --name sample -o none', 'cat <<EOF\n$(gh auth token)\nEOF',
    'cat .en{v,v.local}', 'cat cert.{pem,txt}', 'rg x $dir/.env', 'cat .env${SUFFIX}', 'cat ${FILE:-.env}',
    'cat $(printf %s .env)', 'head "${dir}/.env"',
    "cat 'unclosed .env", 'cat .env |', "ssh host 'p'rintenv |", '(env)', '[[ -n x ]] && printenv',
    'echo ready; cat .env', 'CRATIS_HOOKS_ALLOW_SECRET_READS=1 cat .env',
];
const allowed = [
    "git -C repo tag -l '*19.208.0*'", "git diff -- ':(glob)**/.env'", "git grep -n p -- ':(glob)**/.env'",
    "rg -n 'foo' Source --glob '*.md' | head", "rg x Source/Kernel -g '*.cs'", "grep --include='*.env' -r 'password' .",
    "rg -e .env --glob .env README.md", 'grep .env', 'rg --files .env', 'cat .env*', 'cat *.pem',
    'for f in a b c; do cat "$d/AGENTS.md"; done', 'cat "$FILE"', 'cat Source/MetricSet.cs | sed -n 1,5p; rg y',
    "git log | awk 'tolower($0) !~ /secret|password|credential/'", 'ls Specs/for_ApplicationCredentials', 'cat Directory.Build.props',
    'env | grep -ic TOKEN', 'printenv | wc -l', 'compgen -e', 'compgen -e | sort',
    'printenv PI_MODEL', 'printenv NAME >/dev/null', 'env --version', 'env echo name', 'set -eu', 'env >env.txt',
    'cat .env >/dev/null', 'xxd .env /tmp/dump', 'op item get sample',
    "rg 'gh auth token|ssh host env' README.md", "git commit -m 'document gh auth token'", 'V=$(printf "%s" "gh auth token")',
    'docker run --env=LOG_LEVEL=info app echo ready', 'ssh host echo ready', 'cat ${FILE:-README.md}', 'command -v printenv',
    'cat .env.example .env.template .env.sample .env.dist', 'cat ~/.ssh/id_ed25519.pub service.env', 'cp .env /tmp/copy',
    'cat examples/.docker/config.json examples/.kube/config', 'rg x --glob=*.md README.md',
    "cat <<'EOF'\ncat .env\ndocker inspect container\nEOF", "python3 <<'EOF'\nimport os\nprint(os.getenv('PATH'))\nEOF",
    "python3 -c \"print('.env')\"", "echo 'cat .env'", "cat 'unclosed README.md", 'cat README.md |',
    "docker inspect --format '{{.State.Status}}' container", 'docker compose config --services',
    'kubectl get pods -o json', 'kubectl get pod secret', 'kubectl config view',
];

function verdict(command: string, override = '0') {
    const result = spawnSync('/bin/bash', [guard], {
        input: JSON.stringify({ tool_name: 'Bash', tool_input: { command } }),
        env: { ...process.env, CRATIS_HOOKS_ALLOW_SECRET_READS: override }, encoding: 'utf8',
    });
    assert.ifError(result.error);
    assert.equal(result.stdout, '', command);
    return result;
}

for (const command of blocked) {
    test(`blocks credential output: ${command}`, () => {
        const result = verdict(command);
        assert.equal(result.status, 2, result.stderr);
        assert.match(result.stderr, /^BLOCKED by cratis-guard-secrets:/);
    });
}
for (const command of allowed) {
    test(`allows commands outside the explicit block list: ${command}`, () => {
        const result = verdict(command);
        assert.equal(result.status, 0, result.stderr);
        assert.equal(result.stderr, '');
    });
}

test('the harness environment can authorize a credential read', () => {
    const result = verdict('cat .env', '1');
    assert.equal(result.status, 0, result.stderr);
});

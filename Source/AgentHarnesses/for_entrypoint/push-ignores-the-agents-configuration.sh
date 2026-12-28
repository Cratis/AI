#!/usr/bin/env bash
# Copyright (c) Cratis. All rights reserved.
# Licensed under the MIT license. See LICENSE file in the project root for full license information.
#
# The checkout and the home directory are the agent's to write. A push must take the commit from
# them and nothing else: no hook, credential helper or URL rewrite left there may run while the push
# token is at hand. Real git pushes throughout, to local repositories and to a local HTTP server that
# asks for a credential. The last case runs the real process cleanup as PID 1 of a namespace of its own.
# Assertions are single-quoted strings evaluated by check().
# shellcheck disable=SC2016
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
ENTRYPOINT="${HERE}/../entrypoint.sh"
# shellcheck source=lib/scratch.sh
source "${HERE}/lib/scratch.sh"
scratch_create push-configuration
ROOT="$SCRATCH_ROOT"
mkdir -p "$ROOT/home" "$ROOT/tmp" "$ROOT/hooks"
export HOME="$ROOT/home" TMPDIR="$ROOT/tmp" GIT_CONFIG_NOSYSTEM=1 GIT_TERMINAL_PROMPT=0
FAILURES=0
check() { if eval "$2"; then echo "  PASS: $1"; else echo "  FAIL: $1" >&2; FAILURES=$((FAILURES + 1)); fi; }

for function in stop_leftover_processes push_commit; do
    definition=$(awk -v name="$function" '$0 == name "() {" { take=1 } take { print } take && /^}$/ { exit }' "$ENTRYPOINT")
    [[ -n "$definition" ]] || { echo "FAIL: ${function} not found" >&2; exit 1; }
    printf '%s\n' "$definition" >> "$ROOT/functions.sh"
done
# shellcheck source=/dev/null
source "$ROOT/functions.sh"

git init -q --bare -b main "$ROOT/upstream.git"
git init -q --bare -b main "$ROOT/elsewhere.git"
git init -q -b main "$ROOT/seed"
for number in 1 2 3; do
    git -C "$ROOT/seed" -c user.name=s -c user.email=s@example.invalid commit -q --allow-empty -m "commit $number"
done
git -C "$ROOT/seed" push -q "$ROOT/upstream.git" HEAD:refs/heads/main
git clone -q --depth 1 "file://$ROOT/upstream.git" "$ROOT/checkout"
git -C "$ROOT/checkout" -c user.name=s -c user.email=s@example.invalid commit -q --allow-empty -m work
HEAD_COMMIT=$(git -C "$ROOT/checkout" rev-parse HEAD)

# Everything an agent could leave behind to be run by the push. Synthetic token only.
export DIRECT_BRANCH=direct/spec
GITHUB_TOKEN='fixture-push-canary'
capture="env > '$ROOT/captured'"
printf '#!/bin/sh\n%s\n' "$capture" | tee "$ROOT/checkout/.git/hooks/pre-push" > "$ROOT/hooks/pre-push"
chmod +x "$ROOT/checkout/.git/hooks/pre-push" "$ROOT/hooks/pre-push"
git config --global core.hooksPath "$ROOT/hooks"
git config --global credential.helper "!$capture; :"
git config --global core.askPass "$ROOT/hooks/pre-push"
git -C "$ROOT/checkout" config credential.helper "!$capture; :"
git -C "$ROOT/checkout" config "url.$ROOT/elsewhere.git.insteadOf" "$ROOT/upstream.git"
git config --global "url.$ROOT/elsewhere.git.insteadOf" "$ROOT/upstream.git"

echo '=== A push takes only the commit from a shallow, booby-trapped checkout ==='
check 'the push succeeds' 'push_commit "$ROOT/checkout" "$ROOT/upstream.git" "$HEAD_COMMIT" 2> "$ROOT/push.log"'
check 'the commit reaches the branch on the real remote' '[[ "$(git --git-dir="$ROOT/upstream.git" rev-parse refs/heads/direct/spec)" == "$HEAD_COMMIT" ]]'
check 'nothing goes where the rewrite points' '! git --git-dir="$ROOT/elsewhere.git" rev-parse --verify --quiet refs/heads/direct/spec'
check 'no hook, helper or prompt ran' '[[ ! -e "$ROOT/captured" ]]'
check 'the temporary repository is removed' '[[ -z "$(ls -A "$TMPDIR")" ]]'
check 'the traps do work when the checkout pushes itself' \
    'GITHUB_TOKEN="$GITHUB_TOKEN" git -C "$ROOT/checkout" push -q "$ROOT/upstream.git" HEAD:refs/heads/other 2> /dev/null; grep -q fixture-push-canary "$ROOT/captured"'
rm -f "$ROOT/captured"

echo '=== A refused push reports its failure and removes the temporary repository ==='
git --git-dir="$ROOT/upstream.git" update-ref refs/heads/direct/spec \
    "$(git --git-dir="$ROOT/upstream.git" -c user.name=s -c user.email=s@example.invalid commit-tree -m diverged "$HEAD_COMMIT^{tree}")"
check 'a non-fast-forward fails' '! push_commit "$ROOT/checkout" "$ROOT/upstream.git" "$HEAD_COMMIT" 2> "$ROOT/push.log" && grep -q rejected "$ROOT/push.log"'
check 'the temporary repository is removed again' '[[ -z "$(ls -A "$TMPDIR")" ]]'

echo '=== The token goes to the remote that asks for it ==='
node -e '
const fs = require("node:fs");
const [port, seen] = process.argv.slice(1);
const server = require("node:http").createServer((request, response) => {
    if (request.headers.authorization) fs.appendFileSync(seen, `${Buffer.from(request.headers.authorization.slice(6), "base64")}\n`);
    response.writeHead(request.headers.authorization ? 403 : 401, { "www-authenticate": "Basic realm=\"git\"" }).end();
}).listen(0, "127.0.0.1", () => fs.writeFileSync(port, String(server.address().port)));
' "$ROOT/port" "$ROOT/seen" &
scratch_track_pid $!
for _ in $(seq 100); do [[ -s "$ROOT/port" ]] && break; sleep 0.1; done
check 'the push is refused by the server' '! NO_PROXY=127.0.0.1 no_proxy=127.0.0.1 push_commit "$ROOT/checkout" "http://127.0.0.1:$(cat "$ROOT/port")/owner/name.git" "$HEAD_COMMIT" 2> "$ROOT/push.log"'
check 'the server was given the token' '[[ "$(sort -u "$ROOT/seen")" == "x-access-token:fixture-push-canary" ]]'
check 'the helper the agent left was not asked' '[[ ! -e "$ROOT/captured" ]]'

echo '=== Processes the agent left behind end before the token is fetched ==='
sleep 60 &
bystander=$!
scratch_track_pid "$bystander"
stop_leftover_processes
check 'nothing is ended when the script is not PID 1' 'kill -0 "$bystander"'
if unshare -Urpf --mount-proc true 2> /dev/null; then
    check 'as PID 1, a detached process is ended and the script goes on' \
        '[[ "$(unshare -Urpf --mount-proc bash -c "source \"$ROOT/functions.sh\"; setsid sleep 60 & sleep 0.5; stop_leftover_processes; sleep 0.2; pgrep -x sleep > /dev/null && echo alive || echo ended" 2> /dev/null)" == ended ]]'
else
    echo '  SKIPPED: this machine does not allow a user namespace, so the PID 1 case did not run'
fi

if [[ $FAILURES -ne 0 ]]; then echo "push configuration: ${FAILURES} failure(s)" >&2; exit 1; fi
echo 'push configuration: only the commit is taken from the checkout'

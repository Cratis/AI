#!/usr/bin/env bash
# fixture-requires-linux: needs bash >= 4.4, GNU date and the worker image's tool set (macOS /bin/bash is 3.2)
# fixture-serial: runs entrypoint.sh code that writes fixed /tmp paths shared with the other serial fixtures
# Copyright (c) Cratis. All rights reserved.
# Licensed under the MIT license. See LICENSE file in the project root for full license information.
# Runs the real entrypoint.sh around a session that committed something, and shows that the delivery
# verification runs once the work is on the remote, that the completed callback says what it found, and that
# nothing it does - failing, hanging, taking the container down with it - loses the work.
#
# The corpus's own verifier is what runs where the outcome is its to decide; a stub stands in for it
# only to observe the environment or to hang. The script runs under `env -i`, because the machine
# this runs on may itself be a worker.
set -u

HERE="$(cd "$(dirname "$0")" && pwd)"
ENTRYPOINT="${HERE}/../entrypoint.sh"
HOOKS="${HERE}/../../../.cratis/ai/hooks"
# shellcheck source=lib/scratch.sh
source "${HERE}/lib/scratch.sh"
scratch_create verify-delivery
ROOT="$SCRATCH_ROOT"
BRANCH="direct/spec-verification"
SCRIPTS=.cratis/ai/hooks/scripts
FAILURES=0

commit() { git -c maintenance.auto=false -c gc.auto=0 -C "$1" -c user.email=a@b.c -c user.name=t commit -q "${@:2}"; }

# Creates the remote. The verifier it holds is the corpus's own, none, or the script given.
seed() {
    rm -rf "$ROOT/upstream.git" "$ROOT/seed"
    git init -q --bare -b main "$ROOT/upstream.git"
    git init -q -b main "$ROOT/seed"
    echo start > "$ROOT/seed/readme.md"
    case "$1" in
        none) ;;
        corpus) mkdir -p "$ROOT/seed/.cratis/ai"; cp -R "$HOOKS" "$ROOT/seed/.cratis/ai/hooks" ;;
        *) mkdir -p "$ROOT/seed/$SCRIPTS"; printf '%s\n' "$1" > "$ROOT/seed/$SCRIPTS/cratis-verify-delivery.mjs" ;;
    esac
    git -C "$ROOT/seed" add -A -f
    commit "$ROOT/seed" -m init
    git -C "$ROOT/seed" push -q "$ROOT/upstream.git" HEAD:refs/heads/main
}

mkdir -p "$ROOT/bin"
printf '#!/bin/sh\nexit 0\n' > "$ROOT/bin/rtk"
cat > "$ROOT/bin/curl" <<STUB
#!/usr/bin/env bash
case "\$*" in
    *'/push-token'*) printf '{"token":"fresh-local-token"}\n' ;;
    *'/callback'*)
        body=\$(cat)
        [[ "\$body" == *'"completed"'* || "\$body" == *'"failed"'* ]] || exit 0
        printf '%s\n' "\$body" > "$ROOT/callback.json"
        git -C "$ROOT/upstream.git" rev-parse --verify --quiet "refs/heads/$BRANCH" > "$ROOT/pushed-at-callback"
        ;;
esac
exit 0
STUB
cat > "$ROOT/bin/claude" <<STUB
#!/usr/bin/env bash
cd "$ROOT/workspace" || exit 1
bash "$ROOT/agent-work" || exit 1
printf '%s\n' '{"type":"result","result":"all done","usage":{"input_tokens":1,"output_tokens":2},"total_cost_usd":0.5,"duration_ms":10}'
exit "\$(cat "$ROOT/agent-exit")"
STUB
chmod +x "$ROOT/bin/rtk" "$ROOT/bin/curl" "$ROOT/bin/claude"

COMMIT='git -c maintenance.auto=false -c gc.auto=0 -c user.email=a@b.c -c user.name=agent commit -q'
# A fixture is never the first process, so only that check is taken out.
sed -e '/^require_first_process$/d' -e "s#/workspace#${ROOT}/workspace#g" "$ENTRYPOINT" > "$ROOT/entrypoint.sh"

# start <agent work> [agent exit] [NAME=value...] - runs a worker in the background as $WORKER.
start() {
    printf '%s\n' "$1" > "$ROOT/agent-work"
    printf '%s\n' "${2:-0}" > "$ROOT/agent-exit"
    rm -rf "$ROOT/workspace" "$ROOT/home" "$ROOT/callback.json" "$ROOT/pushed-at-callback" "$ROOT/verifying"
    rm -f /tmp/claude-in /tmp/claude-exit /tmp/claude-stream.jsonl
    mkdir -p "$ROOT/home"
    env -i HOME="$ROOT/home" PATH="$ROOT/bin:$(dirname "$(command -v node)"):/usr/local/bin:/usr/bin:/bin" \
        DIRECT_REPOSITORY_URL="$ROOT/upstream.git" DIRECT_BRANCH="$BRANCH" DIRECT_WORK_ID=spec \
        DIRECT_CALLBACK_URL="https://direct.example/callback" DIRECT_PUSH_TOKEN_URL="https://direct.example/push-token" \
        DIRECT_CALLBACK_TOKEN=local-callback-token GITHUB_TOKEN=local-dispatch-token DIRECT_PROMPT="do the work" "${@:3}" \
        bash "$ROOT/entrypoint.sh" > "$ROOT/worker.log" 2>&1 &
    WORKER=$!
    scratch_track_pid "$WORKER"
}
finish() { wait "$WORKER"; WORKER_STATUS=$?; scratch_untrack_pid "$WORKER"; }
tip() { git -C "$ROOT/upstream.git" rev-parse --verify --quiet "refs/heads/$BRANCH"; }
check() {
    if eval "$2"; then echo "  PASS: $1"; else echo "  FAIL: $1"; FAILURES=$((FAILURES + 1)); tail -15 "$ROOT/worker.log" | sed 's/^/      /'; fi
}
# The callback names the pushed commit with this status, and the branch was there when it was sent.
reports() {
    [[ "$WORKER_STATUS" -eq 0 && -n "$(tip)" && "$(cat "$ROOT/pushed-at-callback")" == "$(tip)" ]] &&
        jq -e --arg status "$1" --arg commit "$(tip)" --arg repository "$ROOT/upstream.git" \
            '.status == "completed" and .verification == [{repository: $repository, commit: $commit, status: $status}]' \
            "$ROOT/callback.json" > /dev/null
}

seed corpus
start "echo more >> readme.md; $COMMIT -am work"; finish
check 'work the corpus verifier accepts is reported verified' 'reports verified'

seed corpus
start "echo more >> readme.md; $COMMIT -am work; echo left > forgotten.md"; finish
check 'work left uncommitted is reported failed, and what was committed is still pushed' 'reports failed'

seed corpus
start "git rm -q $SCRIPTS/cratis-verify-delivery.mjs; $COMMIT -m work"; finish
check 'a run that removes the verifier is reported failed' 'reports failed'

seed none
start "echo more >> readme.md; $COMMIT -am work"; finish
check 'a repository without a verifier is reported unavailable' 'reports unavailable'

seed corpus
start "echo more >> readme.md; $COMMIT -am work; echo left > forgotten.md"; finish
start "true"; finish
check 'a retry with nothing to add verifies the branch the earlier run pushed' 'reports verified && ! grep -q "Pushed $BRANCH" "$ROOT/worker.log"'

seed none
start "true"; finish
check 'a run that committed nothing reports no verification' \
    'jq -e "(.status == \"completed\") and (has(\"verification\") | not)" "$ROOT/callback.json" > /dev/null && [[ -z "$(tip)" ]]'

OBSERVING="import { execFileSync } from 'node:child_process';
import { writeFileSync } from 'node:fs';
const pushed = execFileSync('git', ['-C', '$ROOT/upstream.git', 'for-each-ref', 'refs/heads/$BRANCH']).toString();
writeFileSync('$ROOT/verifying', JSON.stringify({ pushed, leaked: Object.entries(process.env).filter(([, value]) => /local-(callback|dispatch)-token/.test(value)).map(([name]) => name) }));"
seed "$OBSERVING"
start "echo more >> readme.md; $COMMIT -am work"; finish
check 'the work is on the remote before the verifier runs' 'reports verified && jq -e ".pushed != \"\"" "$ROOT/verifying" > /dev/null'
check 'the verifier sees no credential' 'jq -e ".leaked == []" "$ROOT/verifying" > /dev/null'

seed "$OBSERVING"
start "echo more >> readme.md; $COMMIT -am work" 1; finish
check 'a failed session is pushed without being verified' \
    '[[ -n "$(tip)" && ! -e "$ROOT/verifying" ]] && jq -e "(.status == \"failed\") and (has(\"verification\") | not)" "$ROOT/callback.json" > /dev/null'

HANGING="import { writeFileSync } from 'node:fs';
writeFileSync('$ROOT/verifying', String(process.pid));
setTimeout(() => {}, 60000);"
seed "$HANGING"
start "echo more >> readme.md; $COMMIT -am work" 0 CRATIS_VERIFY_DEADLINE_SECONDS=1; finish
check 'a verification past its deadline is reported timed-out' 'reports timed-out'

seed "$HANGING"
start "echo more >> readme.md; $COMMIT -am work"
waited=0
while [[ ! -s "$ROOT/verifying" && $waited -lt 300 ]]; do sleep 0.1; waited=$((waited + 1)); done
stopped_at=$SECONDS
kill -TERM "$WORKER"; finish
check 'a worker stopped while verifying exits at once with its work saved' '[[ -n "$(tip)" && $WORKER_STATUS -eq 143 && $((SECONDS - stopped_at)) -lt 20 ]]'
check 'the stopped verification does not outlive the worker' '! kill -0 "$(cat "$ROOT/verifying")" 2>/dev/null'

# What a memory limit does to the container: no trap runs, so only what was pushed already survives.
seed "$HANGING"
start "echo more >> readme.md; $COMMIT -am work"
waited=0
while [[ ! -s "$ROOT/verifying" && $waited -lt 300 ]]; do sleep 0.1; waited=$((waited + 1)); done
kill -KILL "$WORKER"; finish 2>/dev/null
kill -KILL "$(cat "$ROOT/verifying")" 2>/dev/null
check 'a worker killed while verifying has its work saved' '[[ -n "$(tip)" && $WORKER_STATUS -eq 137 ]]'

start "true" 0 CRATIS_VERIFY_DEADLINE_SECONDS=soon; finish
check 'an invalid deadline is refused before the session starts' \
    '[[ $WORKER_STATUS -ne 0 ]] && jq -e ".detail | startswith(\"[verify-config]\")" "$ROOT/callback.json" > /dev/null && [[ ! -d "$ROOT/workspace" ]]'

echo
[[ $FAILURES -eq 0 ]] && echo OK || echo "FAILED (${FAILURES})"
exit "$FAILURES"

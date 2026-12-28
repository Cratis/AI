#!/usr/bin/env bash
# Copyright (c) Cratis. All rights reserved.
# Licensed under the MIT license. See LICENSE file in the project root for full license information.
# Exercises the real entrypoint with a local bundle and hermetic CLI/HTTP doubles. Temporary
# container paths and GNU time are relocated so this fixture also runs on a non-Linux workstation.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
# shellcheck source=lib/scratch.sh
source "$HERE/lib/scratch.sh"
scratch_create bundle-diff
ROOT="$SCRATCH_ROOT"
mkdir -p "$ROOT/bin" "$ROOT/tmp" "$ROOT/shm"
cp -R "$HERE/../contracts" "$ROOT/contracts"
cp "$HERE/../callback-broker.mjs" "$ROOT/callback-broker.mjs"
CORRELATION=$(jq -c '.correlation + {nested: {feature: 7}}' "$ROOT/contracts/agent-worker-result.sample.json")
mkfifo "$ROOT/hold"
git init -qb main "$ROOT/seed"
git -C "$ROOT/seed" config user.name fixture
git -C "$ROOT/seed" config user.email fixture@localhost
printf 'baseline\n' > "$ROOT/seed/committed.txt"
printf 'baseline\n' > "$ROOT/seed/edited.txt"
printf 'caf\351 baseline\n' > "$ROOT/seed/legacy.txt"
git -C "$ROOT/seed" add -A
git -c maintenance.auto=false -c gc.auto=0 -C "$ROOT/seed" commit -qm baseline
BASE=$(git -C "$ROOT/seed" rev-parse HEAD)
git -C "$ROOT/seed" bundle create "$ROOT/baseline.bundle" --all
jq -cn --arg base "$BASE" '{baseCommit: $base}' > "$ROOT/request.json"
# Only container-specific paths are changed, and the check for being the first process, which a fixture never is.
sed -e '/^require_first_process$/d' -e "s#/tmp/#$ROOT/tmp/#g" -e "s#/workspace#$ROOT/workspace#g" \
    -e "s#/usr/bin/time#$ROOT/bin/time#g" -e "s#/dev/shm#$ROOT/shm#g" \
    -e "s#/usr/local/share/direct/pi-extension-allow-list.sh#$HERE/../pi-extensions/allow-list.sh#g" \
    -e "s#/usr/local/lib/direct-progress-mcp/callback-broker.mjs#$ROOT/callback-broker.mjs#g" \
    -e 's#^stop_leftover_processes() {$#&\n    echo stop >> "$BUNDLE_FIXTURE_ROOT/order.log"#' \
    "$HERE/../entrypoint.sh" > "$ROOT/entrypoint.sh"
grep -q 'echo stop' "$ROOT/entrypoint.sh"
printf '#!/bin/sh\nexit 0\n' > "$ROOT/bin/rtk"
# Storage selection is covered by credential-files-on-tmpfs.sh.
cat > "$ROOT/bin/stat" <<'STUB'
#!/usr/bin/env bash
if [[ "$1 $2 $3" == '-f -c %T' ]]; then echo tmpfs; exit 0; fi
exec /usr/bin/stat "$@"
STUB
# Keep FIFO writers alive on BSD as well as GNU sleep; no production code is changed.
cat > "$ROOT/bin/sleep" <<'STUB'
#!/usr/bin/env bash
if [[ "$1" == infinity ]]; then
    exec 8<> "$BUNDLE_FIXTURE_ROOT/hold"
    read -r -u 8 unused
else
    exec /bin/sleep "$@"
fi
STUB
cat > "$ROOT/bin/time" <<'STUB'
#!/usr/bin/env bash
while [[ "$1" != -- ]]; do shift; done
shift
exec "$@"
STUB
# BSD date does not implement milliseconds. The elapsed-duration contract still gets real time.
cat > "$ROOT/bin/date" <<'STUB'
#!/usr/bin/env bash
if [[ "$1" == +%s%3N ]]; then printf '%s000\n' "$(/bin/date +%s)"; else exec /bin/date "$@"; fi
STUB
REAL_GIT=$(command -v git)
REAL_JQ=$(command -v jq)
# Plant faults after generation/JSON decoding to exercise the fail-closed encoding guards.
cat > "$ROOT/bin/git" <<'STUB'
#!/usr/bin/env bash
echo git >> "$BUNDLE_FIXTURE_ROOT/order.log"
if [[ "$FIXTURE_CASE" == invalid-diff && " $* " == *' --binary '* ]]; then
    "$FIXTURE_GIT" "$@" || exit $?
    printf '\377'
elif [[ "$FIXTURE_CASE" == too-many-files && " $* " == *' --name-only '* ]]; then
    for ((i=0; i<10001; i++)); do printf 'file-%s\0' "$i"; done
else
    exec "$FIXTURE_GIT" "$@"
fi
STUB
cat > "$ROOT/bin/jq" <<'STUB'
#!/usr/bin/env bash
if [[ "$FIXTURE_CASE" == json-corruption && "$1" == -j && "$*" == *result.json* ]]; then
    "$FIXTURE_JQ" "$@" || exit $?
    printf 'corrupted'
else
    exec "$FIXTURE_JQ" "$@"
fi
STUB
cat > "$ROOT/bin/curl" <<'STUB'
#!/usr/bin/env bash
set -euo pipefail
root="$BUNDLE_FIXTURE_ROOT" url= data= dest= auth= timeout= retries= retry_time=
while [[ $# -gt 0 ]]; do
    case "$1" in
        http://fixture/*) url="$1" ;;
        -d|--data-binary) shift; data="$1" ;;
        -o) shift; dest="$1" ;;
        -H) shift; [[ "$1" != Authorization:* ]] || auth="$1" ;;
        --max-time) shift; timeout="$1" ;;
        --retry) shift; retries="$1" ;;
        --retry-max-time) shift; retry_time="$1" ;;
    esac
    shift
done
[[ "$auth" == 'Authorization: Bearer callback-secret' ]]
case "$url" in
    */bundle) cp "$root/baseline.bundle" "$dest"; printf 'GET\n' >> "$root/http.log" ;;
    */evidence)
        [[ "$timeout" == 3 && "$retries" == 1 && "$retry_time" == 5 ]]
        cat "${data#@}" >> "$root/evidence.jsonl"
        [[ "$FIXTURE_CASE" != evidence-down ]] || exit 22
        exit 0 ;;
    *)
        if [[ "$data" == @- ]]; then body=$(cat); else body=$(cat "${data#@}"); fi
        case "$url" in
            */result|*/progress) [[ -n "$timeout" && -n "$retry_time" && $((timeout + retry_time)) -lt 60 ]] ;;
        esac
        if [[ "$url" == */result ]]; then
            echo post >> "$root/order.log"
            printf '%s' "$body" > "$root/check-result.json"
            printf '%s' "${DIRECT_CORRELATION:-}" > "$root/check-correlation.json"
            node "$root/contracts/check-result.mjs" --correlation "$root/check-correlation.json" "$root/check-result.json"
        fi
        if [[ "$FIXTURE_CASE" == stalled-result && "$url" == */result && "$(jq -r .structured.outcome <<< "$body")" == Completed ]] ||
           [[ "$FIXTURE_CASE" == delivered-then-termination && "$url" == */progress && "$(jq -r .phase <<< "$body")" == diffReady ]]; then
            printf 'ready\n' > "$root/ready"
            exec 8<> "$root/hold"
            read -r -u 8 unused
        fi
        printf '%s\n' "$body" >> "$root/http.jsonl"
        case "$url" in
            */result) printf '%s' "$body" > "$root/result.json"; [[ "$FIXTURE_CASE" != delivery-failure ]] || exit 22 ;;
            */progress) [[ "$FIXTURE_CASE" != progress-failure ]] || exit 22 ;;
        esac ;;
esac
STUB
cat > "$ROOT/bin/agent" <<'STUB'
#!/usr/bin/env bash
set -euo pipefail
root="$BUNDLE_FIXTURE_ROOT"
printf '%s\n' "$*" > "$root/agent-args"
[[ -z "$(git remote)" ]]
if [[ "$DIRECT_HARNESS" == claude-code ]]; then
    read -r prompt
    cp "$root/tmp/mcp-config.json" "$root/mcp.json"
fi
if [[ "$FIXTURE_CASE" != empty ]]; then
    printf 'committed change\n' > committed.txt
    git add committed.txt
    git -c maintenance.auto=false -c gc.auto=0 commit -qm 'Agent commit'
    printf 'uncommitted change\n' > edited.txt
    printf 'untracked change\n' > 'new file.txt'
    printf '\000\001\377' > binary.dat
fi
case "$FIXTURE_CASE" in
    excluded-artifacts)
        printf 'ignored-info.txt\n' >> .git/info/exclude
        printf 'ignored-config.txt\n' > "$HOME/fixture-excludes"
        git config core.excludesFile '~/fixture-excludes'
        printf 'local artifact\n' > ignored-info.txt
        printf 'configured artifact\n' > ignored-config.txt ;;
    latin1)
        printf 'caf\340 changed\n' > legacy.txt
        printf 'new caf\351\n' > latin1.txt
        printf 'glob caf\351\n' > 'latin[1]*.txt'
        # macOS filesystems reject non-UTF-8 path names; Linux exercises git's octal path quoting.
        [[ "$(uname)" != Linux ]] || printf 'name caf\351\n' > $'invalid-\351.txt'
        printf '* diff\n' > .gitattributes ;;
    large) printf '%140000s' '' > large.txt ;;
    structured) printf '{"outcome":"Completed","summary":"Agent summary","gaps":["gap"],"selfChecks":["advisory"],"touchedFiles":["lie"]}' > "$DIRECT_STRUCTURED_RESULT_FILE" ;;
    mixed-items) jq -cn '{gaps: ["gap", {code: 7}, 42, null, true, ["nested"]], selfChecks: [null, {check: "build"}, 2, "kept"]}' > "$DIRECT_STRUCTURED_RESULT_FILE" ;;
    long-text) node -e 'require("node:fs").writeFileSync(process.env.DIRECT_STRUCTURED_RESULT_FILE, JSON.stringify({summary:"é".repeat(8200), gaps:["x".repeat(8200)]}))' ;;
    unicode-text) node -e 'require("node:fs").writeFileSync(process.env.DIRECT_STRUCTURED_RESULT_FILE, JSON.stringify({summary:"😀".repeat(4200)}))' ;;
    many-checks) jq -cn '{selfChecks: [range(1500) | tostring]}' > "$DIRECT_STRUCTURED_RESULT_FILE" ;;
    verbose-checks|opaque-numbers) jq -cn '{selfChecks: [range(100) | "x" * 1000]}' > "$DIRECT_STRUCTURED_RESULT_FILE" ;;
    oversized-metadata) jq -cn '{gaps: [range(1000) | "x" * 100]}' > "$DIRECT_STRUCTURED_RESULT_FILE" ;;
    refused) printf '{"outcome":"Refused"}' > "$DIRECT_STRUCTURED_RESULT_FILE" ;;
    malformed) printf 'not json' > "$DIRECT_STRUCTURED_RESULT_FILE" ;;
    cancelled|index-lock)
        if [[ "$FIXTURE_CASE" == index-lock ]]; then
            touch .git/index.lock
            printf 'half-written-index' > .git/index
        fi
        cp .git/index "$root/agent-index"
        printf 'ready\n' > "$root/ready"
        exec 8<> "$root/hold"
        read -r -u 8 unused
        exit 1 ;;
    agent-failure) exit 9 ;;
esac
cp .git/index "$root/agent-index"
if [[ "$DIRECT_HARNESS" == pi ]]; then
    while read -r command; do
        case "$(jq -r .type <<< "$command")" in
            prompt) printf '%s\n' '{"type":"message_end","message":{"role":"assistant","stopReason":"stop"}}' '{"type":"agent_settled"}' ;;
            get_last_assistant_text) printf '%s\n' '{"type":"response","id":"direct-final-text","data":{"text":"all done"}}' ;;
            get_session_stats) printf '%s\n' '{"type":"response","id":"direct-final-stats","data":{"tokens":{"input":3,"output":2},"cost":0.5}}' ;;
        esac
    done
elif [[ "$DIRECT_HARNESS" == copilot ]]; then
    printf '%s\n' '{"text":"all done","usage":{"input_tokens":3,"output_tokens":2}}'
elif [[ "$FIXTURE_CASE" == evidence || "$FIXTURE_CASE" == evidence-down ]]; then
    cat <<'JSON'
{"type":"system","subtype":"init","tools":["Bash","Read","Task"],"model":"claude-sonnet-4-6"}
{"type":"assistant","message":{"id":"main","content":[{"type":"tool_use","id":"bash-1","name":"Bash","input":{"command":"CANARY-431"}},{"type":"tool_use","id":"unknown-1","name":"CANARY_TOOL"}]}}
{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"bash-1","is_error":true,"content":"CANARY-431"}]}}
{"type":"assistant","parent_tool_use_id":"task-1","message":{"id":"subagent","content":[{"type":"tool_use","id":"read-1","name":"Read"}]}}
{"type":"result","subtype":"success","result":"all done","usage":{"input_tokens":1,"output_tokens":2,"cache_creation_input_tokens":1,"cache_read_input_tokens":1},"total_cost_usd":0.5,"duration_ms":10}
JSON
else
    printf '%s\n' '{"type":"result","result":"all done","usage":{"input_tokens":3,"output_tokens":2},"total_cost_usd":0.5,"duration_ms":10}'
fi
STUB
chmod +x "$ROOT/bin/"*
for harness in claude pi copilot; do cp "$ROOT/bin/agent" "$ROOT/bin/$harness"; done
PATH_FOR_WORKER="$ROOT/bin:$PATH"
CASES=0
run_worker() {
    local label="$1" harness="${2:-claude-code}"
    shift 2
    rm -rf "${ROOT:?}/workspace" "${ROOT:?}/home" "${ROOT:?}/tmp"
    rm -f "$ROOT/result.json" "$ROOT/http.jsonl" "$ROOT/http.log" "$ROOT/agent-args" "$ROOT/mcp.json" "$ROOT/agent-index"
    rm -f "$ROOT/evidence.jsonl"
    mkdir -p "$ROOT/home" "$ROOT/tmp"
    : > "$ROOT/http.jsonl"
    env -i HOME="$ROOT/home" PATH="$PATH_FOR_WORKER" TMPDIR="$ROOT/tmp" BUNDLE_FIXTURE_ROOT="$ROOT" \
        FIXTURE_CASE="$label" FIXTURE_GIT="$REAL_GIT" FIXTURE_JQ="$REAL_JQ" DIRECT_RUN_MODE=bundle-diff DIRECT_HARNESS="$harness" \
        DIRECT_BUNDLE_URL=http://fixture/bundle DIRECT_RESULT_URL=http://fixture/result \
        DIRECT_REQUEST_FILE="$ROOT/request.json" DIRECT_PROMPT='do the work' DIRECT_MODEL=fixture \
        DIRECT_PROGRESS_URL=http://fixture/progress DIRECT_CALLBACK_URL=http://fixture/callback \
        DIRECT_CALLBACK_TOKEN=callback-secret DIRECT_CORRELATION="$CORRELATION" \
        DIRECT_WORK_ID=run-1 "$@" bash "$ROOT/entrypoint.sh" > "$ROOT/$label.log" 2>&1 &
    WORKER=$!
    scratch_track_pid "$WORKER"
}
await_worker() {
    STATUS=0
    wait "$WORKER" || STATUS=$?
    scratch_untrack_pid "$WORKER"
    CASES=$((CASES + 1))
}
check_diff() {
    jq -e '.structured.outcome == "Completed" and (.structured.touchedFiles | sort) == ["binary.dat","committed.txt","edited.txt","new file.txt"] and .correlation.nested.feature == 7 and .usage.inputTokens == 3' "$ROOT/result.json" >/dev/null
    jq -j .diff "$ROOT/result.json" > "$ROOT/received.diff"
    hash=$(shasum -a 256 "$ROOT/received.diff"); hash="${hash%% *}"
    [[ "$(jq -r .sha256 "$ROOT/result.json")" == "$hash" ]]
    git -C "$ROOT/seed" apply --check "$ROOT/received.diff"
    jq -se '[.[] | select(.kind == "phase") | .phase] == ["started","cloned","agentRunning","diffReady"] and [.[] | select(.kind == "phase") | .sequence] == [1,2,3,4] and all(.[] | select(.kind == "phase"); .schemaVersion == 1 and .runId == "run-1" and .correlation.session == "293f2084-f860-4d5a-bd6b-89b5b7894281") and (map(.structured.outcome // .phase // .status)) == ["started","cloned","started","agentRunning","Completed","diffReady","completed"]' "$ROOT/http.jsonl" >/dev/null
}
run_worker structured claude-code DIRECT_CONTEXT_MCP_URL=http://fixture/context DIRECT_CONTEXT_MCP_TOKEN=context-secret
await_worker
[[ $STATUS == 0 ]]
check_diff
cmp "$ROOT/agent-index" "$ROOT/workspace/.git/index"
jq -e '.structured.summary == "Agent summary" and .structured.gaps == ["gap"] and .structured.selfChecks == ["advisory"]' "$ROOT/result.json" >/dev/null
jq -e '.mcpServers.context.command == "node" and (.mcpServers.context | has("headers") | not)' "$ROOT/mcp.json" >/dev/null
jq -e '.url == "http://fixture/context" and .headers.Authorization == "Bearer context-secret"' "$(jq -r '.mcpServers.context.args[-1]' "$ROOT/mcp.json")" >/dev/null
if grep -q 'context-secret\|callback-secret' "$ROOT/mcp.json"; then
    echo 'FAIL: MCP configuration contains a credential value' >&2
    exit 1
fi
run_worker evidence claude-code DIRECT_EVIDENCE_URL=http://fixture/evidence
await_worker
[[ $STATUS == 0 ]]
check_diff
[[ $(wc -l < "$ROOT/evidence.jsonl") -eq 1 ]]
jq -e '.kind == "session" and .harness == "claude-code" and .runId == "run-1"
    and .correlation.session == "293f2084-f860-4d5a-bd6b-89b5b7894281"
    and .payload.exitCode == 0 and .payload.subagents == 1
    and .payload.usage.cacheCreationInputTokens == 1 and .payload.usage.cacheReadInputTokens == 1
    and (any(.payload.tools[]; .tool == "Bash" and .calls == 1 and .errors == 1))
    and (any(.payload.tools[]; .tool == "Read" and .subagentCalls == 1))
    and (any(.payload.tools[]; .tool == "other" and .calls == 1))' "$ROOT/evidence.jsonl" >/dev/null
if grep -Eq 'CANARY|do the work|callback-secret|uncommitted change' "$ROOT/evidence.jsonl"; then
    echo 'FAIL: execution evidence contains private data' >&2
    exit 1
fi

run_worker evidence-down claude-code DIRECT_EVIDENCE_URL=http://fixture/evidence
await_worker
[[ $STATUS == 0 && -s "$ROOT/evidence.jsonl" ]]
check_diff

for harness in pi copilot; do
    run_worker "$harness" "$harness"
    await_worker
    [[ $STATUS == 0 ]]
    check_diff
    [[ "$(jq -r .usage.harness "$ROOT/result.json")" == "$harness" ]]
    [[ "$(cat "$ROOT/agent-args")" != *mcp* ]]
    if [[ "$harness" == pi ]]; then
        [[ "$(cat "$ROOT/agent-args")" == *'@gotgenes/pi-anthropic-auth'* ]]
        [[ "$(cat "$ROOT/agent-args")" == *'@narumitw/pi-lsp'* ]]
    fi
done
run_worker excluded-artifacts claude-code
await_worker
[[ $STATUS == 0 && -s "$ROOT/workspace/ignored-info.txt" && -s "$ROOT/workspace/ignored-config.txt" ]]
check_diff
jq -e '(.diff | contains("ignored-info.txt") or contains("ignored-config.txt") | not) and (.structured.touchedFiles | index("new file.txt")) != null' "$ROOT/result.json" >/dev/null
cmp "$ROOT/agent-index" "$ROOT/workspace/.git/index"
for label in mixed-items long-text unicode-text many-checks verbose-checks oversized-metadata opaque-numbers; do
    extras=()
    if [[ "$label" == opaque-numbers ]]; then
        opaque='{"opaqueId":9007199254740993,"decimal":1.50,"exponent":1e3,"9":"nine","2":"two"}'
        extras=("DIRECT_CORRELATION=$opaque")
    fi
    run_worker "$label" claude-code "${extras[@]}"
    await_worker
    [[ $STATUS == 0 ]]
    [[ "$label" == opaque-numbers ]] || check_diff
    case "$label" in
        mixed-items) jq -e '.structured.gaps == ["gap", "{\"code\":7}", "42", "true", "[\"nested\"]"] and .structured.selfChecks == ["{\"check\":\"build\"}", "2", "kept"]' "$ROOT/result.json" >/dev/null ;;
        long-text) jq -e '(.structured.summary | length) == 8192 and (.structured.summary | endswith("…")) and (.structured.gaps[0] | length) == 8192 and (.structured.gaps[0] | endswith("…"))' "$ROOT/result.json" >/dev/null ;;
        unicode-text) node -e 'const s=JSON.parse(require("node:fs").readFileSync(process.argv[1])).structured.summary; if(s.length>8192 || s!=="😀".repeat(4095)+"…") process.exit(1)' "$ROOT/result.json" ;;
        many-checks) jq -e '.structured.selfChecks == [range(1000) | tostring]' "$ROOT/result.json" >/dev/null ;;
        verbose-checks|opaque-numbers) jq -e '(.structured.selfChecks | length) < 100 and (.structured.selfChecks[-1] | test("trailing selfChecks items dropped to fit metadata"))' "$ROOT/result.json" >/dev/null ;;
        oversized-metadata) jq -e '(.structured.gaps | length) < 1000 and (.structured.gaps[-1] | test("trailing gaps items dropped to fit metadata"))' "$ROOT/result.json" >/dev/null ;;
    esac
    if [[ "$label" == opaque-numbers ]]; then
        printf '%s' "$opaque" > "$ROOT/opaque.json"
        jq -cn --slurpfile correlation "$ROOT/opaque.json" '$correlation[0]' > "$ROOT/expected-correlation.json"
        node --input-type=module - "$ROOT/contracts/result-json.mjs" "$ROOT/result.json" "$ROOT/expected-correlation.json" <<'NODE'
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
const { members, rawMember } = await import(process.argv[2]);
const json = readFileSync(process.argv[3], 'utf8');
assert.equal(rawMember(json, members(json), 'correlation'), readFileSync(process.argv[4], 'utf8').trim());
NODE
    fi
done
for label in empty refused malformed; do
    run_worker "$label" claude-code
    await_worker
    [[ $STATUS == 0 ]]
    case "$label" in
        empty) jq -e '.diff == "" and .structured.outcome == "NoChanges" and .structured.touchedFiles == []' "$ROOT/result.json" >/dev/null ;;
        refused) jq -e '.structured.outcome == "Refused"' "$ROOT/result.json" >/dev/null ;;
        malformed) jq -e '.structured.summary == "all done" and .structured.selfChecks == []' "$ROOT/result.json" >/dev/null ;;
    esac
done
for label in large progress-failure invalid-correlation missing-correlation opaque-correlation; do
    extras=()
    case "$label" in
        invalid-correlation) extras=(DIRECT_CORRELATION=invalid) ;;
        missing-correlation) extras=(DIRECT_CORRELATION=) ;;
        opaque-correlation) extras=('DIRECT_CORRELATION={"session":"spec","nested":{"feature":7}}') ;;
    esac
    run_worker "$label" claude-code "${extras[@]}"
    await_worker
    [[ $STATUS == 0 ]]
    case "$label" in
        large) jq -e '(.diff | length) > 140000 and (.structured.touchedFiles | index("large.txt")) != null' "$ROOT/result.json" >/dev/null ;;
        progress-failure) check_diff ;;
        invalid-correlation|missing-correlation) jq -e '.correlation == {}' "$ROOT/result.json" >/dev/null ;;
        opaque-correlation) jq -e '.correlation == {session:"spec",nested:{feature:7}}' "$ROOT/result.json" >/dev/null ;;
    esac
done
for invalid in missing absent; do
    if [[ "$invalid" == missing ]]; then printf '{}' > "$ROOT/request.json"; else jq -cn '{baseCommit: "0000000000000000000000000000000000000000"}' > "$ROOT/request.json"; fi
    run_worker invalid-base claude-code
    await_worker
    [[ $STATUS == 1 && ! -f "$ROOT/agent-args" && ! -f "$ROOT/result.json" ]]
    jq -se 'any(.[]; .status == "failed")' "$ROOT/http.jsonl" >/dev/null
done
jq -cn --arg base "$BASE" '{baseCommit: $base}' > "$ROOT/request.json"
for credential in GITHUB_TOKEN GH_TOKEN DIRECT_PUSH_TOKEN_URL DIRECT_CLONE_CREDENTIALS DIRECT_REPOSITORY_URL DIRECT_REPOSITORY_URLS DIRECT_REPOSITORY_CHECKOUTS DIRECT_BRANCH DIRECT_FETCH_BRANCHES; do
    run_worker credential claude-code "$credential="
    await_worker
    [[ $STATUS == 1 && ! -d "$ROOT/workspace" && ! -f "$ROOT/http.log" ]]
    jq -se 'any(.[]; .status == "failed" and (.detail | startswith("Bundle-diff mode refuses")))' "$ROOT/http.jsonl" >/dev/null
done
run_worker latin1 claude-code
await_worker
[[ $STATUS == 0 ]]
jq -j .diff "$ROOT/result.json" > "$ROOT/received.diff"
hash=$(shasum -a 256 "$ROOT/received.diff"); hash="${hash%% *}"
[[ "$(jq -r .sha256 "$ROOT/result.json")" == "$hash" ]]
# Apply in a separate synthetic repository and compare the exact bytes, not decoded text.
git clone -q "$ROOT/seed" "$ROOT/applied"
git -C "$ROOT/applied" apply "$ROOT/received.diff"
paths=(legacy.txt latin1.txt 'latin[1]*.txt')
[[ "$(uname)" != Linux ]] || paths+=($'invalid-\351.txt')
for path in "${paths[@]}"; do cmp "$ROOT/workspace/$path" "$ROOT/applied/$path"; done
cmp "$ROOT/agent-index" "$ROOT/workspace/.git/index"
for label in delivery-failure agent-failure invalid-diff json-corruption too-many-files oversized-usage; do
    extras=()
    [[ "$label" != oversized-usage ]] || extras=("DIRECT_MODEL=$(printf '%8300s' '' | tr ' ' x)")
    run_worker "$label" claude-code "${extras[@]}"
    await_worker
    [[ $STATUS == 1 ]]
    jq -se 'any(.[]; .status == "failed") and all(.[]; .status != "completed" and .phase != "diffReady")' "$ROOT/http.jsonl" >/dev/null
    [[ "$label" == delivery-failure || ! -f "$ROOT/result.json" ]]
    case "$label" in
        invalid-diff) jq -se 'any(.[]; .detail == "Could not deliver the result: diff is not valid UTF-8")' "$ROOT/http.jsonl" >/dev/null ;;
        json-corruption) jq -se 'any(.[]; .detail == "Could not deliver the result: decoded diff checksum does not match")' "$ROOT/http.jsonl" >/dev/null ;;
        too-many-files) jq -se 'any(.[]; .detail == "Could not deliver the result: structured.touchedFiles: exceeds 10000 items")' "$ROOT/http.jsonl" >/dev/null ;;
        oversized-usage) jq -se 'any(.[]; .detail == "Could not deliver the result: usage: raw JSON exceeds 8192 characters")' "$ROOT/http.jsonl" >/dev/null ;;
    esac
done
mkfifo "$ROOT/ready"
exec 9<> "$ROOT/ready"
for label in cancelled index-lock stalled-result delivered-then-termination; do
    run_worker "$label" claude-code
    read -r -t 20 -u 9 ready
    [[ "$ready" == ready ]]
    started=$SECONDS
    kill -TERM "$WORKER"
    # This timer is a deadline, not a delay before asserting on the worker.
    (sleep 15; kill -KILL "$WORKER" 2>/dev/null || true) &
    watchdog=$!
    scratch_track_pid "$watchdog"
    await_worker
    kill "$watchdog" 2>/dev/null || true
    wait "$watchdog" 2>/dev/null || true
    scratch_untrack_pid "$watchdog"
    [[ $STATUS == 143 && $((SECONDS - started)) -lt 15 ]]
    if [[ "$label" == delivered-then-termination ]]; then
        jq -se '[.[] | select(.structured != null) | .structured.outcome] == ["Completed"]' "$ROOT/http.jsonl" >/dev/null
    else
        jq -e '.structured.outcome == "Cancelled" and (.structured.touchedFiles | length) == 4 and (.diff | length) > 0' "$ROOT/result.json" >/dev/null
    fi
    cmp "$ROOT/agent-index" "$ROOT/workspace/.git/index"
done
exec 9>&-
# Git runs filters the agent may have configured, so whatever they started ends before the callback
# token is used to post the result: nothing but the cleanup stands between the last git and the post.
awk '$0 == "post" { posts++; if (previous != "stop") exposed++ } { previous = $0 } END { exit !(posts > 0 && !exposed) }' "$ROOT/order.log" ||
    { echo 'A result was posted while processes started by git could still run' >&2; exit 1; }
printf 'Passed %s bundle-diff cases\n' "$CASES"

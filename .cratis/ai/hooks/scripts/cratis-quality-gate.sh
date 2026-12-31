#!/usr/bin/env bash
# Stop hook — the real quality gate.
#
# Looks at what actually changed in the working tree, runs only the gates that change touches,
# and exits 2 (blocking turn-end, stderr fed back to the model) when one fails. It never edits
# code: it only builds, tests and lints. With no changes it exits silently. An empty plan for
# a changed tree reports on stderr that no product verification was performed, without running gates.
#
# Gate commands are data (quality-gates.json), not code — see that file for the schema.
#
# Environment:
#   CRATIS_HOOKS_SKIP_GATE=1     skip the gate entirely
#   CRATIS_HOOKS_GATE_DRYRUN=1   print the dispatch plan (which gates would run, and why) and exit 0
#   CRATIS_HOOKS_GATES=<path>    use a different gate configuration file
#   CRATIS_HOOKS_GATE_BASE=<sha> select gates from everything changed since this commit, committed work included
#   CRATIS_HOOKS_GATE_REPORT=<path>  append one "RUN|NOOP<TAB>gate<TAB>changed path" line per selected path; a dry run
#                                also appends "PLAN<TAB>gate<TAB>directory<TAB>valid|missing<TAB>key<TAB>command" per gate and directory
#   CRATIS_HOOKS_RECEIPTS=0      neither record nor reuse gate receipts (cratis-receipts.mjs): every selected gate runs
set -euo pipefail

# SCRIPTDIR, not a path relative to the caller: shellcheck resolves a plain relative `source=`
# against the current working directory, and these hooks are linted from wherever CI happens to run.
# shellcheck source=SCRIPTDIR/hook-lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/hook-lib.sh"

[ "${CRATIS_HOOKS_SKIP_GATE:-0}" = "1" ] && exit 0

input="$(hook_read_stdin)"
root="$(hook_repo_root)"
if ! hook_have jq; then
    # Without JSON parsing, still honor Stop re-entry and never block an unchanged tree.
    LC_ALL=C grep -Eq '"stop_hook_active"[[:space:]]*:[[:space:]]*true' <<<"$input" && exit 0
    git -C "$root" rev-parse --git-dir >/dev/null 2>&1 || exit 0
    [ -n "$(git -C "$root" status --porcelain --untracked-files=normal 2>/dev/null || true)" ] || exit 0
    {
        printf 'BLOCKED by cratis-quality-gate: jq is not installed, so no quality gates ran on this change.\n'
        hook_jq_install_hint
        printf '\nA person who accepts ending turns without the gate sets CRATIS_HOOKS_SKIP_GATE=1 in the environment the agent\n'
        printf 'harness was started from; setting it inside the command has no effect.\n'
    } >&2
    [ "${CRATIS_HOOKS_GATE_DRYRUN:-0}" = "1" ] && exit 0
    exit 2
fi

# Never re-enter: Claude Code sets stop_hook_active when the previous Stop hook already
# blocked and the model is continuing. Blocking again would loop forever.
if [ -n "$input" ] && [ "$(hook_json "$input" '.stop_hook_active')" = "true" ]; then
    exit 0
fi

here="$(cd -P "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
export CRATIS_HOOKS_SCRIPTS_DIR="$here"
config="${CRATIS_HOOKS_GATES:-$here/quality-gates.json}"
dryrun="${CRATIS_HOOKS_GATE_DRYRUN:-0}"

[ -f "$config" ] || {
    printf 'cratis-quality-gate: configuration not found: %s — no gates ran. Shipped defaults: .cratis/ai/hooks/scripts/quality-gates.json; project overrides: .cratis/ai/quality-gates.project.json (merged by gate id). CRATIS_HOOKS_GATES replaces the defaults.\n' "$config" >&2
    exit 0
}
jq -e . "$config" >/dev/null 2>&1 || {
    printf 'cratis-quality-gate: %s is not valid JSON — gate skipped.\n' "$config" >&2
    exit 0
}

# ── Project-owned overrides ──────────────────────────────────────────────────
# Where a repository's own answer to "which directory does this gate build in" lives. It is
# outside the managed tree on purpose: a repository that instead edits the managed
# quality-gates.json mixes project facts into Cratis-owned content, so the next managed update
# either reports drift or silently discards the repository's own configuration. The override
# states only what differs, keyed by gate id, and nothing here needs a script fork. An entry with a new id
# that states both "changed" and "command" is a gate of the repository's own and runs after the managed ones.
#
# The merge is shallow (a patch field replaces the base field), with one exception: a patch that
# replaces `command` but does not state `requires` also drops the base gate's
# requires.packageScripts. Those scripts guard the base command; keeping them would make the
# overriding repository's own command a silent NO-OP whenever it lacks e.g. g:compile.
overrides="$root/.cratis/ai/quality-gates.project.json"
if [ -f "$overrides" ]; then
    if jq -e . "$overrides" >/dev/null 2>&1; then
        merged="$(mktemp "${TMPDIR:-/tmp}/cratis-quality-gates.XXXXXX")"
        if jq -s '
            .[0] as $base | .[1] as $over
            | ($over.gates // []) as $gates
            | def is_gate: (.id | type == "string") and (.changed | type == "array") and (.command | type == "array");
            def patched($gate; $patch):
                ($gate + ($patch | del(.id))) as $m
                | if ($patch | has("command")) and (($patch | has("requires")) | not) and ($m.requires != null)
                  then $m | .requires |= del(.packageScripts)
                  else $m end;
            $base
            + ($over | del(.gates))
            + { gates: ([ $base.gates[] as $gate
                | ($gates | map(select(.id == $gate.id)) | first) as $patch
                | if $patch == null then $gate else patched($gate; $patch) end ]
                + [ $gates[] | select(.id as $id | [$base.gates[].id] | index($id) | not) | select(is_gate) ]) }
        ' "$config" "$overrides" >"$merged" 2>/dev/null; then
            unknown="$(jq -r --slurpfile base "$config" '[.gates // [] | .[] | select(((.changed | type == "array") and (.command | type == "array")) | not) | .id] - [$base[0].gates[].id] | .[]' "$overrides" 2>/dev/null || true)"
            [ -n "$unknown" ] && printf 'cratis-quality-gate: %s overrides unknown gate(s) and they were ignored: %s. A project gate with the id of a shipped gate patches it; any other gate runs only with an "id", a "changed" array of file globs and a "command" array.\n' \
                "${overrides#"$root"/}" "$(printf '%s' "$unknown" | tr '\n' ' ')" >&2
            config="$merged"
        else
            rm -f "$merged"
            printf 'cratis-quality-gate: %s could not be merged — managed gates used unchanged.\n' \
                "${overrides#"$root"/}" >&2
        fi
    else
        printf 'cratis-quality-gate: %s is not valid JSON — managed gates used unchanged.\n' \
            "${overrides#"$root"/}" >&2
    fi
fi

[ "$(jq -r '.enabled // true' "$config")" = "true" ] || exit 0

# ── What changed in the working tree ─────────────────────────────────────────
git -C "$root" rev-parse --git-dir >/dev/null 2>&1 || exit 0
gate_base="${CRATIS_HOOKS_GATE_BASE:-HEAD}"
gate_report="${CRATIS_HOOKS_GATE_REPORT:-}"
# These configure this run only. A gate that runs this script itself, as the specs of a repository
# with its own hooks do, must not inherit them; the managed model gate gets the base by its own name.
unset CRATIS_HOOKS_GATE_BASE CRATIS_HOOKS_GATE_REPORT CRATIS_GATE_DELIVERY_BASE
# A gate that narrows what it checks to what a change can reach compares with this commit. A turn-end run narrows by the
# whole branch, not only by what is uncommitted, so the receipt it records also covers what delivery will ask for.
narrow_base="$gate_base"
if [ "$gate_base" = HEAD ]; then
    default_ref=""
    for candidate in "$(git -C "$root" symbolic-ref --quiet refs/remotes/origin/HEAD 2>/dev/null || true)" refs/remotes/origin/main refs/remotes/origin/master; do
        [ -n "$candidate" ] && git -C "$root" rev-parse --verify --quiet "$candidate^{commit}" >/dev/null 2>&1 && { default_ref="$candidate"; break; }
    done
    [ -z "$default_ref" ] || narrow_base="$(git -C "$root" merge-base "$default_ref" HEAD 2>/dev/null || printf HEAD)"
fi
[ "$narrow_base" = HEAD ] || export CRATIS_GATE_DELIVERY_BASE="$narrow_base"
narrow_commit="$(git -C "$root" rev-parse --verify --quiet "$narrow_base^{commit}" 2>/dev/null || true)"
# Receipts need Node and a Git directory to keep them in; without either every gate runs, as it always did.
receipts_on=0
if [ "${CRATIS_HOOKS_RECEIPTS:-1}" != "0" ] && [ -f "$here/cratis-receipts.mjs" ] && hook_have node && [ -n "$narrow_commit" ]; then
    receipts_on=1
fi
delivery_timeout=3600
if [ "$gate_base" != HEAD ] && ! git -C "$root" rev-parse --verify --quiet "$gate_base^{commit}" >/dev/null; then
    printf 'cratis-quality-gate: UNVERIFIED — CRATIS_HOOKS_GATE_BASE does not name a commit.\n' >&2
    exit 2
fi
# -z keeps non-ASCII and quote characters literal; git otherwise C-quotes such names.
changed="$(
    {
        git -C "$root" diff --name-only -z "$gate_base" -- 2>/dev/null || true
        git -C "$root" ls-files -z --others --exclude-standard 2>/dev/null || true
    } | tr '\0' '\n' | LC_ALL=C sort -u
)"
[ -n "$changed" ] || exit 0
# A file deleted together with its project has no project left to discover. Only a branch-wide run can meet one
# routinely, so an ordinary turn end keeps reporting it as ambiguous.
deleted=""
if [ "$gate_base" != HEAD ]; then
    deleted="$(git -C "$root" diff --name-only --diff-filter=D -z "$gate_base" -- | tr '\0' '\n')"
fi

# ── Project discovery ────────────────────────────────────────────────────────
# A gate names *what kind of project* it builds, never a product's file. The repository's
# own solution or package is discovered here, so the shipped gates activate unchanged in an
# application, a framework, or a corpus-only repository. Read lazily: a configuration whose
# gates all use literal requires.paths never pays for the listing.
repo_paths=""
repo_paths_read=0
repository_paths() {
    if [ "$repo_paths_read" -eq 0 ]; then
        repo_paths_read=1
        repo_paths="$(
            {
                git -C "$root" ls-files -z 2>/dev/null || true
                git -C "$root" ls-files -z --others --exclude-standard 2>/dev/null || true
            } | tr '\0' '\n' | LC_ALL=C sort -u
        )"
    fi
    printf '%s\n' "$repo_paths"
}

# An install manifest distinguishes a managed copy from the corpus's authored source.
# Resolve actual targets, not adapter names: a product may legitimately own .agents (etc.).
physical_root="$(cd -P "$root" && pwd -P)"
managed_root=""
if [ -f "$root/.cratis/ai.manifest.json" ] && [ -d "$root/.cratis/ai" ]; then
    managed_root="$(cd -P "$root/.cratis/ai" && pwd -P)"
fi

repository_contains_path() {
    case "$1" in
        "$physical_root"|"$physical_root"/*) ;;
        *) return 1 ;;
    esac
    if [ -n "$managed_root" ]; then
        case "$1" in
            "$managed_root"|"$managed_root"/*) return 1 ;;
        esac
    fi
}

repository_execution_directory() {
    local dir
    dir="$(cd -P "$root/$1" 2>/dev/null && pwd -P)" || return 1
    repository_contains_path "$dir"
}

repository_project_path() {
    local path="$root/$1" parent dir target hops=0
    [ -f "$path" ] || return 1
    parent=${1%/*}
    [ "$parent" != "$1" ] || parent=.
    # The execution directory must be owned too, even if the file links back into the repo.
    repository_execution_directory "$parent" || return 1
    while :; do
        dir="$(cd -P "${path%/*}" 2>/dev/null && pwd -P)" || return 1
        path="$dir/${path##*/}"
        [ -L "$path" ] || break
        hops=$((hops + 1))
        [ "$hops" -le 40 ] || return 1
        target="$(readlink "$path")" || return 1
        case "$target" in
            /*) path="$target" ;;
            *) path="$dir/$target" ;;
        esac
    done
    repository_contains_path "$path"
}

# Indexed arrays work on Bash 3.2. Populate caches in the parent shell, not a command
# substitution: identical frontend gates share one listing and one physical resolution.
project_cache_paths=()
project_cache_valid=()
candidate_cache_globs=()
candidate_cache_dirs=()
candidate_dirs=""
prepare_candidates() {
    local globs="$1" i group selected_group="" candidate dir candidates valid
    for ((i=0; i<${#candidate_cache_globs[@]}; i++)); do
        if [ "${candidate_cache_globs[$i]}" = "$globs" ]; then
            candidate_dirs="${candidate_cache_dirs[$i]}"
            return 0
        fi
    done
    repository_paths >/dev/null
    # One pass matches all globs; the first group with an eligible candidate retains priority.
    candidates="$(printf '%s\n' "$repo_paths" | CRATIS_GLOBS="$globs" awk "$hook_glob_awk_lib"'
        BEGIN {
            count = split(ENVIRON["CRATIS_GLOBS"], globs, "\n")
            for (i = 1; i <= count; i++) res[i] = g2re(globs[i])
        }
        { paths[++n] = $0 }
        END {
            for (i = 1; i <= count; i++) for (j = 1; j <= n; j++)
                if (!seen[paths[j]] && paths[j] ~ res[i]) { print i "\t" paths[j]; seen[paths[j]] = 1 }
        }
    ')"
    candidate_dirs=""
    while IFS=$'\t' read -r group candidate; do
        [ -n "$candidate" ] || continue
        if [ -n "$selected_group" ] && [ "$group" != "$selected_group" ]; then
            break
        fi
        valid=""
        for ((i=0; i<${#project_cache_paths[@]}; i++)); do
            if [ "${project_cache_paths[$i]}" = "$candidate" ]; then
                valid="${project_cache_valid[$i]}"
                break
            fi
        done
        if [ -z "$valid" ]; then
            valid=0
            repository_project_path "$candidate" && valid=1
            project_cache_paths+=("$candidate")
            project_cache_valid+=("$valid")
        fi
        [ "$valid" = 1 ] || continue
        selected_group="$group"
        dir=${candidate%/*}
        [ "$dir" != "$candidate" ] || dir=.
        candidate_dirs="${candidate_dirs}${candidate_dirs:+
}$dir"
        # Keep main's root workspace/solution dispatch; it owns dependent-workspace coverage.
        [ "$dir" != "." ] || { candidate_dirs="."; break; }
    done <<EOF
$candidates
EOF
    candidate_cache_globs+=("$globs")
    candidate_cache_dirs+=("$candidate_dirs")
}

# With no eligible root project, select the deepest containing directory per trigger.
# Prefix lookup is one awk pass, not a subprocess for every path/candidate pair.
discover_workdirs() {
    [ -n "$candidate_dirs" ] || return 1
    [ "$candidate_dirs" != "." ] || { printf '.\n'; return 0; }
    printf '%s\n' "$1" | CRATIS_PROJECT_DIRS="$candidate_dirs" CRATIS_DELETED="$deleted" awk '
        BEGIN {
            n = split(ENVIRON["CRATIS_PROJECT_DIRS"], dirs, "\n")
            for (i = 1; i <= n; i++) if (!known[dirs[i]]++) ordered[++count] = dirs[i]
            n = split(ENVIRON["CRATIS_DELETED"], paths, "\n")
            for (i = 1; i <= n; i++) deleted[paths[i]] = 1
        }
        NF {
            parent = $0; found = 0
            while (sub("/[^/]*$", "", parent)) {
                if (known[parent]) { selected[parent] = 1; found = 1; break }
            }
            if (!found) {
                # Every surviving project may have depended on what was removed.
                if (count == 1 || ($0 in deleted)) for (i = 1; i <= count; i++) selected[ordered[i]] = 1
                else {
                    printf "cratis-quality-gate: UNVERIFIED — no containing project for %s among multiple candidates. Configure workingDirectory.\n", $0 > "/dev/stderr"
                    failed = 1
                }
            }
        }
        END {
            if (failed) exit 2
            for (i = 1; i <= count; i++) if (selected[ordered[i]]) print ordered[i]
        }
    '
}

gate_count="$(jq -r '.gates | length' "$config")"
[ "${gate_count:-0}" -gt 0 ] || exit 0
# jq's // treats false as absent; failFast=false must keep running after a failed gate.
fail_fast="$(jq -r '.failFast | if . == null then true else . end' "$config")"
max_lines="$(jq -r '.maxOutputLines // 60' "$config")"

tmp_root="$(hook_state_dir "$(hook_json "$input" '.session_id')")" || tmp_root="${TMPDIR:-/tmp}"
log_dir="$tmp_root/gate-logs"
mkdir -p "$log_dir" 2>/dev/null || log_dir="${TMPDIR:-/tmp}"

# Collect ALL paths matching this gate's globs after its exclusions, for discovery too.
gate_changed_paths() {
    local idx="$1" inc exc
    inc="$(jq -r --argjson i "$idx" '.gates[$i].changed // [] | .[]' "$config")"
    exc="$(jq -r --argjson i "$idx" '.gates[$i].excludeChanged // [] | .[]' "$config")"
    printf '%s\n' "$changed" | CRATIS_INCLUDES="$inc" CRATIS_EXCLUDES="$exc" awk "$hook_glob_awk_lib"'
        BEGIN {
            ni = split(ENVIRON["CRATIS_INCLUDES"], includes, "\n")
            ne = split(ENVIRON["CRATIS_EXCLUDES"], excludes, "\n")
            for (i = 1; i <= ni; i++) if (includes[i] != "") inc[++ic] = g2re(includes[i])
            for (i = 1; i <= ne; i++) if (excludes[i] != "") exc[++ec] = g2re(excludes[i])
        }
        NF {
            matches = 0
            for (i = 1; i <= ic; i++) if ($0 ~ inc[i]) { matches = 1; break }
            if (!matches) next
            for (i = 1; i <= ec; i++) if ($0 ~ exc[i]) { matches = 0; break }
            if (matches) print
        }
    '
}

# Record what happened to each path a gate selected, so a caller can tell checked files from skipped ones.
report_gate() {
    [ -n "$gate_report" ] || return 0
    printf '%s\n' "$3" | CRATIS_GATE_STATUS="$1" CRATIS_GATE_ID="$2" awk '
        NF { print ENVIRON["CRATIS_GATE_STATUS"] "\t" ENVIRON["CRATIS_GATE_ID"] "\t" $0 }
    ' >>"$gate_report"
}

# Every path a gate reads, for its receipt: what its "changed" globs match anywhere in the repository (not only what changed)
# and what it names in "inputs", which counts even where "excludeChanged" would not.
gate_input_paths() {
    local idx="$1" inc exc inp
    inc="$(jq -r --argjson i "$idx" '.gates[$i].changed // [] | .[]' "$config")"
    exc="$(jq -r --argjson i "$idx" '.gates[$i].excludeChanged // [] | .[]' "$config")"
    inp="$(jq -r --argjson i "$idx" '.gates[$i].inputs // [] | .[]' "$config")"
    repository_paths >/dev/null
    printf '%s\n' "$repo_paths" | CRATIS_INCLUDES="$inc" CRATIS_EXCLUDES="$exc" CRATIS_INPUTS="$inp" awk "$hook_glob_awk_lib"'
        BEGIN {
            ni = split(ENVIRON["CRATIS_INCLUDES"], includes, "\n")
            ne = split(ENVIRON["CRATIS_EXCLUDES"], excludes, "\n")
            np = split(ENVIRON["CRATIS_INPUTS"], inputs, "\n")
            for (i = 1; i <= ni; i++) if (includes[i] != "") inc[++ic] = g2re(includes[i])
            for (i = 1; i <= ne; i++) if (excludes[i] != "") exc[++ec] = g2re(excludes[i])
            for (i = 1; i <= np; i++) if (inputs[i] != "") inp[++pc] = g2re(inputs[i])
        }
        NF {
            for (i = 1; i <= pc; i++) if ($0 ~ inp[i]) { print; next }
            matches = 0
            for (i = 1; i <= ic; i++) if ($0 ~ inc[i]) { matches = 1; break }
            if (!matches) next
            for (i = 1; i <= ec; i++) if ($0 ~ exc[i]) { matches = 0; break }
            if (matches) print
        }
    '
}

# Keys the gate $1 (index) over every directory in $2 (one per line) with one call to cratis-receipts.mjs, for the command in cmd.
# gate_request holds what it was asked; the answer per directory is kept in four parallel arrays (Bash 3.2 has no maps):
# the directory, its key, whether a receipt covers it and what that run left to CI, one line per \x1f.
gate_request=""
gate_key_dirs=()
gate_key_keys=()
gate_key_valid=()
gate_key_unchecked=()
prepare_receipts() {
    local idx="$1" directories="$2" answer dir key valid unchecked
    gate_request=""
    gate_key_dirs=()
    gate_key_keys=()
    gate_key_valid=()
    gate_key_unchecked=()
    [ "$receipts_on" = 1 ] && [ "${#cmd[@]}" -gt 0 ] || return 0
    gate_request="$(jq -nc --arg root "$root" --arg gate "$id" --arg base "$narrow_commit" \
        --argjson flags "$(jq -c --argjson i "$idx" '.gates[$i] | {affected: (.scope == "affected"), scoped: (.inputScope == "directory"), local: (.local == true)}' "$config")" \
        --argjson command "$(printf '%s\0' "${cmd[@]}" | jq -Rs 'split("\u0000")[:-1]')" \
        '{root: $root, gate: $gate, command: $command, base: $base} + $flags')" || { gate_request=""; return 0; }
    answer="$(gate_input_paths "$idx" | node "$here/cratis-receipts.mjs" keys \
        "$(jq -c --argjson directories "$(printf '%s\n' "$directories" | jq -R . | jq -sc .)" '. + {directories: $directories}' <<<"$gate_request")" 2>/dev/null)" || return 0
    while IFS=$'\t' read -r dir key valid unchecked; do
        [ -n "$key" ] || continue
        gate_key_dirs+=("$dir")
        gate_key_keys+=("$key")
        gate_key_valid+=("$valid")
        gate_key_unchecked+=("$unchecked")
    done <<EOF
$answer
EOF
}

# Sets receipt_key, receipt_valid and receipt_unchecked (what the passing run left to CI) for the directory $1 of the prepared gate.
receipt_key=""
receipt_valid=0
receipt_unchecked=""
gate_receipt() {
    receipt_key=""
    receipt_valid=0
    receipt_unchecked=""
    local i
    for ((i=0; i<${#gate_key_dirs[@]}; i++)); do
        [ "${gate_key_dirs[$i]}" = "$1" ] || continue
        receipt_key="${gate_key_keys[$i]}"
        if [ "${gate_key_valid[$i]}" = valid ]; then
            receipt_valid=1
            receipt_unchecked="${gate_key_unchecked[$i]//$'\x1f'/$'\n'}"
        fi
        return 0
    done
}

# Records that the gate just passed in the directory $1 on the inputs it was keyed by before it ran; $2 is what it left to CI.
record_receipt() {
    [ -n "$receipt_key" ] || return 0
    node "$here/cratis-receipts.mjs" record "$(jq -c --arg d "$1" --arg key "$receipt_key" --arg unchecked "$2" \
        '. + {directory: $d, key: $key, unchecked: ($unchecked | split("\n") | map(select(. != "")))}' <<<"$gate_request")" </dev/null >/dev/null 2>>"$log" \
        || printf 'cratis-quality-gate: no receipt was recorded for %s (see %s); it will run again on the same inputs.\n' "$id" "$log" >&2
    printf 'cratis-quality-gate: recorded %s\n' "$receipt_key" >>"$log"
}

# Does the package.json at $1 define the script named $2? A missing file or a file that is not
# valid JSON defines nothing.
package_defines_script() {
    [ -f "$1" ] && jq -e --arg s "$2" '.scripts[$s] != null' "$1" >/dev/null 2>&1
}

# Requirements are read once per gate, not once per affected directory.
# Report the first unmet requirement for the repo-relative execution directory $1.
gate_unmet() {
    local dir="$1" c p s
    while IFS= read -r c; do
        [ -n "$c" ] || continue
        hook_have "$c" || { printf "command '%s' is not on PATH" "$c"; return 0; }
    done <<EOF
$required_commands
EOF
    while IFS= read -r p; do
        [ -n "$p" ] || continue
        [ -e "$root/$p" ] || { printf "'%s' does not exist in this repository" "$p"; return 0; }
    done <<EOF
$required_paths
EOF
    # A package.json script a gate invokes must exist, or yarn fails with "Couldn't find a script"
    # instead of the gate being a NO-OP. A global script (g:) may live in the root package.json
    # that the workspace's own package.json defers to. That fallback assumes Yarn Berry, where
    # a g: script defined at the root is runnable from every workspace; no workspace package.json
    # is inspected.
    while IFS= read -r s; do
        [ -n "$s" ] || continue
        package_defines_script "$root/$dir/package.json" "$s" && continue
        case "$s" in
            g:*) package_defines_script "$root/package.json" "$s" && continue ;;
        esac
        printf "script '%s' is not defined in %s" "$s" "$dir/package.json"
        return 0
    done <<EOF
$required_scripts
EOF
    return 0
}

# Bash job control gives the command and watchdog separate process groups without GNU timeout
# or a language runtime. Keep the supervisor in the caller's group so Pi cancellation reaches
# its trap too. Wait for escalation even if the command leader exits on TERM: its test hosts
# may still be running. Only configured gates use this wrapper; other gates remain unchanged.
run_timed_gate() (
    set -m
    local worker timer rc=0 marker="$log.timeout" cancelled="$log.cancelled.$$"
    rm -f "$marker" "$cancelled"
    stop_group() {
        kill -TERM -- "-$1" 2>/dev/null || return 0
        sleep 1
        kill -KILL -- "-$1" 2>/dev/null || true
    }
    cleanup() {
        trap '' TERM INT
        : >"$cancelled"
        kill -TERM -- "-$timer" 2>/dev/null || true
        stop_group "$worker"
        wait "$timer" 2>/dev/null || true
        wait "$worker" 2>/dev/null || true
    }
    (cd -P "$root/$wd" && exec "${cmd[@]}") </dev/null &
    worker=$!
    (
        # A timer that cleanup cancelled must not mark the gate timed out. Any other end of the
        # sleep, including a failure, stops the worker and leaves the gate unverified.
        if ! sleep "$gate_timeout" && [ -f "$cancelled" ]; then exit 0; fi
        printf 'timed out\n' >"$marker"
        stop_group "$worker"
    ) &
    timer=$!
    # The cancellation flag is per invocation ($$), so an overlapping run sharing the log path never reads it.
    trap 'cleanup; rm -f "$cancelled"; exit 2' TERM INT
    wait "$worker" || rc=$?
    if [ -f "$marker" ]; then
        wait "$timer" || true
        rc=124
    else
        cleanup
    fi
    trap - TERM INT
    rm -f "$cancelled"
    exit "$rc"
)

ran=0
planned_gates=0
planned_directories=()
# Cheap gates first, so a failure costs as little as it can; gates of one cost keep their configured order.
gate_order=()
while IFS= read -r position; do
    gate_order+=("$position")
done <<EOF
$(jq -r '[.gates | to_entries[] | {i: .key, c: (.value.cost // 50)}] | sort_by(.c, .i) | .[].i' "$config")
EOF
for idx in "${gate_order[@]}"; do
    id="$(jq -r --argjson i "$idx" '.gates[$i].id' "$config")"
    desc="$(jq -r --argjson i "$idx" '.gates[$i].description // ""' "$config")"
    wd="$(jq -r --argjson i "$idx" '.gates[$i].workingDirectory // ""' "$config")"

    gate_changes="$(gate_changed_paths "$idx")"
    if [ -z "$gate_changes" ]; then
        [ "$dryrun" = "1" ] && printf 'cratis-quality-gate: SKIP  %-24s (no matching change)\n' "$id" >&2
        continue
    fi

    # Discovery is a requirement and can select multiple affected project directories.
    workdirs="$wd"
    if [ -z "$workdirs" ]; then
        wd_globs="$(jq -r --argjson i "$idx" '.gates[$i].workingDirectoryFrom // [] | .[]' "$config")"
        if [ -n "$wd_globs" ]; then
            prepare_candidates "$wd_globs"
            discovery_rc=0
            workdirs="$(discover_workdirs "$gate_changes")" || discovery_rc=$?
            if [ "$discovery_rc" -eq 2 ]; then
                printf 'cratis-quality-gate: UNVERIFIED %-24s — ambiguous project discovery.\n' "$id" >&2
                exit 2
            fi
            if [ -z "$workdirs" ]; then
                printf 'cratis-quality-gate: NO-OP %-24s — no repository path matches %s. Configure it in %s.\n' \
                    "$id" "$(printf '%s' "$wd_globs" | tr '\n' ' ')" "${config#"$root"/}" >&2
                report_gate NOPROJECT "$id" "$gate_changes"
                continue
            fi
        fi
    fi
    [ -n "$workdirs" ] || workdirs="."

    required_commands="$(jq -r --argjson i "$idx" '.gates[$i].requires.commands // [] | .[]' "$config")"
    required_paths="$(jq -r --argjson i "$idx" '.gates[$i].requires.paths // [] | .[]' "$config")"
    required_scripts="$(jq -r --argjson i "$idx" '.gates[$i].requires.packageScripts // [] | .[]' "$config")"
    cmd=()
    while IFS= read -r arg; do
        cmd+=("$arg")
    done <<EOF
$(jq -r --argjson i "$idx" '.gates[$i].command // [] | .[]' "$config")
EOF

    prepare_receipts "$idx" "$workdirs"
    gate_timeout="$(jq -r --argjson i "$idx" '(.gates[$i].timeoutSeconds) as $t | if $t == null then "" elif ($t | type) == "number" then ($t | floor | tostring) else ($t | tostring) end' "$config")"
    timeout_hint="$(jq -r --argjson i "$idx" '.gates[$i].timeoutHint // empty' "$config")"
    if ! jq -e --argjson i "$idx" '
        .gates[$i].timeoutSeconds | . == null or (type == "number" and . >= 1 and . <= 86400 and floor == .)
    ' "$config" >/dev/null; then
        printf 'cratis-quality-gate: UNVERIFIED %s — timeoutSeconds must be an integer from 1 to 86400.\n' "$id" >&2
        exit 2
    fi

    # Configured deadlines keep a turn end short. Verifying a whole branch for delivery may take the time its specs need.
    if [ "$gate_base" != HEAD ] && [ -n "$gate_timeout" ] && [ "$gate_timeout" -lt "$delivery_timeout" ]; then
        gate_timeout="$delivery_timeout"
    fi

    project_index=0
    gate_ran=0
    gate_noops=0
    while IFS= read -r wd; do
        project_index=$((project_index + 1))
        if ! repository_execution_directory "$wd"; then
            printf 'cratis-quality-gate: UNVERIFIED %-24s — execution directory %s is outside the repository or inside the managed corpus.\n' "$id" "$wd" >&2
            exit 2
        fi
        unmet="$(gate_unmet "$wd")"
        if [ -n "$unmet" ]; then
            printf 'cratis-quality-gate: NO-OP %-24s — %s. Configure it in %s.\n' \
                "$id" "$unmet" "${config#"$root"/}" >&2
            gate_noops=$((gate_noops + 1))
            continue
        fi
        if [ "${#cmd[@]}" -eq 0 ]; then
            continue
        fi

        gate_receipt "$wd"
        gate_ran=$((gate_ran + 1))
        if [ "$dryrun" = "1" ]; then
            if [ -n "$receipt_key" ]; then
                state=missing
                [ "$receipt_valid" = 1 ] && state=valid
                if [ -n "$gate_report" ]; then
                    printf 'PLAN\t%s\t%s\t%s\t%s\t%s\n' "$id" "$wd" "$state" "$receipt_key" "${cmd[*]}" >>"$gate_report"
                    [ "$receipt_valid" != 1 ] || [ -z "$receipt_unchecked" ] || report_gate PARTIAL "$id" "$(printf '%s\n' "$receipt_unchecked" | sed -E 's/^cratis-(run-specs|build-affected): //')"
                fi
                [ "$receipt_valid" != 1 ] || printf 'cratis-quality-gate: VALID %-24s a receipt covers these inputs (cwd: %s)\n' "$id" "$wd" >&2
            fi
            [ "$gate_ran" -ne 1 ] || planned_gates=$((planned_gates + 1))
            directory_seen=0
            if [ "${#planned_directories[@]}" -gt 0 ]; then
                for directory in "${planned_directories[@]}"; do
                    [ "$directory" != "$wd" ] || directory_seen=1
                done
            fi
            [ "$directory_seen" -ne 0 ] || planned_directories+=("$wd")
            printf 'cratis-quality-gate: RUN   %-24s %s\n                            $ %s   (cwd: %s)\n' \
                "$id" "$desc" "${cmd[*]}" "$wd" >&2
            ran=$((ran + 1))
            continue
        fi

        if [ "$receipt_valid" = 1 ]; then
            printf 'cratis-quality-gate: REUSED %-24s passed on identical inputs (cwd: %s); not run again.\n' "$id" "$wd" >&2
            ran=$((ran + 1))
            if [ -n "$receipt_unchecked" ]; then
                printf '%s\n' "$receipt_unchecked" >&2
                report_gate PARTIAL "$id" "$(printf '%s\n' "$receipt_unchecked" | sed -E 's/^cratis-(run-specs|build-affected): //')"
            fi
            continue
        fi
        log="$log_dir/$id.log"
        [ "$project_index" -eq 1 ] || log="$log_dir/$id-$project_index.log"
        rc=0
        {
            printf 'cratis-quality-gate: LOG %s (cwd: %s)\n' "$id" "$wd"
            if [ -n "$gate_timeout" ]; then
                run_timed_gate
            else
                (cd -P "$root/$wd" && "${cmd[@]}") </dev/null
            fi
        } >"$log" 2>&1 || rc=$?
        ran=$((ran + 1))

        # A suite that did not run here must be visible to whoever relies on the result.
        unchecked="$(grep -E '^cratis-(run-specs: (LEFT TO CI|NOT AFFECTED|NO-OP)|build-affected: (leaving to CI|the change affects only)) ' "$log" || true)"
        if [ -n "$unchecked" ]; then
            printf '%s\n' "$unchecked" >&2
            report_gate PARTIAL "$id" "$(printf '%s\n' "$unchecked" | sed -E 's/^cratis-(run-specs|build-affected): //')"
        fi

        if [ "$rc" -ne 0 ]; then
            {
                if [ -n "$gate_timeout" ] && [ -f "$log.timeout" ]; then
                    printf 'QUALITY GATE TIMED OUT: %s after %ss (cwd: %s) — NOT VERIFIED.\n' "$id" "$gate_timeout" "$wd"
                    printf 'Run a narrower command instead: %s\n' "${timeout_hint:-run the affected project with the command below, not the whole workspace/solution.}"
                    printf 'Configure command/workingDirectory/timeoutSeconds in .cratis/ai/quality-gates.project.json.\n'
                else
                    printf 'QUALITY GATE FAILED: %s (exit %s)\n' "$id" "$rc"
                fi
                printf '  %s\n' "$desc"
                printf '  $ %s   (cwd: %s)\n\n' "${cmd[*]}" "$wd"
                printf -- '--- last %s lines ---\n' "$max_lines"
                tail -n "$max_lines" "$log" 2>/dev/null || true
                printf -- '--- end ---\n\n'
                printf 'Fix a failure this change caused and re-run the gate. Report a failure that was already\n'
                printf 'failing before it as unrelated; never widen scope to fix it. Never change code merely to\n'
                printf 'make a gate pass, and never suppress warnings. Full log: %s\n' "$log"
                # A failure of the environment says what to do about it, so it is not mistaken for a fault in the change.
                if grep -qE "Couldn't find the node_modules state file|Cannot find module|Cannot find package|node_modules.*(not found|missing)" "$log" 2>/dev/null; then
                    printf '\nThe dependencies are not installed in this checkout or git worktree (cwd: %s). Install them with the repository own command (for example yarn install, npm ci or dotnet restore) in that directory, then run the verification again.\n' "$wd"
                fi
                if grep -qE 'error AD0001: Analyzer .* threw an exception' "$log" 2>/dev/null; then
                    printf '\nAn analyzer crashed (AD0001); that is a fault of the tooling, not of this change. Run the verification once more, and if it crashes again report the analyzer and its message instead of working around it.\n'
                fi
            } >&2
            [ "$fail_fast" = "true" ] && exit 2
            failed=1
        else
            record_receipt "$wd" "$unchecked"
        fi
    done <<EOF
$workdirs
EOF
    if [ "$gate_ran" -gt 0 ] && [ "$gate_noops" -gt 0 ]; then
        printf 'cratis-quality-gate: UNVERIFIED %-24s — %s affected project(s) did not meet requirements; the gate is incomplete.\n' "$id" "$gate_noops" >&2
        [ "$fail_fast" = "true" ] && exit 2
        failed=1
    fi
    if [ "$gate_ran" -gt 0 ]; then
        report_gate RUN "$id" "$gate_changes"
    else
        report_gate NOOP "$id" "$gate_changes"
    fi
done

[ "${failed:-0}" -eq 0 ] || exit 2
[ "$dryrun" = "1" ] && printf 'cratis-quality-gate: dry run complete — %s gate(s) would run across %s project directory(s) (%s run(s)).\n' \
    "$planned_gates" "${#planned_directories[@]}" "$ran" >&2
[ "$ran" -eq 0 ] && printf 'cratis-quality-gate: no gates selected — product verification was not performed.\n' >&2
exit 0

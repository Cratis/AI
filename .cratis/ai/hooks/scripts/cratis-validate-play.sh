#!/usr/bin/env bash
# Called from the repository root by the quality gate, which requires cratis on PATH.
# Bash 3.2: Git paths are NUL-delimited and passed to the CLI as quoted arguments.
set -uo pipefail

configured_model_root() {
    [ -f .cratis/ai.json ] || return 0
    local configured physical repository
    configured="$(jq -r '.mcpServers.screenplay.root | strings' .cratis/ai.json)" || return 2
    [ -n "$configured" ] && [ -d "./$configured" ] || return 0
    repository="$(pwd -P)" || return 2
    physical="$(cd -P "./$configured" && pwd -P)" || return 2
    case "$physical" in
        "$repository") printf '.' ;;
        "$repository"/*) printf './%s' "${physical#"$repository"/}" ;;
    esac
}

folder_is_safe_to_validate() {
    local path relative
    while IFS= read -r -d '' path; do
        # An empty record means find finished successfully; EOF alone does not.
        [ -n "$path" ] || return 0
        # Folder discovery could follow a link and compile files outside the scanned tree.
        if [ -L "$path" ]; then
            if [ -d "$path" ] || [[ "$path" == *.[pP][lL][aA][yY] ]]; then
                return 1
            fi
            continue
        fi
        relative="${path#"$1"/}"
        case "/$relative" in
            */.ai-work/*|*/.cratis/*|*/.pi/*|*/.claude/*|*/node_modules/*|*/bin/*|*/obj/*) return 1 ;;
        esac
    done < <(find "$1" \( -type l -o \( ! -type d -iname '*.play' \) \) -print0 && printf '\0')
    return 1
}

configured_root="$(configured_model_root)" || exit 2
roots=()
single_changes=()
complete=0
while IFS= read -r -d '' entry; do
    if [ -z "$entry" ]; then
        complete=1
        break
    fi
    file="./${entry:3}"
    case "$file" in
        ./.cratis/*|./.pi/*|./.claude/*|*/.ai-work/*|*/node_modules/*|*/bin/*|*/obj/*) continue ;;
    esac
    parent="${file%/*}"
    if [ -n "$configured_root" ] && [[ "$file" == "$configured_root"/* ]]; then
        model_root="$configured_root"
    else
        model_root="$parent"
        while [ "$model_root" != . ] && [ ! -f "$model_root/application.play" ]; do
            model_root="${model_root%/*}"
        done
        [ -f "$model_root/application.play" ] || model_root="$parent"
    fi

    for ((i=0; i<${#roots[@]}; i++)); do
        [ "${roots[i]}" != "$model_root" ] || break
    done
    if [ "$i" -eq "${#roots[@]}" ]; then
        roots+=("$model_root")
        single_changes+=("$file")
    else
        single_changes[i]=''
    fi
done < <(git status --porcelain=v1 -z --no-renames --untracked-files=all -- '*.play' && printf '\0')
if [ "$complete" -ne 1 ] || [ "${#roots[@]}" -eq 0 ]; then
    printf 'cratis-validate-play: UNVERIFIED — could not identify affected Screenplay models.\n' >&2
    exit 2
fi

failed=0
unverified=0
for ((i=0; i<${#roots[@]}; i++)); do
    model_root="${roots[i]}"
    single_change="${single_changes[i]}"
    if [ -f "$model_root/application.play" ]; then
        target="$model_root/application.play"
    elif [ -n "$single_change" ] && [ "${single_change%/*}" = "$model_root" ] && [ -f "$single_change" ]; then
        target="$single_change"
    elif folder_is_safe_to_validate "$model_root"; then
        target="$model_root"
        printf 'cratis-validate-play: validating folder %s (no single entry point).\n' "$target"
    else
        printf 'cratis-validate-play: UNVERIFIED — %s: add an application.play entry point to validate it\n' "$model_root" >&2
        unverified=1
        continue
    fi
    if [ -L "$target" ]; then
        printf 'cratis-validate-play: UNVERIFIED — %s: the entry point is a symbolic link.\n' "$target" >&2
        unverified=1
        continue
    fi
    rc=0
    cratis screenplay validate --executable "$target" || rc=$?
    [ "$failed" -ne 0 ] || failed="$rc"
done
[ "$unverified" -eq 0 ] || exit 2
exit "$failed"

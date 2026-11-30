#!/bin/sh
# Report where a project's Screenplay model lives and which .play files are committed or drafts.
# Changes nothing. It reports evidence only: it never decides acceptance and does not read .cratis/ai.json.
# Usage: sh model-first-status.sh [project-dir] [configured-root]
#   project-dir      the folder holding .cratis/ai.json; defaults to the current folder
#   configured-root  the value of mcpServers.screenplay.root in that file, when it is set
# Exit 0 when the report ran; 2 when it could not (bad arguments, not a Git work tree, root not project-relative).
set -eu
fail() { printf '%s\n' "$1" >&2; exit 2; }
[ "$#" -le 2 ] || fail 'Usage: sh model-first-status.sh [project-dir] [configured-root]'
cd -- "${1:-.}" 2>/dev/null || fail "No such project folder: ${1:-.}"
git rev-parse --is-inside-work-tree >/dev/null 2>&1 || fail 'The project folder is not inside a Git work tree.'
configured=${2:-}

# .play files under a folder, tracked or untracked but not ignored, outside build and package folders.
plays() {
  git ls-files --cached --others --exclude-standard -- "$1" 2>/dev/null |
    awk '{ l = tolower($0) } l ~ /\.play$/ && l !~ /(^|\/)(node_modules|bin|obj|artifacts|dist|out|packages)\//'
}
has_state() { [ -f "$1/.screenplay/identities.json" ] || [ -f "$1/.screenplay/pending.json" ]; }

# Resolve the root the way the Screenplay MCP server does.
if [ -n "$configured" ]; then
  case $configured in
    /* | .. | ../* | */.. | */../*) fail "The configured root must be a project-relative path inside the project: $configured" ;;
  esac
  root=${configured%/}
  how=configured
elif [ -d .cratis/screenplay ] && [ -n "$(plays .cratis/screenplay)" ]; then
  root=.cratis/screenplay
  how='discovered, earlier location'
else
  files=$(plays .)
  root=
  if [ -n "$files" ]; then
    # The deepest folder holding every .play file ...
    root=$(printf '%s\n' "$files" | awk -F/ '
      { n = NF - 1
        if (NR == 1) { c = n; for (i = 1; i <= n; i++) p[i] = $i }
        else { if (n < c) c = n; for (i = 1; i <= c; i++) if (p[i] != $i) { c = i - 1; break } } }
      END { s = "."; for (i = 1; i <= c; i++) s = s "/" p[i]; print s }')
    how='discovered from existing .play files'
    # ... unless a folder between the project and it already holds workspace state.
    nearest=$(printf '%s\n' "$root" | awk -F/ '{ s = $1; print s; for (i = 2; i <= NF; i++) { s = s "/" $i; print s } }' |
      while IFS= read -r folder; do
        if has_state "$folder"; then printf '%s\n' "$folder"; break; fi
      done)
    if [ -n "$nearest" ]; then root=$nearest; how='discovered, nearest workspace state'; fi
  else
    for want in source src; do
      for folder in ./*/; do
        folder=${folder%/}
        folder=${folder#./}
        if [ -d "$folder" ] && [ "$(printf '%s' "$folder" | tr '[:upper:]' '[:lower:]')" = "$want" ] && has_state "$folder"; then
          root=$folder
          break 2
        fi
      done
    done
    if [ -n "$root" ]; then how='discovered, workspace state in the source folder'; else root=Screenplay; how=default; fi
  fi
fi
root=${root#./}
[ -n "$root" ] || root=.

printf 'Project: %s\n' "$(pwd -P)"
if [ -d "$root" ]; then
  printf 'Model root: %s (%s)\n' "$root" "$how"
elif [ "$how" = configured ]; then
  printf 'Model root: %s (configured, not created yet)\n' "$root"
  printf '%s\n' '  The Screenplay MCP server refuses to start on a configured root that does not exist: create the folder first.'
else
  printf 'Model root: %s (default, not created yet)\n' "$root"
  printf '%s\n' '  Nothing is modelled yet; the Screenplay MCP server creates this folder on its first write.'
fi

committed=
if git rev-parse --verify --quiet HEAD >/dev/null; then
  committed=$(git ls-tree -r --name-only HEAD -- "$root" | awk 'tolower($0) ~ /\.play$/')
fi
drafts=$(git status --porcelain --untracked-files=all -- "$root" | awk 'tolower($0) ~ /\.play"?$/')
elsewhere=0
if [ "$root" != . ]; then
  elsewhere=$(plays . | awk -v r="$root/" 'index($0, r) != 1' | awk 'END { print NR }')
fi

printf '%s\n' 'Committed .play files at HEAD:'
if [ -n "$committed" ]; then printf '%s\n' "$committed" | sed 's/^/  /'; else printf '%s\n' '  none'; fi
printf '%s\n' 'Draft changes to .play files (staged, unstaged or untracked):'
if [ -n "$drafts" ]; then printf '%s\n' "$drafts" | sed 's/^/  /'; else printf '%s\n' '  none'; fi
printf '.play files outside the root: %s\n' "$elsewhere"

if [ "$how" = configured ]; then evidence='configured root'
elif [ -n "$committed" ]; then evidence='committed .play source'
elif [ -n "$drafts" ]; then evidence='draft .play source only: opted in, but nothing is a contract yet'
else evidence=none
fi
printf 'Opt-in evidence: %s\n' "$evidence"
printf '%s\n' 'Not decided here: modelFirst.frozen in .cratis/ai.json (it wins over this evidence), an explicit' \
  'Screenplay or Stage request in the task, and whether any revision has been accepted.'

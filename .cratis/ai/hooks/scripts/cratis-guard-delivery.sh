#!/usr/bin/env bash
# Copyright (c) Cratis. All rights reserved.
# Licensed under the MIT license. See LICENSE file in the project root for full license information.
# PreToolUse (shell and MCP tools): a pull request is opened once, last, by the main session, from a verified tree.
# This prefilter keeps unrelated calls cheap; cratis-guard-delivery.mjs decides.
set -euo pipefail
payload=''
IFS= read -r -d '' payload || true
case "$payload" in
    *push* | *pulls* | *[Pp]ull*[Rr]equest* | *gh*pr* | *_pr\"* | *PR\"* | *cratis-delivery-receipts*) ;;
    *) exit 0 ;;
esac
if ! command -v node >/dev/null 2>&1; then
    printf 'BLOCKED by cratis-guard-delivery: node is not installed, so this guard cannot check a push or pull request.\n' >&2
    exit 2
fi
status=0
node "$(dirname "${BASH_SOURCE[0]}")/cratis-guard-delivery.mjs" <<<"$payload" || status=$?
[ "$status" -eq 0 ] || exit 2

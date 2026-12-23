#!/usr/bin/env bash
# Copyright (c) Cratis. All rights reserved.
# Licensed under the MIT license. See LICENSE file in the project root for full license information.
# A worker's final callback is its only durable record that a session finished. A rollout of the product
# that receives it takes minutes, so the callback has to keep trying with a growing, capped delay for much
# longer than the old one-minute curl retry, stop at once when the request itself is refused, and still
# give up in bounded time (Cratis/Direct#4299).
#
# post_callback_with_backoff is extracted verbatim from entrypoint.sh and run against a stub curl that
# refuses a set number of times and then accepts; the window and delay are shortened through the same
# environment variables a deployment can set.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$(mktemp -d)"
exec 9> "$root/trace"
BASH_XTRACEFD=9
trap 'status=$?; if [[ $status -ne 0 ]]; then echo "Failed (exit $status); last traced commands:" >&2; tail -n 40 "$root/trace" >&2; fi; rm -rf "$root"' EXIT
set -x

awk '$0 == "post_callback_with_backoff() {" { take=1 } take { print } take && /^}$/ { exit }' "$here/../entrypoint.sh" > "$root/function"
[[ $(grep -c '^}$' "$root/function") -eq 1 ]] || { echo 'post_callback_with_backoff is missing from entrypoint.sh'; exit 1; }

mkdir "$root/bin"
cat > "$root/bin/curl" <<'STUB'
#!/usr/bin/env bash
# Answers from the first line of $ANSWERS that has not been used yet; the last answer repeats.
cat > "$BODIES/$(date +%s%N)"
count=$(( $(cat "$COUNT" 2>/dev/null || echo 0) + 1 ))
printf '%s' "$count" > "$COUNT"
answer=$(sed -n "${count}p" "$ANSWERS")
[[ -n "$answer" ]] || answer=$(tail -n 1 "$ANSWERS")
if [[ "$answer" == refused ]]; then exit 7; fi
printf '%s' "$answer"
STUB
chmod +x "$root/bin/curl"
export PATH="$root/bin:$PATH" COUNT="$root/count" ANSWERS="$root/answers" BODIES="$root/bodies"
mkdir "$BODIES"
log() { printf '%s\n' "$*" >&2; }
# shellcheck source=/dev/null
. "$root/function"

attempts() { cat "$COUNT" 2>/dev/null || echo 0; }
reset() { rm -f "$COUNT"; rm -rf "$BODIES"; mkdir "$BODIES"; printf '%s\n' "$@" > "$ANSWERS"; }

export DIRECT_CALLBACK_RETRY_WINDOW_SECONDS=20 DIRECT_CALLBACK_RETRY_MAX_DELAY_SECONDS=1

# The product is down for a while (connection refused, then bad gateways) and then accepts: delivered.
reset refused refused 502 503 200
post_callback_with_backoff http://direct.example/callback '{"status":"completed"}' -H 'Authorization: Bearer x'
[[ $(attempts) -eq 5 ]]

# Every attempt carried the whole body, not just the first.
[[ $(ls "$BODIES" | wc -l) -eq 5 ]]
for body in "$BODIES"/*; do [[ $(cat "$body") == '{"status":"completed"}' ]]; done

# A callback accepted at the first try is not repeated.
reset 200
post_callback_with_backoff http://direct.example/callback '{}'
[[ $(attempts) -eq 1 ]]

# A request the product says is wrong is not retried.
reset 422
if post_callback_with_backoff http://direct.example/callback '{}'; then exit 1; fi
[[ $(attempts) -eq 1 ]]

# A product that never comes back is given up on once the window has passed, and not before it.
export DIRECT_CALLBACK_RETRY_WINDOW_SECONDS=3
reset refused
started=$SECONDS
if post_callback_with_backoff http://direct.example/callback '{}'; then exit 1; fi
elapsed=$((SECONDS - started))
[[ $elapsed -ge 2 && $elapsed -le 6 ]]
[[ $(attempts) -ge 3 ]]

# The default window outlasts a rollout: fifteen minutes, with the delay growing to half a minute.
grep -q 'DIRECT_CALLBACK_RETRY_WINDOW_SECONDS:-900' "$here/../entrypoint.sh"
grep -q 'DIRECT_CALLBACK_RETRY_MAX_DELAY_SECONDS:-30' "$here/../entrypoint.sh"

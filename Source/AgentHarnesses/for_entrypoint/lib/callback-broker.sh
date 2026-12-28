# Copyright (c) Cratis. All rights reserved.
# Licensed under the MIT license. See LICENSE file in the project root for full license information.
# shellcheck shell=bash
#
# Lifts the real callback-broker functions out of entrypoint.sh, pointed at a copy of this checkout's
# broker instead of the path the images install it at. Call scratch_create first: the copy lies in
# the scratch tree, so the cleanup finds and ends every broker, also one started in a subshell.
lift_callback_broker() {
    local harnesses="$1" definition
    definition=$(awk '/^CALLBACK_BROKER_PID=/ { take=1 } /^prepare_mcp_credentials\(\)/ { exit } take { print }' "$harnesses/entrypoint.sh")
    [[ "$definition" == *'stop_callback_broker()'* ]] || { echo 'FAIL: callback broker functions not found' >&2; exit 1; }
    cp "$harnesses/callback-broker.mjs" "$SCRATCH_ROOT/callback-broker.mjs"
    eval "${definition//\/usr\/local\/lib\/direct-progress-mcp/$SCRATCH_ROOT}"
}

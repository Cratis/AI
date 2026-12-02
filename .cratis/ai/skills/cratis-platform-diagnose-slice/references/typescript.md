# Diagnose a slice with the TypeScript SDK

## First result

On the Node Arc server's actual observable query route, a plain GET can return `202` with `isReady: false`. For a snapshot-capable query use `waitForFirstResult=true`; bound it with `waitForFirstResultTimeout=<seconds>` (positive decimal, up to 120). Invalid or duplicate wait controls are a bad request. `408` means there was no first result during the server wait; an exhausted stream with no first result is an error, not an empty list. Check the envelope for success and readiness before inspecting `data`.

This is a server HTTP control, not a React hook option. If this project calls an Arc service rather than hosting the query, use the owning service's query contract and deadlines.

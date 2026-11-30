# Diagnose a slice with the Go SDK

## First result

For an observable source that supports snapshots, GET the actual Arc route. `202` with `isReady: false` is pending. `waitForFirstResult=true` enables waiting; `waitForFirstResultTimeout=<positive seconds>` accepts fractions and is capped by the host's maximum wait. A `408` means no first result within that wait. Use GET rather than HEAD to test waiting: HEAD is a probe. Check the result for success and readiness before reading its data.

Not supported by the HTTP snapshot: async-enumerable queries — inspect the WebSocket or server-sent event stream instead.

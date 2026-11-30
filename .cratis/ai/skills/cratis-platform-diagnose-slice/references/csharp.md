# Diagnose a slice with the C# SDK

## First result

On the project's actual Arc query route, a plain HTTP GET of a snapshot-capable observable query can return `202` with `isReady: false` before a value exists. Use `waitForFirstResult=true` to wait, and `waitForFirstResultTimeout=<positive seconds>` to bound the wait (fractions are accepted). Arc returns `408` when that wait expires. Check the query result for success and readiness before reading `data`.

Not supported by a plain HTTP snapshot: async-enumerable queries — inspect the application's WebSocket or server-sent event subscription instead. Use only the remaining overall diagnostic budget for either read; an elapsed deadline is not evidence of an absent row.

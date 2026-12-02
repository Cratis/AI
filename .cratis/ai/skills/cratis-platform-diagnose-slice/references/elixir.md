# Diagnose a slice with the Elixir SDK

## First result

A plain Arc GET executes the query once and returns a query result envelope. For an observable route, repeat successful read-only GETs with a bounded deadline and delay if the result has not yet reflected the expected update. Check `isSuccess` and `isReady` before using `data`; keep failures separate from successful reads that miss the key at that moment.

Not supported in this SDK: blocking HTTP first-result wait. The wait parameters are reserved but do not alter snapshot execution. To inspect observable emissions directly, use the route's WebSocket or server-sent event transport with a client-side deadline.

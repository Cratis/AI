# Store a read model in an external service

Read this when a read model, projected or reduced, must live in another HTTP or gRPC system instead of in Chronicle. Names are illustrative.

The external service is the storage: nothing is materialized in Chronicle, and the read model has the shape the service expects. The kernel reads the previous state back from the service, compares it with the computed state and writes only on a difference. This is not a forwarder; use a translation (`cratis-screenplay-model-translation`, where installed) to publish a fact as an event.

## Declare the service and the sink

Both are application-root declarations. The read model chooses the sink with the ordinary `sink <Name>` line.

```play excerpt
service CustomersApi http
  allow writes
  operation PutCustomer    upsert PUT    /customers/{key}
    header X-Tenant "acme"
  operation DeleteCustomer remove DELETE /customers/{key}
  operation GetCustomer    read   GET    /customers/{key}
    body none

service Ledger grpc
  allow writes
  operation PutAccount upsert ledger.Accounts/Put
    key accountId
    body account
  operation GetAccount read ledger.Accounts/Get
    key accountId

sink Customers for readmodels
  external CustomersApi
    upsert PutCustomer
    remove DeleteCustomer
    read   GetCustomer
    replay allowed
```

- **Service.** `service <Name> http|grpc`; `allow writes` is required for a sink to use it (`PLAY1283`). Names are unique ignoring case; operation names are unique per service (`PLAY1278`).
- **HTTP operation.** `operation <Name> <role> <VERB> <route>`: the route is relative and contains `{key}`. `upsert` is PUT, POST or PATCH; `remove` is DELETE or POST; `read` is GET. Optional `header <Name> "<value>"` and `body none` (no request body). The read model is otherwise the JSON body.
- **gRPC operation.** `operation <Name> <role> <package.Service/Method>`: unary only. `key <field>` names the request field that takes the key, and is required on every role, `upsert` included. `body <field>` names the request field that takes the read model; without it the read model is the request message.
- **Sink.** `external <Service>` with `upsert` and `read` (both required), optional `remove`, and `replay allowed|none` (required). Each operation must play the role it is named for (`PLAY1282`).
- **Replay.** `allowed` re-sends writes on a replay with the same idempotency keys. `none` makes the observer non-replayable, for projections and reducers alike; choose it when the service cannot tolerate re-sending.
- **Removal.** A projection that removes instances needs `remove`; without it the model is refused (`PLAY1286`).

## What is refused

| Code | Cause |
| --- | --- |
| `PLAY1277` | Malformed service, line or operation (for example a route without `{key}`, a gRPC operation without `key`) |
| `PLAY1279` | Malformed `external` block, or `upsert`, `read` or `replay` missing |
| `PLAY1280`, `PLAY1281` | The sink names an undeclared service or operation |
| `PLAY1284` | An external sink on `for graphs`; only read models qualify |
| `PLAY1285` | A property typed with a `pii` or `secret` concept, directly or through a type; compliance-bearing read models are refused |

`PLAY1287` (information) reports a capture `api <Service>` that polls a service a sink also writes. A change can then return as an event; the kernel ends it by comparing state before each write, and parks the partition when the same service and key repeat in the causation chain. `PLAY1288` (warning) reports a service that no sink or capture uses.

## Boundaries

- Services and external sinks are realization metadata, like any sink: the ESM bytes and revision stay unchanged. A compilation exposes them as `ExternalServices` and `Sinks[].External`; a renderer or cache keyed on the ESM revision must hash them, or a change will not re-render.
- A passive read model has no storage, so it cannot name a sink (`PLAY0935`).
- Listing or observing instances of such a read model is not supported, and bulk writes are not supported. Every write carries an idempotency key and the correlation id.
- The deployment grants the actual destination: the kernel's external-service policy applies to writes as it does to captures.

Done when the model compiles without the diagnostics above, and a specification proves the upsert, the removal and the chosen replay mode (`cratis-screenplay-specify-outcome`).

# Store a read model in an external service

## Contents

- Declare the service and the sink
- Idempotent operations, the idempotency key and replay
- Credentials and identity
- What is refused
- Boundaries

Read this when a read model, projected or reduced, must live in another HTTP or gRPC system instead of in Chronicle. Names are illustrative.

The external service is the storage: nothing is materialized in Chronicle, and the read model has the shape the service expects. The kernel reads the previous state back from the service, compares it with the computed state and writes only on a difference. This is not a forwarder; use a translation (`cratis-screenplay-model-translation`, where installed) to publish a fact as an event.

## Declare the service and the sink

Both are application-root declarations. The read model chooses the sink with the ordinary `sink <Name>` line.

```play excerpt
service CustomersApi http
  allow writes
  operation PutCustomer    upsert PUT    /customers/{key}
    header X-Tenant "acme"
    header X-Api-Key secret "customers-api-key"
  operation DeleteCustomer remove DELETE /customers/{key}
  operation GetCustomer    read   GET    /customers/{key}
    body none

service Ledger grpc
  allow writes
  operation PutAccount upsert ledger.Accounts/Put
    key accountId
    body account
    idempotent
  operation DeleteAccount remove ledger.Accounts/Delete
    key accountId
    not idempotent
  operation GetAccount read ledger.Accounts/Get
    key accountId

sink Customers for readmodels
  external CustomersApi
    upsert PutCustomer
    remove DeleteCustomer
    read   GetCustomer
```

- **Service.** `service <Name> http|grpc`; `allow writes` is required for a sink to use it (`PLAY1283`). Names are unique ignoring case; operation names are unique per service (`PLAY1278`).
- **HTTP operation.** `operation <Name> <role> <VERB> <route>`: the route is relative and contains `{key}`. `upsert` is PUT, POST or PATCH; `remove` is DELETE or POST; `read` is GET. Optional `header <Name> "<value>"` and `body none` (no request body). The read model is otherwise the JSON body.
- **gRPC operation.** `operation <Name> <role> <package.Service/Method>`: unary only. `key <field>` names the request field that takes the key, and is required on every role, `upsert` included. `body <field>` names the request field that takes the read model; without it the read model is the request message.
- **Idempotency.** An `upsert` or `remove` says `idempotent` or `not idempotent` on its own line under the operation. See the next section; a `read` says nothing (`PLAY1277`).
- **Sink.** `external <Service>` with `upsert` and `read` (both required), optional `remove`, and an optional `replay allowed|none`. Each operation must play the role it is named for (`PLAY1282`).
- **Removal.** A projection that removes instances needs `remove`; without it the model is refused (`PLAY1286`).

## Idempotent operations, the idempotency key and replay

Replaying a read model into a service is safe only when repeating a write leaves the same result. That is a property of the operation, so it is declared per write operation. Three terms are easy to confuse:

| Term | Meaning | Who decides |
| --- | --- | --- |
| Idempotent operation | `idempotent` or `not idempotent` on one `upsert` or `remove`: the author's statement that repeating it leaves the same result | The model author, per operation |
| Idempotency key | The mechanism: every write carries a stable key (an `Idempotency-Key` header for HTTP, metadata for gRPC) that a service can use to ignore a repeat. Saying `idempotent` states that the service honors it or that the write is naturally repeatable; it changes nothing that is sent | The platform sends it always; the service chooses whether to honor it |
| Replay policy | `replay allowed\|none` on the sink. It can only narrow what the operations allow, never widen it | The read model author |

- **Effective idempotency.** What an operation says wins. An HTTP operation that says nothing follows its verb (RFC 9110): GET, PUT and DELETE are idempotent, POST and PATCH are not, so an HTTP model needs no statement unless the verb is not the whole story (a POST whose service honors the key is `idempotent`; a DELETE that appends to an audit trail is `not idempotent`). A gRPC operation has no verb, so an `upsert` or `remove` must say (`PLAY1290`); an unstated one counts as not idempotent.
- **Replay derives when left out.** Replay is allowed when every write operation the sink uses is effectively idempotent, otherwise it is none, and the compiler informs (`PLAY1292`). Leave `replay` out unless the policy must be stated.
- `replay allowed` over a write that is not effectively idempotent is an error naming the operation (`PLAY1291`): mark the operation `idempotent` only if the service honors the key, or say `replay none`. `replay none` is always accepted and makes the observer non-replayable, for projections and reducers alike; choose it when the service cannot tolerate re-sent writes.
- A compilation shows both sides: each operation carries `Idempotency` (as stated) and `IsIdempotent` (effective), each external sink the effective `Replay` and the `StatedReplay` it wrote, or `null` when derived.

```play excerpt
service OrdersApi http
  allow writes
  operation CreateOrder upsert POST /orders/{key}
    idempotent
  operation CancelOrder remove DELETE /orders/{key}
    not idempotent
  operation GetOrder    read   GET    /orders/{key}
```

Done when no `PLAY1290` or `PLAY1291` remains and each `not idempotent` has a reason the owner agreed to; `PLAY1292` is accepted knowingly or removed by stating the operation.

## Credentials and identity

A credential an operation sends never appears in the model, an event or a read model. Name it instead.

```play excerpt
service CustomersApi http
  allow writes
  managed identity scope "api://customers/.default"
  operation PutCustomer upsert PUT /customers/{key}
    header X-Api-Key secret "customers-api-key"
    body signature secret "customer-{key}-signature"
```

- **Stored secret.** `header <Name> secret "<name>"` takes a header value from a secret stored with Chronicle, and `body <property> secret "<name>"` adds a body property from one (not with `body none`; HTTP only). Chronicle keeps the value encrypted, never returns it, and resolves it when it builds the request. A name holds letters, digits and `.`, `_`, `-`, `/` (`PLAY1294`); `{key}` once makes one secret per instance, and no other placeholder is allowed (`PLAY1295`).
- **Environment keys.** Each distinct secret name is listed among the model's environment keys as `storedSecrets.<name>`, marked secret, so an operator knows what to provision before the model runs. The model carries a name, never a value.
- **Managed identity.** `managed identity scope "<scope>" [client "<id>"]`, once per service, authorizes every call, writes and capture polls, with the identity of the platform that runs Chronicle, so no secret is stored. Leave out `client` for the system-assigned or workload identity. The operator approves scopes, identities and hosts in the kernel's options; the model only names which identity. Basic, bearer and OAuth credentials and the base address are not in the model; the deployment supplies them when it registers the service.
- **Retired.** `{env:NAME}` in a header value or a route is an error (`PLAY1293`): use a fixed value for a plain setting, or a stored secret for a credential.

## What is refused

| Code | Cause |
| --- | --- |
| `PLAY1277` | Malformed service, line or operation (for example a route without `{key}`, a gRPC operation without `key`, a second managed identity, an idempotency line on a `read` or stated twice) |
| `PLAY1279` | Malformed `external` block, or `upsert` or `read` missing |
| `PLAY1280`, `PLAY1281` | The sink names an undeclared service or operation |
| `PLAY1284` | An external sink on `for graphs`; only read models qualify |
| `PLAY1285` | A property typed with a `pii` or `secret` concept, directly or through a type; compliance-bearing read models are refused |
| `PLAY1290` | A gRPC `upsert` or `remove` that does not say `idempotent` or `not idempotent` |
| `PLAY1291` | `replay allowed` over a write that is not effectively idempotent |
| `PLAY1292` | Information: no `replay` stated and a write is not idempotent, so replay derives to none |
| `PLAY1293` | `{env:NAME}` in a header value or route; retired |
| `PLAY1294`, `PLAY1295` | A stored secret name that is empty, malformed or misuses `{key}` |

`PLAY1287` (information) reports a capture `api <Service>` that polls a service a sink also writes. A change can then return as an event; the kernel ends it by comparing state before each write, and parks the partition when the same service and key repeat in the causation chain. `PLAY1288` (warning) reports a service that no sink or capture uses.

## Boundaries

- Services and external sinks are realization metadata, like any sink: the ESM bytes and revision stay unchanged. A compilation exposes them as `ExternalServices` and `Sinks[].External`; a renderer or cache keyed on the ESM revision must hash them, or a change will not re-render.
- A passive read model has no storage, so it cannot name a sink (`PLAY0935`).
- Listing or observing instances of such a read model is not supported, and bulk writes are not supported. Every write carries an idempotency key and the correlation id.
- Syntax written before idempotency existed still compiles: an HTTP model needs no statement, while each gRPC `upsert` and `remove` needs one, and a sink that stated `replay allowed` over a POST or PATCH write now fails (`PLAY1291`).
- The deployment grants the actual destination: the kernel's external-service policy applies to writes as it does to captures.

Done when the model compiles without the diagnostics above, and a specification proves the upsert, the removal and, when stated, the replay mode (`cratis-screenplay-specify-outcome`).

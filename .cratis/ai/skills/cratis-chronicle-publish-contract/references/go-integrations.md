# Go: webhooks, external services and captures

These definitions tell the **kernel** to call out or poll; nothing runs in your Go process. They are **store-wide**: every namespace handle of a store sees the same definitions. Register them on a ready store, after its events are registered. Names below are illustrative.

## Deliver events to an HTTP receiver (webhook)

```go
err := store.Webhooks().Register(ctx, "billing-feed", "https://billing.example.com/hooks/parcels",
    webhooks.WithEventTypes(dispatched.Ref()),
    webhooks.WithBearerToken(token))
if err != nil { return err }
```

Import `github.com/cratis/chronicle.go/webhooks`. `dispatched` is the `events.Type[T]` returned by event registration.

| Option | Default | Effect |
| --- | --- | --- |
| `WithEventTypes(refs...)` | every event type registered now | Deliver only these types, at the given generations |
| `WithEventSequence(id)` | `event-log` | Observe another sequence |
| `WithReplayable(bool)` | `true` | Whether the kernel may redeliver history on replay |
| `WithActive(bool)` | `true` | `false` asks for an inactive webhook; confirm with `GetAll` before relying on it |
| `WithHeader(key, value)` | none | Add a request header; the same key replaces |
| `WithBasicAuth(user, password)`, `WithBearerToken(token)`, `WithOAuth(authority, clientID, clientSecret)` | no authorization | Outbound authorization; the last one given wins |

- The target must be an absolute `http`/`https` URL with no user info; put credentials in an authorization option.
- `store.Webhooks().GetAll(ctx)` lists definitions (`Identifier()`, `EventSequence()`, `EventTypes()`, `TargetURL()`, `Headers()`, `IsActive()`, `IsReplayable()`); `Remove(ctx, id)` deletes one. Credentials are never returned, so do not re-register a read-back definition as an update.
- To prepare without sending: `def, err := webhooks.Define(store.EventTypes(), id, url, options...)` then `store.Webhooks().RegisterDefinition(ctx, def)`.
- Registration proves nothing about delivery. Send one disposable event and check the receiver's own record; the receiver must be idempotent.
- Not available: managed-identity authorization, an OAuth scope, and choosing the event generation a webhook receives.

## Describe an external service

An external service names an HTTP or gRPC endpoint or a database that the kernel itself contacts, for example as a capture source.

```go
err := store.ExternalServices().Register(ctx, "CarrierApi",
    externalservices.HTTP("https://carrier.example.com/api"),
    externalservices.WithBearerToken(token))
```

Import `github.com/cratis/chronicle.go/externalservices`.

| Option | Use |
| --- | --- |
| `HTTP(url)` | HTTP endpoint; combine with `WithHeader`, `WithBasicAuth`, `WithBearerToken`, `WithOAuth` |
| `GRPC(url)` | gRPC endpoint a capture calls a method on (route `package.Service/Method`); the server must have gRPC server reflection enabled; headers and authorization apply as for HTTP |
| `PostgreSQL(db)`, `MSSQL(db)` | Database endpoint; `db` is `externalservices.Database{Host, Port, Name, Username, Password, Options}`, port `0` for the provider default |
| `WithOption(key, value)` | Extra database provider setting |

Only the last endpoint kind given is kept; HTTP authorization does not apply to a database. Registration does not test connectivity. The SDK can register only; it cannot list or remove external services. `externalservices.Define(name, options...)` plus `RegisterDefinition` separates preparation from sending.

**Write operations (storage for a read model).** Add `externalservices.AllowWrites()` and operations to `Register`: one declaration per verb, `HTTPPutUpsert(name, "/customers/{key}")`, `HTTPPostUpsert`, `HTTPPatchUpsert`, `HTTPDeleteRemove(...)`, `HTTPPostRemove`, `HTTPGetRead(...)`, `HTTPPostRead` (the route is relative and holds `{key}`; `WithoutBody()` sends no body; `WithOperationHeader(k, v)` adds a header; `externalservices.Idempotent()` or `externalservices.NotIdempotent()` overrides what the verb implies; the generic `HTTPUpsert`, `HTTPRemove` and `HTTPRead` take a method), or `GRPCUpsertWithIdempotency(name, "pkg.Service/Method", keyField, externalservices.OperationIdempotent, externalservices.WithBodyField(f))`, `GRPCRemoveWithIdempotency` and `GRPCRead` (unary methods only; the key field is required on every one; plain `GRPCUpsert` and `GRPCRemove` are deprecated and count as not idempotent). Writes are off until the service allows them; HTTP and GRPC operations have separate shapes and a service takes only its own (a database service takes none). Every write carries an idempotency key and the correlation id. An *idempotent operation* is the author's per-write statement that repeating it leaves the same result (a verb implies it: PUT and DELETE yes, POST and PATCH no; gRPC has no verb, so state it); the *idempotency key* is the stable header or metadata every write carries; the *replay policy* is the sink's `replay`, which only narrows what the operations allow and is refused as allowed over a non-idempotent write. Stored secrets (a header or body value named from the kernel's write-only secret store), the secret-store client and managed identity are not in this client's reference yet; the clients follow the same shape as the C# one with idiomatic names. Until then set secrets with the C# client or the Workbench Secrets view, and never put a credential in a header literal. A read model uses the operations through its external service sink (`cratis-chronicle-project-view`, this SDK's reference), and the kernel refuses a sink naming an unknown operation or a service without writes.

## Declare a capture (edge case)

A capture describes how changes in external data become events. From Go you can author, validate and save a declaration. **Saving does not start it**, and the SDK has no capture worker; activation is a kernel-side operation.

```go
def, err := new(captures.Builder).
    From(captures.API("CarrierApi", "/shipments", "5m")).
    Key("id").
    Append(captures.Append(dispatched, captures.Added(),
        map[string]string{"TrackingNumber": "$.tracking"})).
    Build("ImportShipments")
if err != nil { return err }
if err := store.Captures().Validate(ctx, def); err != nil { return err }
return store.Captures().Save(ctx, def)
```

Import `github.com/cratis/chronicle.go/captures`. Register the external service and the events first.

- The appended event's persisted ID must be a single identifier starting with an uppercase ASCII letter (`ParcelDispatched`); dotted, hyphenated or lowercase-leading IDs fail with `chronicle.ErrUnsupported`. The capture name is a single identifier.
- `Build` needs a name, a source, a key and a condition per append rule. Each `Build` creates a new capture identity; keep `def` to update the same capture.
- `Validate` and `Save` return `*captures.ValidationError` when the kernel rejects the declaration; `Save` can return it even though the declaration was stored (stopped). Its `Messages` can contain mapping values; do not log them wholesale.
- A source with authorization (`captures.Webhook(path, captures.WithBearerToken(...))`) can be authored but not submitted: `Validate` and `Save` return `chronicle.ErrUnsupported`. Do not drop the credentials to get past this.

| Authoring call | Meaning |
| --- | --- |
| `API(service, route, poll)` | Poll an external HTTP or gRPC service; interval units `s`, `m`, `h`, `d` |
| `Webhook(path, options...)`, `MessageTopic(topic)` | Other sources; authoring only for now |
| `Key(path)` | Stable identity used to detect changes |
| `Added()`, `Removed()` | An item appeared or disappeared |
| `PropertyChanges(path)`, `AnyOf(paths...)`, `AllOf(paths...)`, `Transition(path, from, to)` | Property-change conditions |
| `Expression(text)` | Free-form condition; authoring only for now |
| `Append(event, condition, assignments)` | Append this event when the condition holds; assignments map event property to source expression |
| `Map(Rename(...), Template(...), Translate(...), Split(...))` | Ordered value mappings before the rules |
| `Nested(path, scope)`, `Children(path, key, scope)` with `NewScope(mappings, rules...)` | Rules for a nested object or an identified child collection |

To package a declaration as a type, implement `captures.Capturer` (`Define(*captures.Builder) error`) and call `captures.Prepare(name, capturer)`.

## Errors and secrets

- A kernel refusal arrives as `*chronicle.EnvelopeError` (match with `errors.As`; it carries `Authorized`, `AuthorizationFailureReason`, `ValidationResults` and `ExceptionMessages`). A transport failure after sending leaves the outcome unknown; read the definitions back before repeating.
- Definitions redact themselves when formatted or logged. `KernelDefinition()` returns the raw contract **including secrets**; never log it. URLs and headers can be sensitive too.

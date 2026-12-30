# C#: webhooks and external services

## Contents

- Deliver events to an HTTP receiver (webhook)
- Register an external service the kernel may call
- Not supported in this SDK

These definitions tell the **kernel** to call out; nothing runs in your process. They are **store-wide**: every namespace of the store shares them. Register them from a ready `IEventStore`, after its event types are registered. Names are illustrative.

## Deliver events to an HTTP receiver (webhook)

Use a webhook when the consumer cannot hold a connection to Chronicle (a function, another vendor's system).

```csharp
using Cratis.Chronicle.Webhooks;

await eventStore.Webhooks.Register(
    "billing-feed",
    "https://billing.example.com/hooks/parcels",
    webhook => webhook
        .WithEventType<ParcelCleared>()
        .WithBearerToken(token)
        .WithSigning(WebhookSigningMode.Ed25519));
```

| Builder call | Default | Effect |
| --- | --- | --- |
| `WithEventType<T>()` (repeatable) | every event type this client knows when it registers | Deliver only these types; later-added types need a new `Register` |
| `OnEventSequence(id)` | the event log | Observe another sequence |
| `WithBearerToken(token)`, `WithBasicAuth(user, password)`, `WithOAuth(authority, clientId, clientSecret, scope)`, `WithManagedIdentity(scope, clientId)` | no authorization | How the kernel authenticates to the receiver; the last one called wins. `scope` on OAuth and `clientId` on managed identity are optional |
| `WithHeader(key, value)` | none | Extra request header; the same key replaces |
| `WithSigning(WebhookSigningMode.Ed25519)` | `None` (unsigned) | Sign every delivery; re-register with `None` to stop |
| `WithGenerationDelivery(EventGenerationDelivery.Pinned)` | `Compatibility` | Deliver exactly the registered generation of each type |
| `NotReplayable()` | replayable | Never resend history on replay |
| `NotActive()` | active | Store the definition without delivering |

- `Register` with an existing identifier **replaces** that webhook's configuration.
- When the kernel refuses a registration, `Register` **logs the reason and returns normally**; it does not throw. A completed call is not proof: confirm with `await eventStore.Webhooks.GetAll()`.
- `GetAll()` returns `WebhookDefinition` (`Identifier`, `EventTypes`, `Target`, `EventSequenceId`, `IsReplayable`, `IsActive`, `GenerationDelivery`, `Signing`). Secrets are never returned: `Target.Headers` holds names with empty values and `Target.HeaderValuesSet` says which have a value. Never re-register a read-back definition.
- The receiver must be reachable **from the kernel** and allowed by the kernel's destination policy.
- Delivery is at least once, ordered per event source, one batch per `POST`. Make the receiver idempotent on the event sequence number. Answer `2xx` only when the whole batch is handled; answer `503` with `Retry-After` when overloaded, because most `4xx` answers pause the whole webhook.

### Verify a signed delivery in the receiver

```csharp
using Cratis.Chronicle.Webhooks;

var verifier = new WebhookSignatureVerifier(await eventStore.Webhooks.GetSigningKeys());

app.MapPost("/hooks/parcels", async (HttpRequest request) =>
{
    using var body = new MemoryStream();
    await request.Body.CopyToAsync(body);
    var result = verifier.Verify(
        request.Headers[WebhookSigningHeaders.Id],
        request.Headers[WebhookSigningHeaders.Timestamp],
        request.Headers[WebhookSigningHeaders.Signature],
        body.ToArray());
    if (!result.IsValid) return Results.Unauthorized();
    // Deserialize body and process the batch.
    return Results.Ok();
});
```

- Verify the **raw bytes** before any JSON parsing; a re-serialized body fails.
- A receiver without a Chronicle connection builds the verifier from configured key strings instead: `new WebhookSignatureVerifier(["whpk_..."])`. Both constructors accept an optional tolerance (five minutes by default).
- `result.Failure` is `MissingHeader`, `InvalidTimestamp`, `TimestampOutsideTolerance`, `InvalidId`, `NoSupportedSignature` or `SignatureMismatch`; `result.KeyId` names the key that matched.
- Keys rotate. Each `WebhookSigningPublicKey` has `KeyId`, `Status` (`Active` or `Overlap`), `PublicKey`, `CreatedAt` and `OverlapEndsAt`; a verifier built from them stops trusting an overlap key when it ends. When verification fails for a delivery whose `WebhookSigningHeaders.KeyId` header is unknown, load the keys again and verify once more. Never skip verification.
- `GetSigningKeys()` throws `WebhookSigningKeysQueryFailed` when the kernel refuses the query.
- Signing does not replace authorization; use both. Record handled `webhook-id` values to reject a captured request sent again.

## Register an external service the kernel may call

An external service names an HTTP or gRPC endpoint or a database the kernel itself contacts, for example as the source of a capture.

```csharp
await eventStore.ExternalServices.Register("CarrierApi", service => service
    .Http("https://carrier.example.com/api")
    .WithBearerToken(token));
```

| Builder call | Use |
| --- | --- |
| `Http(url)` | HTTP endpoint; combine with `WithBearerToken`, `WithBasicAuth`, `WithOAuth(authority, clientId, clientSecret, scope)` and `WithHeader` |
| `Grpc(url)` | gRPC endpoint a capture calls a method on; the server must have gRPC server reflection enabled; authorization and headers apply as for HTTP and are sent as call metadata |
| `PostgreSql(host, database, username, password, port)`, `MsSql(...)` | Database endpoint; omit `port` for the provider default |
| `WithOption(key, value)` | Extra provider setting for a database endpoint |

To let a read model or reducer store its state in the service, allow writes and declare its operations. HTTP routes are relative and hold `{key}`; a gRPC method is `package.Service/Method` with the request field that takes the key and, for the upsert, the field that takes the read model (empty: the read model is the request message).

```csharp
await eventStore.ExternalServices.Register("CustomersApi", service => service
    .Http("https://api.example.com")
    .WithBearerToken(token)
    .AllowWrites()
    .HttpPutUpsert("PutCustomer", "/customers/{key}")
    .HttpDeleteRemove("DeleteCustomer", "/customers/{key}", operation => operation.WithoutBody())
    .HttpGetRead("GetCustomer", "/customers/{key}"));

await eventStore.ExternalServices.Register("CustomersGrpc", service => service
    .Grpc("https://customers.example.com")
    .AllowWrites()
    .GrpcUpsert("Put", "customers.Customers/Put", keyField: "id", ExternalServiceIdempotency.Idempotent, bodyField: "customer")
    .GrpcRemove("Delete", "customers.Customers/Delete", keyField: "id", ExternalServiceIdempotency.Idempotent)
    .GrpcRead("Get", "customers.Customers/Get", keyField: "id"));
```

| Builder call | Use |
| --- | --- |
| `AllowWrites()` | Permit writes to this service; off by default, so a service is read only until set |
| `HttpPutUpsert`, `HttpPostUpsert`, `HttpPatchUpsert`; `HttpDeleteRemove`, `HttpPostRemove`; `HttpGetRead`, `HttpPostRead` | Named HTTP operation per verb and role; the callback refines it (`WithHeader`, `WithoutBody`, and `Idempotent()` or `NotIdempotent()` to override what the verb implies). `HttpUpsert`, `HttpRemove` and `HttpRead` take an `HttpMethod` and follow the same rule |
| `GrpcUpsert`, `GrpcRemove`, `GrpcRead` | Named unary operation: method, key field and, for a write, the required `ExternalServiceIdempotency`. The overloads without it still compile and count as not idempotent (analyzer `CHR0086`) |
| `WithSecretHeader(header, secretName)`, `WithSecretValue(property, secretName)` | HTTP operation header or body property whose value is a stored secret; the name can hold `{key}` |
| `WithManagedIdentity(scope, clientId)` | Authorize with the kernel's own managed or workload identity; no secret is stored, and the operator must approve the identity, scope and host in the kernel's options first (`cratis-chronicle-deploy-kernel`); `clientId` is optional and selects a user-assigned identity |

**Idempotent operation, idempotency key, replay policy.** An *idempotent operation* is the author's statement, per `Upsert` and `Remove` (a read states nothing), that repeating the write leaves the same result. An HTTP operation that states nothing follows RFC 9110: PUT, DELETE, GET, HEAD and OPTIONS are idempotent, POST and PATCH are not; a gRPC operation has no verb, so state it. The *idempotency key* is the stable `Idempotency-Key` header or `idempotency-key` metadata every write carries; stating an operation idempotent says the service honors it or the write is naturally repeatable, and sends nothing different. The *replay policy* is the sink's `Replay` (`cratis-chronicle-project-view`): it only narrows what the operations allow, and `Allowed` over a non-idempotent write is refused at read model registration, naming the operation. A `POST` that creates a new resource each time is not idempotent whatever it is declared as.

**Credentials and secrets.** The credentials of a service (basic password, bearer token, OAuth client secret, a database password and the value of a sensitive header such as `Authorization` or `X-Api-Key`) are stored encrypted with the kernel's encryption certificate; registering one on a production kernel without a certificate fails with `EncryptionCertificateNotConfigured`. No query, Workbench view or CLI returns them. A value an operation sends per request belongs in the write-only secret store, not in `WithValue` or a header literal: `await eventStore.Secrets.Set("orders-api-key", apiKey)` (scope `SecretStoreScope.EventStore` by default, `Namespace` or `Global`; the narrowest wins; `List()` returns names and scopes, never a value) and name it with `WithSecretHeader`. Store the secret first: registering a service that names an unstored secret is refused, naming it. A request value cannot be read from the kernel's environment (an `{env:NAME}` value is refused at registration); the kernel's environment is not a place for application secrets.

Registration refuses an HTTP operation on a gRPC service and the reverse, a route without `{key}`, a malformed gRPC method, a fixed value and a secret for the same header or property, and a secret on a gRPC operation or an operation without a body. A read model chooses the operations with `[ExternalServiceSink]` (`cratis-chronicle-project-view`). The kernel's external-service policy applies to writes as to captures, and every write carries `Idempotency-Key` and `X-Correlation-Id` (gRPC metadata `idempotency-key` and `x-correlation-id`).

Only the last endpoint kind called is kept. Registration does not test connectivity, and a kernel refusal throws. Load every secret at runtime.

## Not supported in this SDK

- **Removing a webhook or an external service, or listing external services:** use the Workbench.
- **Rotating webhook signing keys:** an administrator operation on the kernel; afterwards call `GetSigningKeys()` again.
- **Captures (turning external data into events):** the capture attributes and builder types describe a capture but the client neither registers nor starts one. Do not build on them; author captures in the Workbench.

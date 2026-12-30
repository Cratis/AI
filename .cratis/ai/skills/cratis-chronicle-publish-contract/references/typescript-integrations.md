# Webhooks and external services from the Node client

These definitions tell the **kernel** to call out; nothing runs in your Node process. They belong to the event store, not to one namespace. The target must be reachable from the kernel and allowed by its outbound policy. Read secrets from configuration, never from source. Names are illustrative.

## Deliver events to an HTTP receiver (webhook)

Default: register explicitly on a ready store, after its event types are registered.

```ts
await store.webhooks.register('billing-feed', 'https://billing.example.com/hooks/parcels', builder => builder
    .withEventType(ParcelDispatched)
    .withBearerToken(token));
```

Keep the ID stable and register at startup. A kernel refusal rejects the promise; an empty target URL throws before anything is sent.

| Builder method | Effect |
| --- | --- |
| `withEventType(Type)` | Select a decorated event class; chain for several. With none selected, **every** event type the client has registered is delivered |
| `onEventSequence(new EventSequenceId('outbox'))` | Observe another sequence; default is the event log |
| `withBearerToken(token)` / `withBasicAuth(user, password)` / `withOAuth(authority, clientId, clientSecret, scope?)` | Authenticate to the receiver; the last call wins. `scope` is a space-delimited string forwarded unchanged; omitted or empty sends none |
| `withHeader(key, value)` | Add a fixed request header; the same key replaces |
| `withSigning(WebhookSigningMode.Ed25519)` / `withSigning(WebhookSigningMode.None)` | Enable or disable signing; omitting it preserves the signing mode of an existing definition |
| `notReplayable()` | Never redeliver history on replay; default is replayable |
| `notActive()` | Register without delivering; default is active |

Alternatively declare a class for discovery; import its module before obtaining the store, which registers it with the store's other artifacts (and again after a reconnect):

```ts
@webhook('billing-feed', 'https://billing.example.com/hooks/parcels')
class BillingFeed implements IWebhook {
    define(builder: IWebhookDefinitionBuilder): void {
        builder.withEventType(ParcelDispatched).withBearerToken(config.billingToken);
    }
}
```

`@webhook(targetUrl)` uses the class name as the ID; `@webhook(id, targetUrl, eventSequenceId)` also selects the sequence. `define` is optional. Use one recipe per webhook, not both.

`await store.webhooks.getWebhooks()` lists the store's definitions (`Identifier`, `EventSequenceId`, `EventTypes`, `Target.Url`, `Target.Headers`, `IsReplayable`, `IsActive`); credentials are never returned, and a definition is not delivery evidence. `await store.webhooks.remove('billing-feed')` deletes one. `discover()` and `registerDiscovered()` exist for the store's own startup; do not call them in application code.

Registration proves nothing about delivery: send one disposable event and check the receiver's own record. The receiver must be repeat-safe. Use `store.webhooks.getSigningKeys()` to list public signing keys, `store.webhooks.rotateSigningKey(overlapSeconds?)` to rotate as a kernel administrator, and `WebhookSignatureVerifier` at the receiver. Delivery retry, host allow-lists and managed identity are kernel configuration, not client options.

## Register an external service

An external service is a named endpoint definition (HTTP, gRPC or database) the kernel can use for integration. It is usually managed in the Workbench; register from code when the application owns the definition. The name is the identifier.

```ts
await store.externalServices.register('CustomersApi', builder => builder
    .http('https://api.example.com')
    .withBearerToken(token)
    .withHeader('X-Tenant', 'north'));

await store.externalServices.register('CustomersDb', builder => builder
    .postgreSql('db.example.com', 'customers', user, password, 5432));
```

| Builder method | Effect |
| --- | --- |
| `http(url)` / `grpc(url)` | HTTP endpoint (the default kind) or gRPC endpoint with server reflection enabled |
| `withBearerToken`, `withBasicAuth`, `withOAuth(authority, clientId, clientSecret, scope?)`, `withHeader` | HTTP or gRPC authentication and fixed headers; gRPC sends headers as call metadata |
| `msSql(host, database, username, password, port?)` / `postgreSql(...)` | Database endpoint; an omitted port is sent as 0, so pass the port explicitly |
| `withOption(key, value)` | Extra string option for a database endpoint |

`register` rejects with the kernel's validation messages when the definition is refused. Choose one endpoint kind per service.

**Write operations (storage for a read model).** Call `allowWrites()` and declare operations on the builder: one declaration per verb, `httpPutUpsert('PutCustomer', '/customers/{key}')`, `httpPostUpsert`, `httpPatchUpsert`, `httpDeleteRemove(name, route, op => op.withHeader('X-Reason', 'sync').withoutBody())`, `httpPostRemove`, `httpGetRead(...)`, `httpPostRead` (the route is relative and holds `{key}`; `op.idempotent()` or `op.notIdempotent()` overrides what the verb implies; the generic `httpUpsert(name, method, route)`, `httpRemove` and `httpRead` take a method), or `grpcUpsert(name, 'pkg.Service/Method', keyField, 'idempotent', bodyField)`, `grpcRemove(name, method, keyField, 'idempotent')` (`'idempotent'` or `'notIdempotent'`) and `grpcRead` (unary methods only; the overloads without an idempotency are deprecated and count as not idempotent). Building fails for an operation of the wrong shape or a route without `{key}`. Writes are off until the service allows them; HTTP and GRPC operations have separate shapes and a service takes only its own (a database service takes none). Every write carries an idempotency key and the correlation id. An *idempotent operation* is the author's per-write statement that repeating it leaves the same result (a verb implies it: PUT and DELETE yes, POST and PATCH no; gRPC has no verb, so state it); the *idempotency key* is the stable header or metadata every write carries; the *replay policy* is the sink's `replay`, which only narrows what the operations allow and is refused as allowed over a non-idempotent write. Stored secrets (a header or body value named from the kernel's write-only secret store), the secret-store client and managed identity are not in this client's reference yet; the clients follow the same shape as the C# one with idiomatic names. Until then set secrets with the C# client or the Workbench Secrets view, and never put a credential in a header literal. A read model uses the operations through its external service sink (`cratis-chronicle-project-view`, this SDK's reference), and the kernel refuses a sink naming an unknown operation or a service without writes.

## Not supported in this SDK

- Listing or removing external services, pinned generation delivery and managed-identity targets: manage these in the Workbench or with a client that exposes them; do not overwrite such a definition from Node.
- Captures that turn external data into events: define them with a supporting client or operator tooling.

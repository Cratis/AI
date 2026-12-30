# Java: webhooks, external services and captures

## Contents

- Deliver events to an HTTP receiver (webhook)
- Describe an external service
- Declare a capture (edge case)
- Not supported in this SDK

These definitions tell the **kernel** to call out or poll; nothing runs in your process. They are **store-wide**: every namespace handle of a store sees the same definitions. The static bridges in `io.cratis.chronicle.java` block until the kernel answers; `store` below is a `BlockingEventStore`. Names are illustrative.

## Deliver events to an HTTP receiver (webhook)

Default: declare a discoverable class. Automatic registration sends it on connect, after event types and projections.

```java
import io.cratis.chronicle.webhooks.IWebhookDefiner;
import io.cratis.chronicle.webhooks.IWebhookDefinitionBuilder;
import io.cratis.chronicle.webhooks.Webhook;

@Webhook(id = "billing-feed", targetUrl = "https://billing.example.com/hooks/parcels")
public class BillingFeed implements IWebhookDefiner {
    @Override
    public void define(IWebhookDefinitionBuilder builder) {
        builder.withEventType(ParcelDispatched.class)
            .withBearerToken(System.getenv("BILLING_HOOK_TOKEN"));
    }
}
```

`@Webhook` is required: `targetUrl` is mandatory and `id` defaults to the simple class name. A definer without the annotation is **silently skipped**. When the URL is only known at runtime, register inline instead:

```java
var webhooks = store.unwrap().getWebhooks();
WebhooksServiceJavaBridge.register(webhooks, "billing-feed", targetUrl,
    b -> b.withEventType(ParcelDispatched.class));
```

| Builder call | Default | Effect |
| --- | --- | --- |
| `withEventType(Event.class)` | none selected | Deliver this event type; repeat per type. A class without `@EventType` is silently ignored |
| `notReplayable()` | replayable | The kernel must not redeliver history on replay |
| `notActive()` | active | Register the definition without delivering |
| `withHeader(key, value)` | none | Add a request header; the same key replaces |
| `withBasicAuth(user, password)`, `withBearerToken(token)`, `withOAuth(authority, clientId, clientSecret[, scope])` | no authorization | Outbound authorization; the last one given wins |

- `WebhooksServiceJavaBridge.register(webhooks, new BillingFeed())` sends annotated definer instances explicitly (use with automatic registration off). Re-registering an ID replaces its definition.
- `WebhooksServiceJavaBridge.getAll(webhooks)` lists definitions (`getIdentifier()`, `getEventSequenceId()`, `getEventTypesList()`, `getTarget().getUrl()`, `getIsActive()`, `getIsReplayable()`); `remove(webhooks, id)` deletes one. Credentials are not returned, so never re-register a read-back definition as an update.
- Registration proves nothing about delivery. Send one disposable event and check the receiver's own record; the receiver must be idempotent.
- Always select event types explicitly. Read secrets from configuration, never from source.

## Describe an external service

An external service names an HTTP or gRPC (`grpc(url)`, server reflection enabled) endpoint or database the kernel itself contacts, for example as a capture source. The name is also its identifier. Register it at startup, before anything that refers to it:

```java
ExternalServicesServiceJavaBridge.register(store.unwrap().getExternalServices(), "CarrierApi",
    b -> b.http("https://carrier.example.com/api").withBearerToken(token));
```

| Builder call | Use |
| --- | --- |
| `http(url)` | HTTP endpoint; combine with `withHeader`, `withBasicAuth`, `withBearerToken`, `withOAuth` (last authorization wins) |
| `postgreSql(host, database, username, password, port)`, `msSql(…)` | Database endpoint; port `0` selects the provider default |
| `withOption(key, value)` | Extra database provider setting, for example `"Encrypt"` to `"true"` |

Only the last endpoint kind given is kept; HTTP headers and authorization do not apply to a database. Registration does not test connectivity. The client can register only; it cannot list or remove external services.

**Write operations (storage for a read model).** Call `allowWrites()` and declare operations on the builder: one declaration per verb, `httpPutUpsert(name, "/customers/{key}", op -> { op.withHeader("X-Source", "chronicle"); return Unit.INSTANCE; })`, `httpPostUpsert`, `httpPatchUpsert`, `httpDeleteRemove`, `httpPostRemove`, `httpGetRead`, `httpPostRead` (the route is relative and holds `{key}`; `op.withoutBody()` sends no body; `op.idempotent()` or `op.notIdempotent()` overrides what the verb implies; the generic `httpUpsert`, `httpRemove` and `httpRead` take a method), or `grpcUpsert(name, "pkg.Service/Method", "id", ExternalServiceIdempotency.Idempotent, "customer")`, `grpcRemove(name, method, keyField, ExternalServiceIdempotency.Idempotent)` and `grpcRead` (unary methods only; Java passes every argument, and the overloads without an idempotency are deprecated and count as not idempotent). An operation of the wrong shape is refused when the service is built. Writes are off until the service allows them; HTTP and GRPC operations have separate shapes and a service takes only its own (a database service takes none). Every write carries an idempotency key and the correlation id. An *idempotent operation* is the author's per-write statement that repeating it leaves the same result (a verb implies it: PUT and DELETE yes, POST and PATCH no; gRPC has no verb, so state it); the *idempotency key* is the stable header or metadata every write carries; the *replay policy* is the sink's `replay`, which only narrows what the operations allow and is refused as allowed over a non-idempotent write. Stored secrets (a header or body value named from the kernel's write-only secret store), the secret-store client and managed identity are not in this client's reference yet; the clients follow the same shape as the C# one with idiomatic names. Until then set secrets with the C# client or the Workbench Secrets view, and never put a credential in a header literal. A read model uses the operations through its external service sink (`cratis-chronicle-project-view`, this SDK's reference), and the kernel refuses a sink naming an unknown operation or a service without writes.

## Declare a capture (edge case)

A capture is a kernel-run job that turns changes in external data into events. Implement `ICapture`; discovery saves it on connect and starts it, after reactors and reducers are registered:

```java
import io.cratis.chronicle.captures.ICapture;

public class CarrierShipments implements ICapture {
    @Override public String getId() { return "7b0c9a52-3e4d-4f6a-9c1b-2d5e8f7a6b10"; }
    @Override public String getDeclaration() {
        return """
            capture CarrierShipments
              source api
                api CarrierApi
                route /shipments
                poll 5m
              key id
              append ShipmentReported
                when status
                trackingNumber = $.tracking
                status = $.status
            """;
    }
}
```

The declaration is parsed and run by the kernel. It needs exactly one `source` block and one `key` directive, and every `append` block needs a `when` clause. `api` names a registered external service; `route` is appended to its URL; `poll` sets the interval. Override `getStartOnRegistration()` to return `false` to save the capture but leave starting to an operator.

The capture `id` must be a **UUID string** and stay stable: the client parses it and any other text fails with `IllegalArgumentException`; a changed ID creates a second capture. The readable name comes from the `capture <Name>` line.

Calls throw `ChronicleCommandRejected` when the kernel refuses the operation or the caller is not authorized. A declaration rejected during automatic registration is **written to standard error and does not fail registration**; read the captures back when one must be running. For declarations known only at runtime use the bridge:

```java
var captures = store.unwrap().getCaptures();
var result = CapturesServiceJavaBridge.save(captures, captureId, declaration);
if (result.isSuccess()) CapturesServiceJavaBridge.start(captures, captureId);
else report(result.getMessages());
```

| `CapturesServiceJavaBridge` | Does |
| --- | --- |
| `validate(captures, declaration)` | Checks without saving; returns `CaptureValidationMessage` (`getMessage()`, `getLine()`, `getColumn()`) |
| `save(captures, id, declaration)` | Saves, replacing that ID; returns `CaptureDeclarationResult.Accepted` (`getCapture()`) or `Rejected`. **Saving does not start it** |
| `start(captures, id)` | Starts appending; a non-empty message list means it did not start |
| `stop(captures, id)` / `delete(captures, id)` | Stops (stays saved) / removes |
| `getAll(captures)` | Snapshot of `Capture` (`getId()`, `getName()`, `getDeclaration()`, `getStatus()`, `isStarted()`) |

Decide on `result.isSuccess()`, not on whether messages exist: an accepted declaration can carry messages. Stopping or deleting a capture never removes events it already appended.

## Not supported in this SDK

- A blocking change stream of captures — poll `getAll` at the interval the task needs.
- Selecting another webhook input sequence from Java (the sequence ID type cannot be constructed from Java) — observe the event log, or define that webhook in Kotlin.

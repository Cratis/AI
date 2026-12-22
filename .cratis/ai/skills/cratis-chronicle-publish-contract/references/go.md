# Publish and receive a contract in Go

Use `github.com/cratis/chronicle.go` (package `chronicle`) and its `events`, `eventsequences` and `eventstoresubscriptions` subpackages. Names are illustrative. The owning producer declares visibility: in Go, register the type with `events.WithPublic()`. The kernel then refuses it on the event log, so use a separate private type there. `events.WithPrivate()` reverts it; omitting both keeps the stored value. Visibility does not route: still append to the outbox.

## Default: consume by origin

On the destination, register the shared wire shape and a handler before constructing the client. Here `recordClearance` is the application's idempotent handler of type `func(context.Context, ParcelCleared) error`.

```go
type ParcelCleared struct { Depot string `json:"depot"` }
```

```go
r := chronicle.NewRegistry()
_, err := chronicle.RegisterEvent[ParcelCleared](r,
    events.WithID("parcel-cleared"), events.WithSourceStore("dispatch"))
if err != nil { return err }
if err := chronicle.RegisterReactorHandler(r, "track-clearance", recordClearance); err != nil { return err }
client, err := chronicle.NewClient(chronicle.WithRegistry(r), chronicle.WithConnectionString(connectionString))
if err != nil { return err }
defer client.Close()
target, err := client.EventStore(ctx, "tracking", chronicle.WithNamespace("operations"))
if err != nil { return err }
```

Use a kernel connection string with appropriate credentials and trusted TLS. Keep the client alive while handling. Store registration combines reactor, reducer and projection type IDs into one subscription per external source (ID = source name). The input is `inbox-dispatch`; a local origin does not select the local outbox. Do not mix origins in an inferred observer or add a second subscription for it.

When the type has no origin, pass `reactors.WithSourceStore("dispatch")` to `RegisterReactorHandler` or `reducers.WithSourceStore("dispatch")` to `RegisterReducerHandlers`; do not also pass `WithEventSequence`. For a projection, `projections.WithEventSequence("inbox-dispatch")` selects that input and provisions forwarding. `definition.ExternalSubscription()` returns its source and distinct consumed IDs, including nested, child and removal inputs. An explicit non-inbox projection input does not provision forwarding.

## Direct append

With a source handle for `dispatch` in `operations`, use this only when the type is already registered and verified public at the kernel. A local Go descriptor or successful append is not that proof. Keep the private inspection on `source.EventLog()`.

```go
out, err := source.EventSequence("outbox")
if err != nil { return err }
result, err := out.Append(ctx, "parcel-42", ParcelCleared{Depot: "north"})
if err != nil { return err } // outcome may be unknown; reconcile before retry
if err := result.Err(); err != nil { return err }
```

For a feed filtered by another client, append with `eventsequences.WithNamedTags(events.NamedTag{Name: "audience", Value: "tracking"})`. Tags are forwarded metadata, not private storage. Private log append and public outbox append are separate writes.

## Explicit feed instead of inference

On a target without an automatically provisioned feed, use a stable ID and specify exactly the persisted IDs needed:

```go
subs := target.Subscriptions()
if err := subs.Subscribe(ctx, "clearance-feed", "dispatch", "parcel-cleared"); err != nil { return err }
```

Alternatively construct `d, err := eventstoresubscriptions.Define(target.EventTypes(), "clearance-feed", "dispatch", "parcel-cleared")`, check `err`, then call `subs.Register(ctx, d)`. IDs need not exist in the local catalog, but each forwarded type must be registered in the destination store before its inbox append succeeds; repeated IDs collapse. Omitting IDs selects the current non-historical catalog, not future types. Blank IDs/source and self-subscription are invalid. Definitions are store-wide, not namespace-specific. Reusing an ID updates the definition. Registration acknowledges configuration only; on ambiguous RPC failure inspect before retrying.

`defs, err := subs.GetAll(ctx)` lists definitions: after checking `err`, inspect `d.Identifier()`, `d.SourceStore()` and `d.EventTypes()`. Go models IDs only and serializes generation-one filters; do not round-trip another client's richer definition. Use `subs.Unsubscribe(ctx, "clearance-feed")` and check the error to stop this feed without deleting inbox rows.

## Verify receipt and recover

Read the same namespace on the destination. Under a caller deadline, repeat this read with a bounded interval until the expected row appears. Leave the type filter empty so unexpected types for the parcel are visible too.

```go
in, err := target.EventSequence("inbox-dispatch")
if err != nil { return err }
parcel := events.SourceID("parcel-42")
rows, err := in.ReadFrom(ctx, 0, eventsequences.FromFilter{SourceID: &parcel})
if err != nil { return err }
```

Inspect each row's `Context.EventType.ID`, `Context.SourceID` and `Content` (JSON); require the expected depot and no private inspection in the test history. Check the handler's effect separately. For handling recovery, `job, err := target.Observers().Replay(ctx, "track-clearance", "inbox-dispatch")` requests replay; job acceptance is not completion. Replaying forwarding on the source instead may add duplicate inbox rows.

## Other outward integrations

To have the kernel deliver events to an HTTP receiver (webhook), register an external service it may call, or declare a capture that turns external data into events, read [webhooks, external services and captures](go-integrations.md).

## Not supported in this SDK

- Assembly-wide origins: specify Go consumer origin per type or observer.
- Event-target projection/reducer publication and output override: explicitly append the approved fact, or use a producer that supports state-change publication. Input sequence selection never sets output.
- Keyed outbox batch append: for one event use `AppendOnce(ctx, key, source, event)` on the outbox sequence and retry with the same key and inputs. Reconcile ambiguous batches using an application occurrence ID; do not blindly retry or repurpose import keys.
- Discoverable named subscription definitions: explicitly register at startup or let observer origins provision the feed.
- Named-tag/audience subscription filters and pinned generation delivery: use a capable client to own the definition; keep Go's automatic route off that feed. Ordinary Go filters rely on kernel compatible delivery, not a generation pin. Consumer-side filtering is not a disclosure boundary.

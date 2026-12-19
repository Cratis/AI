# Guard the history used by a Node command

## Contents

- Read, decide and append
- Guard more than one dependency
- Choose a policy only for writes without explicit evidence
- Guarded decision reads
- Not supported in this SDK

## Read, decide and append

Use `@cratis/chronicle` on the server. Obtain the event log from the command's configured client, store and namespace. The example assumes registered `@eventType()` classes `BayClaimed` and `BayReleased`; these are the only events that change occupancy, and each is routed to the affected bay. Names are illustrative.

```ts
import { ChronicleClient, ChronicleOptions, EventSequenceNumber, getEventTypeFor } from '@cratis/chronicle';

const client = new ChronicleClient(ChronicleOptions.fromConnectionString(connectionString));
const log = (await client.getEventStore('Dispatch')).eventLog;

async function claim(bayId: string) {
    const types = [BayClaimed, BayReleased];
    const history = await log.getForEventSourceIdAndEventTypes(bayId, types);
    // Occupancy is determined entirely by the most recent transition.
    const last = history.reduce<(typeof history)[number] | undefined>((latest, e) =>
        !latest || e.context.sequenceNumber > latest.context.sequenceNumber ? e : latest, undefined);
    if (last?.eventType.id.value === getEventTypeFor(BayClaimed).id.value) return 'occupied';

    const result = await log.append(bayId, new BayClaimed(), {
        concurrencyScope: {
            sequenceNumber: last?.context.sequenceNumber ?? EventSequenceNumber.beforeFirst.value,
            eventSourceId: true,
            eventTypes: types.map(t => getEventTypeFor(t))
        }
    });
    if (result.concurrencyViolation) return 'stale';
    if (!result.isSuccess) throw new Error('Claim rejected', { cause: result });
    return 'claimed';
}
```

`sequenceNumber` is a `bigint` upper bound for matching history. `beforeFirst.value` requires no match; neither zero (a real position) nor `unset.value` means that. Never turn a failed read into empty history or replace its boundary with a later tail. `eventSourceId: true` binds the predicate to the append's source (or batch label); omitted/false does not restrict it. Omit `eventTypes` only when all types should count.

For a stream-specific decision, narrow **both** operations identically:

```ts
const history = await log.getForEventSourceIdAndEventTypes(bayId, types, streamType, streamId, sourceType);
// Fold history and obtain observedPosition as above, then:
const routeScope = { sequenceNumber: observedPosition, eventSourceId: true,
    eventSourceType: sourceType, eventStreamType: streamType, eventStreamId: streamId,
    eventTypes: types.map(t => getEventTypeFor(t)) };
const result = await log.append(bayId, claimed, { sourceType, streamType, streamId, concurrencyScope: routeScope });
```

The three strings in `routeScope` independently filter history; the shorter option names outside it route the new event. A conflict reports `eventSourceId`, `expectedSequenceNumber` and `actualSequenceNumber`. Re-read and decide again only on confirmed conflict. Inspect `constraintViolations` and `errors` separately; reconcile an ambiguous transport outcome before retrying.

## Guard more than one dependency

```ts
const results = await log.appendMany([{ eventSourceId: bayId, event: claimed }], {
    concurrencyScopes: { [bayId]: occupancyScope, [carrierId]: capacityScope }
});
```

Use distinct source IDs and predicates derived from the respective reads. Inspect every returned `AppendResult`. For writes to one source, `log.appendMany(bayId, events, { concurrencyScope: occupancyScope })` reuses one guard. A batch's keyed entry takes precedence over its shared `concurrencyScope`. Only one predicate fits each ID; don't overwrite a required guard. Use one covering predicate derived from a correspondingly broader read, or delegate the decision.

Inside an existing unit, stage `unit.addEvent(log.id, bayId, claimed, { concurrencyScope: occupancyScope })`; unequal scopes for the same ID and sequence conflict. Let the application owner `await unit.commit()` and inspect `unit.isSuccess`, `unit.getConcurrencyViolations()` and `unit.getAppendResults()` before responding, or `await unit.rollback()` to abandon staged events. Keep the guarded write on one sequence; the unit groups commits by sequence.

## Choose a policy only for writes without explicit evidence

`ChronicleOptions` defaults to `ConcurrencyScopeStrategies.optimistic`: for a registered route with concurrency dimensions the SDK reads the tail for the selected source ID/type and stream type/ID, mapping an empty tail to `beforeFirst`. No dimensions means no derived guard. This protects the interval from tail lookup to append, **not** an earlier application decision. `log.getTailSequenceNumber(bayId, sourceType, streamType, streamId, types)` resolves a scoped tail explicitly; it does not return state.

Set the factory option `concurrencyScopeStrategy: ConcurrencyScopeStrategies.none` only for unconditional writes. Alternatively, supply a synchronous or asynchronous callback. Example policy for writes whose only dimension is source ID:

```ts
const options = ChronicleOptions.fromConnectionString(connectionString, {
    concurrencyScopeStrategy: async ({ eventSourceId, readTail }) => {
        const tail = await readTail(eventSourceId);
        return { eventSourceId: true, sequenceNumber: tail.value === EventSequenceNumber.unset.value
            ? EventSequenceNumber.beforeFirst.value : tail.value };
    }
});
```

The callback also receives `events` and `options`; `readTail` accepts optional source ID, source type, stream type and stream ID in that order. Returning `undefined` disables that check; throwing aborts preparation. Explicit scopes bypass the strategy. There is no independent first-append switch.

## Guarded decision reads

`store.decisionReads` folds an admitted projection read model and guards a later append on the state it was read from. `admit(Type)` checks eligibility locally; an ineligible shape (reducer, join, hierarchy, event-property routing, key not the event source ID) is refused with a reason. `getDetached(Type, key)` returns a `DecisionRead` (`instance`, `exists`) with no unit of work; `get(Type, key)` enrolls the read in the current unit of work (`unit.hasEnrolledDecisionReads`). Append detached reads with `store.decisionReads.appendMany(log, events, [read])`, which returns `{ isSuccess, results, concurrencyViolations, conflicts }`; `getConflicts` maps violations to the affected model and key. A read made through another client connection, or before a reconnect, is refused. A later redaction or revision of the read events is not detected; use an explicit scope where that matters.

## Not supported in this SDK

- No dependency description, reducer fold or per-stream decision declaration. For a model that is not an admitted projection, read complete finite history with matching filters as above; do not treat a stored model or query error as decision evidence.
- No protected validator/handler injection. Take the read in the command owner and carry it (or explicit predicates) all the way to the append, or send the intent to a service that can acquire and enforce every read.
- No protected owner claim, immediate-append barrier, guarded empty completion or early HTTP completion feature. An empty unit validates nothing; a batch with explicit keyed scopes needs an event. Keep completion in the command owner, before responding, or delegate both decision and commit. Do not manufacture an event just to validate.

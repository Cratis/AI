# Specify an Arc Node.js server

## Contents

- Command scenarios
- Setup and trusted context
- Command assertions
- Snapshot and observable queries
- Low-level definitions, HTTP and sessions
- In-memory Chronicle
- Chronicle kernel command scenarios
- Kernel-backed queries
- Fixtures and runners

Names in examples are illustrative. Import Arc's scenario helpers from `@cratis/arc.testing`; install `@cratis/arc.chronicle` and `@cratis/chronicle` for Chronicle cases.

## Command scenarios

`CommandScenario.for(Command, ...artifacts)` (or `new CommandScenario(Command, ...artifacts)`) takes the command and its decorated validators, supporting types and integrations. `execute(valuesOrInstance)` executes the pipeline; `validate(valuesOrInstance)` runs binding, authorization and validation but not `provide`, `handle` or execution scopes. Both accept a command instance or partial properties and return a new `ScenarioCommandResult`. Validation preflights handler registrations and resolves validator services. Inspect the returned result; for rejected execution also assert that handler effects did not occur.

```typescript
import assert from 'node:assert/strict';
import { afterEach, beforeEach, describe, it } from 'vitest';
import { command, CommandValidator, inject, roles, validator } from '@cratis/arc.core';
import { CommandScenario } from '@cratis/arc.testing';
import { field } from '@cratis/fundamentals';

class DispatchQueue {
    readonly jobs: string[] = [];
    enqueue(job: string): void { this.jobs.push(job); }
}

@command()
@roles('Dispatcher')
class DispatchJob {
    @field(String) job!: string;

    @inject(DispatchQueue)
    handle(queue: DispatchQueue): string {
        queue.enqueue(this.job);
        return this.job;
    }
}

@validator(DispatchJob)
class DispatchJobValidator extends CommandValidator<DispatchJob> {
    constructor() {
        super();
        this.ruleFor(command => command.job).notEmpty();
    }
}

const dispatcher = { id: 'operator-1', roles: ['Dispatcher'], isAuthenticated: true };
const spectator = { id: 'operator-2', roles: ['Spectator'], isAuthenticated: true };

describe('when dispatching a job', () => {
    let queue: DispatchQueue;
    let scenario: CommandScenario<DispatchJob>;
    beforeEach(() => {
        queue = new DispatchQueue();
        scenario = CommandScenario.for(DispatchJob, DispatchJobValidator);
        scenario.services.addSingleton(DispatchQueue, queue);
    });
    afterEach(() => scenario.dispose());

    it.each([{ principal: undefined }, { principal: spectator }])('should deny a caller without access (%o)', async ({ principal }) => {
        const result = await scenario.withContext({ principal }).execute({ job: 'j-1' });
        assert.deepEqual({ authorized: result.isAuthorized, jobs: queue.jobs }, { authorized: false, jobs: [] });
    });

    it('should enqueue and return the job for a dispatcher', async () => {
        const result = await scenario.withContext({ principal: dispatcher }).execute({ job: 'j-1' });
        assert.deepEqual({ success: result.isSuccess, response: result.response, jobs: queue.jobs },
            { success: true, response: 'j-1', jobs: ['j-1'] });
    });

    it('should reject an empty job without enqueueing it', async () => {
        const result = await scenario.withContext({ principal: dispatcher }).execute({ job: '' });
        result.shouldNotBeSuccessful().shouldHaveValidationErrorForMember('job');
        assert.deepEqual(queue.jobs, []);
    });
});
```

For validate-only coverage, use the same arrangement with `validate`: assert denial for a refused caller and success without enqueuing anything for the valid caller. Data-dependent denial returned by `provide` via `denied(reason)` needs `execute`; assert `shouldNotBeAuthorized()` and the stable `authorizationFailureReason` if it is a contract.

## Setup and trusted context

These setup members also apply to `QueryScenario` and `ObservableQueryScenario` unless noted:

- `services.addSingleton(Token, instance)` — reuse a caller-owned fake and inspect it after the act.
- `services.addScoped(Token, (scope: ServiceScope) => instanceOrPromise)` — resolve once per operation or subscription scope; the application owns what the factory creates.
- `services.addTransient(Token, (scope: ServiceScope) => instanceOrPromise)` — resolve anew on each request for the service; the application owns factory-created instances.
- Tokens are classes or `ServiceToken<T>` values. In a contextual factory use `await scope.resolve(OtherToken)` for another registration and `scope.identity` for the captured execution context. Import these types from `@cratis/arc.core`.
- `extend((builder: ArcApplicationBuilder) => { ... })` — install builder integrations and metadata before the scenario adds its artifacts.
- `context` — inspect the stored partial context; `withContext(overrides)` merges values for subsequent acts. `principal` is `{ id, roles, isAuthenticated, name?, claims?, scheme? }`; leave it unset for anonymous and vary `roles`, `scheme` or `claims` for authorization cases. Set `tenantId`, `correlationId` and `signal` to exercise tenant behavior, correlation or cancellation. A direct tenant override does not exercise the tenant resolver.
- `connectionId` and `remoteAddress` are optional trusted connection fields, not inputs to bind to an operation. Direct subscription budgets group by tenant and authenticated principal, or anonymous peer address. Without a peer address the budget is shared across unattributed anonymous callers in that tenant; a new `connectionId` alone does not grant a new allowance.
- Defaults: no principal or tenant, a random correlation ID, a fresh signal, and `Severity.Warning`. The pipeline blocks authored issues above the allowed severity. `Severity` members are `Unknown`, `Information`, `Warning`, `Error` in ascending order. Command scenarios offer `withAllowedValidationSeverity(severity)`; snapshot calls force `Warning`, whereas direct observable calls use `withContext({ allowedSeverity })` or the supplied execution context.
- `withSerializationRoundTrip(false)` — skip JSON stringify/parse only when testing a direct-object boundary; the scenario still wire-encodes input. By default concept values in responses are observed as wire primitives.
- `dispose()` — await after the last act; idempotent, including a first build in flight. Service and extension registration must finish before the first act. Build/registration mistakes, ambiguous or unknown operations and use after disposal can throw instead of returning a result.

If the application uses generated parameter bindings instead of `@inject(DispatchQueue)`, keep `handle(queue: DispatchQueue)` and the same fake registration. Install the application's generated metadata before the first act:

```typescript
import { metadata } from '../generatedMetadata.js';

scenario.extend(builder => builder.useGeneratedMetadata(metadata));
```

## Command assertions

Chain these on `ScenarioCommandResult`. For a low-level or query result, assert its fields or use `shouldHaveRuleFailure` below.

| Assertion | Use it to prove |
| --- | --- |
| `shouldBeSuccessful()` | `isSuccess` is true |
| `shouldNotBeSuccessful()` | `isSuccess` is false |
| `shouldBeValid()` | `isValid` is true |
| `shouldHaveValidationErrors()` | An issue other than `dependencyUnavailable` or `validatorFailed` was returned |
| `shouldHaveValidationErrorForMember(member)` | A non-dependency, non-validator-failure issue names that exact member |
| `shouldHaveValidationErrorBecauseOf(reason)` | An issue has that exact reason; use for `dependencyUnavailable` and `validatorFailed` too |
| `shouldHaveValidationErrorFor(text)` | A message contains the case-sensitive text; use only when wording is under test |
| `shouldBeAuthorized()` | Arc allowed the caller |
| `shouldNotBeAuthorized()` | Arc refused the caller |
| `shouldHaveExceptions()` | The result reports an exception |
| `shouldNotHaveExceptions()` | The result reports no exception |
| `shouldHaveExecutedOperation(Type)` | An entered operation matching the type's name completed execution |
| `shouldHaveCompensatedOperation(Type)` | An operation matching the type's name completed compensation |
| `shouldHaveNoOperationInvocations()` | No operation was entered, even partially |
| `shouldHaveIndeterminateRecovery()` | The recovery status is `Indeterminate` |

`shouldHaveRuleFailure(result, { reason, member?, severity?, correlationId? })` from `@cratis/arc.testing` requires a matching reason on a single issue with the optional member and severity, plus the result's correlation ID if supplied. It does not accept `dependencyUnavailable` or `validatorFailed` as proof a rule ran. Check `reasonDetail` or `state` directly for structured details when part of the contract.

`CommandResult` exposes `response`, `correlationId`, `isAuthorized`, `authorizationFailureReason`, `validationResults`, `isValid`, `hasExceptions`, `exceptionMessages`, `exceptionStackTrace` and `isSuccess`. Inspect `recovery` (commit disposition, status and counts) and `operationOutcomes` (invocation index, type name, execution completion, compensation disposition and optional failure) to distinguish partial execution, compensated work and known or uncertain commitment. These observations are server-only, not proof of durable rollback.

## Snapshot and observable queries

- `QueryScenario.for<T>(Model, 'method', ...artifacts)` or `new QueryScenario<T>(...)` selects a decorated snapshot method. `perform(args?, options?)` returns `QueryResult<T>`; choose `T` for the wire data shape. For streaming methods use the observable scenario, not `perform` (which throws `StreamingQueryNotSupportedError`).
- `ObservableQueryScenario.for<T>(Model, 'method', ...artifacts)` or `new ObservableQueryScenario<T>(...)` selects a decorated live method. `collect(maximumEmissions, timeoutMs?, args?, options?)` requires positive safe integers for count and timeout. The default deadline is five seconds and includes opening; the scenario combines it with the caller signal. It closes the session even after the deadline. Use bounded, deterministic producers in fast specs.
- `ObservableScenarioResult<T>` has `emissions`, `completed`, and optional `rejection`. `completed` means the iterator ended **before** reaching the requested count. `rejection` is any unsuccessful opening `QueryResult`; then `emissions` is empty and `completed` is false. Inspect success on each emission as well: a failure after opening can be emitted as a result. Unknown or ambiguous bindings, admission failures and deadline expiry can reject the call.
- `QueryResult<T>` has `data?`, `isReady`, `changeSet?`, `paging`, `correlationId`, `isAuthorized`, `validationResults`, `isValid`, `hasExceptions`, `exceptionMessages`, `exceptionStackTrace` and `isSuccess`. Assert denial on the snapshot result or the opening `rejection` as appropriate.
- `QueryOptions` accepts `paging: { page, pageSize }` (zero-based page, zero size leaves results unpaged; each is a nonnegative signed 32-bit integer), and `sorting: { field, direction }` where `SortDirection.Ascending` is `'asc'` and `SortDirection.Descending` is `'desc'`. Arc sorts arrays by a scalar wire field before slicing; for provider-paged data, assert both the options passed to the provider and the returned page. Output `paging` uses `size` instead of `pageSize`, with `page`, `totalItems` and `totalPages`.

```typescript
import assert from 'node:assert/strict';
import { SortDirection } from '@cratis/arc.core';
import { QueryScenario } from '@cratis/arc.testing';
import { DispatchSlot } from '../DispatchSlot.js';

// Arrange available west-depot slots numbered 1 through 5.
const scenario = QueryScenario.for<{ number: number }[]>(DispatchSlot, 'available');
try {
    const result = await scenario.perform({ depot: 'west' }, {
        paging: { page: 1, pageSize: 2 },
        sorting: { field: 'number', direction: SortDirection.Descending }
    });
    assert.equal(result.isSuccess, true);
    assert.deepEqual(result.paging, { page: 1, size: 2, totalItems: 5, totalPages: 3 });
    assert.deepEqual(result.data?.map(slot => slot.number), [3, 2]);
} finally { await scenario.dispose(); }
```

## Low-level definitions, HTTP and sessions

`new ArcScenario(options: ArcOptions, context?: Partial<ExecutionContext>)` creates a real `ArcServer` with low-level definitions and server options. Use namespace-qualified operation names for direct calls. Trusted context passed per call overrides `scenario.context`; HTTP calls instead run the configured ingress and authentication. Import definitions (`defineCommand`, `defineQuery`, `defineObservableQuery`) from `@cratis/arc.core`.

- `server` — access the underlying `ArcServer` for host-level behavior or registrations not exposed by the scenario.
- `executeCommand(name, input, context?)` — execute a definition and return a plain `CommandResult`.
- `validateCommand(name, input, context?)` — run the validation path without executing the handler.
- `performQuery(name, input, context?, options?)` — query with paging and sorting; for an observable operation this takes a current snapshot (not ready when no current value), rather than consuming emissions.
- `observeQuery(name, input, context?, options?)` — directly open a live subscription and return `ObservableQuerySession`.
- `handle(request)` — send a `Request` through HTTP routing and authentication; `null` means not handled. Assert the response status and serialized contract. For a native host adapter or transport framing, test the actual adapter.
- `dispose()` — close the server; dispose a separately supplied `ServiceRegistry` yourself.

### Authentication handlers and status codes

A trusted principal in a scenario context bypasses the application's authentication handlers. A case that sets no principal therefore proves only the anonymous authorization rule, whatever credential the spec meant to represent. Use two kinds of spec:

- **Authorization rule** (roles, policies): vary the trusted principal with `withContext` or the per-call context, and assert `isAuthorized` on the result.
- **Authentication handler and status code**: build the server with the application's `authentication` handlers and send a `Request` through `handle(request)`. Assert `response.status`.

| Request | Status |
| --- | --- |
| A handler returns `Failed` (a wrong credential), whatever the operation requires | 401 |
| Anonymous caller on a protected operation, when the server can authenticate it: a default `authentication` handler is configured, the operation selects a named scheme, or `nativePrincipal` is on | 401 |
| Anonymous caller on a protected operation in any other configuration (for example, named schemes registered but not selected by the operation) | 403 |
| Authenticated caller without a required role, or a policy returned `false` | 403 |
| `provide()` or `handle()` returned `denied(reason)` | 403 |

The body of every row is an Arc result with `isAuthorized: false`. A protected operation is one that requires authentication, a role, a policy or a scheme and is not marked anonymous. Do not assume an anonymous caller always gets 401: without one of the three configurations above, the Arc authorization result is 403. Arc on .NET differs: every result Arc itself refuses as unauthorized, an anonymous caller included, maps to 403 with `isAuthorized: false`. The host's authentication middleware can still challenge an anonymous caller with 401 before Arc runs, and that response is the middleware's own, without an Arc result body.

Session consumers can inspect `rejection` for any unsuccessful opening result; `current()` obtains a rendered current value without starting the iterator, or returns `undefined` when unavailable. `results()` returns a single-consumer async generator; calling it twice throws. If consumed despite an opening rejection, it yields the redacted rejection and ends. Always await `close()` in `finally` to abort, release the iterator and dispose the scope; cleanup can fail. Use the caller's `signal` to cancel a direct open or stream. Arc's internal `cancel()` aborts without cleanup; consumers should use `close()` instead. `reportTransportFailure(error)` forwards transport or serialization failures to the configured logger; it is for transport adapters, not ordinary result assertions. Leave transaction coordination and other internal shutdown methods to Arc.

Direct opening throws for an already canceled request, disposed server or registry, an unknown or non-observable query, or exhausted capacity (`ObservableSubscriptionLimitError`, not a pipeline rejection). The limit error is internal, not a package import. Configure `query.maxObservableSubscriptions` for the total and `query.maxObservableSubscriptionsPerCaller` to test per-caller admission; close the first session before proving another can enter. Pipeline failures are exposed as `session.rejection`, not as that admission error. See `cratis-arc-host-application` for host configuration, `cratis-arc-authorize-request` for authentication and authorization, and `cratis-arc-expose-query` for transport settings.

## In-memory Chronicle

Import `ChronicleCommandScenario` and `ChronicleQueryScenario` from `@cratis/arc.chronicle/testing`.

- `ChronicleCommandScenario.for(Command, ...artifacts)` — pass event types, validators and supporting artifacts. `execute(valuesOrInstance)` exercises the command and captures returned-event appends without a kernel. Use `Object.assign(scenario.context, { tenantId: 'west' })` to merge trusted fields; this helper does not expose `withContext`, `services`, `extend`, `validate` or a serialization switch. For custom command wiring without captured appends use `CommandScenario`.
- `ChronicleQueryScenario.for<T>(Model, 'method', ...artifacts)` — use `perform(args?, options?)` for keyed snapshots; it also exposes `context`, `withContext`, `withSerializationRoundTrip`, `services` and `extend` as above. `ChronicleReadModels` from `@cratis/arc.chronicle` supports `getById` and `findInstanceById` here; a miss returns `null`. Not supported by this helper: lists and subscriptions — see Kernel-backed queries.
- `given.forEventSource(sourceId, tenant?).events(...events)` — seed registered event instances in order for a reducer or supported projection. Unsupported projection operations surface as Chronicle's `UnsupportedProjectionOperation`, not merely a failed Arc result. Seeds never appear in the append log; appended commands do not mutate this seed history.
- `given.forEventSource(sourceId, tenant?).readModel(instance)` — pin one instance inferred by type; or `givenReadModel(Type, sourceId, instance, tenant?)` to name the type. Pins take precedence over folded seed state. Tenant is captured at arrangement time: explicit tenant, context tenant, then `Default`. Required command read-model injection rejects missing state; optional injection gets no model. Input rules run before read-model injection.
- `result.appendedEvents` — the log slice since this execution began; run acts serially. Entries record `tenant`, `source`, `event`, `eventSourceType`, `eventStreamType`, `eventStreamId`, `subject`, `tags`. `scenario.appendedEvents` is the whole command append log; it does not include seeds.
- `result.shouldHaveAppendedEvent(Type, sourceId?, predicate?)` — assert at least one matching instance and optional source and predicate; compare the list when extra events or order would be wrong.
- `dispose()` — await fixture teardown. The in-memory command helper records appends but does not enforce concurrency or constraints, rehydrate aggregates, or run observers. The tail lookup counts command appends for the tenant and source, not seeded history. Use a kernel for those behaviors.

## Chronicle kernel command scenarios

- `ChronicleKernelScenario.for(Command, [artifacts], { connectionString?, timeoutMs? })` from `@cratis/arc.chronicle/testing` — connects to a running kernel via the explicit string or `ARC_CHRONICLE_TEST_URL`; missing connection throws. A fresh store name is generated. The observer wait budget defaults to ten seconds and must be a positive safe integer in milliseconds. Keep these specs in a separate integration suite; when that suite is selected, require the connection and give it a longer runner timeout than the observer wait budget.
- `context` — merge trusted principal, correlation or cancellation with `Object.assign(scenario.context, overrides)` as needed, but keep `tenantId` at `Default`. The command integration follows the context's tenant while seed, append inspection and model reads use `Default` regardless.
- `eventStoreName` — identify the fixture's isolated store; `store()` obtains its `IEventStore` in `Default` for extra integration reads.
- `given.events(...entries)` — append a batch and wait for observer completion before proceeding. Empty batches do nothing. Rejected appends, unsuccessful observer completion or a failing wait reject this call; the events can already be committed if the wait fails.
- `execute(valuesOrInstance)` — run the command and return its `ScenarioCommandResult` plus `appendedEvents` and `shouldHaveAppendedEvent(Type, sourceId?, predicate?)`. The predicate receives a deserialized event; raw list entries are Chronicle `AppendedEvent`s. The helper reads from the sequence captured before executing, so exclude other writers and run acts serially. Seeds done before the act are outside that slice; observer-originated writes in the range are not filtered out.
- `shouldHaveReadModel(Type, id, predicate?)` — one read returning the model, throwing if absent or nonmatching. Call after successful seed or execution; there is no polling loop.
- `dispose()` — await disposal of the application and client; the store is not deleted. Use a disposable test kernel or manage store cleanup separately.

Register the event types, registered event sources, and the observers relevant to the spec. An aggregate used by the command is not itself an integration artifact to add. Each seed entry is an `EventForEventSourceId` from `@cratis/chronicle/eventSequences`:

| Field | Use it for |
| --- | --- |
| `eventSourceId`, `event` | Required source key and registered event instance |
| `eventSourceType` | Explicit raw source type |
| `eventStreamType` | Explicit raw stream type |
| `eventStreamId` | Explicit stream ID |
| `eventSource` | Registered event source definition class or name; use instead of ad hoc type routing |
| `eventStream` | Declared stream name under that source |
| `occurred` | Explicit occurrence time as `Date` |
| `subject` | Override the derived subject (otherwise the event subject or source ID) |
| `tags` | Ordinary string or `Tag` values added alongside static event tags |
| `namedTags` | Exact name/value pairs, e.g. `new NamedTag('depot', 'west')` from `@cratis/chronicle/events`; a name can carry multiple values and exact duplicates collapse |

`given.events` has no batch append-options argument. `correlationId`, `causedBy`, `generation` and `sourceSequenceNumber` on entry objects are import metadata, not seed-append overrides. Seed routing uses Chronicle's batch append rules; distinct declared concurrency guards for one source key may require separate batches.

The helper waits through the sequence number of the last append result, not through new events appended later by downstream reactors. Register the observers whose state you intend to assert: a wait can succeed without any matching observer. When Chronicle rejects every append with only constraint or concurrency violations, nothing is appended and the command fails with validation results. A concurrency violation has `reason` `'concurrencyViolation'`, and its `state` holds `eventSourceId`, `expectedEventSequenceNumber` and `actualEventSequenceNumber`. A constraint violation has `reason` `'constraintViolation'`, and the constraint ID is in `reasonDetail`. Assert the reason you expect, for example `result.shouldNotBeSuccessful().shouldHaveValidationErrorBecauseOf('constraintViolation')`. Any append error, such as an unavailable constraint index, makes the command report an exception instead of a validation result. A failed observer wait is different: it can fail the command after the events were committed, so also assert what was appended. Caller cancellation can stop the command wait without undoing the append. Setup, log reads and disposal can reject separately from a returned command result.

```typescript
import { ChronicleKernelScenario } from '@cratis/arc.chronicle/testing';
import { CloseDepot, DepotOpened, DepotClosed, DepotStatus, DepotStatusProjection } from '../Depots.js';

const scenario = ChronicleKernelScenario.for(CloseDepot, [DepotOpened, DepotClosed, DepotStatus, DepotStatusProjection]);
try {
    await scenario.given.events({ eventSourceId: 'west', event: new DepotOpened() });
    const result = await scenario.execute({ id: 'west' });
    result.shouldBeSuccessful().shouldNotHaveExceptions();
    result.shouldHaveAppendedEvent(DepotClosed, 'west');
    await scenario.shouldHaveReadModel(DepotStatus, 'west', model => model.closed);
} finally { await scenario.dispose(); }
```

## Kernel-backed queries

Use `withChronicle({ eventStore, connectionString })` for an Arc-owned connection, or supply `client` instead of `connectionString` for a caller-owned client you initialize and dispose. Set `completionTimeoutMs` to wait for observers after successful appends; without it, a successful command is not a barrier for read-model assertions. The TypeScript SDK does not send per-event-type tails, so an observer that does not handle the appended types can still block completion while it is behind the append's tail. Chronicle leaves out some observers, such as internal kernel reactors not subscribed in the namespace. If an awaited observer is still behind when the timeout elapses, the command reports an exception although its events are stored. Keep the real observers the test needs, and set `completionTimeoutMs` only where every observer included in the wait can reach each tested append's tail. Match the application's `readModelNamingPolicy` if it customizes storage names (configure it on a caller-owned client). Use `activateArtifactsInScopes` only when testing that integration: it scopes reactor and reducer delivery; prefer the Arc-owned connection so Arc installs its activator and reactor result handler.

Not supported by `ChronicleKernelScenario`: query or subscription entry points. Build an Arc application attached to a fresh kernel store with the real query and Chronicle artifacts. Act through the built server, not a second in-memory query scenario. Import `@cratis/arc.chronicle` for the builder integration; register the slice's generated metadata if it binds parameters that way. For example, with a decorated `CreateDispatchSlot` using explicit bindings, its registered `SlotCreated` event, the `DispatchSlot` read model with snapshot query `available`, and its observer `DispatchSlotProjection`:

```typescript
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { ArcApplication, Severity, type ExecutionContext } from '@cratis/arc.core';
import '@cratis/arc.chronicle';
import { CreateDispatchSlot, SlotCreated, DispatchSlot, DispatchSlotProjection } from '../DispatchSlots.js';

const connectionString = process.env.ARC_CHRONICLE_TEST_URL;
if (!connectionString) throw new Error('A test kernel is required');
const app = await ArcApplication.createBuilder({ configuration: false })
    .withChronicle({ connectionString, eventStore: `DispatchSpec${randomUUID().replaceAll('-', '')}`, completionTimeoutMs: 15_000 })
    .add(CreateDispatchSlot, SlotCreated, DispatchSlot, DispatchSlotProjection)
    .build();
try {
    const context: ExecutionContext = {
        correlationId: randomUUID(), principal: undefined, tenantId: 'Default',
        allowedSeverity: Severity.Warning, signal: AbortSignal.timeout(30_000)
    };
    const created = await app.server.execute(Object.assign(new CreateDispatchSlot(), { id: 'slot-1' }), context);
    assert.equal(created.isSuccess, true);
    const result = await app.server.performQuery('DispatchSlot.available', {}, context);
    assert.equal(result.isSuccess, true);
    assert.deepEqual(result.data, [{ id: 'slot-1' }]);
} finally { await app.dispose(); }
```

Use the actual namespace-qualified query name. For live queries, use `app.server.openObservableQuery(name, input, context, options?)` and the session flow above. Seed before opening for a known starting snapshot; for an update, start consumption, synchronize with the producer's readiness, then make the update and await the expected emission under a deadline. Always close the session before disposing the application. In queries, inject `ChronicleReadModels` to drive `getAll`, `getById` or `findInstanceById`, `observeAll` or `observeById` for live values, or `watch`/`watchIterable` for changesets. Use a real host boundary if authentication ingress or transport delivery is part of the assertion.

## Fixtures and runners

- Keep specs beside their slice as `for_<Subject>/when_<action>/<case>.ts` and reusable fixtures in `given/`. Node artifact discovery skips both. Adopt your runner's spec inclusion pattern; for example, compile `*.test.ts` for `node:test` or target the spec explicitly in Vitest.
- `given(Context, callback)` from `@cratis/arc.testing` constructs **one** context per suite, passing the runner's suite `this` to the context constructor and callback. Use `beforeEach` to create a fresh scenario per case or reset mutable collaborators and results before each act. Dispose fresh fixtures in `afterEach`. Use `beforeAll`/`afterAll` only for a single shared act whose outcome is read by every case without mutation (or the runner's equivalent hooks).
- Compile or configure the test transform for standard decorators and `useDefineForClassFields: true` (implicit with an ES2022 target). Match your application's decorator mode. Plain Node type stripping does not lower decorators. For the built-in runner import `test` from `node:test`, use `try`/`finally` inside the test to dispose its fixture, then compile to ESM with the project's TypeScript configuration and run the emitted spec: `npx tsc -p tsconfig.specs.json` then `node --test dist/for_DispatchJob/when_dispatching/with_a_dispatcher.test.js` (use the project's spec config and output path). Confirm at least one case ran and succeeded.

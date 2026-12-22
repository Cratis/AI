# Go review checklist

Use for Arc or Chronicle Go modules. Consume authorized `go vet` and `go test` evidence in every affected module; look for race-test evidence when shared state, goroutine lifetime or cancellation semantics change. Names are illustrative.

## Application architecture

- **Commands:** verify the typed `commands.Register` adapter and test with the built pipeline via `commands.Execute`. Check both the returned Go error and the result envelope: a business refusal may return a nil error. Use `Response()`'s presence flag rather than treating a zero-valued response as absent. `Validate` does not execute `Provide`, `Handle` or completion participants.
- **Prepared values:** `commands.Prepare` connects a typed preparation result to the handler. Ensure the handler uses the prepared value and that middleware does not let a lookup or request-scope resource outlive its invocation.
- **Queries:** verify the `queries.Register` adapter or generated equivalent. A paging request does not page every slice automatically; use an explicit `Page[T]` for provider-paged output or a renderer. Count only authorized rows before sorting and windowing; avoid fetching everything merely to page in memory.
- **Live queries:** verify authorization and tenant selection for snapshots and ongoing subscriptions. An `AddEmissionGuard` is subscription delivery policy after rendering/interception, not an alternative to authorization or row filtering.
- **Module boundary:** Arc's generator, Chronicle integration, and MongoDB integration are separate Go modules. Verify the application's module resolution and test each module whose code changes; a root-module tag does not establish nested-module availability.
- **Authorization:** an operation with no declaration is public unless the application sets `Authorization.Fallback` in its options. `AllowAnonymous: true` makes one operation public and suppresses the fallback. Flag an undeclared operation in an application without a fallback.
- **Dependency injection (Fundamentals `di`):** an interface that exposes an owned concrete service is registered with a borrowed helper (`di.BindBorrowedFunc1`) and the concrete type's lifetime; two owned keys close the same instance twice. A singleton must not reach a scoped service (`Build` fails with `di.ErrCaptiveLifetime`). A service that opens scopes takes `di.ScopeFactory` (`registry.BindScopeFactory()`), opens and closes one scope per unit of work from its methods, never in its factory, and keeps no scoped value. Details: the Go dependency-injection reference of `cratis-fundamentals-type-discovery`.
- **Static checks:** `arc-vet` reports `ARC` codes for undiscoverable or conflicting declarations and `ARCCHR0041` read-model writes; it does not replace `arc-gen -check`, so look for both. `chroniclevet` runs as `go vet -vettool=<path>`, which replaces the standard vet checks for that run, so plain `go vet` evidence is still needed. Any finding fails the run, also an advisory one; from Chronicle.Go 0.42 it also checks reactors that append without a once-only replay policy or take a MongoDB collection directly, personal data written through a redirected key, and concurrency settings without the event source ID.

## Decision safety

- **Event registration:** use `RegisterEvent[T]` and preserve the stored ID and generation. An explicit `events.WithID` decouples the ID from Go type names. Check exact source, stream and scope when moving a slice or changing an append adapter.
- **Protected decisions:** for a command configured with `commands.WithProtectedDecisions`, verify that the same composition registers the decision provider and the completion owner. Acquire the evidence via the provider's `ReadDecision` in `Prepare`, carry it into the handler, and commit through that owner. The read alone is not an append guard; require evidence that a competing write rejects the stale decision before effects escape.
- **Replay:** `reactors.OnceOnly` can skip an observer or named handler during replay, not on all re-delivery. Check stable observer IDs and duplicate-safe external effects.

## Specifications

- **Pipeline assertions:** exercise production registration rather than calling only the handler when testing wiring or rule enforcement. For a rejected reassignment, inspect `Details().ValidationResults` for the `depotId` member, identifying `Reason` or `ReasonDetail` as appropriate, and prove nothing was appended. Checking only `err` or `IsSuccess()` cannot isolate the rule.
- **Not supported in this SDK:** the `chronicletest.Substitute` engine does not enforce kernel concurrency, constraints or live observer delivery. Use `chronicletest.Kernel` for those claims. Use the local reducer and reactor scenarios for the fold or handler behavior, not for delivery, retries or storage guarantees.

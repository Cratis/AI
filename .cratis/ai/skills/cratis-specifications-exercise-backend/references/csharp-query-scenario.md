# Exercise a C# query through its pipeline

`QueryScenario<TReadModel>` from `Cratis.Arc.Testing` (namespace `Cratis.Arc.Testing.Queries`) runs a static query method on the read model through the real query pipeline: argument conversion, validation, authorization and dependency resolution. A direct method call exercises none of those.

- Use `await scenario.Perform(nameof(TReadModel.Method), arguments)` for a snapshot. It returns one `QueryResult`. Pass `QueryArguments` only when the query takes parameters. For an `ISubject<TReadModel>` or `ISubject<IEnumerable<TReadModel>>` query when only the initial result matters, `Perform` waits up to 30 seconds for the first emission and releases its subscription. A pending result does not prove an empty response.
- Choose `await scenario.Observe(nameof(TReadModel.Method))` when later emissions matter. It returns a `QueryObservation`. `Initial` holds the first result, including a pipeline rejection; `await observation.Next()` waits for the next one. Waiting for either the initial emission during `Observe` or the next emission can throw `TimeoutException` after five seconds unless a timeout is passed. Dispose the observation and scenario with `await using` so they release their resources before the spec ends.
- `Perform` rejects a query returning `IAsyncEnumerable<TReadModel>` with `StreamingQueryNotSupported`; use `Observe` for that shape.
- The scenario takes no principal argument on `Perform` or `Observe`. Register an `ICurrentPrincipalAccessor` in `scenario.Services` before the first call; a denial shows as `IsAuthorized == false`.

For Chronicle-backed seeding, reference `Cratis.Arc.Chronicle.Testing` in the spec project. Its discovered extender supplies the in-memory Chronicle services. Import `Cratis.Arc.Chronicle.Testing.Queries` to seed a row with `Given.ForEventSource(id).ReadModel(instance)` (`.ReadModel<TOther>(instance)` for another read model the query reads) or event history with `Given.ForEventSource(id).Events(...)`. The base `Cratis.Arc.Testing` package alone does not supply this seeding.

This example assumes an authorized static `Carrier.ById` query that reads the exact event source ID through `IReadModels` and returns one `Carrier`.

```csharp
using Cratis.Arc.Chronicle.Testing.Queries;
using Cratis.Arc.Queries;
using Cratis.Arc.Testing.Queries;

await using var scenario = new QueryScenario<Carrier>();
scenario.Given.ForEventSource(id).ReadModel(new Carrier(id, "Aster"));

var result = await scenario.Perform(nameof(Carrier.ById), new QueryArguments { ["id"] = id.Value });

result.IsSuccess.ShouldBeTrue();
((Carrier)result.Data).Id.ShouldEqual(id);
```

A successful result without the expected ID does not satisfy the query contract. A query restricted to an authentication scheme fails closed as unauthorized here, because selecting a scheme needs a live HTTP context: prove it in an HTTP-hosted spec.

Both `Perform` and `Observe` take optional `paging` (`Paging`) and `sorting` (`Sorting`) arguments after the query arguments and a `CancellationToken` last; `Observe` also takes a `timeout` for the first emission, and `Next(timeout)` one for the next. A scenario extender (`IQueryScenarioExtender`) can publish helpers through `scenario.Context`; the Chronicle package uses it for `Given`.

Events seeded through `Given.ForEventSource(id).Events(...)` run the application's own projection or reducer, including children and joins, so the query is proven against the model production would hold. After `Observe`, seed further events and await `observation.Next()` to prove the query pushes the changed model.

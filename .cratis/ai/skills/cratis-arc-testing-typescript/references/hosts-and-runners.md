# Test routes and configure a runner

## ArcScenario: routes, hosts and authentication

`new ArcScenario(options)` accepts the same registrations as `ArcServer`.
Use the optional second constructor argument for trusted direct-call defaults,
and override those defaults per direct call. It delegates to a real server:

| Method | Runs |
| --- | --- |
| `executeCommand(name, input, context?)` | the direct command pipeline |
| `validateCommand(name, input, context?)` | authorization and validation only |
| `performQuery(name, input, context?, options?)` | the direct query pipeline |
| `observeQuery(name, input, context?, options?)` | opens a live query; close the returned session |
| `handle(request)` | the full HTTP pipeline, authenticating with the configured handlers |

Direct calls use the context you supply; `handle` authenticates from its
handlers. Import `shouldHaveRuleFailure` from `@cratis/arc.testing` to assert a rule on a
plain result. Pass `reason` and, when relevant, `member`, `severity`, or
`correlationId`. A missing dependency does not establish that a rule ran.
Dispose the scenario after the spec.

## Share a context with `given`

```typescript
export class a_task_registration {
    tasks = new Tasks();
    scenario = CommandScenario.for(RegisterTask, RegisterTaskValidator);
    constructor() { this.scenario.services.addSingleton(Tasks, this.tasks); }
}
describe('when registering a task', given(a_task_registration, context => { /* ... */ }));
```

Layout: `for_<Subject>/when_<action>/<case>.ts`, with shared setup in a `given/`
folder next to it; `discover()` skips both. With Vitest or Vite, the transform must
lower standard decorators with `useDefineForClassFields: true`, or decorators
silently do nothing in specs.

## With `node:test`

```typescript
import { test, after } from 'node:test';
const scenario = CommandScenario.for(ArchiveTask);
after(async () => { await scenario.dispose(); });
test('archiving executes the handler', async () => {
    (await scenario.execute({ id: 't-1' })).shouldBeSuccessful();
});
```

Compile with the standard decorator configuration first; Node's type stripping
does not transform decorators.

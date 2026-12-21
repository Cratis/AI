# Refuse a command using server state

## Contents

- Rules that read stored state — `readModelForValidation`
- Services in a validator
- Reject from `provide()` or `handle()`
- Severity filtering

Keep access decisions in authorization or `denied(...)`, not validators. A
trusted direct caller can raise the allowed severity. Malformed input is a
binding outcome, not an authored rule. Keep invariants that must survive
concurrency at the store boundary; a preflight read does not guard the append.

## Rules that read stored state — `readModelForValidation`

This excerpt assumes `TaskView` is a registered read model with a `title`.

```typescript
import { field } from '@cratis/fundamentals';
import { command, CommandValidator, key, readModelForValidation, validator } from '@cratis/arc.core';

@command()
export class RenameTask {
    @field(String) @key() id!: string;
    @field(String) title!: string;
    handle(): void { /* rename in storage */ }
}

@validator(RenameTask)
export class RenameTaskValidator extends CommandValidator<RenameTask> {
    constructor() {
        super();
        this.ruleFor(command => command.title).mustAsync(async title => {
            const current = await readModelForValidation(TaskView, { optional: true });
            return current === null || current.title !== title;
        }).withMessage('The task already has this title');
    }
}
```

- Arc resolves the command key (`@key()`, `getKey()`, or a resolver) and asks the
  resolver that owns `TaskView` — registered by MongoDB, Drizzle, the
  experimental Chronicle integration, or `builder.addReadModelForCommandResolver(token)`. The resolver
  receives the caller's tenant.
- `{ optional: true }` returns `null` for a missing model. Without it, a missing
  model makes the rule throw, and the caller gets `validatorFailed` instead of
  your message.
- It works **only** inside a validator of a model-bound command, during
  validation. Validators do not receive read models through their constructors.
- Reads are scoped to the current command/tenant and cancellation signal, on
  both validate and execute routes; do not retain a validation read across calls.
- Within one command, validation, `provide()` and `handle()` share the resolved
  instance of a model type. Outside validation use `commandReadModel(Type)`;
  `readModelForValidation` throws there. A resolver failure is `validatorFailed`,
  not a missing model.

## Services in a validator

Declare constructor dependencies with `@injectable(Service)` or
`static inject = [Service] as const`, and register the service with
`builder.services`. Arc constructs each validator once during `build()` (catching
invalid selectors early), then resolves validators from the operation's scope.
Validators are transient by default, a fresh instance for each model checked;
mark one `@scoped()` to share an instance across the operation. `@singleton()`,
or an explicit singleton registration, fails the build.

Failures never reach the caller as exception text; the error goes to the
`logger` option. They differ in whether a threshold can waive them:

- A rule, `when`/`unless` condition or `must`/`mustAsync` predicate that
  throws (a failing service call, or `readModelForValidation` absence without
  `{ optional: true }`) replaces that validator's findings for that model with
  one `Severity.Error` finding: reason `validatorFailed`, message `The value
  could not be validated.`, no members. It passes the severity filter like any
  finding, so a trusted caller allowing `Severity.Error` waives it.
- A validator whose constructor throws, a validator or handler service that is
  not registered or cannot be resolved, or a throwing low-level `validate` or
  filter fails validation outright: one finding with reason `validatorFailed`
  (message `Validation failed`) or `dependencyUnavailable` replaces every
  finding and blocks at every threshold.

So do not rely on a throwing predicate to stop a trusted caller; keep access
checks in authorization.

## Reject from `provide()` or `handle()`

This excerpt assumes the authorized caller’s non-null `principal` and a task
already resolved by your command. Keep access checks in authorization when
the policy can run without this state.

```typescript
import { denied, rejected, ValidationResult } from '@cratis/arc.core';

if (!task) return rejected(ValidationResult.error('The task does not exist', { members: ['id'], reason: 'notFound' }));
if (task.owner !== principal.id) return denied('Only the owner can rename a task');
```

- `ValidationResult.information/warning/error(message, options?)` builds a result
  at that severity; `options` sets `members`, `state` (must be
  JSON-serializable), `reason` and `reasonDetail`. `members` defaults to `[]`
  and `reason` to `rule`; omitted `state` and `reasonDetail` are left out of
  the result.
- `validation(message, members?, reason?, severity?)` builds an error finding
  by default with positional arguments; it cannot set `reasonDetail` or
  `state`.
- `rejected(...results)` answers 400 when a finding blocks. It throws when
  given no results. `denied(reason?)` answers 403 with
  `authorizationFailureReason`.
- Rejected results go through the same severity filter. If all findings from
  `provide()` are filtered out, a `defineCommand` handler receives `undefined`
  as its provided value. A model-bound command instead fails before its user
  `handle()` runs because its preparation is missing. For model-bound commands,
  put findings callers may waive in a validator and return the actual prepared
  value on the path that proceeds.
- If `handle()` returns only a rejection and all its findings are filtered
  out, it contributes no response value and does not block success.
- Throwing is for failures, not decisions. A missing required
  `commandReadModel(Type)` or command key in `provide()` or `handle()` answers
  400 with one `rule` finding (`... was not found for the command key` or
  `A command key is required for ...`), whatever the allowed severity; any other
  thrown error is a 500.
- Over HTTP a 500 carries `An unexpected error occurred` instead of the
  exception text unless `exposeExceptionDetails` is set in `ArcOptions` or
  `Cratis.Arc.exposeExceptionDetails` in settings; it defaults to on only when
  the first set of `DOTNET_ENVIRONMENT`, `ASPNETCORE_ENVIRONMENT`, `NODE_ENV` is
  `development`. In-process callers (`executeCommand`, scenarios) see the text.

## Severity filtering

`Severity` is `Unknown` (0), `Information` (1), `Warning` (2), `Error` (3).
Results at or below the **allowed severity** are removed and do not block;
results above it block and are returned. The default is `Warning`, so only
errors block.

| Caller | Allowed severity |
| --- | --- |
| HTTP command | `X-Allowed-Severity` header `0`, `1` or `2`; missing or invalid means `2`; `3` is **capped** to `2`, so errors always block |
| HTTP query | Always `Warning`; the header is ignored |
| `server.executeCommand`, `execute`, `validateCommand` or `validate` from code, or `CommandScenario.withAllowedValidationSeverity(...)` | The context's `allowedSeverity` as given, including `Severity.Error` |
| `performQuery` from code | Always `Warning` |

At `Severity.Error` every finding is removed, including rule findings and the
`validatorFailed` a throwing rule produces. Dependency failures, validators that
cannot be constructed, throwing low-level `validate` functions or filters, a
missing `commandReadModel`, and `denied(...)` still stop the command.

`@command({ treatWarningsAsErrors: true })` and
`@query({ treatWarningsAsErrors: true })` set the generated client’s flag;
configure and test server policy independently.

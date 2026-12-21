# Validate Arc input in TypeScript

## Contents

- Prerequisite
- Default: a command validator
- Observable result
- Recovery
- Low-level definitions
- Global pipeline filters
- Read next

Names such as `RegisterTask`, `TaskId`, `TaskTitle`, `Tasks` and `Intake` are illustrative.

## Prerequisite

A Node server built with `ArcApplication.createBuilder()`. Validators, rules,
result helpers and testing hooks come from `@cratis/arc.core`; `field`,
`ConceptAs` and `Guid` from `@cratis/fundamentals`; scenarios and assertions
from `@cratis/arc.testing`.

## Default: a command validator

Keep the validator beside its command:

```typescript
import { ConceptAs, field, Guid } from '@cratis/fundamentals';
import { command, CommandValidator, inject, validator } from '@cratis/arc.core';

export class TaskId extends ConceptAs<Guid> { static readonly valueType = Guid; }
export class TaskTitle extends ConceptAs<string> { static readonly valueType = String; }

@command()
export class RegisterTask {
    @field(TaskId) id!: TaskId;
    @field(TaskTitle) title!: TaskTitle;

    @inject(Tasks)
    handle(tasks: Tasks): TaskId {
        tasks.register(this.id, this.title);
        return this.id;
    }
}

@validator(RegisterTask)
export class RegisterTaskValidator extends CommandValidator<RegisterTask> {
    constructor() {
        super();
        this.ruleFor(command => command.title).notEmpty().withMessage('A title is required');
        this.ruleFor(command => command.title).maxLength(100).withMessage('A title can have at most 100 characters');
    }
}
```

- `Tasks` is a service class registered with `builder.services`. `@inject`
  binds it to `handle()` unless the build installs generated artifact metadata.
- `@validator(RegisterTask)` names the runtime target; the generic argument
  alone is erased. The class must extend one of the validator bases. The
  decorator registers nothing by itself.
- Register by discovery, `await builder.discover(new URL('./Features/', import.meta.url))`,
  which picks up exported classes, or explicitly with
  `builder.add(RegisterTask, RegisterTaskValidator)`.
- `title` is a concept, so the rule receives its primitive `string`.
- One `ruleFor` statement per concern keeps each statement eligible for the
  generated proxy; a chain may still carry several rules.

## Observable result

`POST <command route>/validate` with an empty title answers 400 and the handler
does not run; so does executing the command. The result carries:

```json
{"severity":3,"message":"A title is required","members":["title"],"reason":"rule"}
```

Every rule runs, so one response lists all findings. `state` and `reasonDetail`
appear only when supplied. Queries have no validate-only route; a query's
findings arrive in its normal result.

## Recovery

| Symptom | Cause |
| --- | --- |
| Input is accepted unchecked | The validator was not discovered or added (in a scenario: not passed to `for(...)`) |
| Build fails with `Duplicate validator target` | Two validators name the same exact class |
| Build fails with `Validator ... must extend BaseValidator` | `@validator` is on a class that does not extend a validator base |
| Build fails with `Invalid validation member` | The selector is not a declared `@field` path, or steps through an array or concept |
| Build fails with `Invalid validation rule arguments` | A length bound is negative or not an integer, or a range is descending |
| Build fails with `A rule is required before its options` | `when`, `unless` or a `with...` option precedes every rule on the chain |
| Build fails with `Only direct concept members can ignore concept rules` | `ignoreConceptRules()` follows a nested path |
| Build fails with `Unbound handle parameters` | `handle()` or `provide()` takes a service without `@inject(...)` or generated metadata |
| 400 with a generic message and no members | Binding rejected the wire shape before any rule ran. The reason is `malformedRequest`, or `rule` with `reasonDetail: 'Required'` and `messageArguments: { field }` when localization is enabled and the first binding issue is a missing required command field |
| Build fails with `Validator ... must not be singleton` | The validator is marked `@singleton()` or registered as a singleton; leave it transient or use `@scoped()` |
| 400 with reason `validatorFailed`, message `The value could not be validated.` | A rule, condition or predicate threw, or `readModelForValidation` found nothing without `{ optional: true }`; a trusted caller allowing `Severity.Error` waives it |
| 400 with reason `validatorFailed`, message `Validation failed` | A validator could not be constructed, or a low-level `validate` or filter threw; blocks at every threshold |
| 400 with reason `dependencyUnavailable` | A validator, `provide()` or `handle()` service is not registered or cannot be resolved; blocks at every threshold |
| 400 with a `rule` finding `... was not found for the command key` or `A command key is required for ...` | `commandReadModel(Type)` in `provide()` or `handle()` found no model, or the command has no key |
| A warning never reaches the caller | It is at or below the allowed severity |

## Low-level definitions

`defineCommand` and `defineQuery` take a `validate` function and an optional
`filters` list instead of validator classes. Each receives the decoded input
and the execution context and returns an array of findings, nothing, or a
promise of either; `validate` runs first, then each filter, and all results are
returned together:

```typescript
import { defineCommand, ValidationResult, type CommandFilter } from '@cratis/arc.core';
import { z } from 'zod';

const shortTitle: CommandFilter<{ title: string }> = ({ title }) =>
    title.length > 100 ? [ValidationResult.error('A title can have at most 100 characters', { members: ['title'] })] : [];

export const saveNote = defineCommand({
    name: 'SaveNote',
    schema: z.object({ title: z.string() }),
    validate: ({ title }) => title.trim() ? [] : [
        ValidationResult.error('A title is required', { members: ['title'], reasonDetail: 'TitleRequired' })
    ],
    filters: [shortTitle],
    handle: () => undefined
});
```

- Keep the Zod schema for shape. A schema failure, refinements such as
  `z.string().min(3)` included, is one binding finding with no members;
  return user-facing checks from `validate` or a filter.
- A throwing `validate` or filter yields one `validatorFailed` finding that
  replaces all others and blocks whatever the allowed severity.
- For queries the filter type is `QueryFilter`. `defineObservableQuery` takes
  the same `validate` and `filters` as `defineQuery` and runs them before the
  live query opens.
- Findings pass through the same severity filter. Use a validator class for
  `@command()` classes and query read models; generated proxies copy rules only
  from those.

## Global pipeline filters

A rule every command must pass, whether declared with `@command()` or
`defineCommand`, belongs in a global filter rather than in each validator:

```typescript
import { commandFilterResult, commandPipelineFilter, validation,
    type CommandContext, type CommandPipelineFilter, type CommandResult } from '@cratis/arc.core';

@commandPipelineFilter()
export class IntakeGate implements CommandPipelineFilter {
    static inject = [Intake] as const;
    constructor(private readonly intake: Intake) {}

    onExecution(context: CommandContext): CommandResult | void {
        if (this.intake.paused) return commandFilterResult(context, { validationResults: [validation('Intake is paused')] });
    }
}
```

- Discover it or `builder.add(IntakeGate)`; the decorator registers it scoped.
  Alternatively register the class scoped or transient with `builder.services`
  and call `builder.addCommandPipelineFilter(IntakeGate)`. A singleton filter
  fails the build.
- Order: `ArcOptions` `commandPipelineFilters` tokens, then `add...Filter`
  calls, then decorated classes in `add()` order; a duplicate token runs once.
- Return nothing to continue. A returned fragment merges into the result; its
  findings pass the severity filter, and a blocking one stops the operation
  before validators run. A throwing filter, or a malformed fragment, fails the
  operation with 500.
- It runs on execute and on `/validate`, after authorization and binding.
- For queries: `@queryPipelineFilter()` or `builder.addQueryPipelineFilter(...)`,
  implementing `QueryPipelineFilter.onPerform(context)` and returning
  `queryFilterResult(context, { ... })`.
- Refusing access is not validation: use `AuthorizationCommandFilter` or
  `AuthorizationQueryFilter` (see `cratis-arc-authorize-request`).

## Read next

- [typescript-rules-and-checks.md](typescript-rules-and-checks.md) — when
  choosing a rule, condition or option, checking what reaches generated
  proxies, or writing the specification.
- [typescript-models-and-queries.md](typescript-models-and-queries.md) — when
  a rule belongs to a concept or nested model, or the target is a query.
- [typescript-server-decisions.md](typescript-server-decisions.md) — when a
  rule needs stored state or a service, when rejecting from `provide()` or
  `handle()`, when severity decides what blocks, or when calling from code.

Not supported in this SDK:

- Letting an HTTP caller allow `Error` severity — the header is capped at
  `Warning`; pass the threshold from trusted server code instead.
- Selecting an array index in `ruleFor` — validate the element type with a
  `ModelValidator` or `ConceptValidator` instead.
- Injecting a command read model into a validator constructor — read it inside
  an asynchronous rule with `readModelForValidation`.
- A custom reason or reason detail on a `ruleFor` rule — rules always report
  `rule`; return `ValidationResult` findings from `rejected(...)` or a
  low-level `validate` when a client must tell refusals apart.

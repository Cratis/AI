---
name: cratis-arc-validation-typescript
description: Use when adding rejection rules, state checks or validation assertions to an Arc Node.js server. Not for an invariant that must hold at append (use cratis-chronicle-constrain-append).
license: MIT
---

# Validate an Arc command or query in TypeScript (Node.js server)

Attach an input rule to the existing command with a `CommandValidator`. Arc
checks it on execution and on `POST <command route>/validate`, which does not
execute the handler. The separate `@cratis/arc` client runs supported rules
copied into generated proxies; it does not replace server validation.

- **Default:** put field and cross-field checks in the command validator.
- **Choose reusable rules** when the same concept or model invariant belongs
  wherever that type appears; see [values and query arguments](references/models-and-queries.md)
  for that pattern and for validating query inputs.
- **Choose a server-only decision** when a rule needs services or state. See
  [server decisions](references/server-decisions.md) for state in validators,
  preparation-dependent decisions, and allowed-severity behavior.

For decorators, conditions, generated rule coverage, and assertions, read
[rule vocabulary and checks](references/rules-and-checks.md) when a rule needs
more than a literal field check or its spec fails unexpectedly.

## Command rules — `CommandValidator`

Keep this validator in the slice with the already declared `RegisterTask` command:

```typescript
import { CommandValidator, validator } from '@cratis/arc.core';

@validator(RegisterTask)
export class RegisterTaskValidator extends CommandValidator<RegisterTask> {
    constructor() {
        super();
        this.ruleFor(command => command.title).notEmpty().maxLength(100);
    }
}
```

- `@validator(Target)` supplies the runtime target that the erased generic
  cannot. It registers nothing globally: `discover()` picks the exported class up
  from the folder, or pass it to `builder.add(RegisterTask, RegisterTaskValidator)`
  and to `CommandScenario.for(...)`. A validator that is never imported is never
  registered.
- One validator per **exact** target class; a duplicate target fails at build.
- Rules on a concept member receive the unwrapped primitive — `TaskTitle` rules
  accept a `string`.
- Every rule runs; a failure does not stop the others, so a form sees every
  problem at once. Any result above the allowed severity blocks `handle()`.

## Verify

Register the exported validator with the app’s slice discovery (or add it
explicitly), and include it in `CommandScenario.for(...)`. Submit an empty title
through `validate()` and `execute()`; both should identify `title`, and neither
should write. Execute a valid title and verify the expected effect. If the rule
is missing, check exact target registration before editing the rule. Regenerate
metadata and proxies if the generated client uses the rules.

Use `cratis-arc-testing-typescript` for scenario setup or
`cratis-arc-declare-command` to declare the command itself.

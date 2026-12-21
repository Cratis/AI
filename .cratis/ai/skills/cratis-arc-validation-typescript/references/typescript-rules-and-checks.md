# Choose a rule and assert the caller-visible result

## Contents

- Rule vocabulary
- Specify the rule
- Worked specification


## Rule vocabulary

| Rules | Where they run |
| --- | --- |
| `notNull`, `notEmpty`, `minLength`, `maxLength`, `length`, `emailAddress`, `phone`, `url`, `matches`, `greaterThan`, `greaterThanOrEqual`, `lessThan`, `lessThanOrEqual` | Server; literal, unconditional uses are also copied into generated proxies |
| `empty`, `null`, `equal`, `notEqual`, `inclusiveBetween`, `exclusiveBetween`, `must`, `mustAsync` | Server only |

- `withMessage`, `withSeverity(Severity.Warning)`, and `withState(value)`
  decorate the most recent rule.
- `when(predicate)` / `unless(predicate)` condition **every rule on the chain**
  by default; pass `ApplyConditionTo.CurrentValidator` to condition only the
  latest. Conditions and predicates run on the server only.
- `must` and `mustAsync` receive `(value, model, signal)`; pass the signal to
  cancelable I/O.
- String rules exist only for strings; comparison rules only for numbers and
  temporal values. `notEmpty()` rejects `Guid.empty`.
- Email, phone, URL, regex and Unicode-length behavior is not guaranteed to match
  the client or Arc on .NET exactly. Write an explicit message and specify the
  inputs you accept.
- The generator copies rules for commands (including direct concept fields) and
  for query arguments with an explicit `argumentsModel`. A rule that stays
  server-only produces a source diagnostic. The server validates every request
  regardless.

## Specify the rule

Call `scenario.validate(...)` for preflight feedback. Then use `execute(...)`
with the same invalid input and assert the rule and no handler effect. Only
execute can prove validation prevented a handler that would otherwise run.

- Assert the member with `shouldHaveValidationErrorForMember('title')` by
  default, not presentation text. Assert exact wording only when it is the
  specified behavior, and name that requirement in the fact.
  `shouldHaveValidationErrorFor(text)` passes for any message **containing** the
  text; even a full-message argument does not prove exact equality. Compare
  the actual message for equality when exact wording is the requirement.
- `validatorFailed` and `dependencyUnavailable` never satisfy
  `shouldHaveValidationErrors()` or the member assertion — they mean no authored
  rule was established. Assert them explicitly with
  `shouldHaveValidationErrorBecauseOf('validatorFailed')`.
- `shouldHaveValidationErrors()` is satisfied by `malformedRequest` too, so it
  cannot prove a rule ran; prefer the member assertion.
- `shouldHaveRuleFailure(result, { reason, member?, severity?, correlationId? })`
  from `@cratis/arc.testing` asserts a finding on a plain command or query
  result. Pass the member and the reason the rule reports (`'rule'` for
  validator rules) so a binding failure cannot satisfy it.
- Prove valid input is accepted with `shouldBeSuccessful()`.
  `shouldBeValid()` checks only that no finding blocked; a denied or throwing
  command still passes it.
- For a query, `QueryScenario.perform(...)` returns a result whose
  `validationResults` you assert the same way.

## Worked specification

This fixture uses the default example's `RegisterTask`, `RegisterTaskValidator`,
`TaskId` and `TaskTitle`, and assumes `Tasks` is a fake whose `register` counts
calls in `writes`. The input supplies every required field with its concept
type, so binding succeeds and only the title rule can fail:

```typescript
import { afterAll, beforeAll, describe, it, should } from 'vitest';
import { Guid } from '@cratis/fundamentals';
import { CommandScenario, given, type ScenarioCommandResult } from '@cratis/arc.testing';

export class a_task_registration {
    tasks = new Tasks();
    scenario = CommandScenario.for(RegisterTask, RegisterTaskValidator);
    constructor() { this.scenario.services.addSingleton(Tasks, this.tasks); }
}

should();
describe('when registering a task with an empty title', given(a_task_registration, context => {
    let validated: ScenarioCommandResult;
    let executed: ScenarioCommandResult;
    beforeAll(async () => {
        const input = { id: new TaskId(Guid.create()), title: new TaskTitle('') };
        validated = await context.scenario.validate(input);
        executed = await context.scenario.execute(input);
    });
    afterAll(async () => { await context.scenario.dispose(); });

    it('should identify the title on validate', () => validated.shouldHaveValidationErrorForMember('title'));
    it('should identify the title on execute', () => executed.shouldHaveValidationErrorForMember('title'));
    it('should not write', () => context.tasks.writes.should.equal(0));
}));
```

Zero writes counts as evidence only after `execute`; `validate` never reaches
the handler, so it would pass with no rule at all. If the title finding is
missing, check the validator is registered on the scenario. A binding failure is
`malformedRequest`; with localization, if the first issue is a missing required
command field, it reports `rule`, `reasonDetail: 'Required'` and `messageArguments: { field }`,
with no members. Pair this with a valid-input spec that asserts
`shouldBeSuccessful()` and one write.

---
name: cratis-arc-validation-typescript
description: Use when an Arc TypeScript (Node) server needs command or query input rules, value rules shared across models, state-dependent rejection, severity handling or validation specs. Not for an invariant that must hold at append time under concurrency (use cratis-chronicle-constrain-append).
license: MIT
---

# Validate Arc command and query input

## Contents

- Choose the mechanism
- Runtime behaviour
- Default path
- Targets and member selection
- Rule vocabulary
- Rule options and client feedback
- State, rejection and severity
- Verification operations

A validator checks decoded input before the handler runs and answers with findings that name the offending member, so a form can show every problem at once. Command validation also answers on a validate-only route, so a client can ask before submitting. Authorization decides who may act; binding rejects malformed input before any rule; a state read during validation is not a concurrency guarantee; generated client checks give early feedback but never replace the server decision.

Read `references/<language>.md` for the project's SDK (Node server `package.json` → typescript); only the project's languages are installed.

Names below are the SDK's API names; your language reference shows them in use.

## Choose the mechanism

- The command's own fields, cross-field rules or a service lookup → a command validator (the default).
- One value's rule wherever it occurs → a concept validator; a nested model reused in several places → a model validator.
- Query arguments → a query validator on the query's explicit arguments model.
- Stored state for the entity the command is about → a command-validator rule that reads the read model for validation.
- A decision that needs data the command loads anyway, or that only the handler can make → return a rejection (400) or denial (403) from preparation or handling. These never run on the validate-only route.
- Who may act → authorization, never a validator, because a trusted caller can lower the blocking severity and nothing lowers authorization.
- A rule every command or query must pass → a global pipeline filter.
- Types, required, optional, nullable and default values → field declarations; violations are binding failures, not validator findings.

## Runtime behaviour

- Order: authorization and binding, then global pipeline filters, then validators (the target's own validator, then concept and model validators across the declared field graph, array items included), then, on execution only, preparation and handling.
- Every rule runs and findings accumulate. A finding carries severity, message, member paths, reason, and optional reason detail and state (omitted when absent). Rules always report reason `rule`; a rule without a message reports a generic one.
- Findings at or below the allowed severity are dropped; any remaining finding blocks with 400 and the handler never runs. A denial answers 403.
- A missing command key or required read model during preparation or handling answers 400 with one `rule` finding naming the model, whatever the allowed severity. Any other error thrown there is a 500; over HTTP its exception text is replaced by a generic message unless the application exposes exception details (by default only in a development environment). Trusted in-process callers see the text.
- The validate-only command route runs authorization, binding, filters and validators, never preparation, handling or execution scopes; your language reference names the route and which operations have one. Validators run inside any registered command execution runner on both routes, so ambient state a runner sets up is available to them.
- Validators are constructed once while the application builds, without a request or tenant, to check their selectors; at runtime they are transient by default, a fresh instance for each model they check. Constructors declare rules and keep injected services; state is read inside asynchronous rules.
- A rule, condition or predicate that throws while it runs (including a missing required read model or a failing resolver) replaces that validator's findings for that model with one Error-severity `validatorFailed` finding with no members. Like any finding it passes the severity filter, so a trusted caller that allows Error waives it.
- A validator that cannot be constructed, a validator or handler service that cannot be resolved, or a throwing low-level validation function fails validation outright: one `validatorFailed` or `dependencyUnavailable` finding with no members replaces every finding and blocks whatever the allowed severity. In both cases the error goes to the logger, never to the caller.
- Malformed input yields one finding with a generic message and no members. The reason is `malformedRequest` except when localization is enabled and the first binding issue is a missing required command field: then it is `rule`, with `reasonDetail: 'Required'` and `messageArguments: { field }`.

## Default path

1. Start with a declared command. Put one command validator beside it, name the exact command type as its target, and select the declared member that should receive each finding. Prefer a built-in rule over a predicate so generated proxies can reproduce it, and give each rule an explicit message.
2. Export and discover the validator with the command, or add both explicitly. A duplicate validator for an exact type fails at build; a validator that is neither discovered nor added leaves the input unchecked.
3. Preflight invalid input on the validate-only route and expect a finding naming the member. Execute the same invalid input and assert the member and the absence of the handler's effect; execute valid input to prove the handler still runs. Regenerate proxies when client feedback changes.

## Targets and member selection

- `CommandValidator` — command-specific field and cross-field rules.
- `QueryValidator` — target the query's declared arguments model, not the query method; that model's fields must match the argument descriptors. Without such a model, supplied non-null arguments still get their concept checks.
- `ConceptValidator` — rules on a concept's underlying value, run wherever that concept occurs in a command, query arguments or nested model.
- `ModelValidator` — rules on a nested model class, run wherever it appears. Array items are visited one by one; member paths omit indexes (`entries.title`).
- `validator` — name the exact runtime target. It registers nothing, so discover or add the validator too; one validator per exact target.
- `ruleFor` — select a declared member path; a concept member exposes its primitive. A path cannot step through an array or a concept, and an undeclared or invalid path fails at build.
- `ignoreConceptRules` — on a direct member's chain, skip that member's concept validator; the owner's rules and deeper members still run.
- `validate` and `filters` on low-level definitions — for commands, queries and live (observable) queries defined from a schema rather than a class: a function returning findings plus shared filter functions, run in the validator stage, all of them every time. Schema refinements there surface as `malformedRequest`, so return member findings for anything a user must fix. Never copied to generated proxies.
- `CommandPipelineFilter`, `QueryPipelineFilter` — global filters for a rule every command or query must pass, class-based and low-level alike; they run after authorization and before validators, on the validate-only route too, and a blocking fragment stops the operation. Access decisions belong in authorization filters instead (`cratis-arc-authorize-request`).
- `addCommandPipelineFilter`, `addQueryPipelineFilter`, `commandPipelineFilter`, `queryPipelineFilter` — register a global filter explicitly or mark it for discovery; it is resolved per operation, so register it scoped or transient (a singleton fails the build). Filters run in registration order and each token runs once.
- `onExecution`, `onPerform` — the command and query filter callbacks; return nothing to continue, or a fragment from `commandFilterResult` or `queryFilterResult` carrying findings. Fragment findings pass the severity filter; a throwing filter fails the operation with 500.

## Rule vocabulary

String-shape, length and ordered-comparison rules accept null; add a presence rule when null is invalid. String rules apply only to strings, comparisons only to numbers and temporal values. Length bounds are nonnegative safe integers and ranges are ascending, or the validator fails at build.

- `notNull` — require a present value without rejecting zero or false.
- `null` — require an absent or null value.
- `empty` — require null, zero, false, an empty array, an empty GUID, or empty or whitespace-only text.
- `notEmpty` — reject those empty values when a meaningful value is required.
- `minLength` — require at least the given string length.
- `maxLength` — cap string length inclusively.
- `length` — require string length within two inclusive bounds.
- `emailAddress` — check email shape, not deliverability.
- `phone` — check phone-number shape, not ownership.
- `url` — require an HTTP or HTTPS URL shape.
- `matches` — require a regular-expression match; optionally pass the failure message.
- `equal` — require equality to a value; GUIDs and temporal values compare by value.
- `notEqual` — reject equality to the given value.
- `greaterThan` — require a value strictly above a bound.
- `greaterThanOrEqual` — include the lower bound.
- `lessThan` — require a value strictly below a bound.
- `lessThanOrEqual` — include the upper bound.
- `inclusiveBetween` — accept either endpoint of a range.
- `exclusiveBetween` — exclude both endpoints of a range.
- `must` — synchronous predicate over the value, the owning model and the cancellation signal, when no built-in expresses the rule.
- `mustAsync` — awaited predicate with the same inputs; pass the signal to service calls.

## Rule options and client feedback

Options and conditions need a preceding rule on the chain.

- `when` — run the rules already on this chain only if a model predicate passes; the predicate may be asynchronous.
- `unless` — skip those rules if the predicate passes.
- `ApplyConditionTo.AllValidators` — condition every rule already on the chain (the default); successive conditions must all pass.
- `ApplyConditionTo.CurrentValidator` — condition only the most recent rule.
- `withMessage` — replace the last rule's message with literal text or a message derived from the value and model.
- `withSeverity` — set the last rule's severity when its failure need not always block.
- `withState` — attach JSON-serializable data, fixed or derived from the model, to the last rule's finding.
- Generated proxies — a statement is copied only when it selects one declared member (a concept validator's rule is copied onto each command or arguments-model field of that concept) and uses only `notNull`, `notEmpty`, `minLength`, `maxLength`, `length`, `emailAddress`, `phone`, `url`, `matches` (flagless pattern, no message argument), `greaterThan`, `greaterThanOrEqual`, `lessThan` or `lessThanOrEqual` with literal finite arguments, plus a literal `withMessage`. Any other call in the statement (`when`, `unless`, `withSeverity`, `withState`, `must`, `mustAsync`, a computed message or argument) keeps the whole statement server-only and produces a generator diagnostic. Commands and queries with an explicit arguments model are covered.
- `treatWarningsAsErrors` — operation option that only sets the same-named flag on the generated proxy; it changes no server filtering.
- Browser-side checks — the allowed-severity rules in this skill are the server's. In the browser, any finding from a query's client validator blocks the query, whatever its severity; only a command's client checks are filtered by allowed severity. See `cratis-arc-react-bind-slice` for client behaviour.

## State, rejection and severity

- Validator dependencies — declare constructor services and register them with the application's services; they are resolved per execution scope by their registered lifetime.
- `scoped`, `transient`, `singleton` — validator lifetime: transient by default; mark a validator scoped to share one instance across an operation; a singleton validator, marked or registered, fails the build.
- `readModelForValidation` — inside an asynchronous command rule, load the read model for the command's key and the caller's tenant. Pass the optional flag to get null for a missing model; otherwise absence fails the rule as `validatorFailed`. Works only during command validation. Validation, preparation and handling share the resolved instance within one command.
- `key` — mark the command member that identifies the entity, have the command supply `getKey`, or register a key resolver with `addCommandKeyResolver`; the read-model lookup uses that key.
- `addReadModelForCommandResolver` — register a resolver when no storage integration (MongoDB, Drizzle, Chronicle) supplies one for the model; a resolver failure is `validatorFailed`, not absence.
- `commandReadModel` — the injection token for the same read model in preparation or handling, where the validation read is not available; pass the optional flag to receive null. A missing required model or command key there answers 400 with a `rule` finding, not a 500.
- `rejected` — return one or more findings from preparation or handling when the decision needs data obtained there; never throw for an expected refusal. Its findings pass the same severity filter. If all of preparation's findings are filtered out, a class-based command fails for lack of a prepared value, so put waivable checks in a validator.
- `denied` — return from preparation or handling for an access decision that needs loaded data; answers 403 with the optional reason, whatever the allowed severity.
- `ValidationResult.information`, `ValidationResult.warning`, `ValidationResult.error` — build a finding with a message and optional members, reason, reason detail and JSON-serializable state. Use a stable reason or reason detail when a client must tell refusals apart; rules cannot set them.
- `validation` — build a finding from positional message, members, reason and severity (an error with reason `rule` by default); it cannot carry reason detail or state.
- `Severity` — Unknown, Information, Warning and Error, in increasing order.
- Allowed severity — findings at or below it are removed and not returned; Warning by default, so only errors block. Who may set it, and how high, differs per caller: see Severity filtering in your language reference.
- `X-Allowed-Severity` — the request header through which an HTTP command caller chooses the threshold, within the SDK's limits.
- `executeCommand`, `execute`, `validateCommand`, `validate`, `performQuery` — call a command or query from trusted server code; the validate forms skip preparation and handling. Which allowed severity each honours is listed under Severity filtering in your language reference.

## Verification operations

- `CommandScenario.for` — host a command with the validators and other artifacts it needs; pass every validator explicitly, concept validators included.
- Scenario `validate` and `execute` — preflight versus execution; only execution proves a rejection prevented the handler's effect.
- `withAllowedValidationSeverity` — exercise the threshold a trusted caller chooses.
- `shouldBeSuccessful` — prove valid input is accepted: no blocking finding, denial or exception.
- `shouldBeValid` — only that no finding blocked; a denied or failed command still passes, so never use it alone to prove acceptance.
- `shouldHaveValidationErrorForMember` — the default assertion for an authored finding; infrastructure reasons and member-less `malformedRequest` never satisfy it.
- `shouldHaveValidationErrors` — any finding except `validatorFailed` and `dependencyUnavailable`; `malformedRequest` satisfies it, so it does not prove a rule ran.
- `shouldHaveValidationErrorFor` — a message containing the text; a substring match, so use it only when wording is specified.
- `shouldHaveValidationErrorBecauseOf` — a finding with the given reason, infrastructure reasons included; use it for `malformedRequest`, `validatorFailed` or `dependencyUnavailable`.
- `shouldHaveRuleFailure` — on any command or query result, a finding with the given reason and optional member, severity and correlation ID; `validatorFailed` and `dependencyUnavailable` never match. Pass the member and the reason your rule reports (`rule` for validator rules) so a binding failure cannot satisfy it.
- `QueryScenario.for` and `perform` — run a query with its validators and assert its validation results.

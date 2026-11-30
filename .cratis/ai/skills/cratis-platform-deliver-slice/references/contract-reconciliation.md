# Reconcile the slice with its contract

## Contents

- Which contract wins
- Reconcile in both directions
- When the evidence conflicts
- Report

## Which contract wins

| Situation | The contract is | The code is |
| --- | --- | --- |
| The slice is in an accepted `.play` model | The `.play` slice and its specifications | Derived; the model stays the oracle for hand-written and rendered code alike |
| The repository uses Screenplay but this scope has no model | Nothing yet: model the slice first | Not started |
| An accepted model exists but lacks this behaviour | The model once the behaviour is added. Code first only when the person chooses that or `.play` cannot express it; then report that the model lags | Provisional |
| The repository does not use Screenplay | The agreed outline: module, feature, slice type, fields, events, rules, outcomes | Derived |

- A committed model is the contract at its committed state. Working-tree edits to it, and staged or
  untracked `.play` files, are drafts until they are committed and accepted.
- A `.play` file outside the model root is not a contract.

Within a contract, the parts rank in this order:

1. The executable parts: specifications, mappings, constraints, authorization and rules.
2. The slice's description and documentation. They explain intent and state realization requirements;
   they never license contradicting an executable part, and you never add rules they do not state.
3. Issue or ticket text.
4. Existing code. It has no authority.

## Reconcile in both directions

Use the whole accepted contract and the whole delivered slice, even when only a change was requested.

- **Contract to code.** List every contracted field, rule, default and outcome by its address (slice,
  declaration, member). Map each to the code that implements it, or mark it missing.
- **Code to contract.** Walk the implemented slice back. Map every business field and default, including
  implicit defaults and derived values, to its contract element. Mark anything extra as unspecified; code
  is not a new decision.
- **Outcomes to witnesses.** For every contracted outcome record its address, the executable
  specification that proves it, where that specification is, and its result or "not run". Reuse an
  existing specification only when it witnesses that same outcome; add a case for uncovered behaviour.
  A result from the model's reference evaluator or the sandbox is not proof of the application.

For example, map the "blank registration plate" outcome of an illustrative `Permits.Issuing.Issue` slice
to its rule and to the one specification that checks the refusal and that nothing was appended, not to a
green backend suite as a whole.

For a .NET application, use `cratis screenplay conform <model-root>` to seed the structural comparison.
The root is an authored document with its imports, or a folder for one application. Use `--project` to
select the solution, project or source folder and `--provider` to select `arc`, `marten` or
`critter-stack` if `auto` does not resolve the provider. Use `--framework` for multi-targeted projects.
Match the authored addresses with `--domain`, `--module`, `--skip-segments` or `--modules-from-namespace-roots`
with Arc, and `--feature-root` with Marten or Critter Stack. `--authoring-only-constructs` includes
Arc declarations that are not yet executable. Exit 0 means no blocking structural differences; 1 means
blocking defects, 2 means incomplete or could not run. Model-only declarations and missing extraction
coverage are not proof of a missing implementation; reconcile them with executed witnesses.

## When the evidence conflicts

Triggers: prose contradicts a mapping or specification, two specifications disagree, a specification
contradicts its own description, or a requirement is missing a decision.

1. Do not guess, and do not build the contested part anyway.
2. Stop that scope as blocked and write down both readings with their addresses.
3. For a `.play` contract, return an edit request: address, change, reason. For an outline, ask one
   specific question.
4. Finish unaffected scope only when it stands on its own; otherwise report the slice as partial.

A requested change to a name that is already persisted (an event type, a read model, an observer) is a
migration decision, not an edit; raise it with whoever owns the model.

## Report

Report the inventory, the witness mapping and every unmatched or unverified item.

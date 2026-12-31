# Authoring inputs for the corpus

Nothing here ships or runs a model automatically. These inputs are kept beside the corpus at `.cratis/ai`.

- `examples/cratis-<skill>/` holds a small compiled example for a few representative skills. Each builds on its own with `dotnet build -c Release` or, for the frontend example, the script in its `package.json`. `examples/Directory.*.props` pin the package versions the examples compile against.
- `skills/cratis-<skill>/` holds optional authoring cases for a skill: realistic requests that should and should not select it, and held-out scenarios. A skill needs none. Use these cases for opt-in comparison against a clean no-skill baseline, following the [evaluation guidance](../../.cratis/ai/skills/cratis-ai-corpus-authoring/references/evaluation.md).

A `holdout.json` beside the development cases holds the held-out set for a skill, whose scenarios state the outcomes the request asked for rather than the wording of the guidance that answers them. A miss is triaged first: a false assertion is corrected, and guidance is never loosened to satisfy one. A held-out set is graded against two frozen arms resolved from the profile catalog - the candidate install and a clean control without the skill - so the evidence is re-runnable by anyone instead of living in an untracked transcript. `cratis-direct-start-work/holdout.json` is graded that way by `Source/Verification/direct-levels.spec.ts`. That grading reads the guidance an install delivers, not model answers; whether a model then follows it stays a model run, which never happens in CI.

`yarn workspace @cratis/ai-verification run verify` checks that every directory in both trees names a skill that exists and that each case file parses. It does not build the examples, and it grades no case; `cratis-platform-deliver-slice` is built, with the card's slice written into it, by `Source/Verification/application-route.spec.ts`.

`../conformance/` holds the install fixtures that `cratis ai test --install-only` runs in CI.

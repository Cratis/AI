# Authoring inputs for the corpus

Nothing here ships or runs a model automatically. These inputs are kept beside the corpus at `.cratis/ai`.

- `examples/cratis-<skill>/` holds a small compiled example for a few representative skills. Each builds on its own with `dotnet build -c Release` or, for the frontend example, the script in its `package.json`. `examples/Directory.*.props` pin the package versions the examples compile against.
- `skills/cratis-<skill>/` holds optional authoring cases for a skill: realistic requests that should and should not select it, and held-out scenarios. A skill needs none. Use these cases for opt-in comparison against a clean no-skill baseline, following the [evaluation guidance](../../.cratis/ai/skills/cratis-ai-corpus-authoring/references/evaluation.md).

`yarn workspace @cratis/ai-verification run verify` checks that every directory in both trees names a skill that exists and that each case file parses. It does not build the examples or grade the cases; `cratis-platform-deliver-slice` is built, with the card's slice written into it, by `Source/Verification/application-route.spec.ts`.

`../conformance/` holds the install fixtures that `cratis ai test --install-only` runs in CI.

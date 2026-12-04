# Authoring skills

The guidance for writing and changing corpus skills, rules and references lives in two places, so there is one copy to keep current:

- the `authoring-skills` rule (`.cratis/ai/rules/authoring-skills.md`) holds the quality bar and loads on every corpus edit;
- the `cratis-ai-corpus-authoring` skill holds the process, with its checklist, evaluation and rewrite references.

Before merging, regenerate the adapters and run the gate:

```bash
yarn install --immutable
yarn workspace @cratis/harness-setup run setup
yarn workspace @cratis/harness-setup run check
yarn workspace @cratis/ai-verification run verify
yarn workspace @cratis/ai-verification run test:corpus
git diff --check
```

Renames and removals are covered in [Migration](./corpus-migration.md).

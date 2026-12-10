# Tone outcomes

## Contents

- Asserting tones

## Asserting tones

For a query with a `tone <name>` block, pin `given clock` and `given time zone` and assert the generated `<name>` words and `<name>Tone` in the `result` blocks; an unmatched row without `otherwise` asserts `null` for both.

Cover overdue, due today, future and the no-fallback row.

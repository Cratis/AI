---
name: cratis-chronicle-cli-operations
description: Use when inspecting a running Chronicle store or performing an authorized store operation through the cratis CLI. Not for choosing MCP tools (use cratis-chronicle-mcp-inspection).
license: MIT
---

# Inspect a running Chronicle store with `cratis`

Start with an installed CLI, a trusted server endpoint, read access and the exact event store and namespace. Default to read-only inspection of one target.

1. Establish the intended server, store and namespace. Check [connection precedence](references/project-tooling.md#reach-the-right-server) if the target is unclear. Do not run `cratis context show` on a context that might contain embedded credentials; it prints the saved server verbatim, not the effective target.
2. Run `cratis llm-context` to find the command, flags, `effect` and `requiresConfirmation`. Use only `read-only` commands for diagnosis; treat unknown effects as changes. Use `cratis llm-context --schema` for the catalog schema or `cratis <group> --help` for one group.
3. Read the smallest relevant scope and verify the effective target from the redacted `--debug` output on stderr. For example, inspect one observer:

   ```bash
   cratis chronicle observers show <observer-id> -e <store> -n <namespace> --debug -o json-compact
   ```

   Stop if the resolved server, store or namespace differs from the intended target. Confirm the returned observer and sequence before checking its position. If absent, recheck scope and registration. Use [inspection results](references/inspection.md) to distinguish failed partitions, quarantine and lag. Redact sensitive identifiers and payloads before sharing results.

## Choose the next path

- **Setup or authentication:** [Project tooling](references/project-tooling.md) covers installation, connection precedence, server-bound login, templates and managed MCP. Verify the resolved target before returning to inspection.
- **Model comparison:** [Recovery outcomes and namespace comparison](references/recovery-and-comparison.md#compare-a-model-with-live-metadata) covers the bounded, read-only Screenplay comparison for post-deploy verification.
- **Authorized recovery:** Check [command effects and write preflight](references/command-effects.md#preflight-for-a-write), then [recovery outcomes](references/recovery-and-comparison.md) for the exact operation. A diagnosis request does not authorize changes. Re-read after an accepted request and verify the actual outcome.

The CLI does not delete, redact or revise individual events. Those actions require separate authorization and a supported Workbench operation. Leave mutating interactive keys in terminal Workbench to an operator. For Chronicle MCP tools, use `cratis-chronicle-mcp-inspection` when installed.

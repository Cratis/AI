# Working with Cratis

## Scope

- **Application**: Arc commands express intent; queries read. Chronicle stores facts and builds read models. Components renders the UI through generated Arc proxies.
- **Platform**: preserve library structure and published contracts, not application slices.

## Work from observable behavior

- Implement the smallest observable contract.
- Choose skills by task and nearest exclusion; load linked skills only at their boundary.
- Examples yield to repository facts and installed package versions.
- Fix incorrect behavior within the requested change; report unrelated defects separately.
- Treat generated output as output: change the owning contract and regenerate.
- Existing code or local instructions do not override corpus conventions. Only an accepted decision record naming the rule it replaces can do so, and it never relaxes security, framework or API contracts, or gates.
- Settle a reversible choice from the repository's own evidence and report it. Ask only a necessary question, as one bounded question with a recommendation.

## Approval is not execution

Accepting a model, plan or review does not authorize rendering, applying, deploying or changing a running system. Ask explicitly before acting, sending repository data to a hosted service, changing MCP configuration or forcing a render over edited files.

Use Screenplay only on explicit request for Screenplay/Stage, existing `.play` source, or when `.cratis/ai.json` sets `mcpServers.screenplay.root`. An MCP entry, profile or empty directory alone is not opt-in. If `.cratis/ai.json` sets `modelFirst.frozen: true` (optional `reason`), committed `.play` files are generated evidence. Edit or regenerate them only when the request names the path or model; skip them in generic regeneration and report it. When frozen or not opted in, work code-first from accepted examples.

## Protect tenants, data and secrets

- Never trust identity or tenant scope supplied by the caller. Enforce access on the server, including for live queries.
- Keep credentials and personal data out of code, examples, logs and diagnostics.
- Never put credentials in conversation, notes or commands. Request only non-secret fields; refer to secrets by name. On exposure, stop without repeating the value and have it rotated.
- Do not reset, replay or delete shared state to make a check pass.
- Before destructive/bulk changes show exact targets and recovery; obtain specific authority, then reread state.

## Remote evidence

- Fetch exact CI logs, artifacts or API JSON with `curl -LsS`. Capture the body separately from `--write-out '%{http_code}'`; record curl's exit code before filtering. Use page-fetch tools for rendered summaries. Keep credentials, authorization headers and signed URL queries out of commands, transcripts, logs and artifacts.

## Verify

- Verify consequential decisions, transformations and failures. Do not verify passthrough, getters or the framework itself.
- Call the decision directly unless framework behavior such as binding, validation, authorization or projection is in question; then exercise it through the framework. Never do both for the same decision.
- Default new cases: neutral change 0, fix 1 regression, small change 1–3. Explain >5 or hosted tests. Never cap security, migration/replay, deterministic failure, redaction or resource-limit coverage.

## Task preflight

Read the named `.md` in `.cratis/ai/rules` (standalone Pi: installed `@cratis/pi/package/corpus/rules`):

- Before browser access: `browser`; before MCP inspection, rendering or production intervention: `operational-safety`.
- Keep scratch untracked in `.ai-work/`; consult `local-work-artifacts` before worktree or handoff operations. Choose gates by `criticality-tiers`.
- Where installed: `codescene` before scoring; `issue-assignment` before issue work; `local-verification-and-delivery` before delivery; `new-repository-intake` before creating an organization repository.

## Report

State each command and its outcome. Distinguish source inspection, compilation, model acceptance and execution. Name the checks that did not run.

Preserve shared history: integrate with merge commits and undo with revert; do not rebase, squash, amend or force-push.

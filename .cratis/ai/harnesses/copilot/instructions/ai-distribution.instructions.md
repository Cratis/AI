---
applyTo: "**/.cratis/**"
paths:
  - "**/.cratis/**"
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Shared AI distribution

- Author shared corpus changes in `Cratis/AI`, generalized and free of private facts; never copy one consumer's `.cratis/ai` or native assistant folders into another repository, and keep consumer settings, private skills and repository knowledge local.
- Never hand-edit installed managed files, generated adapters or a marketplace wrapper, because the next update overwrites or flags them; install, update, roll back and remove through the channel that installed them (`cratis ai install`, `update`, `uninstall`), previewing with `--dry-run`.
- Use `cratis ai update --force` only after reviewing the modified managed files it will overwrite; `cratis ai status` exits nonzero when a managed file was modified, so CI can gate on it.
- Never merge, overwrite or remove project context (repository documentation, `.cratis/ai/rules/project.md`, local bootstraps, user prompts) while installing, updating, rolling back or uninstalling, and never delete a project-owned prompt because an old corpus supplied one.
- Treat `mcp-servers.json` as launch capability, not permission: enable an optional server only once authorized, and opt out with `mcpServers.<id>.enabled: false` in `.cratis/ai.json`.
- Audit by reporting missing, stale, modified and dangling paths separately with the smallest repair, and change nothing unless asked; never remove user-owned or legacy adapters as a side effect of a canary.
- Do not treat an installed role prompt as delegation: confirm the subagent tool and role are available and return a distinct result before relying on them, because an installed file is not a running reviewer.

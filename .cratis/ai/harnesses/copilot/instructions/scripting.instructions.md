---
applyTo: "**/*.sh,**/*.py,**/*.mjs,**/*.cjs,**/*.ps1,**/scripts/**,**/tools/**,**/.github/workflows/**,**/.cratis/ai/hooks/**"
paths:
  - "**/*.sh"
  - "**/*.py"
  - "**/*.mjs"
  - "**/*.cjs"
  - "**/*.ps1"
  - "**/scripts/**"
  - "**/tools/**"
  - "**/.github/workflows/**"
  - "**/.cratis/ai/hooks/**"
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Scripts and tooling

- Write repository scripts, CI helpers and tooling in Node with only `node:` built-ins (`.mjs`, or `.ts` limited to erasable syntax: no enums or parameter properties), because Node and the .NET SDK are the only runtimes every Cratis build machine and runner has.
- Use a C# file-based app (`dotnet run --file tool.cs`, pinned `#:package`) only when the script needs .NET, Cratis libraries or product types, and never in hooks or per-call hot paths, because of its startup cost.
- Write hooks under `.cratis/ai/hooks` in Bash 3.2-compatible shell or Node, because macOS ships Bash 3.2. Read a hook's small stdin payload with `IFS= read -r -d '' x || true`, not `$(</dev/stdin)`.
- Add no Python scripts or `python3` workflow steps unless the project itself is Python; port an existing Python script to Node in the change that substantially edits it.
- As an agent, edit files with the edit or write tools, query JSON with `gh --jq` or `jq`, and run ad-hoc logic with `node -e` or `node --input-type=module`. Never use `python3 -c` or rewrite files by script, because a scripted rewrite escapes per-edit review.

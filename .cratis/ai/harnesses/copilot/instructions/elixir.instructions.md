---
applyTo: "**/*.ex,**/*.exs"
paths:
  - "**/*.ex"
  - "**/*.exs"
audience: public
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Elixir conventions

Follow the project's `mix.exs` and `.formatter.exs`. `cratis-chronicle-select-client` and `cratis-arc-select-backend-sdk` choose the Cratis client; `specs.elixir` shapes specs.

- Run `mix compile --warnings-as-errors`, `mix test` and `mix format --check-formatted` for affected projects. Arc exports its macro formatting through `import_deps`; Chronicle exports none, so list its declaration macros in your own `locals_without_parens`.
- In a Cratis repository, start every `.ex` and `.exs` file with the two-line header `# Copyright (c) Cratis. All rights reserved.` / `# Licensed under the MIT license. See LICENSE file in the project root for full license information.` A repository built on Cratis uses its own header, or none.
- Name a source file for the type it holds, in PascalCase (`BookRoom.ex`, `Page.html.heex`, `DataTable.css`), and a spec folder for the unit it specs (`for_BookRoom`). Folders stay `snake_case`; `when_`/`with_` spec files stay `snake_case`.
- Never create atoms from input: the atom table is never collected. Map an untrusted name through an explicit string allowlist (a `case` or map from each accepted string to its atom) and refuse the rest; never `String.to_atom/1`. `String.to_existing_atom/1` is not validation, because any unrelated existing atom passes and an unknown name raises `ArgumentError`; use it only for names your own code produced, such as field names from a validation result. Decode wire strings to bounded atoms or domain structs at the boundary.
- Give each event and read-model field a typed default (a concept struct, `0`, `[]`) or declare its type with `types:`: the schema is inferred from the default, and an undeclared `nil` registers as a string.
- Return named tagged results for expected outcomes and handle refusals with `case` and `with`, so a long-lived process never crashes on one. Do not hide missing required input behind defaults or rescue broadly; rescue narrowly around foreign failures. Never rescue to learn whether a function exists: call `Code.ensure_loaded?/1`, then `function_exported?/3`. Return `{:error, :not_found}`, never `{:ok, nil}`, when absence is a failure for the caller.
- Supervise long-lived processes and consequential async work (`Task.Supervisor`, never a bare `spawn`), await real readiness, and pass process-local context to tasks explicitly.
- Libraries accept options; the owning application reads `Application.get_env` in one place, and `compile_env` only for compile-time needs.
- Use functions for ordinary calls, macros for declaration syntax and `use` for definition or registration, never as a substitute for `import`.
- Keep secrets and anything derived from them (hashes, verifiers, tokens) out of events and logs. Deliver external effects after append, and run an authorized follow-up command through the pipeline rather than deriving authority from the triggering event.
- Check the dependency's Mix requirement before changing the CI Elixir version; the CI toolchain is not the supported minimum.
- Document public API with `@moduledoc`, `@doc` and `@spec`.

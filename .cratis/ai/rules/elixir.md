---
applyTo: "**/*.ex,**/*.exs"
paths:
  - "**/*.ex"
  - "**/*.exs"
---

# Elixir conventions

Follow the project's `mix.exs` and `.formatter.exs`. `cratis-chronicle-select-client` and `cratis-arc-select-backend-sdk` choose the Cratis client; `specs.elixir` shapes specs.

- Run `mix compile --warnings-as-errors`, `mix test` and `mix format --check-formatted` for affected projects. Arc exports its macro formatting through `import_deps`; Chronicle exports none, so list its declaration macros in your own `locals_without_parens`.
- Start every `.ex` and `.exs` file in Cratis source with the two-line header `# Copyright (c) Cratis. All rights reserved.` / `# Licensed under the MIT license. See LICENSE file in the project root for full license information.`
- Never create atoms from input: the atom table is never collected. Map an untrusted name through an explicit string allowlist (a `case` or map from each accepted string to its atom) and refuse the rest; never `String.to_atom/1`. `String.to_existing_atom/1` is not validation, because any unrelated existing atom passes and an unknown name raises `ArgumentError`; use it only for names your own code produced, such as field names from a validation result. Decode wire strings to bounded atoms or domain structs at the boundary.
- Declare every event, read-model and value-object field with `schema do field ... end` and a type (`:string`, `:datetime`, `{:list, Child}`, `{:enum, [...]}`, a struct module); Chronicle 5 has no `defstruct` and no `types:` option. A field that is set once or cleared starts as `nil`. Say where a read-model value comes from on the type and field (`from_event`, `set_from:`, `set_value:`, `count:`, `children_from:`) or in `define/1`; a read model is a projection unless it needs a reducer.
- Return named tagged results for expected outcomes and handle refusals with `case` and `with`, so a long-lived process never crashes on one. Do not hide missing required input behind defaults or rescue broadly; rescue narrowly around foreign failures. Never rescue to learn whether a function exists: call `Code.ensure_loaded?/1`, then `function_exported?/3`. Return `{:error, :not_found}`, never `{:ok, nil}`, when absence is a failure for the caller.
- Supervise long-lived processes and consequential async work (`Task.Supervisor`, never a bare `spawn`), await real readiness, and pass process-local context to tasks explicitly.
- Libraries accept options; the owning application reads `Application.get_env` in one place, and `compile_env` only for compile-time needs.
- Use functions for ordinary calls, macros for declaration syntax and `use` for definition or registration, never as a substitute for `import`.
- Keep secrets and anything derived from them (hashes, verifiers, tokens) out of events and logs. Deliver external effects after append, and run an authorized follow-up command through the pipeline rather than deriving authority from the triggering event.
- Check the dependency's Mix requirement before changing the CI Elixir version; the CI toolchain is not the supported minimum.
- Document public API with `@moduledoc`, `@doc` and `@spec`.

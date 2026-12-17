---
applyTo: "**/for_*/**/*.exs, **/when_*/**/*.exs, **/mix.exs, **/test_helper.exs"
paths:
  - "**/mix.exs"
  - "**/test_helper.exs"
  - "**/for_*/**/*.exs"
  - "**/when_*/**/*.exs"
audience: public
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Elixir specs

- Use ExUnit. Call pure functions directly; drive commands and queries through `Cratis.Arc.Test` and events, reducers and reactors through `Cratis.Chronicle.Testing.Case`, asserting with the scenario's `should_*` functions, so the real pipeline runs.
- In a `for_*`/`when_*` suite, name each case `test "should ..."`.
- Build fresh state in `setup`; keep `setup_all` for immutable inputs, since shared mutable state leaks between cases.
- Mix runs only files matching `test_load_filters` (by default `*_test.exs`) and merely warns about the rest. When specs are `for_*` scripts, add a load filter that matches them, keep `given/` in `test_ignore_filters` and out of the load filter, and load each given one way only (`Code.require_file` from the spec, or one sorted loader in the helper). Specs under `lib/` also need `lib` in `test_paths`, `lib/test_helper.exs` and their `.exs` files in the formatter inputs. Compile `test/support` only in `:test`.
- Keep existing paths and load filters, including `*_test.exs`, until a discovery migration is complete; then account for every previously discovered case.
- Use sibling `describe` blocks with named setups for variants (ExUnit rejects nested `describe`) and a new file when setup diverges.
- For Phoenix, render components with `render_component/2`; use `live/2` only when the behavior needs a mounted view.
- Confirm a scoped `mix test` reports a nonzero case count before trusting a green run.

Mechanism: `cratis-specifications-exercise-backend`.

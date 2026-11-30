---
name: cratis-stage-render-slice
description: Use when an implementer needs to invoke Stage generation and review the generated target. Not for implementing the working outcome by hand (use cratis-platform-deliver-slice).
compatibility: Requires the Cratis CLI and the toolchain named by the generated application README.
---

# Render into an owned destination

Start with the accepted handoff (`cratis-screenplay-handoff-slice` skill in `cratis/screenplay`): full source, exact revision, application name, scope and the outcomes the target must demonstrate. Use the CLI's bundled Stage: standalone Screenplay acceptance does not prove renderability.

1. Choose the destination and scope **before** running a check. For a new application accepted in full, use an empty destination separate from `model/`. Do not run `cratis new` there first: a template scaffold is not a previous Stage publication and can collide. Preview the whole application to include the scaffold and default Scene:

   ```sh
   cratis render model --name Library --destination out --check
   ```

   **Choose a scoped render when** the handoff covers only part of the application. Keep the same application identity and check only the approved source scope. Use the authored `Module[.Feature…][.Slice]` address, without prepending the application name. For a slice `RegisterAuthor` in module `Authors`:

   ```sh
   cratis render model --name Library --destination out --scope Authors.RegisterAuthor --check
   ```

   The first scoped publication adds the plain scaffold but not the default Scene. Include separately changed views and dependencies not already published with repeatable `--scope` options; `CLI-RENDER-014` names the missing declaration and scope. Get agreement before widening the scope and check the revised selection again.
2. [Review ownership and the planner result](references/review-render-plan.md). Exit 6 means changes are pending; exit 0 means current and needs no publication. A refusal isn't an empty plan. Don't use `--force` to get past edited or colliding files: save manual work and reconcile it with its owner first. On `CLI-RENDER-004`, keep the accepted model intact; use a renderer verified to admit its schema or agree on a hand-written implementation (`cratis-platform-deliver-slice` in `cratis/application`). If a scoped projection is refused for overwriting identity, compare the assignment with the resolved key: a simple assignment restating its event-source, event-property or literal key can be admitted; a different value is not equivalent.

   For pending changes, get approval for the checked writes and removals from the requesting user unless they named another owner. Publish by repeating the approved command with **only** `--check` removed. If the inputs or destination changed, preview and review again first. Compare the resulting diff to the approved plan, including deletions, and repeat the same check: no pending writes should remain.
3. Use the whole-slice reconciliation procedure in `cratis-platform-deliver-slice` (in `cratis/application`): map contract to code and code to contract, name an executable target spec for every contracted scenario, and report unmatched items even after delta delivery. For an attached C# query body, check the C# performer reference in `cratis-screenplay-model-interaction` (in `cratis/screenplay`) before treating it as a gap. Inspect diagnostics and `STAGE-NOT-RUNNABLE.md` when present. A compiled stub that throws is a gap, not delivered behavior. Record the requirement identity, missing effect, application owner and target check that remains unmet. A refused plan is not permission to remove a rule from the model.
4. Fill an authorized gap only at a supported seam: for example, implement the generated host's `ConfigureServices` partial in the application-owned `Customizations/Program.cs` to register a directory adapter. In the global namespace, add `static partial void ConfigureServices(WebApplicationBuilder builder)` inside `public partial class Program`; add the registration to the existing implementation if present. Keep the generated declaration untouched. Registering a service doesn't replace a throwing stub. If the stub has no callable extension point, stop and choose a supported model attachment or a separately owned implementation with the team. Do not add another handler for the same generated route.
5. From `out/`, run `dotnet build Library.csproj` to generate client proxies (the scaffold expects Debug), then install and build the frontend as directed by the generated README (Yarn for the ordinary scaffold, npm for a repository-root scaffold). With the configured local Chronicle available, run the existing covering specs. Add a spec for any uncovered consequential decision; check the visible outcome once on the running target. For Library, prove registering Aster adds the row for the addressed ID, and a blank name reports `Name is required` without adding one. Rerender in a comparison copy and repeat the tests before declaring manual work regeneration-safe. A clean diff or a passing model test alone proves neither outcome on the target. Report any Stage semantic specification job separately from rendered application tests; use `cratis-stage-run-sandbox` in `cratis/stage` when installed.

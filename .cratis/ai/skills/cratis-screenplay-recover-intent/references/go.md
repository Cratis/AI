# Recover intent: Go reference

The default path is language-neutral. Write the candidate as `.play` source and use the `screenplay` tool, `cratis screenplay conform-namespace` and the Stage sandbox as the skill describes.

## Source-derived evidence

- `arc-gen` exports partial metadata as a `.play` file when the profile has `"formatVersion": 2` and `"screenplay": { "out": "<file>.play" }`, or with `-screenplay-out <file>.play`. The profile `name` becomes the `domain`. `-check` with the same profile, package scope and flags fails when the committed file drifts from source.
- It holds command inputs as state-change slices and read models with their snapshot and observable queries as state-view slices. The `Application` module and `Metadata` feature are presentation grouping, not domain structure.
- It holds no events, projections, reducers, reactions, constraints, specifications or screens, and omits authorization, validation, defaults, paging, sorting and command responses. Comments at the top of the file name every omission. Absence from the export is not evidence of absence.
- Use it to check the names and property shapes of recovered commands, read models and queries by reading. Its grouping never matches the candidate's, so `screenplay diff` would show every element as removed and added.
- `arc-gen` owns the file and refuses to overwrite a hand-edited one. Never edit it; keep the candidate in its own folder.

## Not supported in this SDK

- **Embedded event-model explorer:** none. Open the exported file with the `screenplay` tool.
- **Code conformance (`cratis screenplay conform`) and Arc draft diagnostics:** they read .NET source only. Compare the candidate with the code by review.
- **Observation comparison library:** C#-only. Use `cratis screenplay conform-namespace` against the stored events instead.

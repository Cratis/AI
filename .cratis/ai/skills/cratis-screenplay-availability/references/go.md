# Availability in Go

Arc for Go enforces availability natively with audiences, blocks, gates and suspension. Stage does not render Screenplay declarations into Go. Write the model's availability as Go declarations by hand and keep them in step with the model. Names below are illustrative.

Set `arc.Options{Availability: &availability.Options{Definition: ..., AudienceSource: ..., SuspensionSource: ...}}`. Without `Availability` everything is available and nothing is decided.

| Model | Go |
| --- | --- |
| `availability Paid` with its lines | an entry in `Definition.Blocks` |
| A gate on a module, feature or slice | an entry in `Definition.Scopes`, keyed by namespace; it covers every part whose namespace is or starts with the key |
| A gate on a command or read model | an entry in `Definition.Parts`, keyed by the command or model identity (namespace and name) |
| A gate on one query | an entry in `Definition.Parts` keyed by the query identity |
| `provide <name> ...` | `Definition.Values` |

- Expressions are `availability.AvailableFor("Plus", "Admin")` (any listed audience), `AvailableNot("Trial")` (none held), `AvailableWith("Paid")` (the named block holds) and `AvailableWhen("arguments.vesselId", availability.Equal, "v1")`.
- Every gate on the path must hold. An unknown, such as a missing value, denies as unavailable does.
- An `AudienceSource` says which audiences the caller holds. A `SuspensionSource` says which paths an operator switched off, and a suspension closes every part below it first. `availability.NewInMemory()` implements both for tests.
- A refused part answers 403 with `NotAvailable` or `Suspended`. A source error answers 503 with `isRetryable`, never a denial.
- `GET /.cratis/availability` lists what is not available to the caller. `app.Availability().Tree()` writes the client tree.

Availability is not access control. Authorize each operation as well (`cratis-arc-authorize-request`).

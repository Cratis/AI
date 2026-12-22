# Protect and release personal data in Go

Use packages from `github.com/cratis/chronicle.go` (root package `chronicle`). Declare both the event **and its destination** before dialing the client. In this example the order is the event source and view key, but the technician owns the number.

```go
type ContactAssigned struct {
    Technician string `json:"technician" chronicle:"subject"`
    Number string `json:"number" chronicle:"pii;compliance-details(value=\"dispatch callback\")"`
}

type OrderContact struct {
    ID string `json:"id"`
    Technician string `json:"technician" chronicle:"subject"`
    Number string `json:"number" chronicle:"pii;compliance-details(value=\"dispatch callback\")"`
}
```

```go
registry := chronicle.NewRegistry()
if _, err := chronicle.RegisterEvent[ContactAssigned](registry); err != nil { return err }
model, err := chronicle.RegisterReadModel[OrderContact](registry)
if err != nil { return err }
```

Register the projection or reducer populating that model in the same registry. Pass `chronicle.WithRegistry(registry)` to `chronicle.Dial` alongside the application's connection and authentication options. Select the intended store and namespace with `client.EventStore(ctx, storeName, chronicle.WithNamespace(namespace))`. Check connection and registration errors; never fall back to writing unclassified data.

```go
result, err := store.EventLog().Append(ctx, events.SourceID(orderID), ContactAssigned{technicianID, number})
if err != nil { return err }
if err := result.Err(); err != nil { return err }
```

Use one opaque subject per event. If it is the source, omit the tag. If known only by the caller, add `eventsequences.WithSubject(events.Subject(technicianID))` to `Append`; this overrides inference. For computed ownership instead of a tag, register `events.WithSubjectResolver(func(e ContactAssigned) (events.Subject, bool) { return events.Subject(e.Technician), e.Technician != "" })`: `false` selects the source, so use that fallback only if the source really owns the data. Never protect the source ID or use the reserved `$chronicle-encrypted-value$` subject prefix. An inner object's tag does not establish independent ownership. An empty subject, or one starting with `$chronicle-encrypted-value$`, is refused with `*compliance.InvalidSubjectError` before anything is sent; `compliance.ValidateSubject(id)` runs the same check on input.

## Schema options

- For a named personal type such as `type CallbackNumber string`, use that type on the field and add `events.WithProtection(compliance.For[CallbackNumber](compliance.Classification{PII: true, Details: "dispatch callback"}))` at registration. Apply `readmodels.WithProtection(...)` independently on each destination, including reducer outputs. A declaration is local to the registered schema; unreachable types fail. Composite type classification descends to leaves; classifying a collection field protects the whole container instead of just its classified members.
- For external types, use `compliance.Property("number", compliance.Classification{PII: true, Details: "dispatch callback"})` inside either protection option. Paths must match serialized names; duplicate declarations and unknown paths fail. `readmodels.WithPII("number")` is shorthand without a rationale. Use `readmodels.WithSubjectProperty("technician")` instead of tagging the model owner.
- For shared policy, pass `compliance.Using(policy)` where `policy` has signature `func(compliance.Target) (compliance.Classification, error)`. Inspect `Type`, `DeclaringType` and `Field` (empty for a type); return a zero classification for no policy. Providers run at registration, must be deterministic, concurrency-safe and I/O-free; errors abort registration. Member metadata takes precedence over inherited metadata; `DetailsSet: true` explicitly replaces inherited details with empty text. Details are persisted, never sample personal data.
- For **non-erasable** confidentiality instead, tag a separate field `chronicle:"encrypted"` (subject key), or use `chronicle:"encrypted(scope=namespace,details=\"dispatch routing\")"` or `scope=global` only when wider sharing is intended. Equivalent metadata: `compliance.Classification{Encrypted: true, Scope: compliance.Namespace, Details: "dispatch routing"}`; scopes are `compliance.Subject`, `compliance.Namespace`, `compliance.Global`. Combining PII and confidentiality on a value fails registration.

## Read and release

After authorization, `reader := readmodels.For(store.ReadModels(), model)` binds the registered model. `instance, err := reader.Get(ctx, key)` releases it; use `instance.Value` only when `err == nil && instance.Exists`. Do not release its result again. `Watch` refuses any model with classified properties with `chronicle.ErrUnsupported`; use keyed reads instead. Validate at-rest protection separately with synthetic data.

For a raw sink document, **keep the original JSON**, including `__subject` and per-property `__subjects`:

```go
released, err := store.ReadModels().Release(ctx, model.Identifier(), document) // document: json.RawMessage
if err != nil { return err }
```

Stored lineage wins over the model owner, then the model's `ID` is the fallback. Never round-trip a multi-subject document through a struct that drops this metadata. For externally loaded typed values that retain sufficient ownership information, use `reader.Release(ctx, value)` or `reader.ReleaseMany(ctx, values)`; both return the released result and an error. On `readmodels.ErrRelease`, do not serve ciphertext or partial results. Never log released values.

## Erasure, new keys and redaction

After verifying subject, namespace and authorization, call `if err := store.Compliance().ErasePII(ctx, technicianID); err != nil { return err }`. `DeleteEncryptionKeyFor(ctx, technicianID)` is equivalent. This fences future PII writes and destroys the key, not the events. Repeat deliberately per applicable namespace. `compliance.ErrLifecycle` can indicate partial execution; inspect `*compliance.LifecycleError` inside the sensitive-data boundary, reconcile coverage and retry erasure rather than assuming nothing changed. Verify fresh reads and unrelated subjects; handle independent plaintext copies separately.

Only under separate approval call `store.Compliance().AllowNewEncryptionKeyFor(ctx, technicianID)` and check its error. A replacement key permits future writes, not recovery of prior values. It is not an erasure retry.

For irreversible **event redaction**, not subject erasure, use `store.EventLog().Redact(ctx, position, reason)` or `store.EventLog().RedactForEventSource(ctx, source, reason, eventTypeID)`. Omitting the type filter selects every type for the source; supplied IDs select all generations. Use a nonblank, nonpersonal reason. Nil error means accepted, not completed; verify the redaction separately.

## Correct a stored actor name

Chronicle stores the identity (subject, name, user name) of whoever caused each event. To change the stored display name of one subject without touching its subject or user name:

```go
result, err := store.Identities().Rename(ctx, "person-42", identities.Name("Alex Rivera"))
switch {
case errors.Is(err, identities.ErrNotFound):
    // No stored identity has exactly this subject; nothing was sent.
case errors.Is(err, chronicle.ErrIdentityRenameRefused):
    // The kernel refused (authorization or validation); nothing changed.
case errors.Is(err, chronicle.ErrIdentityRenameUnknown):
    // Sent, but not confirmed. Do not retry blindly; result.Acknowledged says whether the kernel accepted it.
case err != nil:
    return err
}
```

Import `github.com/cratis/chronicle.go/identities`. A nil error means the new name was read back (`result.Disposition == chronicle.IdentityRenameObserved`); the other dispositions are `IdentityRenameNotDispatched`, `IdentityRenameRefused` and `IdentityRenameUnknown`.

- It renames only; identities are created by appends. Subject and name are matched exactly, with no trimming or case folding.
- Pass a context with a deadline: there is no default timeout or retry.
- Each call reads the namespace's whole identity list twice (before and after), so it is costly in a large namespace, and the caller's credentials must allow both listing and renaming.
- It does not release, encrypt or erase anything, and it appends no event.

## Not supported in this SDK

- No application event-read option for erased-property paths. An empty released value does not prove erasure. Track confirmed lifecycle operations separately; do not infer command decisions from emptiness.
- No per-store coverage report on the Go lifecycle manager's successful return. Where scope must be attested, reconcile registered stores with the kernel operator before declaring completion.
- No append-time causation property retention setting. Have the kernel operator set `events.causationPropertyRetention` to `Omit` for future writes; review historical metadata separately.

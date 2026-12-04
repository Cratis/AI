# Go: ask what a scope usually does (behavior patterns)

The kernel can mine established behavior from recorded events. `store.Patterns()` only queries those answers; it starts no mining in your process. An answer is an inference about the past, **not a prediction or a permission**. An empty answer means nothing is established yet. Names below are illustrative.

```go
facets := patterns.NewFacetSet(map[patterns.FacetName]patterns.FacetValue{
    patterns.AggregateType: "Parcel",
})
result, err := store.Patterns().GetUsualActions(ctx, "dispatcher-17", facets, patterns.QueryOptions{})
if err != nil { return err }
for _, p := range result.Data {
    fmt.Println(p.Action(), p.Confidence, p.Occurrences)
}
```

Import `github.com/cratis/chronicle.go/patterns`. The second argument is a `patterns.GroupingKey`: a string scope, usually a user identity, not an event source ID.

| Call | Answers |
| --- | --- |
| `GetUsualActions(ctx, key, facets, options)` | What usually happens in this context; ranked, at most one row per action |
| `GetPatterns(ctx, key, facets, options)` | Which established patterns describe this context; most specific first, then most confident |
| `GetPatternsAt(ctx, key, moment, alsoConstraining, options)` | What usually happens at this moment; `moment` is a `*time.Time` (nil means now in the process's local zone) and sets the `Day` and `TimeBucket` facets from its own UTC offset |
| `GetPatternsForScope(ctx, key)` | Every pattern for the scope, unfiltered |
| `GetScopes(ctx)` | Scopes known in this namespace (`ID`, optional `Name` and `UserName`) |

- **Moment:** on a server a nil moment is the server's clock and zone, not the user's; pass the user's local moment, a `time.Time` in that user's location.
- **An added facet is not a filter:** in `GetPatternsAt` and `GetUsualActions` a pattern answers when everything it was established on, apart from its action, appears in the question. A pattern established only on the day and time bucket therefore still answers a question that also names `AggregateType`. Read `Facets` to see what each row was established on, and keep only the actions the application offers in that situation before showing them.
- **Facets:** `CommandType`, `InitiatorType`, `InitiatorID`, `OnBehalfOf`, `CausedByCommand`, `CorrelationRootID`, `AggregateType`, `Year`, `Month`, `Day`, `TimeBucket`. `set.With(name, value)` returns a new set; an empty value means unspecified; an empty `FacetSet` constrains nothing.
- **Options:** `patterns.QueryOptions{MinimumConfidence, MaximumResults}` are pointers. Nil or zero both mean the server default; you cannot ask for zero results.
- **Rows:** `BehaviorPattern` has `ID`, `GroupingKey`, `Facets`, `Confidence`, `Support`, `Occurrences`, `Weight`, `Specificity`, `FirstSeen`, `LastSeen`; `Action()` is its `CommandType` facet, empty for a context-only pattern.
- **Errors:** `errors.Is(err, patterns.ErrUnsupported)` when the kernel lacks the feature; `*patterns.EnvelopeError` for a refused or invalid query; `*patterns.CallError` for a transport failure. No error is turned into an empty answer.
- Scope IDs and actor facets are query input, not credentials. `UserName` can be personal data.

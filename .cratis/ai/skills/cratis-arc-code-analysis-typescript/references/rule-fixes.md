# Arc server lint findings and fixes

Rule names are `arc-core/<name>`. Arc rules keep the .NET ARC ids only where the
same mistake exists in TypeScript.

| Rule | Finds | Fix |
| --- | --- | --- |
| `missing-field` | public instance property on `@command()`/`@readModel()` without `@field` (private, `#` and `_` names are ignored) | add `@field(String)` etc.; unmarked properties are invisible to the wire schema |
| `declared-field` | decorated property declared with `declare` | use `!` with a real class field |
| `inject-binding` | `@inject` token count or provable type disagrees with `handle` parameters | align tokens and parameters (type comparison needs type information) |
| `query-binding` | `@query` descriptor count differs from the method's parameters, or a token type disagrees | one descriptor per parameter |
| `query-argument-name` (opt-in) | literal wire argument name differs from the method parameter | rename one to match |
| `misplaced-decorator` | `@query` not on a static read-model method, `@inject` not on a command instance `handle` or `provide`, authorization on an unsupported member | move it |
| `unexported-artifact` | decorated artifact not exported (including an export at the end of the file) | export the class; `discover()` only registers exports |
| `validator-target` | validator subclass without `@validator(Target)` in the default rule configuration | add `@validator(Target)`, or use the generated-metadata option below |
| `arc0002` | class with public fields and an instance `handle()` but no `@command()` | add `@command()` and `@field`s; no decorator is needed if the class is a service |
| `arc0003` | external `handle(command: DecoratedCommand)` that never runs | move `handle` onto the command |
| `arc0004` | command without an instance `handle()` (inherited counts) | add one |
| `arc0005` | `provide()` value discarded because `handle` takes no parameter for it | add the parameter or drop the value |
| `arc0010` | async `handle()` with no `await`, `for await` or returned value | remove `async` or await |
| `arc0012` | built-in `Error` thrown from a decorated artifact | throw a domain-named error class (or reject through validation) |
| `arc0014` | generic type arguments on `@query` (HTTP cannot supply them) | use a concrete type |
| `arc0015` | primitive query parameter converted to a `ConceptAs` inside the query, skipping concept validation | bind the concept as the parameter |
| `arc0019` | `@allowAnonymous()` with `@authorize()` or `@roles()` on one declaration | remove one |
| `arcchr0003` | reactor appends directly through `eventLog.append`/`appendMany` on a store from `getEventStore`/`getStore` | return the event from the reactor |
| `arcchr0006` | command-returning reactor without once-only or a replay handler | add `@onceOnly()` or a replay handler (type-checked) |
| `arcchr0007` | command handler bypassing the append pipeline with a direct write | return the event |
| `arcchr0009` | secret command field persisted into Chronicle causation | mark with `@notAudited` or `@pii` |
| `arcchr0010` | keyless command returning a plain `Guid` beside an event (type-checked) | if the GUID is meant to select the event source, return `tuple(eventSourceIdResponse(id), new Created())` with `id` as a string and keep the actual event in the tuple. This sets the event **source** ID and returns it to the caller; it does not set the stream ID. Keep an ordinary GUID response when it is not meant to route the event. |

### Validators with generated metadata

Choose the undecorated form only when the generator captures the validator's exact generic target and the host registers that metadata before discovery or `add()`. In the ESLint override for those files, set `rules: { 'arc-core/validator-target': ['error', { generatedMetadata: true }] }`. The option disables the lint finding; it does not register the validator. Keep `arc-proxygenerator --check-metadata` in the build and verify that invalid input is rejected by the validator.

The .NET IDs ARC0001, ARC0006–ARC0009, ARC0011, ARC0013, ARC0016–ARC0018,
and ARC0020–ARC0021 have no TypeScript rule: TypeScript queries may return any
shape, a missing command read model is explicit through
`commandReadModel(Type, { optional: true })`, concepts are classes, roles are
strings, operations are returned `CommandOperation` objects, and ASP.NET
attributes do not exist in the Node host.

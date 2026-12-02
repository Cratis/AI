# Validate reusable values and query arguments

## Contents

- Value rules — `ConceptValidator`
- Wire shape versus authored rules
- Query rules — `QueryValidator`


## Value rules — `ConceptValidator`

Define a rule that belongs to the value once. Put its validator in the same
module as the concept, here `TaskTitle`:

```typescript
import { ConceptValidator, validator } from '@cratis/arc.core';

@validator(TaskTitle)
export class TaskTitleValidator extends ConceptValidator<TaskTitle> {
    constructor() {
        super();
        this.ruleFor(title => title.value).must(value => !value.startsWith('!'))
            .withMessage('A title cannot begin with an exclamation mark');
    }
}
```

Arc walks the declared `@field` members of commands, query arguments and nested
models, and runs the concept validator on every `TaskTitle` it meets, including
inside arrays. A failure inside `entries[]` reports `entries.title`, not an
index. The owner's own rules still run. To skip only the **direct** member's
concept rules, call `.ignoreConceptRules()` on the owner's `ruleFor(...)` chain;
descendants are still traversed.

`ModelValidator<T>` validates a nested model class the same way, wherever it
appears in a command or query-argument graph.

## Wire shape versus authored rules

Binding shape is declared on the model, not in a validator: `@field` for the
wire type, `@optional()` when the member may be omitted, `@nullable()` when it
may be `null` and `@defaultValue(value)` for a declared default. A request that
violates the shape is rejected as `malformedRequest` before any authored rule
runs. When a result is unexpected, check a malformed request separately from an
authored rule on both `validate()` and `execute()`; do not assume a malformed
result carries messages or members.

## Query rules — `QueryValidator`

A `QueryValidator` targets an explicit **arguments model** whose `@field`
declarations match the query's `argument(...)` descriptors:

```typescript
import { ConceptAs, field } from '@cratis/fundamentals';
import { QueryValidator, argument, query, readModel, validator } from '@cratis/arc.core';

export class Name extends ConceptAs<string> { static readonly valueType = String; }

export class SearchArguments {
    @field(Name) term!: Name;
}

@validator(SearchArguments)
export class SearchArgumentsValidator extends QueryValidator<SearchArguments> {
    constructor() {
        super();
        this.ruleFor(arguments_ => arguments_.term).notEmpty().withMessage('Term required');
    }
}

@readModel()
export class Search {
    @query({ argumentsModel: SearchArguments }, argument('term', Name))
    static byTerm(term: Name): string { return term.value; }
}
```

Without an arguments model, Arc still runs concept validators on each supplied,
non-null argument under that argument's name, but a `QueryValidator` has nothing
to target. Queries always use `Warning` as the allowed severity.

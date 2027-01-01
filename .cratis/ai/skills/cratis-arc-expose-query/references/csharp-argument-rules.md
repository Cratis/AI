# Argument rules and absence in C#

A query refuses a bad argument before it reads anything, and answers an absent subject as an answer. It never throws either for Arc to map to a status (`exceptions-are-not-control-flow`).

## Contents

- A rule on the arguments
- One rule for every entry point
- Prove it through the pipeline
- An absent or hidden subject

## A rule on the arguments

A format, a range, a pair of arguments that must agree and a value that must be current are rules on the argument set. Declare the set as a record named `{QueryName}Parameters` (or `{ReadModelName}{QueryName}Parameters`) in the read model's assembly, with one member per caller argument, of the same name and type, and a `QueryValidator<T>` over it:

```csharp
public record MonthlyReportParameters(PlantId PlantId, string? Month);

public class MonthlyReportParametersValidator : QueryValidator<MonthlyReportParameters>
{
    public MonthlyReportParametersValidator(TimeProvider time) =>
        RuleFor(_ => _.Month)
            .Must(month => ReportMonth.Of(month, time.GetUtcNow()).IsSuccess)
            .WithMessage("Choose a complete month written yyyy-MM.");
}
```

Arc builds the record from the caller's arguments, runs the validator before the query method, and answers `isValid: false` with the member in `validationResults`; the method does not run. The validator takes constructor dependencies, so a rule that depends on the clock or a lookup needs no static state. Without a matching record Arc validates each argument alone and a cross-field rule is never checked, so confirm that the record is found (below).

## One rule for every entry point

Keep the rule itself in a plain function that returns a `Result` (`ReportMonth.Of(month, now)`, `TimelineWindow.Of(from, to, now)`), and have the validator call it. An MCP tool, a job or an e-mail that cannot go through Arc's pipeline calls the same function and gets the same answer, instead of carrying a second copy of the rule or catching an exception the query throws. Where a caller is certain the value is valid, take the value with `GetResult()` there: a value that is not valid at that point is a fault.

## Prove it through the pipeline

Run the query by name with `QueryScenario<TReadModel>.Perform(nameof(ReadModel.Method), arguments)` (`cratis-specifications-exercise-backend`) and assert `IsValid` is false, the member named, the message, and that the method did not run. This also proves that Arc found the argument record and the validator; asserting the rule on the validator alone does not.

## An absent or hidden subject

A subject that is not there, or that the caller may not see, is a successful empty answer (`null` or an empty list) or an access decision in an authorization filter, never a `NotFound` exception. Do not register an `IExceptionResponseMapper` for it. When the screen must tell "not found" from "not allowed", make that distinction a field of the answer or the filter's result, and keep the two from disclosing whether the subject exists.

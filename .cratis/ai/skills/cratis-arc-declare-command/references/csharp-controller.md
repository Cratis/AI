# C#: controller-based commands

Choose a controller action only when extending an existing MVC API or when MVC must own routing, binding and action-level control. The default is a model-bound `[Command]` (`references/csharp.md`): only that form runs through the command pipeline and can be executed in-process.

Prerequisite: an ASP.NET Core host with Arc's MVC integration and controllers mapped.

```csharp
using Microsoft.AspNetCore.Mvc;

public record AddCartLine(Sku Sku, Quantity Quantity);

[Route("api/carts")]
public class CartsController(ICartService carts) : ControllerBase
{
    [HttpPost("add")]
    public CartLineId AddItemToCart([FromBody] AddCartLine command) =>
        carts.AddItem(command.Sku, command.Quantity);
}
```

- A `[HttpPost]` action's return value is wrapped in the same command result envelope a model-bound command produces. The request type is a plain body type, not a `[Command]`.
- The generated frontend proxy is named after the action method.
- **Validate route.** Arc adds `POST <route>/validate` for the action. It runs MVC binding and filters and skips the action body, so a precondition checked only inside the action or its service is not a pre-flight rule.
- **Validation.** Discovered FluentValidation validators and data annotations run during MVC model binding. `[TreatWarningsAsErrors]` (`Cratis.Arc`) on an action or controller makes warning-level results block; the caller-severity header does not apply to controllers.
- **Authorization.** Use ASP.NET Core's own `[Authorize]` and `[AllowAnonymous]`; MVC authorization runs before body binding.
- **Native response.** `[AspNetResult]` (`Cratis.Arc`) on an action or controller returns the ASP.NET result as written, with no envelope, no validate route and no execution scopes. Use it to keep an existing response contract.
- **Binding.** `[FromRequest]` (`Cratis.Arc.ModelBinding`) binds one parameter from several request sources. `[property: ExplicitOffset]` works on body properties. `[ApiController]` automatic problem responses can short-circuit before Arc and keep ASP.NET's shape.

What a controller action does not get:

- Command filters, `Provide`, generated values and response value handlers. Use MVC filters.
- Tuple or operation return handling: the returned value is the response as written. To run operations, execute a model-bound command through `ICommandPipeline` from the action; that command owns its own transaction.
- Approval (`[RequiresApproval]`) and the validate-only pipeline call.
- Execution scopes for validate requests and for requests refused by model-state validation.

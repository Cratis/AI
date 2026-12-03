# Localize a C# Arc backend

## Contents

- Enable localization
- What changes on the server
- Refusals
- Avoid

The frontend steps are in `typescript.md`. Language tags and the resource name below are illustrative.

## Enable localization

Set `ArcOptions.Localization` (or `Cratis:Arc:Localization` in configuration) to the same languages as the frontend's `localization.json`. The host does not read that file, so keep the two lists equal by hand or in one build step you own.

```csharp
builder.AddCratisArc(configureOptions: options =>
{
    options.Localization = new()
    {
        SupportedUICultures = ["en", "nb"],
        DefaultUICulture = "en"
    };
});
```

- Use distinct canonical .NET culture names and include the default. Invalid options stop startup.
- Without `Localization` Arc negotiates nothing and sends no `Content-Language`.
- Matching is exact, alias, supported parent, then a unique regional descendant: `nb-NO` selects a supported `nb` and `nb` selects a lone supported `nb-NO`, but `fr-CA` does not select `fr-FR`. Add an alias only when you want one; `Aliases` maps for example `no` to `nb`.
- Default source is `Accept-Language`. Add `Providers` (`QueryString`, `Cookie`, `AcceptLanguage`, in priority order) only when you need them; the cookie provider makes responses non-cacheable.
- The Arc client sends a `_cratisUiCulture` hint on stream URLs for you. If you use ASP.NET Core WebSockets, call `UseWebSockets()` before request localization.
- `UseCratisArc()` installs the middleware. Call `app.UseCratisRequestLocalization()` earlier only when earlier middleware needs the culture. Never run a second request-localization policy.
- The self-hosted `ArcApplication` listener applies the same policy.

Done when a request with `Accept-Language: nb` returns `Content-Language: nb` and an unsupported language returns the default.

## What changes on the server

The selection sets `CultureInfo.CurrentUICulture` for the request only. Formatting stays on `CultureInfo.InvariantCulture` unless you set `FormattingCulture`, and then it is fixed for every request: a client's language never selects a format or a time zone. Do not copy `CurrentUICulture` into `CurrentCulture`.

## Refusals

- The server keeps sending a stable `reason`, `reasonDetail` and English `message`. The client maps these to its catalog. There is no server catalog package; the client supplies the text.
- Server-side localized text only helps for rules that run on the server. Generated proxies run a copy of the rule in the browser by default, so see `cratis-arc-generate-proxies` for the client validation setting.
- For an application-specific message, resolve the resource inside a lambda so it is read at validation time, after the culture is known: `.WithMessage(_ => ValidationMessages.NameRequired)`. FluentValidation's built-in messages already follow the UI culture.
- Give each application-specific refusal a stable `reasonDetail` (see `cratis-arc-validate-command`) and a frontend catalog ID. Never make the client branch on message text.

## Avoid

- Setting `DefaultThreadCurrentUICulture` for the process.
- A language list on the server that differs from the frontend list.
- Putting personal data or secrets in a refusal message or its arguments: refusals travel to the client and may be logged.

# Localize an Arc.Go backend

The frontend steps are in `typescript.md`. This reference applies to Arc.Go releases that include `arc.Options.Localization` (v0.2.0 does). Tags and IDs below are illustrative.

## Enable localization

```go
b, err := arc.NewBuilder(arc.Options{
    Localization: &arc.LocalizationOptions{
        Languages: []string{"en", "nb-NO"},
        Default:   "en",
        Aliases:   map[string]string{"no": "nb"},
    },
})
```

- Languages must be distinct BCP 47 base tags and the default must be one of them.
- Arc does not read `localization.json`. To share it with the frontend, decode its `languages` and `default` fields into `arc.LocalizationOptions` before building.
- `Accept-Language` is the default source. `Providers` can add `arc.QueryString` (`ui-culture`) and `arc.Cookie` (`.AspNetCore.Culture`, format `c=en|uic=fr`); the cookie provider makes every response non-cacheable.
- With localization on, every response sets `Content-Language`. The selection never changes number or date formats, time zones, JSON or stored data.
- With `Localization` nil, nothing is negotiated.

## Messages the server renders

Read the tag with `arc.UILanguage(ctx)` (empty when none). Outside HTTP derive one context per recipient with `arc.WithUILanguage(ctx, recipientLanguage)`. Register catalogs before `Build` and look a message up after it:

```go
err = b.AddCatalog(arc.MessageCatalog{
    "en": {"app.notice.saved": "Saved"},
    "nb": {"app.notice.saved": "Lagret"},
})
// after Build:
text, found := app.Message(ctx, "app.notice.saved")
```

Use stable, namespaced IDs. `Message` falls back from the tag to its parent and then to the default, and returns `found == false` when no catalog has the ID. Duplicate IDs for one language are rejected. Arc ships no Go language packs and does not interpret template syntax, so you format any values yourself.

## Refusals

On a localized host framework findings keep their English `message` and add `reason`, `reasonDetail` and named `messageArguments`; the client formats them from its catalog. Application validators may set `validation.Result.MessageArguments` with strings, booleans or finite numbers. Never put raw request values, secrets or diagnostics in them. Unlocalized hosts keep the previous findings.

## Other stacks

Kotlin, Java and Elixir follow the same shared contract (Arc `Specifications/localization/v1/`: tag matching, `Accept-Language`, the `_cratisUiCulture` stream hint, cookie and response headers). Use their API only after the SDK documents it; until then rely on the frontend steps and English server text.

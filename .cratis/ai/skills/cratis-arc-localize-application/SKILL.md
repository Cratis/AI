---
name: cratis-arc-localize-application
description: Use when an Arc application with a React frontend must show screens, refusals and widget text in more than one language, add a language, add a language switcher or hand translation files to a translation service. Not for the backend culture settings alone (use cratis-arc-host-application) or for restyling Components (use cratis-components-theme-application).
compatibility: Needs an Arc backend and an Arc React frontend. The optional localization tooling needs a Node.js version its package supports.
---

# Localize an Arc application

Localization here is one shared policy, English written beside each slice, and one locale root. Three facts decide everything else:

- **English is the only built-in language.** Every other language is an opt-in catalog: files the application owns, or an optional pack such as `@cratis/arc.locale.nb` and `@cratis/components.locale.nb`. A pack is never downloaded for you. A missing pack falls back to English, so the application works without it.
- **The nearest Arc locale decides the language.** Read it from the `<Arc locale>` root (or the request on the server). Never pick a language from the browser, a header you wrote or the wording of a message.
- **Language and regional format are independent.** The UI language never selects the date, number, currency or time zone format. Set the format locale separately.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed. The React frontend is always in the typescript reference, whatever the backend. A Kotlin, Java or Elixir backend has no released localization: do the frontend steps, and expect framework refusals to reach the client as English text.

Python has no Arc application SDK: localize the service that owns the Arc routes.

## Default path

1. **Declare the languages once.** Put the supported languages and the default in a shared `localization.json` at the application root, and enable localization on the backend from the same list. Done when a request sending `Accept-Language` for a supported language returns a `Content-Language` header naming it.
2. **Write English beside each slice** in `messages.en.json`: flat full message IDs mapped to ICU MessageFormat strings. Show text with the locale's `t(id, values)`, never with a literal. Map each refusal the application authors to an ID by its descriptor (`reason/reasonDetail`). Done when no component renders a literal sentence or a server `message`.
3. **Mount once.** Create one locale store, pass it to `<Arc locale>` at the root and give each route only its own catalog. Done when the network panel shows no catalog request for a route that is not open.
4. **Add a language.** Add one translated file per feature, sparse overrides for platform text, and an optional pack for platform text. Missing keys must fall back to English, so omit what you have not translated instead of copying English into it. Done when the check below passes and the screen shows the language.
5. **Add the switcher and verify on an open route.** Switch with the locale store, never a reload. Done when the checks in your reference pass, including a refusal that arrives after the switch and an unsaved draft that keeps its values.
6. **Optional: generate loaders and types** with the `cratis-l10n` tool, hand translation files to a translation service and diagnose a missing pack. The same wiring written by hand is valid; the tool only generates it.

## Rules

- **Match descriptors, never prose.** A server message can be reworded or translated, so branching on its text breaks. Display framework and mapped refusals from the descriptor and show unmapped authored text as written.
- **Widget text and accessible names stay configurable.** Supply Components' labels and accessible names through the catalog or `value.messages`, and give a custom control a translated accessible name, so assistive technology hears the same language as the screen.
- **Tag foreign text.** Text left in another language than the UI carries its own `lang`, so a screen reader pronounces it correctly.
- **Never put a user's language in process-wide state on a server**, because requests would share it.
- **Never write `Accept-Language` yourself.** The root sends the language (and a stream URL hint); a hand-written header replaces it.

## Catalog

| Piece | Use it when |
| --- | --- |
| Shared `localization.json` | Backend and frontend must agree on languages and default. |
| `messages.en.json` per slice | Texts belong to one feature; English is the source. |
| `locales/<tag>/<area>.json` | A language translates one feature's texts. |
| `locales/<tag>/overrides.json` | Reword a few platform (`arc.*`, `components.*`) texts. |
| Optional pack | A maintained translation of platform text exists for the language. |
| `value.catalog` on Components | Components-owned labels must follow the UI language. |
| Format locale | Dates and numbers follow a regional convention other than the UI language. |
| `LanguageSelector` | The user picks the language; use your own control only when it cannot fit. |
| `cratis-l10n build`, `add`, `export`, `check` | Generate loaders and types, add a language, write exchange files, validate. |

## Related skills

Backend culture options and middleware: `cratis-arc-host-application`. Command feedback and form fields: `cratis-components-submit-form`. Provider and messages: `cratis-components-theme-application`. Accessibility of the switcher: see `references/typescript-switcher.md` here, and `cratis-components-accessibility` for the rest.

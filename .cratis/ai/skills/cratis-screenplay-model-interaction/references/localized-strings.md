# Write companion strings

For `invoicing.play`, add `invoicing.en.strings` alongside it:

```text
// Invoice labels and notifications
invoices.fields.number = "Invoice number"
notifications.invoiceRegistered = "Invoice {number} from Acme"
```

A value uses ICU MessageFormat 1 apostrophe quoting: `''` is an apostrophe, `'{'` and `'}'` are literal braces, so `'{number}'` is the text `{number}`, and an apostrophe directly before `<` or `>` is refused (write `''<`). A placeholder is a single name, or a number 0–32767 without leading zeros. Typed forms such as `{count, number}` are not supported. Write plain placeholders in `.strings` values, except in a validation or requirement message rendered by Stage: those take no arguments, so write plain text there. Every locale of a key uses the same placeholder names.

Use the same dotted keys and preserve `{number}` and any other placeholders in each locale's file, such as `invoicing.nb.strings`. At a screen label or title, use the unquoted reference; for example, a form field can use:

```play
field invoiceNumber label $strings.invoices.fields.number
```

Use the same reference format for validation or requirement messages. Assert the symbolic key with `then error "$strings.<dotted.key>"` in the model spec, not the translation; `then error` accepts only a quoted message (or the bare form), never an unquoted `$strings` token. When a localized rule fails, the reference evaluator returns the key itself as the rejection message and marks it as a string key (`MessageIsStringKey = true`; literal and default messages are false). It loads no `.strings` file, chooses no locale and applies no fallback; translating the key at the active locale is the consuming application's job. Binding checks only the key's syntax (PLAY0357), not that any locale defines it, so check yourself that every key exists in the default locale and in each other locale you ship. Verify the host's selected locale and fallback separately; Stage-rendered validation looks up UI culture then its parents, then the default locale. Supply every modeled key in that default locale.

# Language and regional format in Cratis Components

## Contents

- What each setting controls
- Default path
- Message packs
- Override a label
- Message groups
- Language switcher
- Format values
- Avoid

This is the home for the language of Components-owned labels and for the date and number formats of Components controls. The application's own screen texts and the language sent to the backend belong to Arc; see `cratis-arc-react-bind-slice` (`references/typescript-localization.md`). Cratis Components is React-only, so the examples are TypeScript whatever SDK the backend uses. Language tags and names in examples are illustrative.

## What each setting controls

| Setting | Controls | Does not control |
| --- | --- | --- |
| `value.locale` | The UI language: the texts and announcements the underlying React Aria controls supply themselves, the calendar popover, and which message pack is selected. Default `en-US`. | Components-owned labels when no message pack is on. The format, when `formatLocale` is set. |
| `value.formatLocale` | The regional format of the date field, the number field and `useFormatting`. Omit it to follow `locale`. | The label language. Changing it never changes a label. |
| `messagePacks="builtin"` | Turns on the shipped translations of Components-owned labels, including their accessible names. | Application text, data and server validation messages. |
| `value.messages` | Single labels the product words differently, or a language no pack covers. | Formats. |

All tags are BCP 47. An invalid `locale` falls back to `en-US` for the UI language; a valid `formatLocale` still sets the format. An invalid `formatLocale` is ignored, and the format follows `locale`.

## Default path

1. **The app uses Arc's locale (default).** Mount `ArcComponentsProvider` from `@cratis/components/Localization` inside `<Arc>`, in place of `CratisComponentsProvider`. It always turns the message packs on and follows Arc's UI language and Arc's format locale separately. It takes every `CratisComponentsProvider` prop except `messagePacks`.
2. **Configure the languages in Arc**, not here: pass the locale to `<Arc>` as described in `cratis-arc-react-bind-slice` (`references/typescript-localization.md`).
3. **Add `LanguageSelector`** where the user switches language.

```tsx
import { Arc } from '@cratis/arc.react';
import { ArcComponentsProvider, LanguageSelector } from '@cratis/components/Localization';
import { locale } from './locale'; // the Arc locale store

export const App = () => (
    <Arc locale={locale}>
        <ArcComponentsProvider toaster>
            <LanguageSelector />
            {/* routes */}
        </ArcComponentsProvider>
    </Arc>
);
```

- Set `value.locale` or `value.formatLocale` on `ArcComponentsProvider` only to override that one setting; the other still follows Arc.
- `ArcComponentsProvider` is the application's Components provider. Never mount a `CratisComponentsProvider` next to it or around it.
- When `<Arc>` has no locale configured, `ArcComponentsProvider` behaves like a standalone provider with the packs on: `en-US` and English labels.

**Without Arc's locale:** mount `CratisComponentsProvider` with `messagePacks="builtin"` and `value.locale`. The application owns the language state.

```tsx
<CratisComponentsProvider messagePacks="builtin" value={{ locale: 'nb-NO' }}>
    {/* routes */}
</CratisComponentsProvider>
```

## Message packs

- This is the legacy built-in registration. It still works and is deprecated: Arc and Components are moving to English as the only built-in language, with other languages as opt-in catalogs or packs the application supplies through `value.catalog`. For a new language or a new application, follow `cratis-arc-localize-application`.
- Components ships two packs: English and Norwegian Bokmål.
- `nb-NO`, `nb` and `no` select Bokmål. Every other language gets English labels.
- The English fallback affects Components labels only. `locale` and `formatLocale` keep the values you set, so React Aria texts and formats still follow them.
- Without `messagePacks="builtin"` (and outside `ArcComponentsProvider`), `locale` selects no pack. Labels stay English unless `value.messages` supplies them, or the deprecated `value.locales` has an entry for the exact `locale` tag, which still supplies its paginator and date labels.

## Override a label

Resolution order for every label, first match wins:

1. The prop on the component instance.
2. `value.messages`.
3. The deprecated `value.locales` entry for the active locale (old paginator and date labels only).
4. The selected message pack, when packs are on.
5. English.

- Overrides merge per key. Override one key without restating its group.
- Function-valued keys stay functions: supply a function, never a string.
- For a language no pack covers, supply every label the application renders through `value.messages`.

```tsx
<ArcComponentsProvider value={{ messages: { paginator: { page: number => `Side ${number}` } } }}>
    {/* routes */}
</ArcComponentsProvider>
```

Keep a `value` object stable (module-level or memoized), as for any Components provider.

## Message groups

`value.messages` (`CratisComponentsMessages`) has thirteen groups. Every key is optional. A key is a string unless a signature is shown; those keys build the text from values.

| Group | Labels for | Keys |
| --- | --- | --- |
| `paginator` | Table paging | `navigation`, `first`, `previous`, `next`, `last`, `pages`, `page: (page: number) => string`, `range: (start: number, end: number, total: number) => string` |
| `datePicker` | Date field and calendar actions | `today`, `clear`, `openCalendar`, `previousMonth`, `nextMonth`, `label` |
| `dropdown` | Dropdown actions | `showOptions`, `clearSelection` |
| `dialog` | Buttons of every Components dialog | `ok`, `cancel`, `yes`, `no`, `close`, `refused` (announced when a confirm is refused and the dialog stays open) |
| `stepper` | Step navigation | `next`, `previous`, `submit` |
| `notifications` | Toasts | `dismiss`, `region` |
| `dataTable` | Table selection, search and query states | `selectRow`, `selectAllRows`, `sortAscending`, `sortDescending`, `search`, `searchAriaLabel`, `loading`, `failed`, `unauthorized`, `filteredEmpty`, `filteredEmptyServer` |
| `filter` | Filter panel and its option lists | `label`, `searchAriaLabel`, `searchPlaceholder`, `searchFallback`, `empty`, `noMatches`, `clearFilter`, `clearRange`, `minimum`, `maximum`, `items` |
| `columnFilter` | Column filter popup | `filterTriggerAriaLabel: (field: string) => string`, `valueAriaLabel: (field: string) => string`, `matchModeAriaLabel`, `matchModeLabel: (mode: string, defaultLabel: string) => string`, `clear`, `apply`, `true`, `false` |
| `toolbar` | Toolbar names | `label`, `closeDrawer` |
| `command` | Command form feedback | `validationAnnouncement: (count: number, firstMessage: string) => string`, `guidFormat`, `guidRequired`, `showPassword`, `hidePassword` |
| `controls` | Remove buttons on chips and tags | `remove`, `removeItem: (item: string) => string` |
| `languageSelector` | Language switcher | `label` |

The packs leave `filter.searchAriaLabel` unset so the search placeholder names the input; set it only when the placeholder is not a fitting name.

## Language switcher

`LanguageSelector` from `@cratis/components/Localization` is a native select of languages.

- **Under Arc's locale it needs no props.** It lists the languages Arc supports and asks Arc to switch; nothing reloads.
- Each language is shown in its own name (for example "English", "Norsk bokmål"). When two supported tags share a language, each of them that carries a region adds it; a tag without a region shows the language name alone.
- **It renders nothing** when it has no selected language, no options or no change handler. That is the case when `<Arc>` has no locale configured and you pass no props.
- **Application-owned state:** pass `value`, `options` (language tags) and `onChange`; each one you pass replaces Arc's.
- A `value` outside `options` selects the first option with the same language; with no such option nothing is selected.
- Accessible name: the `languageSelector.label` message by default. Pass `label` to name it yourself, or give `pt.root` an `id` and associate a visible label with it.
- Styling: `className`, and `pt.root` / `pt.option` for other attributes.

```tsx
const [locale, setLocale] = useState('en-US');

<CratisComponentsProvider messagePacks="builtin" value={{ locale }}>
    <LanguageSelector value={locale} options={['en-US', 'nb-NO']} onChange={setLocale} />
    {/* routes */}
</CratisComponentsProvider>
```

When the app uses per-area stylesheets, load `@cratis/components/Localization/styles` or `@cratis/components/Common/styles`, not both: they are the same sheet.

## Format values

In a component, call `useFormatting()` from `@cratis/components/Formatting`. It returns the active format locale as `locale` and four helpers bound to it, and it updates when the format locale changes.

| The value is | Helper | Notes |
| --- | --- | --- |
| A date without a time (due date, birthday) | `formatCalendarDate({ year, month, day }, options?)` | `month` and `day` are one-based. The day never shifts with the time zone; it accepts no `timeZone`. |
| A point in time (when something happened) | `formatInstant(value, options?)` | Takes a `Date`, or an ISO string with a time that ends in `Z` or an offset. Shows the viewer's time zone unless `options.timeZone` names another. |
| A number | `formatNumber(value, options?)` | `options` are `Intl.NumberFormat` options. |
| Month names | `getMonthNames(width?)` | Twelve names in calendar order; `long` (default), `short` or `narrow`. |

```tsx
import { useFormatting } from '@cratis/components/Formatting';

const DueDate = ({ year, month, day }: { year: number; month: number; day: number }) => {
    const { formatCalendarDate } = useFormatting();
    return <span>{formatCalendarDate({ year, month, day }, { dateStyle: 'medium' })}</span>;
};
```

- Absent or invalid input returns an empty string, never a shifted date; `getMonthNames` returns an empty array for an invalid locale. `formatInstant` returns an empty string for a date-only string and for a string without `Z` or an offset.
- Outside React, import the same four functions from `@cratis/components/Formatting` and pass the locale as the second argument (`getMonthNames` takes it first). They need no provider.
- Changing the language does not change the viewer's time zone.
- **One field in another format (edge case):** `formatLocale` on `DatePickerInput` or `NumberInput` overrides the provider for that field. The calendar popover and the control's labels stay in the UI language.

## Avoid

- Changing `locale` to get a date or number format. Set `formatLocale`.
- Setting `locale` and expecting translated labels without a message pack.
- Formatting a date-only value with `formatInstant`, or building a `Date` from one to format it. Use `formatCalendarDate`.
- Translating by hand what a pack already covers. Override single keys only.
- Replacing a function-valued key with a string.
- Nesting `ArcComponentsProvider` with another Components provider.

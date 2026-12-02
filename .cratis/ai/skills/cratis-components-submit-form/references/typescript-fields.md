# Bind command inputs in TypeScript

## Contents

- Field examples
- Field options
- Nested data
- Custom fields
- Generated forms

Import every field from `@cratis/components/CommandForm` and pass the command type as the generic. Each example sits inside a container whose command declares the property; command names, properties and option arrays are illustrative and belong to the application. A field's `title` labels it; `label` on a checkbox, switch or radio button is the inline text.

## Field examples

Never set the no-effect options `ptOptions`, `unstyled`, `resizable`, `dialogPtOptions`, `dialogUnstyled`, or `MultiSelectField`'s `display` and `maxSelectedLabels`.

```tsx
<InputTextField<UpdateSite> value={site => site.name} title="Name" placeholder="Site name" />
<InputTextField<UpdateSite> value={site => site.contactEmail} title="Email" type="email" />
<TextAreaField<UpdateSite> value={site => site.description} title="Description" rows={3} />
<PasswordField<SetPassword> value={c => c.password} title="Password" />
<NumberField<UpdateStock> value={stock => stock.quantity} title="Quantity" min={1} />
<NumberInputField<UpdateStock> value={stock => stock.weight} title="Weight" step={0.01}
    minimumFractionDigits={2} maximumFractionDigits={2} suffix="kg" />
<SliderField<UpdateSite> value={site => site.volume} title="Volume" step={5} />
<RatingField<SubmitReview> value={review => review.rating} title="Rating" />
<CheckboxField<UpdateSite> value={site => site.isPublic} label="Public" />
<ToggleSwitchField<UpdateSite> value={site => site.notificationsEnabled} label="Notifications" />
<DropdownField<UpdateSite> value={site => site.region} title="Region"
    options={regions} optionValue="code" optionLabel="name" />
<MultiSelectField<UpdateSite> value={site => site.tagIds} title="Tags" options={tags} optionValue="id" />
<RadioGroupField<UpdateSite> value={site => site.size} title="Size"
    options={sizes} optionValue="id" optionLabel="label" layout="horizontal" />
<RadioButtonField<UpdateSite> value={site => site.size} name="size" buttonValue="small" label="Small" />
<CalendarField<ScheduleVisit> value={visit => visit.startsAt} title="Starts" showTime />
<ChipsField<UpdateSite> value={site => site.keywords} title="Keywords" addOnBlur />
<ColorPickerField<UpdateSite> value={site => site.brandColor} title="Brand color" />
<GuidField<AssignDevice> value={device => device.deviceId} title="Device identifier" />
```

- `DropdownField` and `RadioGroupField` require `optionValue` and `optionLabel`; `MultiSelectField` falls back to `value` and `label` properties on the options.
- `RadioButtonField`s that share a property need the same `name` and a distinct `buttonValue` each; prefer `RadioGroupField`.
- `ColorPickerField` stores hex without `#`.
- `NumberField` and `NumberInputField` turn an empty input into `0`; seed `undefined`-sensitive numbers deliberately.
- `GuidField` keeps the typed text as a draft until it parses; `formatErrorMessage` and `requiredErrorMessage` localize its messages, and changing `resetKey` discards the draft.
- Override derived requiredness with `required`, and supply a field-level seed with `currentValue`.

## Field options

Every field takes the binding props: `value` (required accessor of one top-level command property), `title`, `description`, `icon`, `required`, `id`, `currentValue`, `fieldName`, and, when the form populates from a query, `noInitialValue`, `initialValue` and `populationKey`. `className` and `pt` (attributes for the named inner parts) style it. Required keys are marked; everything else is optional.

- `InputTextField`: `type` (`text`, `email`, `password`, `color`, `date`, `datetime-local`, `time`, `url`, `tel`, `search`), `placeholder`.
- `TextAreaField`: `rows`, `cols`, `placeholder`.
- `PasswordField`: `placeholder`; `showLabel` and `hideLabel` name the visibility toggle.
- `NumberField`: `min`, `max`, `step`, `placeholder`.
- `NumberInputField`: locale-formatted number with `locale`, `useGrouping`, `minimumFractionDigits`, `maximumFractionDigits`, `min`, `max`, `step`, `prefix`, `suffix`, `showSteppers`, `placeholder`, `readOnly`, `disabled`, `name`; `aria-labelledby` names it by an existing visible element instead of `title`.
- `SliderField`: `min`, `max`, `step`.
- `RatingField`: `stars`, `name` (generated when omitted), `starAriaLabel(starValue)`.
- `CheckboxField`, `ToggleSwitchField`: `label` (inline text, also the accessible name).
- `DropdownField`: **required** `options`, `optionValue`, `optionLabel`; `placeholder`. Holds a string or number.
- `MultiSelectField`: **required** `options`; `optionValue` and `optionLabel` default to the options' `value` and `label`; `filter`, `showClear`, `placeholder`. Holds an array.
- `RadioGroupField`: **required** `options`, `optionValue`, `optionLabel`; `layout` (`horizontal` or `vertical`), `name`.
- `RadioButtonField`: **required** `name` and `buttonValue`; `label`.
- `CalendarField`: holds `Date | null`; it starts as `null` and clearing it writes `null`, so make the command property nullable or require it. `showTime`, `hourFormat` (`'12'` or `'24'`), `minDate`, `maxDate`, `dateFormat`, `placeholder`, `showIcon`, `openCalendarLabel`, `isNonModal` (outside controls stay usable while open).
- `ChipsField`: holds `string[]`; `max`, `separator` (splits typed text into chips), `addOnBlur`, `allowDuplicate`, `removeAriaLabel` (a string or `(item, index) => string`), `placeholder`.
- `ColorPickerField`: `defaultColor` (hex without `#`, shown while empty), `inline`.
- `GuidField`: `placeholder`, `formatErrorMessage`, `requiredErrorMessage`, `resetKey`.

`CalendarField`, `ChipsField`, `DropdownField`, `MultiSelectField`, `GuidField` and `NumberInputField` also take `aria-label` and `aria-describedby`; on the other fields put them on the input part through `pt`.

In a form populated from a query, a field can compute its value from the query result and recompute it when a captured input such as the locale changes:

```tsx
<InputTextField<UpdateContact>
    value={c => c.displayName}
    initialValue={(contact: Contact) => formatDisplayName(contact, locale)}
    populationKey={locale}
    title="Display name"
/>
```

A change of `populationKey` recomputes the field from the current result with the latest committed callback; a new inline callback with the same key does not. `Contact`, `UpdateContact`, `formatDisplayName` and `locale` stand for the application's own query result, command, formatter and captured input.

## Nested data

A field binds exactly one top-level command property. The binding reads the accessor's first member, so `c => c.address.street` binds `address`, and `fieldName` is used as a literal key, so `fieldName="address.street"` reads and writes a property of that literal name. Neither reaches the nested value.

- Use `fieldName` only when the accessor is a computed lookup of a top-level property, such as `c => c[descriptor.name]` in a generic form.
- For an object-valued property, bind the top-level property with a custom field that edits the object as a unit and reports a new object on every change (see Custom fields), or flatten the command into top-level properties.

## Custom fields

Wrap an input with `asCommandFormField` from `@cratis/arc.react/commands`. The wrapped component receives `id`, `value`, `onChange`, `onBlur`, `invalid`, `required` and `errors`; forward `id` to the focusable control so the title labels it.

```tsx
import { useId, type ChangeEvent } from 'react';
import { asCommandFormField, type WrappedFieldProps } from '@cratis/arc.react/commands';

interface PostalCodeInputProps extends WrappedFieldProps<string> { placeholder?: string; }

export const PostalCodeField = asCommandFormField<PostalCodeInputProps>(
    function PostalCodeInput(props: PostalCodeInputProps) {
        const generatedId = useId();
        return <input id={props.id ?? generatedId} value={props.value ?? ''} onChange={props.onChange}
            onBlur={props.onBlur} required={props.required} aria-invalid={props.invalid}
            placeholder={props.placeholder} />;
    },
    { defaultValue: '', extractValue: event => (event as ChangeEvent<HTMLInputElement>).target.value },
);
```

Use it as `<PostalCodeField<UpdateSite> value={site => site.postalCode} title="Postal code" />`. `defaultValue` is only what an untouched control shows; it does not initialize the command. Omit `extractValue` when `onChange` already reports the value. Set `groupRole: 'group'` or `'radiogroup'` in the config for a control made of several inputs; the title then names the group.

An object-valued property gets one field that edits the whole object:

```tsx
type AddressInputProps = WrappedFieldProps<PostalAddress>;

export const AddressField = asCommandFormField<AddressInputProps>(
    function AddressInput({ value, onChange, onBlur }: AddressInputProps) {
        const update = (part: Partial<PostalAddress>) => onChange({ ...value, ...part });
        return <div onBlur={onBlur}>
            <input aria-label="Street" value={value?.street ?? ''} onChange={e => update({ street: e.target.value })} />
            <input aria-label="City" value={value?.city ?? ''} onChange={e => update({ city: e.target.value })} />
        </div>;
    },
    { defaultValue: { street: '', city: '' }, groupRole: 'group' },
);
```

Use it as `<AddressField<RegisterSite> value={site => site.address} title="Address" />`.

Fields made with `asCommandFormField` already bind wherever they render, including inside your own layout components. `withCommandFormFieldBinding` is only for a hand-written field component that consumes the injected field props without `asCommandFormField`.

## Generated forms

`AutoCommandForm` renders a whole form with one field per supported property; `AutoCommandFields` adds the generated fields inside an existing container:

```tsx
<AutoCommandForm<UpdateSite> command={UpdateSite} exclude={['siteId']} initialValues={{ siteId }}
    footer={<button type="submit">Save</button>} />

<CommandDialog<UpdateSite> command={UpdateSite} title="Edit site" initialValues={{ siteId }}>
    <AutoCommandFields<UpdateSite> exclude={['siteId']} />
</CommandDialog>
```

Generated titles come from property names. Register a provider once at startup to change which field a type gets; the newest registration wins:

```tsx
import { Guid } from '@cratis/fundamentals';
import { GuidField, registerFieldTypeProvider } from '@cratis/components/CommandForm';

registerFieldTypeProvider({ canHandle: property => property.type === Guid, component: GuidField });
```

`resolveFieldTypeProvider` returns the provider a property would get; `clearFieldTypeProviders` also removes the built-in defaults and is for tests.

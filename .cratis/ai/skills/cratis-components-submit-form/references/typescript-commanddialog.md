# Command dialogs and steppers in TypeScript

## Contents

- Transform before executing
- Confirm before executing
- Several steps
- Controlled visibility
- Layout, footer and announcements

Everything here imports from `@cratis/components/CommandDialog` unless stated. Names are illustrative. The containers take every `CommandForm` prop plus their own; the catalog in the skill lists them.

## Transform before executing

`onBeforeExecute` receives the command instance after validation passes. Mutate it and return the same instance; it may be async. A spread copy loses the instance's `execute()` and accessors.

```tsx
<CommandDialog<ScheduleVisit> command={ScheduleVisit} title="Schedule visit"
    onBeforeExecute={visit => { visit.note = visit.note?.trim(); return visit; }}>
```

## Confirm before executing

`confirmBeforeExecute` receives the (transformed) values and executes only on `true`. Register `ConfirmationDialog` in `DialogComponents` above the component; call `useConfirmationDialog` in a child of that provider, not in the component that renders it.

```tsx
import { DialogButtons, DialogComponents, DialogResult, useConfirmationDialog } from '@cratis/arc.react/dialogs';
import { ConfirmationDialog } from '@cratis/components/Dialogs';

function ArchiveSiteDialog() {
    const [confirm] = useConfirmationDialog('Archive site?', 'Visitors lose access.', DialogButtons.YesNo);
    return (
        <CommandDialog<ArchiveSite> command={ArchiveSite} title="Archive site"
            confirmBeforeExecute={async () => (await confirm()) === DialogResult.Yes} />
    );
}

export const SiteDialogs = () => (
    <DialogComponents confirmation={ConfirmationDialog}>
        <ArchiveSiteDialog />
    </DialogComponents>
);
```

In an app that opens dialogs with `useDialog`, render the `useDialog` wrapper inside `DialogComponents`, usually registered once at the app root.

## Several steps

Use `StepperCommandDialog` in a dialog and `CommandStepper` on a page. Give each step one `StepperPanel` with a distinct `header`; fields stay ordinary fields.

```tsx
<StepperCommandDialog<OnboardTenant> command={OnboardTenant} title="Onboard tenant" okLabel="Create">
    <StepperPanel header="Organization">
        <InputTextField<OnboardTenant> value={tenant => tenant.name} title="Name" />
    </StepperPanel>
    <StepperPanel header="Contact">
        <InputTextField<OnboardTenant> value={tenant => tenant.contactEmail} title="Email" type="email" />
    </StepperPanel>
</StepperCommandDialog>
```

`CommandStepper` takes the same children and no dialog props. It stays mounted after success, so leave the page from `onSuccess`:

```tsx
<CommandStepper<OnboardTenant, OnboardTenantResponse> command={OnboardTenant}
    onSuccess={response => navigate(`/tenants/${response.tenantId}`)}>
    {/* StepperPanel children */}
</CommandStepper>
```

A conditional step is `{needsBilling && <StepperPanel header="Billing">…</StepperPanel>}`; hiding it keeps its values and the command's rules for them. On `CommandStepper`, `showNavigation={false}` hides the whole built-in footer, Submit included, and `showSubmit={false}` hides only Submit; labels fall back to the provider's stepper messages.

## Controlled visibility

Without `useDialog` nothing closes the dialog. Render it conditionally and close it yourself:

```tsx
{renaming && (
    <CommandDialog<RenameSite> command={RenameSite} title="Rename site" initialValues={{ siteId, name }}
        onSuccess={() => setRenaming(false)} onCancel={() => setRenaming(false)}>
        <InputTextField<RenameSite> value={site => site.name} title="Name" />
    </CommandDialog>
)}
```

Conditional rendering gives a fresh form per opening; keeping it mounted and toggling `visible` keeps typed values across a cancel.

## Layout, footer and announcements

- **Columns:** wrap fields in `CommandDialog.Column` (the same as `CommandForm.Column`) inside your own grid or flex container; it does not position itself, and fields inside still bind.
- **Footer:** `buttons={DialogButtons.YesNo}` relabels the predefined footer; custom footer content does not run the command, and `buttons={null}` removes it. Both custom and no footer turn off X, Escape and backdrop dismissal unless you set `dismissable`.
- **Validation announcement:** `validationAnnouncement={results => …}` receives the refused validation results and returns the text a screen reader announces when an execution is refused for validation; the built-in text is English.
- **Values from the caller:** use `initialValues` for seeds and `currentValues` for a reactive overlay; `AutoCommandFields` inside a `CommandDialog` follows the dialog's own `currentValues`.

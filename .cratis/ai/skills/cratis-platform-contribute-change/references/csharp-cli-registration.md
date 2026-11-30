# Register and describe a cratis CLI command

Change the command class and its settings, not generated registration or completion scripts. A generated command, its shell completions and the machine-readable descriptor have distinct audiences; verify each affected audience independently.

## Registration and completion

| Declaration | What it does and when to use it |
| --- | --- |
| `CliBranch(name, description)` | Gives a branch its command path segment and help text; nested branch types define nested groups. |
| `CliCommand(name, description)` | Gives a command its callable name and short help text; apply again only for separate registrations on the same class. |
| `Branch` | Selects the branch type for a grouped command; omit for a root command. |
| `IsBranchDefault` | Runs on the branch path, without a named leaf; set the registration name to the branch name so the descriptor describes that same path. |
| `IsDefault` | Keeps the named leaf callable and also runs it when the branch is invoked without a leaf. |
| `IsHidden` | Hides a registration from help, without removing the command or opting it out of the descriptor. |
| `ExcludeFromLlm` | Omits the registration from `llm-context`, separately from help visibility. |
| `DynamicCompletion` | Supplies the `_complete` context key for live candidates for the first positional argument. |
| `DynamicOptionCompletion(context)` | Supplies the `_complete` context key for the value of the settings property marked with `CommandOption`. |
| `CliExample(args)` | Adds a usage example to help; repeat for multiple examples. |
| `CliExample.CommandName` | Limits an example to the named registration when a class has more than one. |

## Effects and confirmation

- `CommandEffect(effect)` is required on every command class. Missing effects fail the build. Declare the strongest possible effect, even if only some invocations produce it.
- `ReadOnly` reads without changing state; a read-only command that prompts for confirmation fails the build.
- `Local` changes local state rather than server state.
- `Mutating` changes server or store state without removing or resetting existing state.
- `Destructive` removes or resets server or store state; this includes rebuilding an observer's existing state by replay.
- When a command requires confirmation, use the command's confirmation hook or helper rather than a descriptor override. Verify refusal without `--yes` in a non-interactive call and that confirmation precedes the effect. The generator derives `requiresConfirmation` from the convention; effect alone does not determine it.

## Descriptor controls

| Declaration or output | What it does and when to use it |
| --- | --- |
| `LlmDescription(description)` | Replaces the short help description only in `llm-context`; use for a richer purpose, result and selection condition. |
| `LlmOption(name, type, description)` | Describes a named option or flag for agents; use an angle-bracket name for a positional argument and keep argument order. This does not register a parser option. |
| `LlmOption.CommandName` | Limits an option descriptor to one registration on a multi-command class. |
| `LlmOutputAdvice(recommendedFormat, reason)` | Records per-command format guidance when the consumer should choose a particular output; it does not change actual output. |
| `LlmOutputAdvice.CommandName` | Limits format advice to one registration on a multi-command class. |
| `cratis llm-context` | Emits JSON describing the tool, its identity and description, global options, command hierarchy, connection settings and precedence, tips and output-format guidance; the hierarchy includes inherited options, effects, confirmation, positional arguments and named options. |
| `cratis llm-context --schema` | Emits the descriptor's JSON Schema instead; use to verify the document shape. |

For a read-only branch command that lists shipments, choose `IsDefault` if both the named leaf and bare branch are valid. Verify both dispatch paths, that help shows the named leaf and that the descriptor still advertises its read-only effect without confirmation. A descriptor match alone cannot prove either dispatch.

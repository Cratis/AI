# A Screenplay editor in a web application

Use `@cratis/screenplay-language` when a web page must host a Monaco editor for `.play` text. It gives highlighting, completions, hover and diagnostics in the browser, with no .NET process. For editing on a developer machine, install the VS Code extension instead (see the skill's catalog).

## Register the language

```typescript
import * as monaco from 'monaco-editor';
import { languageId, register, screenplayDarkThemeName } from '@cratis/screenplay-language';

register(monaco);

monaco.editor.create(element, {
    language: languageId,
    theme: screenplayDarkThemeName,
});
```

- `register(monaco)` is the single entry point: it registers the `screenplay` language for `.play`, the tokenizer, the completion, hover and quick-fix providers, the diagnostics watcher and both themes. Calling it again for the same Monaco instance does nothing.
- `monaco-editor` is a peer dependency; the package never bundles it.
- Themes: `screenplayDarkThemeName` and `screenplayLightThemeName`.

## What the editor checks

Editor diagnostics carry the compiler's `PLAY` codes, so a squiggle and a CLI diagnostic for the same condition agree. They cover a subset: unknown slice types and primitive types, references to undeclared policies and events, tab indentation and unclosed code fences. **A clean editor is not a valid model.** Run the `screenplay` gate before treating the text as accepted.

Quick fixes are offered for `PLAY0479` (replace the retired `?` suffix with `optional`, once or for the whole document) and `PLAY0471` (remove a redundant event `id` line).

## Highlight a construct of your own (edge case)

```typescript
import { registerSubLanguage } from '@cratis/screenplay-language';

registerSubLanguage('workflow', {
    tokens: [[/\b(?:start|step|end)\b/, 'keyword']],
    completions: [{ label: 'step', insertText: 'step ${1:Name}', documentation: 'A workflow step.' }],
    hovers: { step: 'A step executed in sequence.' },
});
```

- `tokens` are Monarch rules applied inside the construct's indented body; strings, numbers, comments and context variables are inherited.
- `completions` are offered inside the construct (`insertText` takes Monaco snippet syntax); `hovers` maps a keyword to one line of documentation.
- It can be called before or after `register(monaco)`.

This is a reading aid only. It does not add the construct to the language: the compiler still reports an unknown construct keyword inside a slice as warning `PLAY0029` and skips its body, and rejects one anywhere else.

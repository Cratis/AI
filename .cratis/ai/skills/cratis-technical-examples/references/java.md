# Java technical examples

## Contents

- Setup
- Java idiom
- Snippet contract
- Snippet contexts
- Gates
- Page examples
- Package checks
- Not supported in this SDK

Java example code lives in the Kotlin repositories. The Chronicle Kotlin
client's Java snippets fill the Java tab of `<ChronicleClientTabs>`. Arc for
Kotlin's Java snippets fill the Java tab of `<ArcBackendTabs>`. One validator
per repository compiles the Kotlin and Java snippets together, so a changed id
usually needs its Kotlin sibling changed too. Names such as `ParcelDispatched`
and ids such as `shipping/...` are illustrative. In paths and commands below,
`<docs>` stands for the repository's `Documentation` folder.

## Setup

| | Chronicle Kotlin client | Arc for Kotlin |
|---|---|---|
| Java snippets | `<docs>/client-snippets-java/` | `<docs>/client-snippets-java/` |
| Validator compiles | Java and Kotlin snippets, plus page examples | Java and Kotlin snippets |
| Warnings | do not fail the build | `-Xlint:all -Werror`, with unused, serial, rawtypes, unchecked, deprecation and this-escape suppressed |
| No JVM | fails with `Unable to locate a Java Runtime`, which the site reports as blocked | exits 2 with `BLOCKED:`; never a pass |

You need JDK 17, Python 3 and the repository's `gradlew`. Run every command
from the repository root. Both validators compile the repository's own source,
not the published artifact, so a packaged API also needs a package check.

## Java idiom

Java uses the same artifacts as Kotlin, through Java-facing surfaces:

- **Chronicle:** the blocking client in `io.cratis.chronicle.java`, for
  example `BlockingChronicleClient.connect(ChronicleOptions.development())`,
  and its `BlockingEventStore`.
- **Arc:** an extension point is a `Blocking...` or `Async...` interface
  registered through its adapter. A command validator, for example, is a class
  implementing `BlockingCommandValidator` or `AsyncCommandValidator`, published
  as a `CommandValidator` bean through `BlockingCommandValidatorAdapter` or
  `AsyncCommandValidatorAdapter`. Command and query filters, identity details
  providers and command execution scopes follow the same pattern.

Never hand-translate a Kotlin `suspend` or coroutine call into Java; use the
Java surface the release ships.

## Snippet contract

Both repositories:

- **One fence:** each file holds exactly one fenced block, either `java` (a
  title is allowed: ```` ```java title="Main.java" ````) or a `text` fence
  containing `does not support this workflow yet`, which is skipped. Any other
  language, or a second fence, fails.
- **Ids:** `.md` and `.mdx` files with the same id fail as duplicates. Files
  under `legacy/` are compiled like any other.
- **Prose:** the validators ignore text outside the fence, but the site renders
  the whole file in the tab. Keep the file to the fence.

Chronicle Kotlin client:

- **Whole compilation unit:** each snippet becomes one Java file in one shared
  package. Write imports and complete type declarations; statements belong in
  a method of a small class, such as `class Main { void run() { ... } }`.
- **Names:** a snippet may declare at most one public top-level type, and the
  file is named after it. Two snippets that produce the same file name fail.
  All snippets share the package, so keep type names unique across snippets.
- **Concepts pages:** ids under `site-concepts/<page>/` are split into one file
  per top-level type in a package per page. Make those types public, because
  the client discovers only public artifact types. A page that declares a type
  twice fails.
- **Schema validation example:** the validator requires the
  `events/appending/schema-validation` snippet to show `SchemaValidation`,
  `result.getConstraintViolations()` and a `"path"`, and to never call
  `result.getErrors()`.

Arc for Kotlin:

- **Sibling parity:** every id under `client-snippets-java` needs a file with
  the same id under `client-snippets`, and the reverse. An unsupported-marker
  file counts as a sibling.
- **Isolation:** each snippet is wrapped separately, so type names may repeat
  across snippets.

## Snippet contexts

**Chronicle Kotlin client.** No context table: each Java snippet must compile
as written.

**Arc for Kotlin.** Every Java snippet needs an entry in
`JAVA_SNIPPET_CONTEXTS`. A missing entry, an entry for a file that no longer
exists, or an unknown kind or fixture fails.

- **`kind`:** `declaration` (default) for top-level declarations such as a
  command record or a validator; they become members of a generated wrapper
  interface, so they are implicitly public and static. `member` for class
  members such as a `@Bean` factory, a `@Test` or a static query method,
  emitted inside a generated host class.
- **`fixtures`:** shared domain fixtures whose types the snippet uses. Every
  fixture type is imported.
- **`hides`:** fixture types not to import, because the snippet declares that
  name itself.
- **`imports`:** framework imports the page leaves out.
- **`host`:** for `member` only, the field declarations of the generated host
  class that the fragment reads.
- **`prelude`:** supporting declarations no fixture supplies.
- **`prelude_from`:** the id of another Java snippet whose code becomes the
  prelude. Use it when the page shows the supporting declarations as a snippet
  of their own. It cannot be combined with `prelude`.

```python
"commands/dispatch-parcel": JavaSnippetContext(
    fixtures=("<fixture>",),
    imports=(JAVA_IMPORT_COMMAND,),
),
```

Run `python3 <docs>/validate-client-snippets.py --print <id>` to see the
source generated for a snippet id or fixture name.

## Gates

- **Chronicle Kotlin client:** `python3 <docs>/validate-client-snippets.py`
  compiles the Java and Kotlin snippets and the page examples in one Gradle
  run. Pass: exit 0 with `Kotlin Chronicle client snippets compiled
  successfully.` and `Documentation page snippets compiled successfully.` It
  counts page examples only, so confirm yourself that your snippet is not an
  unsupported marker.
- **Arc for Kotlin:** `python3 <docs>/validate-client-snippets.py`
  compiles both languages. Pass: exit 0 with `Compiled N Java Arc client
  snippet(s)` followed by each id and its kind. Exit 1 is a compile or contract
  failure.
  - `--self-test` plants a reference to a missing type in each language and
    fails unless compilation rejects it. Run it after changing contexts,
    fixtures or the validator.
  - `--dry-run` generates sources without compiling. It is never a pass.
- **Site check:** for Arc, the site's Java entry runs the compiler for both
  languages. When it reports blocked, no Arc Java or Kotlin snippet was
  compiled.

## Page examples

**Chronicle Kotlin client.** Every ```` ```java ```` fence on a `.md` page
outside the snippet folders needs a directive within the three lines above it.
The directive, not the fence title, controls compilation. A missing directive,
an unknown mode or an unknown need fails. `.mdx` pages are not scanned. Imports
from non-skipped Java fences are pooled, so a later fence can rely on imports
an earlier one showed.

- `<!-- validate: declarations -->`: one file, with at most one public
  top-level type.
- `<!-- validate: body needs=client,blockingStore -->`: statements, wrapped in
  a method that may throw. `needs` adds stand-ins: `client` (a
  `ChronicleClient`), `store` (an `EventStore`), `blockingStore` (a
  `BlockingEventStore`) and `employeeId` (a `String`).
- `<!-- validate: skip -->`: not compiled. Report the fence as unverified.

**Arc for Kotlin.** No check compiles page fences. The source-contract check
only confirms that allow-listed framework symbol names exist in source. Prefer
a client snippet or a sample extract for code that must compile.

## Package checks

1. Create a scratch Gradle project outside the repository. Copy the build
   setup from the SDK's Java getting-started page, including `mavenCentral()`.
2. Depend on the latest released version of the artifact the example uses:
   `io.cratis:chronicle`, `io.cratis:chronicle-spring-boot-starter` or
   `io.cratis:chronicle-testing` for Chronicle; `io.cratis:arc`,
   `io.cratis:arc-spring-boot-starter`, `io.cratis:arc-testing` or the Arc
   integration artifact the page names for Arc.
3. Paste the example unchanged and run `gradle compileJava`.

Done when it compiles against the published artifact. Delete the scratch
project afterwards.

## Not supported in this SDK

- **Validator self-test (Chronicle Kotlin client):** not supported. Break your
  new snippet once, confirm that the validator fails, then revert. Report the
  check as manual.
- **Page-example check (Arc for Kotlin):** not supported. Compile the fence in
  a scratch project as in Package checks, or move it into a client snippet.
- **Tutorial check (both):** not supported. Base a multi-step walkthrough on a
  maintained Java sample the repository builds, run it yourself and report the
  run as manual.
- **Unreferenced-snippet check (both):** not supported. Before you add or
  delete a snippet, search the shared pages for `snippet="<id>"`.
- **Sample-equality check (both):** not supported. Compare an extract with its
  sample by hand and report it as a one-time review.

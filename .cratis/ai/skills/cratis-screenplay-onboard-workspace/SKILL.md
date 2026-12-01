---
name: cratis-screenplay-onboard-workspace
description: Use when starting a Screenplay workspace, connecting its toolchain or MCP clients, exchanging model files with Studio, or migrating retired source forms. Not for editing declarations in an open workspace (use cratis-screenplay-edit-workspace) or approving a finished model (use cratis-screenplay-accept-model).
compatibility: Requires the Screenplay CLI (`screenplay`) or the Cratis CLI (`cratis`). An MCP client is optional.
---

# Onboard a Screenplay workspace

## Contents

- How a workspace works
- Choose the model root
- Default path: create the application root
- Choose MCP when
- Connect an MCP server
- Create the first document through MCP
- Migrate retired source forms
- Exchange a model with Studio
- Capability catalog

Names such as `Greenhouse` and `Watering` are illustrative.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

Workspace onboarding uses the same DSL and tools on every stack; the language reference covers embedding the compiler or a `.play` editor in your own code.

## How a workspace works

- **Folder compilation is the default.** Compiling a directory discovers every `.play` file beneath it as one application. Keep comparison copies and scratch files outside it. Put the application preamble in `application.play`; standalone slice documents restate their module and feature headers because directory names do not place declarations.
- **Choose explicit composition when membership or placement must be controlled.** Compile the entry `.play` file rather than the folder. It loads only files reached by quoted imports; an import inside a module or feature places its declarations there instead of requiring those headers in the imported file. Use the same entry point for compilation, testing and export.
- **`.play` files are the source of truth.** The MCP server also owns a reserved `.screenplay/` folder in the root. Commit `identities.json` (stable declaration identities across renames and moves), `notes.json` (model notes) and `release-baseline.json` (admitted event contracts). `pending.json` and staging or backup files exist only around an interrupted write. Keep them until recovery is verified. Never hand-edit or delete this folder: a malformed or conflicting state file is an error and is never regenerated from names.
- **`screenplay.json` in the root** declares the gate for standalone model checking (`screenplay <path>`) and bundled `cratis screenplay validate`, not standalone `test` or `export`. See `cratis-screenplay-accept-model`.
- **Two compiler distributions.** The standalone `screenplay` tool authors, tests and serves MCP. Verify delivery with the Cratis CLI's bundled compiler as well. `cratis render` plans and publishes an application for delivery; `cratis run` instead starts a local Stage sandbox to try a model without rendering an application.
- **Paths must be physical.** A root that is a symbolic link, or has one in its ancestors, is refused. On macOS `/tmp` is a link, so use a real folder; `pwd -P` prints the physical path.

## Choose the model root

Reuse an existing root rather than starting a second application. Take the first that applies:

1. `mcpServers.screenplay.root` in `.cratis/ai.json`, a project-relative path.
2. A folder holding `.screenplay/identities.json` or `.screenplay/pending.json`. Existing identity state keeps its root.
3. The common folder of the project's existing `.play` files, for example `.cratis/screenplay` when it holds them.
4. For a new model, a `Screenplay` folder at the project root. Both MCP servers pick this folder too. Never pick an ordinary code `src` folder.

Done when exactly one root is named and no other `.play` files sit beneath it unintentionally.

## Default path: create the application root

Use this when the root has no `.play` files. If it already has some, the application exists. Skip to the next task (`cratis-screenplay-declare-slice` for new behaviour).

1. Run `screenplay version`. If the command is missing, install it with `dotnet tool install --global Cratis.Screenplay.Tool`, which needs a .NET SDK compatible with the tool and the global .NET tool folder on `PATH`. Without .NET, use the Docker image or the Cratis CLI (see Connect an MCP server).
2. Create `<root>/application.play` with this content:

   ```play
   reaction batches atomic
   command reads protected
   ```

   `reaction batches atomic` makes each reaction's production batch succeed or fail as a whole, so a rejected later item cannot leave an accepted prefix. `command reads protected` lets commands read read models while they are handled. Without it, those reads are refused when the model binds. Declare each line once, in the root document only. Imported documents inherit both settings. Never add or change these lines in an existing application while onboarding, because they change the runtime meaning of every reaction and command read. That change needs the owner's decision.
3. Run `screenplay <root>`. Expect `1 file(s) compiled - 0 error(s), 0 warning(s)` and exit `0`. Exit `1` means model defects: read the diagnostics. Exit `2` means the check could not run, for example because a path, argument or scope is invalid.
4. Run `screenplay test <root>`. With no specifications yet, expect `passed: 0 discovered` and exit `0`. Exit `3` means the model did not bind (or execution was unsupported): read the diagnostics before going on. This only proves that the workspace loads. It says nothing about business behaviour.

   Without the .NET tool, run the same checks through Docker: `docker run --rm -v "<absolute root>:/work:ro" cratis/screenplay /work`, and `... cratis/screenplay test /work`.
5. Commit `application.play`. Next, declare the first slice from the agreed timeline (`cratis-screenplay-declare-slice`).

If systems reference extensions, run `screenplay restore <root>` before standalone validation, tests or export. Those commands reject unpinned or unrestored contracts.

## Choose MCP when

- an assistant should propose changes that a person reviews byte for byte before anything is written, or
- declaration identities must survive renames and moves, which only the server's `.screenplay/identities.json` tracks.

Of the MCP tool calls, only `apply` and `recover-workspace` write files. Require explicit client approval for either; server startup has separate filesystem effects.

## Connect an MCP server

The server is the `screenplay` program speaking MCP over stdio. Choose one launch:

- **Native:** command `screenplay`, arguments `mcp` and the absolute model root.
- **Cratis CLI:** command `cratis`, arguments `screenplay`, `mcp` and the absolute root. This uses the CLI's bundled compiler, so no second tool is needed. Use `--project-root <dir>` or `--project-root-env <variable>` to resolve the root as described in Choose the model root.
- **Docker:** `docker run -i --rm -v "<absolute host root>:/model" cratis/screenplay mcp /model`. Run `docker pull cratis/screenplay` first so the first start does not time out. On Linux add `--user "$(id -u):$(id -g)"` before the image so that applied files stay writable. Docker silently creates a missing host folder, which shows up as an empty model, so check the host path first.
- **Project registration:** `cratis ai install` registers the server when the selected profiles include `cratis/screenplay`. In Pi, call `cratis_enable_mcp` with `server: "screenplay"` to make tools available from the next step. Set `mcpServers.screenplay.eager: true` in `.cratis/ai.json` only to register them at session start.
- **Desktop apps:** `cratis screenplay desktop install --clients claude,chatgpt`. Always pass `--clients` when running noninteractively; only an interactive terminal may omit it to pick detected hosts. For ChatGPT, pass `--model-root <existing folder>`. For Claude, name the folder in the conversation. Finish host-owned removal in each host's own UI.

A missing physical workspace folder whose parent exists is created on the first approved write. Standalone `--create-root <dir>` instead creates it at startup. Standalone startup with an existing root configures the editor resolver for that root and can update `screenplay.lock` and the extension cache when `SCREENPLAY_EXTENSION_SOURCE` names a package directory and the model references extensions. Do not assume that a later `open-workspace` restores extensions; restore explicitly if needed.

Without a startup root, the server binds one at `open-workspace`:

1. the `path` argument, if given;
2. otherwise, if the client offers exactly one root, the model folder found in that project, keeping any existing `.screenplay` state root (with several client roots, `path` is required);
3. otherwise, with no client roots, the working folder if it holds `.play` files or `.screenplay`, otherwise `Documents/Screenplay` in the home folder.

Verify the connection by listing the server's tools. Then ask the assistant to confirm the bound root (`/model` under Docker).

## Create the first document through MCP

1. Call `open-workspace`. For a new model, pass `applicationName: "Greenhouse"`. The default name is the persisted name, or else the root folder's name, so a `Screenplay` root would be named `Screenplay`. Passing a name that differs from a persisted one is refused with `IdentityStateConflict`. Keep `revision` and `catalogRevision`. Check `readiness.state`:
   - `empty`: a valid start.
   - `authored`: an application already exists. Do not initialize another one.
   - `invalid`: fix the existing source first.

   If `rootBindingConflict` is reported, or `workspace-state` shows `recovery.pending`, resolve that before editing.
2. Call `propose-source`, substituting the revisions returned by `open-workspace`. For other document operations or review selectors, use the [workspace request catalog](references/workspace-mcp.md).

   ```json
   {
     "expectedRevision": "<revision>",
     "expectedCatalogRevision": "<catalogRevision>",
     "formatting": "PreserveExactSource",
     "documents": [{"operation":"create-document","stableKey":"application","path":"application.play","source":"reaction batches atomic\ncommand reads protected\n"}]
   }
   ```

   Proceed only on a successful proposal. `SourceParseFailed` returns located diagnostics and no proposal.
3. With the returned `proposalId`, page `read-proposal` with `view: "changes"`. For each changed document with an `afterPath`, call it with `view: "after"` and that `documentId`. Follow `result.content.nextOffset`, decode each `result.content.bytesBase64` chunk, and concatenate the decoded bytes in order. Review those bytes and the `diagnostics` and `executable-diagnostics` views. With read-only access, return the proposal and stop.
4. Only with the owner's explicit approval of the reviewed change, call `apply` with `proposalId`, `expectedRevision` and `expectedCatalogRevision` from the original base. A stale revision means reopen and propose again; never substitute fresh revisions into an old proposal.
5. Reopen, then call `read-workspace` with the reopened `revision` as `expectedRevision`. The document inventory lists `application.play`; `screenplay <root>` compiles it. Put each later declaration in one owning document, such as `Watering/scheduling.play`, restating its module and feature headers for folder compilation.

Opening another root, or reopening the same one, discards outstanding proposals. Re-read revisions before proposing again.

## Migrate retired source forms

Use this when a diagnostic names `screenplay migrate`, including `PLAY0890`–`PLAY0896` and `PLAY0026` on a template `toolbar` slot containing a toolbar or buttons. Migrate the whole physical model folder when forms cross files.

1. Start from a clean tree. Run `screenplay migrate <physical-model-root> --from <source-major> --dry-run --report <file>`. Take the migration arguments from the diagnostic; include its `--to` if supplied. Review per-file changes, decisions and remaining diagnostics in the report. Dry run leaves `.play` files untouched but writes the requested report.
2. Once the preview is understood and the owner agrees to the write, rerun without `--dry-run`:
   - exit `0`: every file migrated and compiles;
   - exit `2`: some items need review (every possible change is written). Resolve each item with the owner, because exit `2` is not completion;
   - exit `1`: the migration could not run (invalid argument, no `.play` files, no step chain between the versions, or a file that could not be rewritten). A failed write stops there and names the files already written; restore them from the clean tree before retrying.
3. Review the diff. Check and test the model using its usual entry point, with `--warnaserror` on the model check. Keep the migration separate from the requested edit.

For an isolated saved file, VS Code **Screenplay: Migrate document** asks for the source major, replaces the editor text and reports changes and review items in **Screenplay migration** output. Review the edit before saving. Use the CLI for cross-file changes.

## Exchange a model with Studio

- **Import:** In an open board choose Screenplay file, folder or ZIP. Check the preview's diagnostics and omissions before **Accept & Import**. Check the imported slices and any reported sketch, mockup, image or issue-link losses. Cancel rather than treating a lossy preview as a round trip.
- **Export:** Choose Screenplay folder for a repository or to carry sketches, mockups, images and issue links. Extract the ZIP intact, read export warnings, and compile the exported model; re-import into an empty project and compare when continuity matters.
- **Git sync:** Choose a dedicated branch/folder destination; Studio commits the board's files there, replacing whatever the folder holds. Studio never overwrites a repository change it has not seen: when the folder changed since its last commit, it stops committing and lists **Files that differ**. Then import the repository's version through import preview, or confirm committing the board's version on top (the repository's change stays in history). Enable the import offer if repository edits should come back. Reconcile elsewhere first if both changes must survive. **Stop syncing** (after confirmation) only stops future commits; nothing already committed is removed.

## Capability catalog

Toolchain and hosting:

- `screenplay version` (or `--version`), `screenplay help`: identify the installed compiler; show usage.
- `dotnet tool install --global Cratis.Screenplay.Tool` / `dotnet tool update --global Cratis.Screenplay.Tool`: install or update the standalone tool (needs the latest .NET SDK).
- `cratis/screenplay` Docker image: the same program without a local .NET.
- Compiler as a library and browser editor support: embed the compiler in your own tool, or host a `.play` editor in a web page (SDK-specific; see the language reference).
- `cratis version`: the Cratis CLI's bundled compiler version.
- `cratis screenplay validate [<path>]`: check with the CLI's bundled compiler before Stage delivery; exit `0` valid, `1` invalid input or scope, `5` validation failed. Options belong to `cratis-screenplay-accept-model`.
- `code --install-extension cratis.screenplay`: VS Code board and diagnostics beside the source.
- VS Code User settings `screenplay.repairs.enabled`, `.executable`, `.arguments`, `.modelRoot`: opt into typed repairs, choose the approved bridge executable and launch arguments, and bind one physical root. Workspace-level overrides are refused.
- `screenplay <path>`: compile and gate the model. Gate options belong to `cratis-screenplay-accept-model`.
- `screenplay test <path>`: run model specifications in process.
- `screenplay restore <folder>`: pin referenced extensions in `screenplay.lock` and restore their contracts.
- `screenplay migrate <path> --from <source-major>`: rewrite retired source forms forward.
- `screenplay contract`: print the language and tool contract, for tooling.
- See [command selection and flags](references/cli.md) for CLI options, desktop verbs and delivery commands.

Server launch and registration:

- `screenplay mcp <root>` / `screenplay mcp --create-root <dir>` / `screenplay mcp`: fixed root, root created at startup, or dynamic binding.
- `cratis screenplay mcp [<path>] | --project-root <dir> | --project-root-env <variable>`: the server hosted by the CLI. With no argument and `.cratis/ai.json` present, it uses the configured root.
- `cratis ai install`: project-local registration when the Screenplay profile is selected.
- `mcpServers.screenplay.enabled: false`: opt out in `.cratis/ai.json`.
- `mcpServers.screenplay.root`: override discovery with an existing project-relative directory without `..` or symlinks.
- `mcpServers.screenplay.eager: true`: register Pi tools at session start instead of on demand.
- `cratis screenplay desktop install`: prepare integration for selected desktop apps; complete setup in the host.
- `cratis screenplay desktop update`: refresh the owned desktop integration.
- `cratis screenplay desktop status`: inspect local registration and available updates, not whether a host enabled the integration.
- `cratis screenplay desktop uninstall`: remove the CLI-owned integration; remove the host-owned plugin or extension in the app.

MCP tools used while onboarding:

- `open-workspace`: bind a disk root or open a portable snapshot; use returned revisions for later operations.
- `syntax-schema`: discover the language contract before writing typed edits.
- `workspace-state`: inspect identities, notes, baselines and interrupted writes; page exact identity state when needed.
- `propose-source`: propose whole-document creates, replacements, moves, key changes or removals.
- `read-proposal`: review paged changes, exact before/after bytes, diagnostics and identity or contract consequences.
- `discard-proposal`: drop a reviewed but unwanted plan without writing.
- `apply`: write an approved proposal against its original base.
- `read-workspace`: page workspace inventory, diagnostics, identities or portable contracts.
- `recover-workspace`: roll back the reported interrupted operation with explicit approval.
- `export-workspace`: page a portable snapshot for transfer or backup; identity continuity on disk does not depend on exporting.
- `migrate`: preview the migration report and request one document's migrated source without writing.
- `recommend-layout`: ask for layout advice as the model grows.
- `expand-layout`: propose a canonical single, module, feature or slice layout (`cratis-screenplay-edit-workspace`).
- Every other MCP tool (reading, typed edits, renames, specifications, the `visualize-model` board): `cratis-screenplay-edit-workspace`.

Application-root directives (declare each once, in the root document only; a repeat or a non-root placement is an error):

- `reaction batches atomic`: make each reaction production batch all-or-nothing.
- `command reads protected`: admit protected read-model reads in commands. Do not change either execution mode on an existing application without owner agreement.
- `time zone "<id>"`: set a fixed application zone for calendar operands such as `today`.
- `time zone configurable default "<id>"`: let the deployment select the application zone when it must vary.

File directives:

- `domain <Qualified.Name>`: group a file under a business domain; optional, first, and at most once per file.
- `import "<path-or-glob>"`: compose documents when using a file entry point; place it in the intended module or feature to place the imported declarations there.
- `import <Qualified.Contract>`: name an external contract, not a file.
- `import <Qualified.Event> from "<origin>"`: record a public event contract's origin in source. This form does not bind for execution (`PLAY0268`).

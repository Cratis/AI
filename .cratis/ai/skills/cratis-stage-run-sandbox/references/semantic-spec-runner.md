# Run the model's specifications with the standalone runner

The Stage specification runner is a container job, not a sandbox: it compiles the `.play` sources, executes the
model's specifications with the engine you choose, writes one report and exits. It needs no session and no event
store, so use it in CI or whenever no sandbox is running. Inside a running session, the specification run
endpoint gives the same report.

Mount one application's model read-only and a new writable folder for the report. Arguments after the image name
replace its default command, so pass `--engine semantic`, `--model` and `--output` together. This command is for specifications that do not need a code body:

```sh
docker run --rm --pull=always -v /absolute/path/to/model:/model:ro -v /absolute/path/to/new-results:/output \
  cratis/stage-specrunner:latest --engine semantic --model /model --output /output/results.json
```

## Arguments

- `--engine semantic` - run executable specifications and write `stage-spec-run/1`. Pass it explicitly.
- `--engine structural` - the default when `--engine` is omitted, including the image's default command; deprecated and scheduled for removal in the next major version. It checks model consistency, not behaviour, and writes the legacy GUID-keyed report; use it only for an existing structural-results consumer. `--slice <guid>` and `--spec <guid>` filter this engine only.
- `--model <file-or-folder>` - one `.play` file, or a folder searched recursively and compiled as one application.
  A single file does not load its siblings.
- `--output <file>` - where the report is written.
- `--application <name>` - the application name; defaults to the input folder or file name. Pass the accepted
  name when the folder is named differently, because the name changes semantic identities.
- `--specification <semantic-id>` - run one specification.
- `--scope <semantic-id>[,<semantic-id>...]` - run the specifications under application, module, feature, slice or
  specification identities; repeatable.
- `--allow-refused-specifications true` - load a model whose specifications the engine refuses. By default any
  refused specification exits `1` with its diagnostics on stderr; with this flag a `--scope` that selects only
  admitted specifications runs, and one that reaches a refused specification still exits `1`.
- `--catalog <file>` - an authoritative semantic identity catalog, when the accepted model uses one; a missing or
  invalid catalog exits `1`.

## Specifications that reach code bodies

Use the specification endpoint of a Stage session with its body worker configured. The stock standalone image has only the .NET runtime and ships no worker. Flags do not install one. For standalone execution, provision the matching Stage worker and its dependencies (use a compatible .NET SDK to publish it if not already packaged), a `dotnet` host and runtime that can launch it, and a writable cache. The published worker compiles against embedded reference packs; installing an SDK in the runtime image is not a substitute for providing the worker. Without a worker configured, a specification that reaches a supported code body reports `Unsupported`.

- `--body-worker-path <file>` - point to the provisioned worker assembly in the runner's filesystem; required when passing other worker-process options.
- `--body-worker-dotnet <file>` - choose the .NET host used to launch the worker if it is not on the runner's path.
- `--body-worker-cache <folder>` - choose writable storage for temporary files and compiled units.
- `--body-worker-timeout-ms <ms>` - bound worker startup and each evaluation.
- `--body-worker-compile-timeout-ms <ms>` - separately bound worker startup and compilation for the compile role.
- `--body-worker-heap-limit-mb <MiB>` - cap the execution worker's managed heap, not total memory.
- `--body-worker-working-set-limit-mb <MiB>` - bound the execution worker's working set via the watchdog.
- `--body-worker-max-response-bytes <bytes>` - bound each worker response line.
- `--body-worker-max-stderr-bytes <bytes>` - bound captured worker stderr.
- `--body-worker-profile-version <profile>` - select the body compiler target for scaffold profile `3` or `4` when matching a scaffold.

## One-call check with `cratis run --verify`

`cratis run --verify` compiles the model, checks Cratis target admission, starts a disposable Stage, runs the specs,
optionally calls one command (`--verify-command <NAME>`, `--verify-args <JSON>`) and one query
(`--verify-query <NAME>`, `--verify-params <JSON>`), stops the sandbox and writes one report; use `-o json`.
It is not allowed with `--detach` or `--engine eventmodel`; `--timeout` bounds it (default 300 seconds).

It exits `5` when Stage cannot run one of the model's specifications, even if everything else is ready. The same model
can still start with `cratis run --detach`, so use that to try commands and screens, and report the refused
specifications as not run. Prove those with `screenplay specs`.

## Reading the result

- Exit `0` means a completed report, not a pass. Exit `1` covers invalid model/catalog input, selected specification refusal, report I/O errors and worker option errors during semantic execution (such as a missing worker path or invalid limit). Exit `2` covers top-level argument errors such as missing `--model`/`--output`, an invalid profile, an unknown engine or invalid semantic selection syntax. Use a new report path and never use a report from a non-zero exit.
- Check `schemaVersion` is `stage-spec-run/1`, and match `applicationId`, `semanticRevision` and each
  `results[].specificationId` to the intended model and selection.
- Count `results[].outcome` and report `Passed`, `Failed`, `Unsupported` and `Cancelled` separately, including
  zeros. A failure lists its `failures`; an unsupported record names its `unsupported` capability, construct and
  details. A case table yields one result per case, named `<Spec>_<Case>`, with the effective fixtures in the
  failure text.
- A missing report, an unknown outcome, a missing selected specification or any non-passing outcome cannot
  establish a green run.

## Making a run identifiable

To make the evidence reproducible, pull the image and resolve its digest with
`docker image inspect --format '{{index .RepoDigests 0}} {{.Os}}/{{.Architecture}}' cratis/stage-specrunner:latest`,
then run that `cratis/stage-specrunner@sha256:…` reference (with `--platform` on a multi-architecture host)
instead of the tag, and record it with `semanticRevision`, the scope and the outcomes.

Report these results separately from Screenplay acceptance (`cratis-screenplay-accept-model`) and from rendered
application tests (`cratis-stage-render-slice`, profile `cratis/stage`). A semantic pass is evidence about the model; it does not prove
generated code.

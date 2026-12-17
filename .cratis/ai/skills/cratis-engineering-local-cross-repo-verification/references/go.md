<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Go modules

## Contents

- How the substitution works
- Prerequisites
- Module map
- Default path
- Replace in a disposable copy
- Kernel image boundary
- Capability catalog
- Not supported in this SDK

## How the substitution works

The helper has no Go commands. Go resolves modules from source directories and module proxies,
not from a folder feed, so there is nothing to pack, stamp or overlay. Instead, a Go workspace
file kept outside both repositories substitutes the producer's module directory for the version
the consumer pins, without editing a tracked file. Every directory the workspace `use`s becomes
a main module, and minimal version selection picks every other dependency across all of them.

The proof is the consumer against the producer's source on disk, not against the module archive
a release publishes. The producer commit takes the place of the stamp: record it with the result.
Directory paths such as `/abs/scratch` are placeholders; module paths, variables and commands are
the real ones. `$local` is the helper path from the skill's Prepare step.

## Prerequisites

- The Go toolchain the consumer's CI uses. Run with `GOTOOLCHAIN=local`, as Cratis CI does, so
  the go command never switches to another toolchain mid-proof.
- An empty `GOFLAGS`: workspace mode rejects `-mod=mod`.
- A scratch directory outside both repositories. The Arc.Go and Chronicle.Go module checks
  reject a committed `go.work`. Chronicle.Go's check also rejects any `go.work` or `go.work.sum` that Git can see,
  and a `go.work` at the repository root even though `.gitignore` lists it.
- The consumer's CI workflow: the module directory each job runs in, its commands, and which
  steps start `go` with `GOWORK=off` themselves.
- Docker, for the kernel image boundary only.

## Module map

Cratis Go repositories hold several modules. `./...` never crosses into a nested module, and
`use` of a repository root adds only the root module, so name every module root the chain needs.

| Repository | Module directory → module path | Requires |
|---|---|---|
| Fundamentals.Go | `.` → `github.com/cratis/fundamentals.go` | — |
| Chronicle.Go | `.` → `github.com/cratis/chronicle.go` | fundamentals.go |
| Arc.Go | `.` → `github.com/cratis/arc.go` | fundamentals.go |
| Arc.Go | `integrations/chronicle` → `github.com/cratis/arc.go/integrations/chronicle` | arc.go, chronicle.go, fundamentals.go |
| Arc.Go | `integrations/mongodb` → `github.com/cratis/arc.go/integrations/mongodb` | arc.go, fundamentals.go |

Each repository also has an unpublished `recipes` module, and Chronicle.Go and Arc.Go a `tools`
module. Add one only when it is the consumer under test, because every module in the workspace
joins version selection.

The chain, upstream first, is fundamentals.go → chronicle.go → Arc.Go's `integrations/chronicle`.
Arc.Go's root module does not require chronicle.go, so a Chronicle.Go change reaches Arc.Go only
through `integrations/chronicle`. No other Cratis repository consumes these modules. The helper's
`closure` and `plan` do not know them: order producers by hand from this map.

## Default path

The example proves an unreleased Chronicle.Go fix in Arc.Go's Chronicle integration.

```bash
producer=/abs/Chronicle.Go
consumer=/abs/Arc.Go/integrations/chronicle   # the consumer module directory
scratch=/abs/scratch/go-verify
```

1. **Reproduce.** In `"$consumer"`, run the regression test with released pins:
   `GOWORK=off GOTOOLCHAIN=local go test -count=1 -run 'TestName' ./path/to/package`. Done when
   it fails for the reported reason.
2. **Producer.** Run the producer's CI build and specs for each changed module with
   `GOWORK=off`, then commit the change, because uncommitted and untracked files would take part
   in the proof but never in a release. Done when `git -C "$producer" status --porcelain` prints
   nothing; record `git -C "$producer" rev-parse HEAD`.
3. **Workspace.**

   ```bash
   mkdir -p "$scratch"
   cd "$scratch"
   go work init "$consumer" "$producer"
   export GOWORK="$scratch/go.work" GOTOOLCHAIN=local GOFLAGS=
   ```

   Absolute arguments become absolute `use` lines. Add each further changed upstream module with
   `go work use /abs/Fundamentals.Go`; the order of `use` lines does not matter. Done when
   `go env GOWORK` prints the scratch file.
4. **Verify resolution.** From `"$consumer"`, for every substituted module:

   ```bash
   go list -m -f '{{.Dir}} {{.Main}}' github.com/cratis/chronicle.go
   ```

   Done when it prints the producer directory and `true`. A module cache path and `false` means
   the module is not in the workspace or `GOWORK` is not exported in this shell.
5. **Prove.** In the same shell, rerun the regression test, then the consumer module's CI steps
   (such as `go build ./...`, `go vet ./...`, `go test -count=1 ./...` and the race run). Done
   when all pass. A step that starts `go` with `GOWORK=off` (module boundary scripts, generators,
   example tests that build a binary) resolves the released pin, so its result is not proof:
   take it from the final gate, or use a replace when it must see the producer.
6. **Restore.**

   ```bash
   unset GOWORK
   rm -f -- "$scratch/go.work" "$scratch/go.work.sum"
   rmdir "$scratch"
   ```

   Then inspect each repository root `$repo` on both sides:

   ```bash
   git -C "$repo" ls-files --cached --others --exclude-standard | grep -E '(^|/)go\.work(\.sum)?$'
   test ! -e "$repo/go.work"
   git -C "$repo" diff --exit-code -- '*go.mod' '*go.sum'
   bash "$local" check "$repo"
   ```

   Done when `grep` prints nothing, `test` succeeds, the diff is empty and `check` reports
   `0 leaks`. `check` cannot see workspaces or `replace`; the other three commands can.
7. **Ship.** Release upstream first through each producer's normal workflow: fundamentals.go,
   then chronicle.go once it requires the released fundamentals.go, then the Arc.Go modules. In
   each consumer module, run `go get github.com/cratis/chronicle.go@vX.Y.Z` with the released
   tag and `go mod tidy`, then every CI gate with `GOWORK=off GOTOOLCHAIN=local`, including the
   module policy scripts and `go mod tidy -diff`. Done when they pass with released pins only.

Never run `go work sync`, `go get` or `go mod tidy` during steps 3 to 5: they write `go.mod` and
`go.sum` of the modules in the workspace, and `go work sync` writes every `use`d module's.

## Replace in a disposable copy

Choose this only when a check that must see the producer starts `go` with `GOWORK=off`, because
a `replace` in `go.mod` applies with or without a workspace. Cratis module checks reject
`replace`, so run those in the final gate instead.

```bash
copy=/abs/scratch/arc-copy
git -C /abs/Arc.Go worktree add --detach "$copy"
cd "$copy/integrations/chronicle"
go mod edit -replace=github.com/cratis/chronicle.go=/abs/Chronicle.Go
go list -m -f '{{.Version}} => {{with .Replace}}{{.Dir}}{{end}}' github.com/cratis/chronicle.go
```

The copy holds only the consumer's committed state, so commit the regression test first. Done
when `go list` prints the pinned version, `=>` and the producer directory; then run the check
with `GOWORK=off`. Afterwards run
`git -C "$copy" restore -- integrations/chronicle/go.mod integrations/chronicle/go.sum` and
`git -C /abs/Arc.Go worktree remove "$copy"`. Without `--force`, removal refuses a copy with
other edits: inspect them instead of forcing. `go mod edit -dropreplace=MODULE` removes a single
replacement when the copy should stay.

## Kernel image boundary

Use this when a Chronicle kernel change must reach a Go repository's kernel integration tests.
The kernel is a .NET producer, so the helper's stamp names the image:

```bash
stamp=$(bash "$local" stamp /abs/Chronicle)
```

1. Build `cratis/chronicle:$stamp-development` for the daemon's architecture, as
   [Docker images](docker-images.md) describes. Use this development image with embedded
   MongoDB: both repositories' CI does, and Chronicle.Go's storage assertions run `mongosh`
   inside the kernel container. Done when `docker image inspect` finds the tag.
2. Start it on loopback only, because development images accept well-known credentials:

   ```bash
   docker run -d --rm --name chronicle-go -p 127.0.0.1:35000:35000 "cratis/chronicle:$stamp-development"
   ```

   If the port is taken, choose another host port and change the connection string; never stop
   a kernel you did not start.
3. Chronicle.Go only: from its root, `bash scripts/configure-compliance-integration.sh chronicle-go`
   installs a disposable encryption certificate and restarts the container. Compliance tests fail
   without it. Run it once per container; a second run fails its own guard.
4. Wait for health, then confirm the running image:

   ```bash
   for attempt in $(seq 90); do curl -skf https://localhost:35000/health >/dev/null && break; sleep 2; done
   docker inspect --type container --format '{{.Config.Image}}' chronicle-go
   ```

   Done when `curl -skf https://localhost:35000/health` exits `0` and the inspect prints the
   stamped tag.
5. Run the integration tests the consumer's CI runs:

   ```bash
   # Chronicle.Go, from the repository root
   CHRONICLE_INTEGRATION_CONNECTION_STRING=chronicle://localhost:35000 \
   CHRONICLE_INTEGRATION_CONTAINER=chronicle-go \
     go test -tags=integration -count=1 -timeout=10m ./internal/integration ./chronicletest/...

   # Arc.Go, from integrations/chronicle
   CHRONICLE_INTEGRATION_CONNECTION_STRING=chronicle://localhost:35000 \
   CHRONICLE_INTEGRATION_IMAGE="cratis/chronicle:$stamp-development" \
   CHRONICLE_INTEGRATION_IMAGE_DIGEST="$(docker inspect --type container --format '{{.Image}}' chronicle-go)" \
     go test -tags=integration -count=1 -timeout=2m ./internal/integration ./examples/taskboard
   ```

   A missing endpoint, or Chronicle.Go's missing container variable, fails these tests rather
   than skipping them. Arc.Go's test log prints `CHRONICLE_INTEGRATION_IMAGE` and the digest; the
   digest identifies the image actually used. Use `GOWORK=off`
   for a kernel-only change, or keep the workspace exported when a Go module change is under test
   too. Done when the tests that failed with the released kernel pass.
6. `docker stop chronicle-go` removes the container, because it ran with `--rm`. Review
   `bash "$local" clean --stamp "$stamp"`, then repeat it with `--apply` to remove the image tag.

After the kernel ships, the consumer moves its CI kernel image to the released tag. That is a
workflow change under the `github-actions` rule.

## Capability catalog

**Go workspace and resolution**

- `go work init DIR...`: creates `go.work` in the current directory; absolute directories become
  absolute `use` lines. Run it in scratch only.
- `go work use DIR`: adds one more module directory, such as an upstream producer or a nested
  module.
- `go work use -r DIR`: adds every module under `DIR`, including `tools` and `recipes`; only when
  all of them are under test.
- `GOWORK=FILE`: selects that workspace for every go command in the shell. Without it, go looks
  for `go.work` only in the current directory and its parents, so a scratch workspace stays
  inactive.
- `GOWORK=off`: disables workspace mode. Cratis CI runs this way, and so do the reproduction and
  the final gate.
- `go env GOWORK`: prints the active workspace file, `off`, or nothing.
- `go list -m -f '{{.Dir}} {{.Main}}' MODULE`: where a module resolves; the producer directory
  and `true` when the workspace substitutes it.
- `go mod edit -replace=MODULE=DIR` and `-dropreplace=MODULE`: the off-path substitution in a
  disposable copy, and its removal.
- `go list -m -f '{{.Version}} => {{with .Replace}}{{.Dir}}{{end}}' MODULE`: confirms a
  replacement.
- `GOTOOLCHAIN=local`: keeps the installed toolchain, as CI does.
- `-count=1` on `go test`: bypasses the test cache, as CI does.
- `go get MODULE@vX.Y.Z`, then `go mod tidy`: the released pin update after shipping; never during
  the proof.

**Helper commands that still apply**

- `stamp PRODUCER`: names a local kernel image.
- `check REPO [--staged]`: finds stamps and the feed path in changed and untracked files; blind
  to `go.work` and `replace`.
- `clean --stamp STAMP [--apply]`: lists, then removes, that stamp's image tags.

**Kernel integration tests**

- `-tags=integration`: selects the kernel integration tests in both repositories.
- `CHRONICLE_INTEGRATION_CONNECTION_STRING`: the kernel endpoint, required by both.
- `CHRONICLE_INTEGRATION_CONTAINER`: Chronicle.Go; the kernel container name or ID, required by
  its storage assertions.
- `CHRONICLE_INTEGRATION_IMAGE` and `CHRONICLE_INTEGRATION_IMAGE_DIGEST`: Arc.Go; recorded in the
  test log only.

## Not supported in this SDK

- `closure`, `plan`, `--map` and `CRATIS_LOCAL_MAP`: the dependency map has no Go rows. Order
  producers by hand from the module map.
- `stamp` for modules, `pack-nuget`, `pack-npm` and `verify-pack`: no local module artifact
  exists. Use the workspace and record the producer commit.
- Proving the published module archive: a workspace reads the directory. A clean, committed
  producer removes the main difference; a defect in what the archive contains can only be proven
  after the producer's release.
- `use-nuget`, `use-npm`, `--pin-transitive`, `--private-cache` and `--composition`: use the
  workspace. For mixed producer states, `use` each producer worktree checked out at the state
  you want.
- `stamp --train` and train overlays: `use` each producer worktree checked out at the train
  state.
- `verify-assets`: use `go list -m` as in step 4.
- `restore`: unset `GOWORK` and delete the scratch workspace as in step 6.
- `list`, `finish`, `--task`, `CRATIS_LOCAL_TASK` and `clean --expired`: Go substitutions leave
  no records. Remove only task-owned scratch directories and worktrees.
- Regenerating Chronicle.Go contracts from an unpushed kernel change: the generator fetches only
  pinned upstream inputs. Prove the current Go contracts against the local kernel image, and
  regenerate in the producer's normal workflow after the kernel release.

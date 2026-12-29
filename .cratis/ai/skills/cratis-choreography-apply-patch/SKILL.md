---
name: cratis-choreography-apply-patch
description: Use when a service hosting a Cratis Choreography silo must change stored data once per store when a release starts (rename a stored field, backfill a value, move records to a new shape), including choosing patch storage, setting the host version and getting a rolling upgrade right. Not for changing Chronicle events (cratis-chronicle-evolve-event), relational migrations your tooling owns (cratis-arc-migrate-relational-schema), work that must run on every start, or choosing between building blocks (cratis-choreography-choose-building-block).
---

# Patch a store when a release starts

## Contents

- What a patch is
- Default path
- Rules that keep patching correct
- Rolling upgrades
- Capability catalog
- Verify

Choreography is C#-only. Read `references/<language>.md` for the project's SDK (`.csproj` → csharp); only the languages the project uses are installed.

## What a patch is

A patch is a class that implements the patch contract: the version of the release that introduced the change, a name that defaults to the type name, and an `Up` that makes the change. When a silo with patching enabled becomes active, it asks one cluster-wide patch manager grain to apply the patches newer than the store's patched version, oldest first, recording each one after its `Up` completes. A patch is found by scanning loaded assemblies; nothing is registered, and the container supplies its constructor dependencies.

The store keeps two versions. The **patched version** is the newest patch applied; a patch whose version is not newer is never applied, even without a record of its own. The **host version** is the newest host that patched the store; an older host applies nothing.

## Default path

1. **Write the patch** with the version of the release that brings it, and an `Up` that checks before it changes anything, so a second run does no harm.
2. **Turn patching on** in the co-hosted silo options, or on the silo builder when you configure Orleans yourself.
3. **Register patch storage** in the same database family as the jobs storage, shared by every silo of the store: MongoDB or SQL. In-memory storage is for tests and local runs only, and a restart forgets every record.
4. **Set the host version** explicitly when the entry assembly does not carry the version you ship.
5. **Start the host** and read the log: one `Applying patch` and one `Successfully applied patch` line per patch, then nothing on the next start.

## Rules that keep patching correct

- **`Up` must be safe to run more than once.** The record is written after `Up` completes, so an interrupted or failed patch runs again.
- **Never rename a patch class without pinning its name.** The record is keyed by name; a new name is a new patch and runs again.
- **Keep a patch short.** A patch that throws stops the host from starting, and a slow one delays every start; start a job from the patch for a long backfill.
- **One patch store per Choreography store.** Two clusters that share a store but record patches in different places each believe nothing ran.
- **Patching needs patch storage and the Choreography serializers on the silo.** Starting without patch storage throws when the silo starts, on purpose.
- **Set the response timeout and the patching wait above your longest patch.** A timeout raised by the patch itself fails the start at once; Orleans' own timeouts are retried.

## Rolling upgrades

During a rolling upgrade old and new silos share one store. The patch manager answers a newer host that asks an older manager with *relocate*: it migrates to the caller's silo and the caller asks again, with a doubling delay, until it reaches it or gives up. Giving up fails the start. Never scale the old release down to make room: the manager moves to the first new silo that asks, and old silos that restart later find the store marked with the newer host and apply nothing.

An unknown host version (unset, or `1.0.0`, which an unversioned build carries) still applies patches but marks no host version and bypasses the older-host gate, so a development build never blocks a release. Relocation needs both versions known.

## Capability catalog

- Patch contract - version (required), name (defaults to the type name; override only to keep history across a rename), up.
- Semantic version - major, minor, patch, pre-release and build metadata; parse, try-parse and conversion from a string; ordering.
- Co-hosted patching flag and patching options callback - turn patching on for the co-hosted silo.
- Silo builder patching - apply patches when the silo becomes active; patching services without the startup task, for a host that runs patches itself.
- Patch runner - apply patches at a point of the host's own startup; throws on a failed patch, a manager that could not relocate, or a wait that ran out.
- Patching options - host version (default: the entry assembly's informational version), max relocation attempts (5), relocation delay (1 s, doubling up to 30 s), max total wait (15 min).
- Failures - patch manager could not relocate; patching did not complete (keeps the last failure).
- Patch storage - in-memory, MongoDB (database `choreography` by default; collections `patches` and `patch-versions`) and SQL (tables `Patches` and `PatchVersions`, migrated on first use; resolver takes no scope or namespace); your own by implementing the storage contract (applied patches, patched version, host version).
- Log - `Applying patch`, `Successfully applied patch` and `Failed to apply patch` from the patch manager; warnings for a skipped older host and an unknown host version.

## Verify

Start the host twice against durable patch storage: the first start applies every new patch in version order, the second applies none. Specify `Up` directly against a store that already holds the change, to prove it is safe to repeat. Never verify a patch against a production store.

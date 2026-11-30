---
applyTo: "**/Kernel/Core/**/*.cs,**/Choreography/**/*.cs,**/Choreography.*/**/*.cs,**/*Grain.cs,**/Grains/**/*.cs"
paths:
  - "**/Kernel/Core/**/*.cs"
  - "**/Choreography/**/*.cs"
  - "**/Choreography.*/**/*.cs"
  - "**/*Grain.cs"
  - "**/Grains/**/*.cs"
profile: framework
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Orleans conventions

## Grain contracts only grow within a major release

- Never move or rename a grain interface or class, or change or remove an existing interface method, because rolling upgrades run old and new silos side by side; a break needs a major release with a full stop.
- Extend a grain by adding a method, keeping the old one forwarding to it, raising the interface `[Version]` (imported with `using`, not qualified) and regenerating `OrleansContracts.txt`.
- Give a payload type that crosses silos a short stable alias such as `[Alias(nameof(ReadModelDefinition))]`, and keep the old alias string after a permitted CLR rename.
- Keep Chronicle grain interfaces and implementations in `Kernel/Core` and gRPC contracts in `Contracts`.

## Kernel state

- Register each kernel storage provider in `StorageProviderExtensions.AddStorageProviders` with `AddKeyedSingleton(WellKnownGrainStorageProviders.X, CreateResilientStorageFor<TStorage>)`, because only that registration routes it through the resilience pipeline. Give each new kind of state its own constant instead of reusing another concern's key.
- Reach storage through kernel `IStorage`, never through database driver calls from a grain.

## Hosting, jobs and reminders

- Choose clustering in the host, never in grain code. Run more than one kernel replica only with `MongoDB` or `Sql` clustering (`Cratis__Chronicle__Clustering__Type`) and the same storage and cluster id on every replica, because a second `Localhost` replica on shared storage only waits for the first one's single-writer lease.
- Never copy the kernel's MongoDB reminder setup into a Choreography host, which uses in-memory reminders, and keep `Microsoft.Orleans.Reminders` aligned with `Microsoft.Orleans.Server`.
- Never add a second activity propagation registration after `AddCratisChoreography`, because every call then emits duplicate spans; register host-owned propagation before it.
- Keep job and job-step grain class names distinct within a silo or give each a stable `[GrainType]`, and configure durable jobs storage separately from clustering.

State ownership, communication and hosting choices: `orleans`. Jobs, steps and their storage: `cratis-orleans-jobs`.

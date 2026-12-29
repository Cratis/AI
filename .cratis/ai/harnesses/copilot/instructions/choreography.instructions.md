---
applyTo: "**/*Grain.cs,**/Grains/**/*.cs,**/*Job.cs,**/*JobStep.cs,**/*Patch.cs"
paths:
  - "**/*Grain.cs"
  - "**/Grains/**/*.cs"
  - "**/*Job.cs"
  - "**/*JobStep.cs"
  - "**/*Patch.cs"
profile: cratis/choreography
audience: public
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Choreography and Orleans in an application

- Grow a grain interface or a serialized payload within a release; never rename, move or retype a member, because a rolling update runs old and new silos side by side in one cluster.
- Give a `[GenerateSerializer]` type that crosses silos an `[Alias]` with its full name as a string literal, and keep it after a rename; the alias is its wire identity.
- Configure serializers, jobs storage and the recovery catalog the same way on every silo of the cluster, from one place, because a silo that differs fails only when a grain lands on it.
- Put work that must happen once in the cluster behind one grain, never in a hosted service, because every replica runs a hosted service.
- Keep job and step class names distinct within a silo, or pin each with a stable `[GrainType]`, because grain types are named after the class and two classes of one name collide.
- Keep the in-memory reminders a Choreography host sets up, and do not add a second activity propagation registration after `AddCratisChoreography`, which would duplicate every span.
- Make a job step's external effect and a patch's `Up` safe to repeat, because both run at least once.

Choosing the block: `cratis-choreography-choose-building-block`. Jobs, workers, state machines and hosting: `cratis-orleans-jobs`. Plain grains: `orleans`.

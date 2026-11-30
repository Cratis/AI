# Prove a rendered Axon application

This is the experimental `--target axon` path, not a Cratis Java application SDK. Use it only for
an explicitly approved Axon backend. Not supported in this target: a generated Scene frontend
or Chronicle runtime proof — implement the UI separately or use the default Cratis target.

## Build and prove the target

1. In the rendered destination use JDK 25 or later and run `sh ./mvnw verify` (`mvnw.cmd verify`
   on Windows). The generated wrapper obtains Maven; neither Axon Server nor Docker is required
   for the default profile.
2. Inspect the render diagnostics, `UNSUPPORTED.md` when present and the Maven test results.
   Reconcile the modeled scenarios with executed JUnit tests: `@Disabled` fixtures and skipped
   tests are gaps, even if Maven exits successfully. A strict planning refusal is not a published
   fallback. Do not substitute the sandbox run for these native tests.
3. Start the generated app with `sh ./mvnw spring-boot:run` (use `mvnw.cmd` on Windows). It binds
   to loopback by default. Exercise the modeled command and rejection paths over HTTP and check
   their observable query/event outcomes with the intended identity. Configure a trusted JWT
   provider and audience before proving any protected endpoint. Views update asynchronously;
   wait for the expected state within a bounded timeout rather than assuming an immediate update.
4. The default stores are in memory and lose data on restart. Models that do not require
   multi-tag event consistency can get a `persistent` profile for event, token and read-model
   storage. If generated, start it with `sh ./mvnw spring-boot:run -Dspring-boot.run.profiles=persistent`
   and prove persistence explicitly. This store keys streams by identifier value; two event sources
   with the same value share a stream. Specs that read the whole event store use the default profile.

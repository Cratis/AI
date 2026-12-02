# Contribute as a Java consumer of the JVM SDKs

Java consumes Chronicle.Kotlin and, with Spring Boot, Arc.Kotlin. There is no separate Java SDK repository to patch. Change the shared JVM package and prove the surface from Java; do not treat a Kotlin call as proof of Java usability.

For a new or reshaped Arc API, add or extend a Java consumer test that calls it like an application. For example, exercise a changed binding from a Java command through the Spring host and assert the bound value or public rejection. Run the owning module's tests, then `./gradlew build`. If Java compilation fails while Kotlin passes, fix the JVM API shape before recording parity. For an intentional public API diff, inspect and include the `./gradlew apiDump` output.

## Documentation gates

For shared JVM snippets, run `validate-client-snippets.py` in the SDK's Documentation folder with Python from the repository root; it compiles Java as well as Kotlin. Also run that SDK's `verify-markdown.sh`; Arc CI passes `--strict-toolchains` to require working snippet toolchains.

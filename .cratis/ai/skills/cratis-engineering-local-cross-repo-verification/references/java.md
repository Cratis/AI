<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Java

## Contents

- How the substitution works
- Default path
- Kernel image boundary
- Capability catalog
- Not supported in this SDK

## How the substitution works

Java projects consume the same `io.cratis` JVM artifacts as Kotlin projects; the producers are
Gradle builds (Fundamentals.Kotlin, Chronicle.Kotlin, Arc.Kotlin). The helper has no Gradle or
Maven commands. Instead, the producer publishes its real artifacts into the local Maven
repository (`~/.m2/repository`) under a stamp version, and the consumer resolves that version
from there. This proves the published artifacts and their declared dependencies.

- **Version.** The producers read their version from the `version` Gradle property. Use the
  helper's stamp with `-SNAPSHOT` appended: they sign every publication whose version does not
  end in `-SNAPSHOT`, and a local publication has no signing key.
- **Resolution.** Maven always looks in the local repository first. Gradle needs `mavenLocal()`
  in the repositories that resolve Cratis artifacts.

Paths such as `/abs/Chronicle.Kotlin` are placeholders; `$local` is the helper path from the
skill's Prepare step.

## Default path

The example proves an unreleased Chronicle.Kotlin fix in a Java service that pins
`io.cratis:chronicle`.

1. **Reproduce.** Run the consumer's regression test with released pins. Done when it fails for
   the reported reason.
2. **Producer.** Run the producer's CI build (`./gradlew build --no-configuration-cache`) and
   commit the change, because the stamp names the commit. Publish upstream producers first when
   the change spans several.
3. **Publish.**

   ```bash
   version="$(bash "$local" stamp /abs/Chronicle.Kotlin)-SNAPSHOT"
   cd /abs/Chronicle.Kotlin
   ./gradlew publishToMavenLocal "-Pversion=$version" --no-configuration-cache
   ```

   Done when `~/.m2/repository/io/cratis/chronicle/$version/` holds a POM and a jar.
4. **Select.** In a disposable worktree of the consumer
   (`git -C /abs/consumer worktree add --detach /abs/scratch/consumer-copy`, with the regression
   test committed first), set every Cratis coordinate the change touches to `$version`. A Gradle
   consumer also adds `mavenLocal()` to its dependency repositories, and to
   `pluginManagement.repositories` when it applies the `io.cratis.arc` plugin.
5. **Verify resolution.** Maven: `mvn dependency:tree -Dincludes=io.cratis`. Gradle:
   `./gradlew dependencyInsight --dependency io.cratis:chronicle --configuration runtimeClasspath`.
   Done when every planned Cratis artifact shows `$version`.
6. **Prove.** Run the regression test and the consumer's CI gates in the copy. Done when all
   pass; a skipped test is not proof.
7. **Clean up.** Inspect `git status --short` and the diffs in the copy. Use `git restore --`
   with only the POM or Gradle build/settings files and lockfiles whose changes are confirmed
   to come from this proof; preserve unrelated work. When the copy is clean, remove it with `git worktree remove`
   without force. Then remove exactly the stamped folders under `~/.m2/repository/io/cratis`,
   never the whole repository. Run `bash "$local" check` on both original repositories.
   Done when it reports `0 leaks`.
8. **Ship.** Release the producer, then update the consumer's pins through its normal workflow.

Artifact names: Fundamentals.Kotlin publishes `fundamentals` and `fundamentals-jackson`;
Chronicle.Kotlin `chronicle`, `chronicle-testing` and `chronicle-spring-boot-starter`;
Arc.Kotlin `arc`, `arc-testing`, `arc-spring-boot-starter`, `arc-chronicle-spring-boot-starter`
and its other starters and integrations. Chronicle.Kotlin and Arc.Kotlin pin Fundamentals as a
literal, so a Fundamentals change reaches them only through a disposable copy of each, published
under its own stamp.

## Kernel image boundary

Build the image as the Docker images reference describes, using the `-development` variant
(MongoDB included), and run it:

```bash
docker run -d --rm --name chronicle-java -p 127.0.0.1:35000:35000 "cratis/chronicle:$stamp-development"
until curl -skf https://localhost:35000/health > /dev/null; do sleep 2; done
```

Point the consumer's kernel-backed tests at it; the development image accepts
`chronicle://chronicle-dev-client:chronicle-dev-secret@localhost:35000`. Afterwards run
`docker stop chronicle-java`, review `bash "$local" clean --stamp "$stamp"`, then repeat it with
`--apply`.

## Capability catalog

- `publishToMavenLocal` with `-Pversion=V` on the producer: publishes every module at `V`.
- `-SNAPSHOT` suffix: avoids the producers' signing requirement locally.
- `mavenLocal()`: Gradle resolution from `~/.m2/repository`; Maven needs nothing.
- `mvn dependency:tree -Dincludes=io.cratis` and Gradle `dependencyInsight`: confirm the
  resolved version.
- Helper `stamp`: the version base. `check`: finds the stamp in changed and untracked files.
  `clean --stamp`: removes image tags only.

## Not supported in this SDK

- `closure`, `plan`, `pack-*`, `verify-pack`, `use-*`, `verify-assets`: publish with Gradle,
  select in a disposable copy and confirm with the dependency tree.
- `restore`, `list`, `finish`, `--task`, `clean --expired` and Maven cleanup: remove the copy and
  the stamped `~/.m2/repository/io/cratis/*/VERSION` folders yourself.

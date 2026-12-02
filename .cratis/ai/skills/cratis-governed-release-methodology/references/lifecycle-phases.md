# Published install cycle

Run after publication, in a disposable real host with a realistic project.
Resolve the approved version at its published location, match its digest or
source revision, and capture the host and project baseline before installing.
Record the exact artifact, host, observation class and outcome per phase.

## Phases

- **collision-negative** - with the artifact absent, nothing already answers to its name; otherwise isolate the host before testing discovery.
- **install** - install from the published location, not a local build or tree; for source delivery, materialize the exact published ref.
- **discovery** - confirm the host actually finds and lists the installed capability.
- **behavior-positive** - exercise the capability and check the result a consumer depends on.
- **behavior-negative** - exercise a case it must reject and confirm the refusal or safe outcome.
- **update** - start separately from the exact supported predecessor and update to the candidate; confirm the new revision and consumer behavior.
- **rollback** - return to that predecessor and confirm the exact revision and its behavior, not merely a tag change.
- **uninstall** - remove the installed capability and confirm it is no longer discoverable.
- **project-context-preservation** - compare consumer-owned files, effective instructions and settings across install, update, rollback and uninstall; an intended migration must retain their meaning and be reviewed, not silently overwrite them.
- **cleanup** - check for unwanted residue in the test host, registry or caches without deleting shared state or evidence.

## First release

If there is no published predecessor, mark update and rollback blocked and
explain why. Exercise uninstall and verify restoration of the clean baseline.
That proves removal, not rollback. Record how to halt distribution or roll
forward if the release is bad, and do not claim a complete lifecycle pass or
support while the required evidence is missing.

## Canary

For promotion or governed support, exercise a real downstream project using
its own build and tests against the verified published version. Check what the
consumer actually resolved, and tie passing checks to its exact tested head.
A dependency-update PR can carry that evidence, but opening it or passing the
updater's build is not enough. If a bot-created PR has no CI run, obtain an
authorized exact-head run; missing checks are not a pass. Do not widen the
channel on missing or failing canary evidence.

# Run the model's specifications in Stage

With Docker and permission for a disposable run, use the latest published Stage SpecRunner image. This is a separate job, not the sandbox CLI. Mount one application's model at `/model` read-only and a new writable directory at `/output`; replace the example host paths. Arguments after the image name replace its default command, so give both paths explicitly when selecting the semantic engine:

```sh
docker run --rm --pull=always -v /absolute/path/to/model:/model:ro -v /absolute/path/to/new-results:/output \
  cratis/stage-specrunner:latest --engine semantic --model /model --output /output/results.json
```

The default application name comes from the input path (`model` in this example). Add `--application Library` if the accepted name is Library; a changed name changes semantic identities. For a focused run, add `--specification` with one specification's semantic identity or `--scope` with comma-separated semantic identities. Report the selected scope.

If the accepted model uses an authoritative identity catalog, make it available inside the container and pass its container path with `--catalog`. The catalog supplies identities; it does not select which specs to run.

Exit `0` means the report was written, not that specs passed. Require `schemaVersion: stage-spec-run/1` and read the report as semantic results. Match `semanticRevision` and `results[].specificationId` to the intended revision and selection. Count `results[].outcome` and report Passed, Failed, Unsupported and Cancelled separately, including zeros. Include expectation details for failures and the capability and reason for unsupported checks. A missing report, unknown outcome, missing selected specification or nonpassing outcome cannot establish a green run. If the runner refuses, report the diagnostic rather than reading a stale report.

Report Stage semantic results separately from Screenplay reference execution (`cratis-screenplay-accept-model`) and [rendered application tests](../../cratis-stage-render-slice/SKILL.md). Structural verification does not execute behavior; a Stage semantic pass does not prove generated code.

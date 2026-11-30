# Product release checks

## Studio

- Publish handles merged PRs with its own pending-PR aggregation, independently of the Release action's `release-window`. Read the aggregation mode, PR list and calculated version, then the required-check and compatibility verdicts. A single-PR merge can let the action calculate the bump; aggregate and recheck runs pass the calculated version and notes explicitly.
- A compatibility hold can prevent the release itself; deferred PR or pending-merge checks can also prevent the Release step from running. **Publish Recheck** checks for pending work when Publish is idle and dispatches Publish again from the default branch when compatible. A held merge can appear in that later run's range without having a tag at its own merge SHA.
- Verify the actual tag's ancestry and the artifacts relevant to the change (npm packages or container images). For a production claim, verify deployment separately. A deployment-only change can redeploy the currently released version without a new tag.

## Direct

- The compatibility gate can hold **deployment after publication**. Check the tag and images separately, then the compatibility output and deployment/smoke results. A green run with a hold and skipped deploy is not production evidence.
- **Release compatibility retry** checks production again and dispatches the production deployment when compatible; it does not publish a new release. Confirm the deployed version and smoke result before saying it reached production.

## Arc and Chronicle Go SDKs

- Publish runs on a push to `main` and releases only the canonical lowercase root module, after Go and Markdown verification. Check the GitHub release/tag and that the version resolves through the public Go module proxy at `github.com/cratis/arc.go` or `github.com/cratis/chronicle.go`. If indexing fails after tagging, request a retry of the failed jobs for that same tag rather than moving the tag or bumping again.
- The Go major-release policy and Publish enforce `GO_RELEASE_MAJOR_CEILING`: the neutral setting `0` blocks the first major launch, and a maintainer must approve setting it to `1`. A further major needs a new module path and release design, not a label workaround.
- For a nested-module change, ask the maintainer how it should ship. Do not assume the root workflow publishes it or prescribe a special title or dispatch.

## MCP artifacts

- **Chronicle MCP:** confirm the release tag and the versioned Docker Hub image `cratis/chronicle-mcp`, then confirm the MCP Registry entry `io.github.Cratis/chronicle-mcp` for that version points to the matching versioned image. A registry failure can leave the image published without an entry.
- **Arc MCP:** check the matching `Cratis.Arc.Mcp` package on NuGet. A GitHub release by itself does not show that the package is available.

# Isolate worktrees

## Worktrees

- One lane, one worktree, one branch. Never two lanes committing in one tree.
- Create worktrees outside the repository tree, and keep plans, inbox files and
  notes under `<work-root>` (the ignored `.ai-work` directory or a folder inside it).
- Never rewrite history, force-remove a worktree or delete another lane's
  branch.
- A worktree costs its build output, not its source (gigabytes of `bin`, `obj`, `node_modules`). Build only the projects the lane changed, and let `cratis-cleanup-worktrees.sh` reclaim an idle lane's output.
- Run builds and tests only through the gate command in the brief.

## Build cost per worktree

- **Build and test the project you changed, not the solution.** `dotnet build path/to/Project.csproj` (and `dotnet test` on it) builds only that project and its `ProjectReference` closure; building the solution builds every project. Incremental build does not help here: it skips unchanged work inside one tree, but a new worktree starts with no `bin/` or `obj/`, so its first solution build compiles and copies everything.
- **Hardlinked output.** Where projects copy their dependencies next to themselves (executables and test hosts), `CreateHardLinksForCopyLocalIfPossible`, `CreateHardLinksForCopyFilesToOutputDirectoryIfPossible` and `CreateHardLinksForAdditionalFilesIfPossible` set to `true` (environment variables work) make each copy a hardlink instead of a full file copy. It only links within one volume, so keep the NuGet package folder (`globalPackagesFolder` in `NuGet.config`, or `NUGET_PACKAGES`) on the same volume as the worktrees; otherwise MSBuild silently copies. Verify with disk free before and after a build: `du` counts a linked file once per directory and overstates.
- **Never write through copied output.** With hardlinks, editing a file in `bin/` in place changes the NuGet cache entry or the other project's output too. Signing or patching steps must write a new file.
- Keep the setting out of CI: runners build once, and package caches there are often on a different filesystem.

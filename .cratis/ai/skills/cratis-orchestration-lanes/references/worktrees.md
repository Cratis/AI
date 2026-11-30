# Isolate worktrees

## Worktrees

- One lane, one worktree, one branch. Never two lanes committing in one tree.
- Create worktrees outside the repository tree, and keep plans, inbox files and
  notes under `<work-root>` (the ignored `.ai-work` directory or a folder inside it).
- Never rewrite history, force-remove a worktree or delete another lane's
  branch.
- A worktree costs its build output, not its source (gigabytes of `bin`, `obj`, `node_modules`). Build only the projects the lane changed, and let `cratis-cleanup-worktrees.sh` reclaim an idle lane's output.
- Run builds and tests only through the gate command in the brief.

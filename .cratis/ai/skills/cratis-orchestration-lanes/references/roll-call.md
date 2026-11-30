# Roll call

## Roll call

A roll call asks each lane for its state. Answer from evidence, not memory:
`git status`, `git log -1`, `git rev-parse HEAD`, `git worktree list` and
`gh pr list --head "$branch"` and `gh run list --branch "$branch"`, with
`branch` set to the lane's branch. Match a run to the full head SHA before
using it as gate evidence. Report the commands' facts
(branch, HEAD, dirty or clean, open PR, last run) and label anything you did
not check as unverified. A lane that cannot confirm its state says so; it never
reports "done" from recollection.

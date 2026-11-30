# Lane roles and authority

## Roles

- **Operator**, `<operator>`: the human who starts the lanes and owns the goal.
  The only source of product direction and spending decisions.
- **Coordinator**, `<coordinator>`: the lane that assigns work, keeps the claim
  register and assembles the final candidate. At most one per repository.
- **Repository owner**: whoever the repository's governance names. Consulted
  for public contracts, breaking changes and release intent.
- **Lane**, `<lane-id>`: one session with one brief, one worktree and one
  branch. A lane writes only to the files its brief owns.

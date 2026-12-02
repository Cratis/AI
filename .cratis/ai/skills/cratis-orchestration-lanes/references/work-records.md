<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Prepare and protect work records

1. Find the main checkout: the first `worktree` entry in `git worktree list --porcelain`. Use its absolute path as `main_checkout`, even when running from a linked worktree. Resolve `<work-root>` to that checkout's `.ai-work` or a directory within it; don't follow symlinks out of it.
2. Create the task directory and `inbox/<lane-id>/read/` and `outbox/<lane-id>/` under that root for each lane, including the coordinator.
3. Before creating or moving a record, check its exact destination after creating the parent. Set `record` to the absolute destination. Both commands must exit zero and the second must print nothing:

   ```bash
   git -C "$main_checkout" check-ignore -q -- "$record"
   git -C "$main_checkout" --literal-pathspecs ls-files -- "$record"
   ```

   Check every register, brief, handoff, inbox, outbox, archive and temporary file destination, including paths generated later. If a path isn't ignored, is tracked, or cannot be checked, stop and report; don't write there or change the index to make the check pass.
4. Only the coordinator initializes `claims.md`, and only if it doesn't exist. If it exists, read and preserve its rows. If you can't interpret them, stop and reconcile ownership with the operator rather than resetting the register. On updates, stage the complete register in a checked temporary file in the same directory and rename it into place so readers never see a partial write. A new coordinator takes over only after confirming the former one has stopped writing the register.

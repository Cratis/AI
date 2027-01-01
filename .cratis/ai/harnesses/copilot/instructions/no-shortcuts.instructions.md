---
applyTo: "**/*"
paths:
  - "**/*"
profile: cratis/engineering
audience: engineering
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# No shortcuts

Do it properly or do not merge it: a shortcut that works moves its cost to the next person, at a worse time. A shortcut that hides a fault is also a workaround, which `root-cause-not-workaround` forbids outright.

In a change you make, review or merge, do not leave:

- **A placeholder, "for now", "temporary" or TODO** in code or a comment. A constant described as a placeholder is a decision nobody made: decide it, specify it and name the reason. Track real follow-up work in an issue, not in a comment.
- **A broad catch** (`catch (Exception)`, `except Exception`, `catch {}`) that logs and carries on. Catch what you can handle, let the rest fail and report a partial result as partial (`cratis-engineering-effect-boundaries`).
- **A raised limit, quota, timeout, retry count or pool size** that hides a cause. Find the cause. When the number is truly wrong, state what it protects against and how the new value follows from a measurement, and prove it.
- **A skipped, deleted, weakened or exclusive (`.only`) spec**, a snapshot updated to make a failure pass, or a build step switched off. If the spec is wrong, say why in the commit and fix it; if it is right, fix the code.
- **A suppression without its reason on the same line**, or a rule switched off for a glob. Name the exact file, and fix the finding first (`code-quality`).
- **A hand-copied generated value**: a hash, digest, lock file, proxy or generated file. Regenerate it with the tool that owns it, because a hand-edited value is a lie that CI does not always catch.
- **A second mechanism for what the project already has**: a parallel table, formatter, paging, cache, localization or configuration mechanism. Use the one that exists, or change it.
- **A workaround for a defect in a dependency** written in your code. File the defect with the owner, fix it there when you can, and leave the behavior as it was until it ships; see `root-cause-not-workaround`.
- **A fix that works for the one case you could see**: one tenant, one customer, one sensor, one language. State the general case and check it against a second.
- **A decision that binds more than the change**, made in code, a pull request or an issue comment. Record it as a decision where the project keeps them.

When you cannot do it properly now, make a smaller change that is proper, or raise an issue and a conversation. Never make a quiet hack.

Enforcement is review (`cratis-code-review`).

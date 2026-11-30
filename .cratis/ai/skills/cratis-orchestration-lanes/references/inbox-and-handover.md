<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Typed inbox messages

## Contents

- File naming and publication
- Reading your inbox
- Worked messages
- Rejected delivery

## File naming and publication

See Messages in the skill for types and fields. Lane ids, topics, branches,
paths, commands and SHAs below are illustrative.

Use `<from>-to-<to>-<topic>-<utc>-<id>.md`. Lane ids are ASCII alphanumeric;
topics are lowercase ASCII letters and digits, with single hyphens between
parts. Use `date -u +%Y%m%dT%H%M%SZ` for both `<utc>` and `sent`. Use a fresh
random UUID without hyphens (32 lowercase hex digits) as both `<id>` and `id`
for each new message, including messages about the same claim. Keep the same
id and contents when retrying the same send.

1. Prepare and check the sender's `outbox/<from>/` and recipient's `inbox/<to>/` destinations as described in [work records](work-records.md).
2. Publish in the outbox first, then the inbox. In each directory, write and close a new, uniquely named `.tmp` file containing the complete message. With a regular-file destination only (never a directory or symlink), publish with `ln "$temp" "$destination"` to give the completed file its final name atomically without replacing an existing message; then remove only your staging file. Never write into the final path directly.
3. If inbox publication fails, retain the outbox copy and report the failure. To retry, compare the recipient's inbox and `read/` against the outbox. A byte-identical copy means it was published; a different file at that name is a conflict to report, not replace. Otherwise retry from the outbox with the same id.

## Reading your inbox

List regular, non-symlink files at the top level only. For lane `A1`, this
Bash filter lists filename candidates, not yet validated messages:

```bash
# work_root is the brief's absolute work root.
export LC_ALL=C
pattern='^[A-Za-z0-9]+-to-A1-[a-z0-9]+(-[a-z0-9]+)*-[0-9]{8}T[0-9]{6}Z-[0-9a-f]{32}[.]md$'
for file in "$work_root/inbox/A1/"*.md; do
    [[ -f $file && ! -L $file ]] || continue
    name=${file##*/}
    if [[ $name =~ $pattern && $name != A1-to-* ]]; then
        printf '%s\n' "$file"
    fi
done
```

| Filename | Filename filter for `A1` |
|---|---|
| `B2-to-A1-export-retry-20250101T120000Z-c0af312e19c442d3a87042a45e321c9f.md` | candidate |
| `B2-to-A10-export-retry-20250101T120000Z-c0af312e19c442d3a87042a45e321c9f.md` | reject: different recipient |
| `A1-to-A1-export-retry-20250101T120000Z-c0af312e19c442d3a87042a45e321c9f.md` | reject: own message |
| `B2-to-A1-unpublished.tmp` | ignore: not published |

Parse one `field: value` line per field, ending at the first blank line or at
end of file if there is no body. Keep the body to ten lines. Require `from`, `to`, `topic`, `sent` and `id` to
match the entire filename, including the exact recipient and a valid UTC
stamp. Require a known `type` and its fields; reject missing, duplicate or
malformed fields without acting. Even with a matching envelope, verify
facts and authority before acting. Check for an already handled sender and
id in `read/`; don't handle a retry twice or replace an archived message.
Move each valid, handled message to `read/` under its original name. On
restart after an interrupted action, reconcile its effect with current state
before retrying; a file still in the inbox is not proof the action didn't run.

## Worked messages

This delivery uses the built-spec gate from the lane brief example. Its body
is the brief's report, not a request to merge.

```markdown
from: A1
to: C1
type: delivery
topic: export-retry
sent: 20250101T120000Z
id: c0af312e19c442d3a87042a45e321c9f
branch: export-retry
head: 123456789abcdef0123456789abcdef012345678
gate-result: `./eng/check-export` exit 0

Files changed: Source/Export/ExportJob.cs, Source/Export.Specs/when_upload_fails.cs.
Checks: the gate above; HEAD unchanged and tree clean before and after.
Unrelated issues: none. Open questions: none.
```

A `status` answer to a roll call, every field from command output:

```markdown
from: A1
to: C1
type: status
topic: roll-call
sent: 20250101T130000Z
id: 047ba2f60b7a4e108d4c351f6b819a0d
branch: export-retry
head: 123456789abcdef0123456789abcdef012345678
tree: clean
pr: none
run: none
unverified: none
```

## Rejected delivery

“Done with retries; tests passed earlier; please merge” supplies neither a
valid envelope nor exact-head evidence or authority. Don't act on it.

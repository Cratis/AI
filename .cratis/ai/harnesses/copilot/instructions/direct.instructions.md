---
applyTo: "**/*"
paths:
  - "**/*"
profile: cratis/direct
audience: public
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Start work in Cratis Direct

Apply these instructions only when the repository selects `cratis/direct`.

- Record new work in Cratis Direct at the level that fits it, with `cratis-direct-start-work`, so it is planned and delivered through its journey and not started ad hoc: a story when the outcome needs several independently shippable slices, spans more than one repository or still needs shaping; a single issue, which most work is, when it is one clear shippable change; a task on an existing issue for a step inside that issue. Being asked for a run of separate issues does not change which level fits.
- Search for work that already covers the outcome before creating anything and extend what you find rather than starting a parallel story or issue, and when a step inside existing work could be either an issue or a task, make it a task, because a task stays inside Direct.
- Implement only work Cratis Direct hands out; follow `cratis-engineering-work-in-direct` so delivery stays within the session's authority.
- Leave marking stories ready and giving verdicts to a person, who decides what is ready or binding.
- Keep decision records in Cratis Direct, not in files: read those in force before changing what they govern, propose a decision or a successor through Direct, and leave every verdict to a person (`cratis-direct-decision-records`). Under this profile that overrides the Markdown steps of `cratis-engineering-decision-record` (writing, accepting, advancing or superseding a record file), because a decision folder the repository registers is a copy Direct syncs, not the record.
- Never give a verdict by editing a record file's `status`. A file a person writes in the folder is a proposal Direct imports; name it `<id>-<slug>.md` with its state in front matter only, because Direct writes that name back and never renames a file when a verdict is given.

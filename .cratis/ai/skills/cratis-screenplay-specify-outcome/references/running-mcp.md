# Running specifications through MCP

Use the read-only MCP `run-specifications` tool when you work through a model workspace. With no selector, it runs all executable specifications.

- `specification`: select an exact address or semantic id, including a table or an individual case.
- `scope`: select a module, feature or slice and its descendants; combined selectors intersect.
- `proposalId`: run the outstanding proposal instead of the current model.
- `limit`: bound the page size (1–200); totals and overall outcome cover the complete selection.
- `offset`: for continuation, pass `page.nextOffset` with the same selectors and, if used, the same `proposalId`. Rows are sorted by address; oversize responses are refused, not truncated.
- `expectedSourceRevision`: required at nonzero `offset`; echo the first response's `sourceRevision` (the candidate revision for a proposal). On `StaleSourceRevision`, restart from the first page.

Check that every intended address passed, across all pages.

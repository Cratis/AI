# Account for each modeled command and view

List every command and every view once. Where one of its obligations has a different disposition from the rest, give that obligation its own row.

- **Commands.** Derive the obligations from `validate`, `authorize`, `reads`, constraints and `produces`.
- **Views.** Derive them from the projection's joins, keys and removals, and from the behavior of each query.

Passing examples alone do not show that every command and view was considered. For an MCP handoff, keep the selectors, `proposalId` if any, and `sourceRevision` with the passing addresses and tracked gaps. Use one revision across all pages; do not combine results from different revisions.

Give each obligation exactly one disposition:

- **Executed:** name the specification address (or backend test for a performer query) and case that the report shows passed. A missing result is not executed even if the overall run passed.
- **Not applicable:** say why the concern cannot arise for this artifact.
- **Open domain question:** name the owner and track the question. Do not claim acceptance for it.
- **Target-engine gap:** record the unsupported capability and reason, and where it will be proven at the first executable boundary. It does not count as passed.

| Modeled artifact | Obligation from the model | Disposition |
| --- | --- | --- |
| `ScheduleWorkshop` command | `produces` routes `WorkshopScheduled` to the requested workshop | Executed: `SchedulingPottery` passed |
| `ScheduleWorkshop` command | `seats > 0` rule | Executed: `RefusingNoSeats` passed |
| `BookSeat` command | `authorize CanBook` | Executed: `DenyingAGuest` passed |
| `SeatsLeft` view | Join isolation | Not applicable: one row per workshop, no joins |
| `SeatsLeft` view | `remove with WorkshopCancelled` leaves other workshops intact | Executed: `RemovingACancelledWorkshop` passed |

---
applyTo: "**/*.cs,**/*.tsx"
paths:
  - "**/*.cs"
  - "**/*.tsx"
profile: application
audience: public
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Observable queries and lists

`cratis-arc-expose-query` teaches declaring a query, `cratis-arc-page-query` paging, and `cratis-components-display-list` the table components.

- Declare every query as an observable query: a collection, a single record and a count alike (`ISubject<T>` in C#). A screen then updates itself when the data changes, with no refresh button, no manual re-read and no stale list, and every screen behaves the same. Use a one-shot query only for a read that must not follow later changes, such as a value a command copies at one moment.
- Page, sort and count at the query, never on the screen. Over MongoDB, observe the collection with a filter (`collection.Observe(filter)`): Arc applies the requested sort and page and keeps the total current. For rows that are not in a database Arc watches, build the observable and end it with `ApplyQueryContext(queries.Current)`, taking `IQueryContextManager` as a parameter; search the rows before that call, because paging first would search only one page.
- Narrow a MongoDB collection with filter definitions (`Builders<T>.Filter`) given to `Observe`, not with LINQ (`AsQueryable`, `Where`, `OrderBy`): the database then does the work, so the page and the total are right and nothing depends on how a LINQ provider translates. LINQ stays for rows that are not in a database and for shaping results already narrowed.
- Show every list a person reads in `DataPage`, or `DataTableForObservableQuery` inside a layout the screen owns. Both sort by column, keep the header in view while rows scroll, page, and send the search box to the query through `serverQuery`. Do not use `DataTableCore` or a hand-made `<table>`, a list of `<li>` rows or a `.map` into rows for tabular data: they hold one loaded page, never refetch and cannot page. Cards and tiles that are not tabular are the exception.
- Give each table its own query with a default order, so a page is stable. A table that needs only a few rows still reads them through a query, which is what makes it live.
- Enforced by code review (`cratis-code-review`); an `IQueryable` return, an `AsQueryable()` call or a `DataTableCore` import in application code is a finding.

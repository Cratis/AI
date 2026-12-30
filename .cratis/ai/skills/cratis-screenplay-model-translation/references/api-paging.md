# API wrapped lists and paging

Read this when a `source api` capture polls an HTTP service that wraps its list in an envelope or returns it a page at a time. Names are illustrative.

Without help a capture treats one response as the list, or a single object as one item, so a wrapped list arrives as one item and everything past the first page is never seen.

```play excerpt
capture CustomerSync
  source api
    api CustomersApi
    route /customers
    poll 5m
    response data.items
    paging url paging.next
    pages 20
  key id
```

| Setting | Meaning |
| --- | --- |
| `response <path>` | Dot-separated path to the list, or to a single instance. `{ "data": { "items": [ ... ] } }` is `data.items`; names match ignoring case. |
| `paging url <path>` | The next page is the URL at the path in the response, absolute or relative to the service. |
| `paging token <path> as <parameter>` | The next page is requested with the token at the path, sent as the named query parameter. A token without `as <parameter>` is an error. |
| `paging link` | The next page is the `rel="next"` target of the `Link` response header. |
| `pages <n>` | The most pages one poll follows, one or more. It can only lower the kernel's limit for captures. |

- Each setting is stated once (`PLAY1296`, `PLAY1297`, `PLAY1298`). They apply to `source api` over an HTTP service only; on another source, or over a gRPC service whose method returns its messages as they are, they are an error (`PLAY1299`). `pages` without `paging` warns (`PLAY1300`).
- When a poll reaches the page limit while more pages remain, Chronicle fails the poll rather than use a truncated snapshot, because a truncated snapshot would report the items past the limit as removed. Raise `pages` (up to the kernel limit) or fix the paging; do not work around it by dropping `pages`.
- A next-page URL must stay on the service's origin, so the service's authorization never goes to another host.
- The settings are realization metadata of the source: the executable model, its bytes and its revision do not change, and specifications still supply records through `given capture` and `when capture` without contacting the service.

Done when the capture compiles without `PLAY1296` to `PLAY1300` and a specification with records shaped as the mapped list proves the appends.

# Diagnose a tool call

Work top to bottom. Steps 3 to 9 follow the order in which Arc checks a request, so the status tells which layer refused. Refusals are JSON bodies of the form `{"error":"<code>"}`. Do not relax authorization to make a probe pass.

1. **Host fails to start.** Fix the first error:
   - Capability hosting is not enabled, or its endpoint group has no port assigned.
   - A receiver option is invalid for the profile; the message names the option. Both OAuth profiles need the public origin, the resource (public origin plus path) and at least one authorization server.
   - A tool name is invalid, declared twice or taken by a server-registered tool; a description is blank.
   - The exposed operation is unknown: the command has no handler or the query method name is wrong.
   - An exposed command requires approval.
   - No kind scope exists: neither the application name nor explicit read and write scopes are set.
   - A curated tool has an empty or blank scope set, a write tool has a set (primary or alternative) without a configured write scope, or an output schema does not describe an object.
   - Arc validates authorization declarations of every discovered command and query at startup, so an operation that is not exposed can also be the cause.
2. **Cannot connect.** The endpoint exists only on the capabilities port. Check that a listener is bound to that port, separately from the endpoint group assignment. A gated port also refuses anonymous health probes.
3. **403 `origin_not_allowed`.** The request carried an Origin header that is not the public origin or an allowed origin, carried several, or carried a value that is not an origin. Add the exact browser origin. The refused origin and reason are logged at debug level as event `5101`.
4. **401 `unauthorized`.** No accepted credential: none was sent, it is expired or revoked, it holds a scope outside the PAT allowed scopes, or it is valid but of a kind the profile does not accept (a PAT on OAuth-only, an OAuth grant on PAT-only, any browser session). The challenge is a bearer realm under PAT-only and the metadata location under the OAuth profiles.
5. **405 `method_not_allowed`.** A GET or DELETE on the tool path; the response carries `Allow: POST`.
6. **413 `request_too_large`.** The body exceeds the configured limit.
7. **400 `invalid_request`.** Invalid JSON, a duplicated member at any depth, or a batch array. Send one JSON-RPC object.
8. **403 `insufficient_scope`.** The caller holds neither the tool's required set nor any complete alternative set. `WWW-Authenticate` lists the required scopes, plus the metadata location when an OAuth caller can step up. A PAT can only hold scopes on the allowed list: add the scope there and issue a new token.
9. **403 `forbidden`.** A tool authorizer denied the call or threw. No reason is returned.
10. **Tool absent from the list.** List with the actual caller; the host's catalog is not evidence that this caller can see the tool. Causes: the caller lacks the scopes, an authorizer hides it, the availability gate decides it is unavailable, or it was never exposed. Startup warning `5103` names a tool scope that the PAT allowed scopes lack: no PAT can see that tool until the scope is allowed. Scopes with an `admin` or `approve` segment can never be allowed for a PAT.
11. **HTTP 200 but the call failed.** Inspect the tool error flag and the outcome; a tool-level refusal is not a successful write.
    - Invalid arguments: an argument is missing, mistyped or not in the input schema.
    - Scope or permission text: the check failed again at dispatch, or the operation's own authorization refused (outcome not authorized).
    - Outcome not valid: command validation failed; read the validation results.
    - Not available on this host: a streaming query, or a replaced command or query pipeline.
    - Outcome with reason `NotAvailable`: an availability gate refused the operation; the outcome says whether a retry can succeed.
    - Generic failure: the operation threw, or a curated tool returned a malformed result. The server log has the cause; the message is never returned to the caller.
12. **Trace a call.** Information event `5102` records each call to a catalog tool: the tool name and kind, person and tenant identifiers when present, credential identifier and kind, outcome and correlation identifier; never the credential secret, arguments or results. Restrict access and retention: person and tenant are personal data. A tool registered directly on the MCP server (`ExclusiveTools` off) never reaches the catalog dispatcher, so it has no `5102` record: give it its own audit.

## Audit outcomes

| Outcome | Meaning |
|---|---|
| `succeeded` | The tool ran and returned a result. |
| `failed` | The tool ran and returned a tool error, such as a validation or authorization failure of the operation. |
| `invalid_arguments` | The arguments did not match the input schema. |
| `malformed` | A curated tool returned a result that breaks the result rules. |
| `error` | The tool threw or the call was cancelled. |
| `insufficient_scope` | A verified caller lacked the tool's scopes (the 403 in step 8). |
| `not_allowed` | A tool authorizer refused a verified caller (the 403 in step 9). |

The audit covers catalog tools only. Requests rejected before a tool is identified have no record: a refused origin, no accepted credential, a wrong method, an oversized body or a malformed body. Calls to tools registered directly on the MCP server have no record either and need their own audit.

---
name: cratis-chronicle-connect-application
description: Use when connecting an application client to a named Chronicle store and namespace or verifying its readiness. Not for starting a kernel (use cratis-chronicle-deploy-kernel).
compatibility: A supported application client and access to the intended kernel.
---

# Connect a workload to its event store

A client owns communication with the kernel. The event store name selects the application's logical store; the namespace selects the partition of its data. A healthy transport does not mean the application's definitions registered, and successful registration does not mean an observer has caught up.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

## Default path

1. Obtain the kernel endpoint, trusted certificate chain, deployment credentials and intended store and namespace. Enable certificate verification explicitly. Load secrets at runtime; never print the raw connection string.
2. Let the application host own one long-lived client. Include the application's compiled artifacts in discovery or its registry. Open the intended store with the authorized namespace; do not retain a request's scoped store in a singleton.
3. Check the registration outcome before starting dependent work. Distinguish transport failure, a bounded wait expiring, and a rejected definition. For the last case inspect the registered artifacts, not the certificate settings.
4. For a wiring test only, append a registered fact with a fresh source ID in a disposable namespace, check success, then read it back there. Reading that source in another empty namespace of the same store must not return it. Do not turn this write into a production health probe.
5. Stop accepting work before releasing the client. If the host supplied the channel, leave channel shutdown to its owner.

## Capability catalog

Use the spelling and constraints in the project’s SDK reference. URI parsing alone does not establish that a transport supports an option.

- **Open the client** — use host registration or an explicitly owned client at process startup.
- **Select the data partition** — pass the store name and authorized namespace together, including in background work.
- **Resolve an implicit namespace** — use a trusted request context only when the caller cannot select it explicitly.
- **Inspect store names** — enumerate stores to diagnose routing; listing does not register a model.
- **Inspect namespaces** — list the namespaces in the selected store to diagnose partition mismatches. Ensuring a namespace is a write; removing one is destructive, not cache eviction.
- **Evict cached stores** — invalidate client-side handles when the application needs to obtain new ones; this is not data deletion.
- **Check registration** — inspect the latest result or await completion rather than inferring readiness from client construction.
- **Close the client** — let the host supervise shutdown or explicitly dispose of owned resources.
- **Select endpoints** — use a direct host or host list; use DNS service discovery when endpoints rotate.
- **Local development** — use the development preset only for a matching local kernel; it supplies credentials, not just an address.
- **Balance connections** — select a strategy for multiple endpoints or a discovery resolver for private DNS.
- **Authenticate** — supply the deployment's client ID and secret, or an API key only where supported. Select anonymous mode only for an intentionally unauthenticated kernel.
- **Configure transport trust** — use a trusted CA and, for mutual TLS, a client certificate; do not confuse skipping validation with disabling encryption.
- **Place request middleware** — when a namespace or audit identity depends on authentication, resolve it after authentication and before the application uses the scoped store.
- **Borrow a channel** — supply an existing transport only when another component owns its security and lifecycle.
- **Bound startup** — set the connection deadline separately from the registration wait.
- **Compatibility check** — the client asks the kernel whether it still serves the client's contracts. When the check runs is language-specific: usually on connect, in some clients before the first append is admitted, so a mismatch can surface as a failed connect or as a refused append. Either way a refusal is a deployment mismatch, not a transient fault: it names the differences, and retrying cannot fix it. Align the client and kernel releases rather than catching it. Bypass the check only when the deployment has independently established compatibility.
- **Keepalive** — retain session monitoring for services; change keepalive policy only for a known workload lifetime or network constraint.
- **Message limits** — bound inbound and outbound messages independently when the expected payload exceeds the transport limit.
- **Artifact selection** — restrict discovery to deployed artifacts, or supply explicit definitions when discovery is inappropriate.
- **Artifact activation** — supply application-managed dependencies when handlers cannot be constructed conventionally.
- **Registration policy** — register inline by default; choose event-types-only or deployment registration only if another process owns the remaining definitions.
- **Retry and reconnect** — bound retries for transient registration or session failure rather than retrying invalid definitions indefinitely.
- **Short-lived or serverless execution** — choose a workload preset rather than starting a permanent observer session for a job or function.
- **Artifact identity checks** — detect identity drift, accidental default IDs or incompatible event generations before running handlers.
- **Delivery policy** — select the event generation seen by handlers only when the workload requires a specific generation contract.
- **Observation streams** — multiplex compatible observers to share transport; customize observer concurrency only when needed to control load.
- **Storage defaults** — choose the read-model sink and graph sink separately; neither sets kernel event storage.
- **Naming and serialization** — align serialized fields and read-model names with the application's contracts.
- **Concurrency** — set the default append concurrency strategy when the application needs a common conflict boundary.
- **Unit-of-work lifecycle** — select the process-wide lifecycle policy when the application controls transaction boundaries.
- **Append context** — supply identity, causation, correlation, origin or enrichment from application context rather than reconstructing it at every write.
- **Reactor outcomes** — override result or error handling only when the application's reaction pipeline requires it.
- **Workload identity** — give deployments stable program and build identifiers for operations and occurrence attribution.
- **Diagnostics** — integrate application logging, traces or session notifications when diagnosing connection and processing failures.

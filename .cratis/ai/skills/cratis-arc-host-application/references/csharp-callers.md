# Gate a C# capability port

Use ASP.NET Core with `Cratis.Arc`. Assign a dedicated group port, configure the listener for it, then install **one** verified-caller configuration. Do not treat an authenticated web principal as a verified capability caller. The following fragments run inside `configureBuilder: arc => { ... }`; person directories, key material and adapters belong to the deployment.

## Select the gate

```csharp
arc.WithCapabilities(o => o.GatedEndpoints = new CapabilityEndpointSelector()
    .ForEndpointMetadata<DispatchCapability>());
```

Import `Cratis.Arc` for the builder extensions and `Cratis.Arc.Capabilities` for gate types. `EndpointGroup` defaults to `capabilities`; the group needs its own port assignment. Normally omit the selector: every request on that port requires verification. Use `ForRoutePattern(pattern)` for an exact route template, not a URL prefix. Metadata and pattern rules form a union; an empty selector is invalid and unresolved routes remain gated. Selection implies routing first; `GateAfterRouting` requests that ordering even for a whole-port gate. `AllowedPrincipalKinds` initially admits `Person` and `DelegatedActor`. For a workload-only group clear the set and add `CapabilityPrincipalKind.ClusterWorkload`. Test both an admitted and an unverified request on the group port.

## Choose one credential installation

- **Signed browser hop:** identify the exact target, supply an application person directory, admit a public P-256 key and enforce replay prevention. `WithTenantHeader(name)` aligns the signed tenant header with ingress. Use `UseNonceStore<TStore>()` for shared replay state across replicas; `UseProcessLocalNonceStore()` is only process-local.

```csharp
arc.WithVerifiedCallers(c => c.ForResource("dispatch", "dispatch-api", "production")
    .UsePersonDirectory<DispatchPeople>()
    .UseSignedForwardedIdentityV2(f => f.WithRealmIssuer(issuer)
        .AddPublicKey(keyId, publicKeyPem).UseNonceStore<SharedNonceStore>()));
```

- **Cluster workloads instead:** `arc.WithVerifiedCallers(c => c.ForResource(resource, audience, environment).UseWorkloadCallers(w => w.WithOptions(new WorkloadCallerOptions { Allowlist = new(entries) })));`. Map exact namespace, service-account name and UID, target resource and environment to a service principal and its scope and permission ceilings. Installation rejects an empty allowlist or missing reviewer-token and CA files. `ApiServer`, `ReviewerTokenPath`, `CaPath` default to the in-cluster Kubernetes API and mounted service-account token and CA. `RequestTimeout` defaults to five seconds, `CacheCapacity` to 1024 and `DeletedPodRejectionLatency` to 30 seconds. Do not compose this installation with PATs or browser forwarding.
- **Personal tokens instead:** reference `Cratis.Arc.PersonalAccessTokens`. Specify a supported format key (`direct`, `studio`, or `stage-` plus the application key), receiving target and directory. The default scope ceiling is empty; allow explicit non-administrative scopes. `MaximumLifetime` defaults to 90 days. Set `ReservedLegacyPrefixes` only to reject retired namespaces.

```csharp
arc.WithPersonalAccessTokens(new PatOptions("stage-dispatch") { AllowedScopes = ["dispatch.read"] },
    c => c.ForResource(resource, audience, environment).UsePersonDirectory<DispatchPeople>());
```

Provide production `IPatAuthority`, `IPatPolicy` and `IPatRecoveryEpoch` adapters; the fallbacks are unavailable, not permissive. `arc.UseDevelopmentPersonalAccessTokenAdapters()` from `Cratis.Arc.PersonalAccessTokens.Development` is for Development only. If signed browser callers must also issue/use tokens, configure signed forwarding and `AllowPersonalAccessTokenCallers()` inside the PAT callback, not via a second `WithVerifiedCallers` registration. For an MCP endpoint, use `arc.WithMcp()` from `Cratis.Arc.Mcp` and `cratis-arc-expose-mcp-operation` for tool selection.

# Backend quick start: hello chat

This page takes you from an empty ASP.NET Core application to a first chat response from
`Cratis.AI`. It registers the backend, seeds one provider, asks for a chat client by
purpose, and sends one message. Along the way it explains what a `LanguageModelPurpose` is and
how the package turns one into a concrete provider and model.

## What a purpose is

Your code never names a provider or a model. It names a **purpose**: what the call is for, such
as `"Conversation"` or `"IssueTriage"`. A `LanguageModelPurpose` is a string value. Any string is
a valid purpose, and you can write it directly where a purpose is expected:

```csharp
LanguageModelPurpose greeting = "Greeting";
```

Keeping provider and model choices out of your code means an operator can move a purpose to
another provider, a cheaper tier, or a pool without a code change.

### Which purposes exist

There is no fixed list you must pick from: you define the purposes your application needs. The
purposes the Cratis products use are collected as constants on `Cratis.AI.Agents.AgentPurposes`,
so you can reuse them instead of repeating strings:

`Conversation`, `IssueTriage`, `VisionGuardian`, `PlanGeneration`, `BuildFailureAnalysis`,
`WeeklyDigestAnalysis`, `AutoMergeClassification`, `WorkExecution`, `SecurityScreening`,
`ContentModeration`, `ContentCreation`, `ContentAuthoring`, `TaskExecution`, `BugFixing`,
`SupportTriage`, `SupportInvestigation`, `SupportReplyDrafting`, `SupportWorkItemAuthoring`, and
`SpeakingOpportunityScreening`.

### How a purpose becomes a provider and a model

A purpose resolves in three steps, all of them configuration you record through commands:

1. **Purpose to agent.** The `ConfigureAgent` command gives a purpose an agent: a name, a
   description, a `ModelTier` (`Fast`, `Balanced`, `Powerful` or `Premier`), and either one
   provider (`ProviderId`) or one pool of providers (`PoolId`).
2. **Agent to provider.** The agent's provider, or the member of its pool chosen at call time,
   serves the call.
3. **Tier to model.** Each provider maps tiers to concrete model names with the
   `SetAIProviderTierModels` command and its `TierModels` value. A tier you leave unmapped is
   filled in from the models the package discovers in the provider's catalog when the provider
   is added.

A purpose with no agent configured has nowhere to go: asking for it reports the agent as
unavailable, with a message that it has no AI provider or pool configured.

## Before you start

- A .NET 10 web application.
- A Chronicle server and MongoDB that your application can reach, for example both running
  locally on their default ports.
- An OpenAI API key, read from the `OPENAI_API_KEY` environment variable. Never put the key in
  source code or a committed configuration file.

Add the packages to the project:

```shell
dotnet add package Cratis
dotnet add package Cratis.Arc.MongoDB
dotnet add package Cratis.AI
```

## The complete example

Replace `Program.cs` with the following. Its three numbered parts are explained below.

```csharp
using Cratis.AI.Abstractions;
using Cratis.AI.Configuration;
using Cratis.AI.Configuration.Seeding;
using Cratis.AI.Conversations;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers;
using Cratis.AI.Providers.SettingTierModels;
using Cratis.Arc;
using Microsoft.Extensions.AI;

var builder = WebApplication.CreateBuilder(args);

var greeting = new LanguageModelPurpose("Greeting");

// 1. Register the backend. AddCratisAI must come before AddCratis.
// 2. Seed one provider and a purpose.
builder.Services.AddCratisAI(ai => ai.SeedOpenAIProvider(new SeededOpenAIProvider(
    "OpenAI",
    builder.Configuration["OPENAI_API_KEY"],
    [new SeededAgent(greeting, "Greeter", "Answers the hello-chat sample.", ModelTier.Fast)],
    TierModels.NotSet with { Fast = "gpt-4.1-mini" })));
builder.AddCratis(configureArcBuilder: arc => arc.WithMongoDB(mongo =>
{
    mongo.Server = "mongodb://localhost:27017";
    mongo.Database = "HelloChat";
}));

var app = builder.Build();
app.UseCratis();

// 3. Ask for a chat client by purpose and send one message.
app.MapGet("/hello", async (IAIChatClients chatClients) =>
{
    var response = await chatClients.For(greeting).GetResponseAsync("Say hello in one sentence.");
    return response.Text;
});

await app.RunAsync();
```

### 1. Register the backend

`AddCratisAI` registers the package. Call it before `AddCratis`, so Chronicle's type discovery
sees the package's events, projections and commands (see [Abstractions](./abstractions.md) for
why the order matters).

It also registers the two seams a first application would otherwise write itself:

- **An `IAIAgents` lookup**, `PurposeAgents`: one agent per purpose, identified by
  `AgentId.For(purpose)`, so every event a chat causes names the agent that caused it. Replace it
  with `ai.WithAgents<T>()` when your application looks its agents up.
- **A Chronicle `IIdentityProvider`**, the ASP.NET Core one, so events record who caused them. It
  is registered only when you have not registered one, so your own wins.

`AddCratis` with `WithMongoDB()` sets up Arc and Chronicle with MongoDB read models, and
`UseCratis()` adds them to the request pipeline. `WithMongoDB` needs the MongoDB server and
database name; the example sets them in code, and you can bind them from configuration instead.
Change the server address if your MongoDB does not run on `localhost:27017`.

### 2. Seed one provider and a purpose

Configuration is recorded as events, through the same commands an administration screen would
send. `SeedOpenAIProvider` sends them for you at startup:

- It adds an OpenAI provider named `OpenAI` with the key from `OPENAI_API_KEY`. The key comes
  from configuration and is never written to the log. When it is empty, nothing is seeded and a
  warning is logged.
- It maps the provider's `Fast` tier to the `gpt-4.1-mini` model. Start from `TierModels.NotSet`
  and set only the tiers you want to pin.
- It connects the `Greeting` purpose to an agent named `Greeter` that uses the `Fast` tier on that
  provider.

Seeding only creates. When the provider already exists a restart sends nothing, so anything an
administrator changed afterwards with `SetAIProviderTierModels` or `ConfigureAgent` is kept. The
provider is identified by its name, so renaming it in code seeds a second provider. The seed runs a
few seconds after startup and retries while Chronicle and the read models come up, so the first
request can arrive before it has finished.

Seeding runs with the package's own authority and has no endpoint, so only your server code can
trigger it. For production, prefer an administration screen or command endpoint that requires an
administrator, and remove the seed once the provider is administered by hand.

### 3. Ask for a chat client by purpose and send one message

`IAIChatClients.For(purpose)` returns a standard `Microsoft.Extensions.AI` `IChatClient` for
the provider and model the purpose resolves to. From there you use the ordinary `IChatClient`
API: `GetResponseAsync` sends the message and returns the response.

## Run it

1. Start Chronicle and MongoDB.
2. Set the key and start the application:

   ```shell
   export OPENAI_API_KEY="<your OpenAI API key>"
   dotnet run --environment Development
   ```

3. Ask for a greeting once the seed has run. Use the address `dotnet run` prints:

   ```shell
   curl http://localhost:5000/hello
   ```

The call prints the model's one-sentence greeting.

## Next steps

- [Architecture](./architecture.md) describes what each part of the package owns.
- [Abstractions](./abstractions.md) covers the seams a consumer implements, including
  `IAIAgents` and `IAgentExecution`.
- [Provider capacity](./provider-capacity.md) explains pools and how they choose a provider.

## Restrict outbound provider requests

Guarded egress is opt-in. Add `WithGuardedEgress` to your existing registration before registering Arc or Chronicle:

```csharp
builder.Services.AddCratisAI(ai => ai
    .WithGuardedEgress(builder.Configuration)
    .WithDecisions());
```

Configure policy in host-owned settings that tenants cannot edit:

```json
{
  "Cratis": {
    "AI": {
      "Egress": {
        "AllowedOrigins": [ { "Origin": "https://api.openai.com" } ],
        "DecisionEngineOrigins": [
          { "Origin": "http://decisions.internal:8080", "Destinations": ["10.10.12.4"] }
        ],
        "RequireCredentialBinding": false,
        "AllowNetworkIsolatedSubprocesses": false
      }
    }
  }
}
```

Specify the scheme, host, and port without a path. HTTPS entries without pins can reach only public addresses. HTTP requires exact IP pins. Link-local, metadata, and other special destinations that cannot be safely pinned remain blocked. The built-in engine uses only `DecisionEngineOrigins`; a tenant-configured Jev endpoint uses `AllowedOrigins`. An empty list denies every destination for that authority. Include all the vendor endpoints you use, such as token exchanges and usage APIs, not just completion endpoints.

Guarded HTTP connections check every DNS answer and connect directly to a checked numeric address. Normal TLS hostname and certificate validation still apply. Guarded requests do not follow redirects, use environment proxies, or download certificates during validation. Do not point a guarded registration at an HTTP redirect in place of the final service URL. Without `WithGuardedEgress`, existing requests, credentials, and worker launches are unchanged.

### Approve endpoints that tenants configure

With `WithGuardedEgress`, set `Cratis:AI:Egress:TenantEndpoints:Enabled` to let Azure OpenAI, OpenAI-compatible, and Z.AI providers use their tenant's configured endpoints without an operator edit or restart. `ProviderTypes` can narrow that set. Omit it to allow all three. Fixed vendor endpoints still use `AllowedOrigins`.

```json
{
  "Cratis": {
    "AI": {
      "Egress": {
        "TenantEndpoints": {
          "Enabled": true,
          "ProviderTypes": ["AzureOpenAI", "OpenAICompatible", "ZAI"],
          "PinnedOrigins": [
            {
              "Origin": "http://models.internal:11434",
              "Destinations": ["10.10.12.4"],
              "Namespaces": ["Example"]
            }
          ]
        }
      }
    }
  }
}
```

Approval follows the provider's stored endpoint and the current tenant. Each request rechecks that the provider still has the same type and origin in that tenant. HTTPS endpoints connect only to public addresses unless they have host-managed pins. HTTP and private destinations require exact address pins and an explicit list of tenant namespaces. Redirects are not followed. `AllowedOrigins` retains its host-wide behavior and cannot overlap with `PinnedOrigins`. `OutboundOriginPolicy.IsAllowed` checks only the host list.

### Bind credentials to their intended origins

An approved network origin is not authorization to send a provider's credential there. To enforce that authorization, inventory your provider slots first, then turn on `RequireCredentialBinding` and add entries to `CredentialBindings`:

```json
{
  "Namespace": "Example",
  "ProviderId": "46f38157-9011-446b-9faa-e818fc618a73",
  "ProviderType": "OpenAI",
  "Purpose": "Completion",
  "CredentialKind": "ApiKey",
  "Origin": "https://api.openai.com"
}
```

Use the actual tenant namespace and provider ID, including for seeded providers. For Jev, use its decision configuration ID `decision-engine`, provider type `DecisionEngine`, and purpose `Completion`. Choose `Completion`, `Listing`, `Usage`, or `Exchange` for each permitted use, and `ApiKey` or `Subscription` for the credential kind. These entries contain no secrets. A key may rotate in the same approved slot and origin; this is not approval for an individual key revision. Changing a provider's endpoint does not move its binding. A credentialed request without an approved slot fails; keyless requests still need an approved network destination. Pre-provider device sign-in uses only fixed vendor protocol endpoints. For a tenant-approved endpoint, no `CredentialBindings` entry is needed: the guard derives the binding from the current namespace, provider ID, and provider type. Static bindings still apply only to `AllowedOrigins`.

### Enforce policy outside the HTTP clients

`AllowNetworkIsolatedSubprocesses` is false by default. Before enabling it, confine the `claude` child in its own network namespace or container, without host networking or inherited proxy variables. Allow egress only to `https://api.anthropic.com:443` and any other approved Anthropic origins. Block metadata and private address ranges. Verify the restrictions independently, for example by confirming that a connection to a blocked address fails. The package checks the fixed vendor origin and any applicable binding before launch; it cannot validate the addresses the child dials.

If you cannot isolate the child yet, set `Cratis:AI:Egress:UnguardedSubprocessProviders` to `["Anthropic"]` to allow Claude subscription subprocesses without attesting isolation. This list is empty by default. `Anthropic` is currently the only supported name; other names fail at startup. The host warns at startup for each configured exemption and warns again whenever it authorizes an exempt launch.

An exempt subprocess has **no egress guard**. The package still checks the fixed vendor origin in `AllowedOrigins` and any required credential binding before launch, but those checks do not enforce where the child connects. Use the exemption only as a stopgap until the child is network-isolated. An exemption is not an isolation attestation: leave `AllowNetworkIsolatedSubprocesses` off until you independently verify isolation, then enable it and remove the exemption. HTTP calls, including Anthropic API-key requests, remain guarded.

Credentials handed to other processes, such as interpreters, coding-agent workers, and harness runners, are outside the HTTP guard. Confine these processes separately. Host-owned clients, direct constructors, and legacy static SDK helpers do not inherit the guard either. To use guarded reverse-proxy or discovery clients, follow [the reverse proxy guide](reverse-proxy.md#restrict-which-backends-the-proxy-can-reach). A tunneled connection also needs enforcement at the remote exit.

Studio and Direct can opt in independently. In Studio, add `WithGuardedEgress` to the existing `AddCratisAI` configuration and pin the built-in decision service separately from provider origins. Enable `TenantEndpoints` rather than adding tenant endpoints to `AllowedOrigins`. In Direct, configure the AI builder the same way and select the guarded proxy and discovery registrations where used. Before requiring static bindings in either host, inventory tenant namespaces and provider IDs, including seeded providers, and approve each required origin and purpose. No provider needs to re-enter its stored credential to opt in.

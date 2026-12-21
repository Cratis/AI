// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.AI.Abstractions;
using Cratis.AI.Configuration;
using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.OpenAI;
using Cratis.Arc.Tenancy;
using Cratis.Chronicle;
using Cratis.Chronicle.EventSequences.Concurrency;
using Cratis.Execution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Providers.Refreshing.for_SubscriptionCredentials.given;

public class all_dependencies : Specification
{
    protected SubscriptionCredentials _credentials;
    protected IOpenAISubscriptionTokens _tokens;
    protected IClaudeSubscriptionTokens _claude;
    protected AIProviderType _type = AIProviderType.OpenAICodex;
    protected IAIAlerts _alerts;
    protected AIProviderOptions _options;
    protected AIProviderId _provider;
    protected AIProviderApiKey _current = CredentialExpiringIn(TimeSpan.FromMinutes(1));
    protected EventSequenceNumber _revision = new(1);
    protected bool _refused;
    protected bool _storageUnavailable;
    protected EventSourceId? _recordedAgainst;
    protected readonly List<object> _published = [];
    protected readonly List<AppendedEvent> _staged = [];
    IChronicleClient _client;
    ITenantIdAccessor _tenants;

    protected static readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    /// <summary>
    /// A stored credential expiring at a given distance from now.
    /// </summary>
    /// <param name="expiresIn">How much life it has left.</param>
    /// <returns>The stored form.</returns>
    protected static AIProviderApiKey CredentialExpiringIn(TimeSpan expiresIn) =>
        new OpenAISubscriptionCredential("access", "refresh", _now.Add(expiresIn).ToUnixTimeMilliseconds(), "acct").ToApiKey();

    void Establish()
    {
        _provider = AIProviderId.New();
        _tokens = Substitute.For<IOpenAISubscriptionTokens>();
        _claude = Substitute.For<IClaudeSubscriptionTokens>();
        _alerts = Substitute.For<IAIAlerts>();
        _options = new AIProviderOptions();
        _client = Substitute.For<IChronicleClient>();
        _tenants = Substitute.For<ITenantIdAccessor>();
        var store = Substitute.For<IEventStore>();
        _client.GetEventStore(Arg.Any<EventStoreName>(), Arg.Any<EventStoreNamespaceName>()).Returns(store);
        _tenants.Current.Returns(new TenantId("tenant"));
        store.EventTypes.GetEventTypeFor(Arg.Any<Type>()).Returns(call => TypeFor(call.Arg<Type>()));
        store.ReadModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)_provider).Returns(_ => new ConfiguredAIProvider(_provider, _type, _current));
        store.EventLog.GetTailSequenceNumber((EventSourceId)_provider, filterEventTypes: Arg.Any<IEnumerable<EventType>>()).Returns(_ => _revision);
        store.EventLog.GetFromSequenceNumber(Arg.Any<EventSequenceNumber>(), (EventSourceId)_provider, Arg.Any<IEnumerable<EventType>>()).Returns(call =>
        {
            object refreshed = _type == AIProviderType.Anthropic
                ? new ClaudeSubscriptionCredentialRefreshed(_current)
                : new OpenAISubscriptionCredentialRefreshed(_current);
            var published = EventAt(_revision, refreshed);
            return _staged.Prepend(published).Where(item => item.Context.SequenceNumber.Value >= call.Arg<EventSequenceNumber>().Value &&
                call.Arg<IEnumerable<EventType>>().Contains(item.Context.EventType)).ToImmutableList();
        });
        store.EventLog.Append((EventSourceId)_provider, Arg.Any<object>(), concurrencyScope: Arg.Any<ConcurrencyScope>()).Returns(call =>
        {
            if (_storageUnavailable)
            {
                throw new InvalidOperationException("Recording unavailable");
            }

            if (call.Arg<ConcurrencyScope>().SequenceNumber != _revision)
            {
                return AppendResult.Failed(CorrelationId.New(), [new AppendError("Revision changed")]);
            }

            _staged.Add(EventAt(_revision.Next(), call.Arg<object>()));
            return new AppendResult();
        });
        store.EventLog.AppendMany((EventSourceId)_provider, Arg.Any<IEnumerable<object>>(), concurrencyScope: Arg.Any<ConcurrencyScope>()).Returns(call =>
        {
            if (_refused || call.Arg<ConcurrencyScope>().SequenceNumber != _revision)
            {
                return AppendManyResult.Failed(CorrelationId.New(), [new AppendError("Refused")]);
            }

            _recordedAgainst = call.Arg<EventSourceId>();
            _published.AddRange(call.Arg<IEnumerable<object>>());
            return new AppendManyResult();
        });
        _credentials = NewCredentials(NewRotation());
    }

    private protected ServiceProvider BuildServices() => new ServiceCollection()
        .AddCratisAI(_ => { })
        .AddLogging()
        .AddSingleton(_tokens)
        .AddSingleton(_claude)
        .AddSingleton(_client)
        .AddSingleton(_tenants)
        .AddSingleton(Options.Create(_options))
        .AddSingleton(Options.Create(new ChronicleClientOptions { EventStore = "store" }))
        .BuildServiceProvider(validateScopes: true);

    private protected SubscriptionCredentials Restart() => NewCredentials(NewRotation());

    SubscriptionRotation NewRotation() => new(_client, Options.Create(new ChronicleClientOptions { EventStore = "store" }), _tenants);

    SubscriptionCredentials NewCredentials(SubscriptionRotation rotation) =>
        new(rotation, _tokens, _claude, _alerts, Options.Create(_options), Substitute.For<ILogger<SubscriptionCredentials>>());

    static EventType TypeFor(Type type) => new(type.Name, EventTypeGeneration.First);

    static AppendedEvent EventAt(EventSequenceNumber revision, object content) => new(EventContext.Empty with { SequenceNumber = revision, EventType = TypeFor(content.GetType()) }, content);

    protected Task<AIProviderApiKey?> EnsureCurrent(AIProviderApiKey key)
    {
        _current = key;
        return _credentials.EnsureCurrent(_provider, key);
    }
}

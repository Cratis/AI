// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Claims;
using Cratis.AI.Providers.Copilot;
using Cratis.Arc.Authorization;
using Cratis.Arc.Http;
using Cratis.Arc.Tenancy;
using Cratis.Chronicle;
using Cratis.Chronicle.EventSequences.Concurrency;
using Cratis.Chronicle.ReadModels;
using Cratis.Execution;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Providers.SigningIn.given;

public class a_detached_sign_in : Specification
{
    protected readonly AIProviderId _provider = AIProviderId.New();
    protected readonly List<(EventSourceId Source, object Event)> _events = [];
    protected readonly List<(EventStoreName Store, EventStoreNamespaceName Namespace)> _destinations = [];
    protected readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected readonly IHttpRequestContextAccessor _requests = new HttpRequestContextAccessor();
    protected IChronicleClient _client;
    protected IEventStore _store;
    protected ITenantIdAccessor _tenants;
    protected IOptions<ChronicleClientOptions> _options;
    protected ConfiguredAIProvider? _current;
    protected ClaimsPrincipal _principal;
    protected IHttpRequestContext _request;
    protected bool _denied;
    protected bool _internalDuringRecording;
    protected IHttpRequestContext? _requestDuringRecording;
    protected ClaimsPrincipal? _principalDuringRecording;
    protected string? _ambientDuringRecording;
    protected bool _throwOnFirstFailure;
    protected bool _refuseCredentialAppend;
    protected bool _supersede;
    protected bool _changeCredential;
    protected bool _disconnectBeforeCompletion;
    protected Func<object, object> _persistStart = static started => started;
    protected int _batches;
    readonly List<AppendedEvent> _history = [];
    readonly TaskCompletionSource _committed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected int _failureAttempts;
    protected TenantId _tenant = new("sign-in-tenant");
    static readonly AppendError[] _credentialAppendErrors = [new("Refused")];
    readonly AsyncLocal<string?> _ambient = new();

    void Establish()
    {
        _principal = new(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Member")], "test"));
        _request = Substitute.For<IHttpRequestContext>();
        _client = Substitute.For<IChronicleClient>();
        _store = Substitute.For<IEventStore>();
        _tenants = Substitute.For<ITenantIdAccessor>();
        _options = Options.Create(new ChronicleClientOptions { EventStore = "sign-in-store" });
        _client.GetEventStore(Arg.Any<EventStoreName>(), Arg.Any<EventStoreNamespaceName>()).Returns(call =>
        {
            _destinations.Add((call.Arg<EventStoreName>(), call.Arg<EventStoreNamespaceName>()));
            return Task.FromResult(_store);
        });
        _store.ReadModels.GetInstanceById<ConfiguredAIProvider>(Arg.Any<ReadModelKey>()).Returns(_ => Task.FromResult(_current!));
        _store.EventTypes.GetEventTypeFor(Arg.Any<Type>()).Returns(call => TypeFor(call.Arg<Type>()));
        _store.EventLog.GetNextSequenceNumber().Returns(new EventSequenceNumber(1));
        _store.EventLog.GetTailSequenceNumber((EventSourceId)_provider, filterEventTypes: Arg.Any<IEnumerable<EventType>>()).Returns(new EventSequenceNumber(0));
        _store.EventLog.GetFromSequenceNumber(Arg.Any<EventSequenceNumber>(), (EventSourceId)_provider, Arg.Any<IEnumerable<EventType>>()).Returns(call => ReadCommitted(call.Arg<EventSequenceNumber>(), call.Arg<IEnumerable<EventType>>()));
        _store.EventLog.GetForEventSourceIdAndEventTypes((EventSourceId)_provider, Arg.Any<IEnumerable<EventType>>()).Returns(call => Read(call.Arg<IEnumerable<EventType>>()));
        _store.EventLog.Append(Arg.Any<EventSourceId>(), Arg.Any<object>(), concurrencyScope: Arg.Any<ConcurrencyScope>()).Returns(call =>
            Task.FromResult(Append(call.Arg<EventSourceId>(), call.Arg<object>())));
        _store.EventLog.AppendMany(Arg.Any<EventSourceId>(), Arg.Any<IEnumerable<object>>(), concurrencyScope: Arg.Any<ConcurrencyScope>()).Returns(call =>
        {
            if (_disconnectBeforeCompletion)
            {
                Commit(new Codex.OpenAICodexProviderDisconnected(AIProviderApiKey.NotSet));
            }

            if (_refuseCredentialAppend || call.Arg<ConcurrencyScope>().SequenceNumber != _history[^1].Context.SequenceNumber)
            {
                return Task.FromResult(AppendManyResult.Failed(CorrelationId.New(), _credentialAppendErrors));
            }

            _batches++;
            foreach (var item in call.Arg<IEnumerable<object>>())
            {
                Append(call.Arg<EventSourceId>(), item);
            }

            return Task.FromResult(new AppendManyResult());
        });
    }

    static EventType TypeFor(Type type) => new(type.Name, EventTypeGeneration.First);

    async Task<IImmutableList<AppendedEvent>> ReadCommitted(EventSequenceNumber from, IEnumerable<EventType> types)
    {
        await _committed.Task;
        return Read(types).Where(item => item.Context.SequenceNumber.Value >= from.Value).ToImmutableList();
    }

    IImmutableList<AppendedEvent> Read(IEnumerable<EventType> types) => _history.Where(item => types.Contains(item.Context.EventType)).ToImmutableList();

    void Commit(object item)
    {
        var context = EventContext.Empty with
        {
            EventType = TypeFor(item.GetType()),
            SequenceNumber = new EventSequenceNumber((ulong)_history.Count)
        };
        _history.Add(new(context, item));
    }

    AppendResult Append(EventSourceId source, object @event)
    {
        _internalDuringRecording = AIInternalExecution.IsActive;
        _requestDuringRecording = _requests.Current;
        _principalDuringRecording = new CurrentPrincipalAccessor(_requests).Current;
        _ambientDuringRecording = _ambient.Value;
        if (@event is CopilotSignInFailed or OpenAISubscriptionSignInFailed)
        {
            _failureAttempts++;
            if (_throwOnFirstFailure && _failureAttempts == 1)
            {
                throw new InvalidOperationException("Recording failed");
            }
        }

        _events.Add((source, @event));
        Commit(@event);
        if (@event is CopilotSignInCompleted or CopilotSignInFailed or OpenAISubscriptionSignInCompleted or OpenAISubscriptionSignInFailed or ProviderDeviceSignInSuperseded)
        {
            _finished.TrySetResult();
        }

        return new AppendResult();
    }

    protected async Task RunDetached(Func<Task<object>> begin)
    {
        _request.User = _principal;
        _requests.Current = _request;
        _ambient.Value = "request-only";
        _tenants.Current.Returns(_tenant);
        var policy = new AIManagementAuthorization(Substitute.For<IAIAdministrators>());
        _denied = !await policy.IsAuthorized(new(_principal, typeof(AIManagementAuthorization), new object()), CancellationToken.None);
        try
        {
            Commit(new Refreshing.OpenAISubscriptionCredentialRefreshed(AIProviderApiKey.NotSet));
            var started = _persistStart(await begin());
            Commit(started);
            if (_supersede)
            {
                Commit(started);
            }

            if (_changeCredential)
            {
                Commit(new Refreshing.OpenAISubscriptionCredentialRefreshed(AIProviderApiKey.NotSet));
            }

            _committed.TrySetResult();
            _requests.Current.ShouldEqual(_request);
            _request.User.ShouldEqual(_principal);
            _tenants.Current.Returns(new TenantId("different-tenant"));
            _requests.Current = null;
            _release.TrySetResult();
            await _finished.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            _requests.Current = null;
            _ambient.Value = null;
        }
    }
}

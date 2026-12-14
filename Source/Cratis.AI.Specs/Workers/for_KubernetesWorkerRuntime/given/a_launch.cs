// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Text.Json;
using Cratis.AI.Usage;
using k8s;
using k8s.Autorest;
using k8s.Models;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.given;

public class a_launch : Specification
{
    protected IKubernetesClientFactory _factory;
    protected IBatchV1Operations _batch;
    protected ICoreV1Operations _core;
    protected WorkerRuntimeOptions _options;
    protected WorkerJob _job;
    protected WorkerLaunchOutcome _outcome;
    protected V1Job _createdJob;
    protected V1Secret _createdSecret;
    protected V1Job? _currentJob;
    protected V1DeleteOptions? _deletion;
    protected string? _propagation;
    protected Func<V1Job, Task>? _beforeCreate;
    protected Action? _beforeDelete;
    protected Action? _afterCreate;
    protected Action? _afterActivate;
    protected Action<V1Secret>? _beforeSecretCreation;
    protected bool _wasSuspendedAtSecretCreation;
    protected bool _hadFilesAtActivation;

    static HttpOperationException Failure(HttpStatusCode status) => new("fixture cluster response")
    {
        Response = new HttpResponseMessageWrapper(new HttpResponseMessage(status), string.Empty)
    };

    void Establish()
    {
        _options = new WorkerRuntimeOptions();
        _job = new(AgentSessionId.New(), "image", new Dictionary<string, string>(), new Dictionary<string, string>());
        _batch = Substitute.For<IBatchV1Operations>();
        _core = Substitute.For<ICoreV1Operations>();
        _batch.ReadNamespacedJobWithHttpMessagesAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<string>>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new HttpOperationResponse<V1Job> { Body = _currentJob ?? throw Failure(HttpStatusCode.NotFound) }));
        _batch.DeleteNamespacedJobWithHttpMessagesAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<V1DeleteOptions>(), Arg.Any<string>(), Arg.Any<int?>(), Arg.Any<bool?>(), Arg.Any<bool?>(), Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<string>>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _beforeDelete?.Invoke();
            _deletion = call.Arg<V1DeleteOptions>();
            _propagation = call.ArgAt<string>(7);
            if (!Matches(_deletion?.Preconditions, _currentJob?.Metadata))
            {
                throw Failure(HttpStatusCode.Conflict);
            }
            _currentJob = null;
            return Task.FromResult(new HttpOperationResponse<V1Status> { Body = new V1Status() });
        });
        _core.CreateNamespacedSecretWithHttpMessagesAsync(Arg.Any<V1Secret>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<string>>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var secret = call.Arg<V1Secret>();
            _beforeSecretCreation?.Invoke(secret);
            _wasSuspendedAtSecretCreation = _currentJob?.Spec?.Suspend == true;
            _createdSecret = secret;
            return Task.FromResult(new HttpOperationResponse<V1Secret> { Body = _createdSecret });
        });
        _batch.CreateNamespacedJobWithHttpMessagesAsync(Arg.Any<V1Job>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<string>>>(), Arg.Any<CancellationToken>()).Returns(async call =>
        {
            var requested = call.Arg<V1Job>();
            if (_beforeCreate is not null)
            {
                await _beforeCreate(requested);
            }
            if (_currentJob is not null)
            {
                throw Failure(HttpStatusCode.Conflict);
            }
            requested.Metadata.Uid = "job-uid";
            requested.Metadata.ResourceVersion = "1";
            requested.Metadata.CreationTimestamp = DateTime.UtcNow;
            requested.Status = new V1JobStatus();
            _createdJob = requested;
            _currentJob = requested;
            _afterCreate?.Invoke();
            return new HttpOperationResponse<V1Job> { Body = requested };
        });
        _batch.PatchNamespacedJobWithHttpMessagesAsync(Arg.Any<V1Patch>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<bool?>(), Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<string>>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var patch = JsonElement.Parse((string)call.Arg<V1Patch>().Content);
            if (_currentJob is null || !Matches(patch[0], "/metadata/uid", _currentJob.Metadata.Uid) ||
                !Matches(patch[1], "/metadata/resourceVersion", _currentJob.Metadata.ResourceVersion))
            {
                throw Failure(HttpStatusCode.UnprocessableEntity);
            }
            if (patch[2].GetProperty("path").GetString() == "/spec/suspend")
            {
                _hadFilesAtActivation = _currentJob.Spec.Template.Spec.Volumes.Single(volume => volume.Secret is not null).Secret.SecretName == _createdSecret?.Metadata.Name;
                _currentJob.Spec.Suspend = patch[2].GetProperty("value").GetBoolean();
                _afterActivate?.Invoke();
            }
            return Task.FromResult(new HttpOperationResponse<V1Job> { Body = _currentJob });
        });
        _factory = Substitute.For<IKubernetesClientFactory>();
        _factory.Create().Returns(_ =>
        {
            var connection = Substitute.For<IKubernetes>();
            connection.BatchV1.Returns(_batch);
            connection.CoreV1.Returns(_core);
            return connection;
        });
    }

    static bool Matches(V1Preconditions? target, V1ObjectMeta? current) =>
        target is not null && current is not null && target.Uid == current.Uid &&
        (target.ResourceVersion ?? current.ResourceVersion) == current.ResourceVersion;

    static bool Matches(JsonElement operation, string path, string value) =>
        operation.GetProperty("op").GetString() == "test" && operation.GetProperty("path").GetString() == path && operation.GetProperty("value").GetString() == value;

    protected KubernetesWorkerRuntime Runtime() => new(Options.Create(_options), Microsoft.Extensions.Logging.Abstractions.NullLogger<KubernetesWorkerRuntime>.Instance, _factory);

    protected Task<WorkerLaunchOutcome> Start() => Runtime().Start(_job);

    protected int SecretCreations => _core.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(ICoreV1Operations.CreateNamespacedSecretWithHttpMessagesAsync));

    protected int SecretDeletions => _core.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(ICoreV1Operations.DeleteNamespacedSecretWithHttpMessagesAsync));
}

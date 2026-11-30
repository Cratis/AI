// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s;
using k8s.Autorest;
using k8s.Models;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_purging;

public class and_the_job_was_replaced_before_releasing_finalizers : given.a_launch
{
    string? _podSelector;

    void Establish()
    {
        var name = DockerWorkerRuntime.NameFor(_job.Session);
        _currentJob = new V1Job { Metadata = new V1ObjectMeta { Name = name, Uid = "purged-uid", ResourceVersion = "1" } };
        _beforeDelete = () => _currentJob!.Metadata.ResourceVersion = "2";
        _core.DeleteCollectionNamespacedPodWithHttpMessagesAsync(Arg.Any<string>(), Arg.Any<V1DeleteOptions>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int?>(), Arg.Any<bool?>(), Arg.Any<string>(), Arg.Any<int?>(), Arg.Any<bool?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<string>(), Arg.Any<int?>(), Arg.Any<bool?>(), Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<string>>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _podSelector = call.ArgAt<string>(7);
                _currentJob = new V1Job
                {
                    Metadata = new V1ObjectMeta { Name = name, Uid = "replacement-uid", ResourceVersion = "replacement-version", DeletionTimestamp = DateTime.UnixEpoch, Finalizers = ["example.com/retained"] }
                };
                return Task.FromResult(new HttpOperationResponse<V1Status> { Body = new V1Status() });
            });
    }

    Task Because() => Runtime().Purge(_job.Session);

    [Fact] void should_only_delete_the_pod_owned_by_the_purged_job() => _podSelector.ShouldEqual("controller-uid=purged-uid");
    [Fact] void should_not_strip_the_replacement_finalizer() => _batch.ReceivedCalls().Any(call => call.GetMethodInfo().Name == nameof(IBatchV1Operations.PatchNamespacedJobWithHttpMessagesAsync)).ShouldBeFalse();
    [Fact] void should_not_delete_any_secret_directly() => SecretDeletions.ShouldEqual(0);
}

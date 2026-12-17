// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s.Autorest;
using k8s.Models;
using NSubstitute;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_launching;

public class with_a_heavy_job_at_the_cap : given.a_launch
{
    void Establish()
    {
        _job = _job with { Size = WorkerSize.Heavy };
        _options.MaximumHeavyWorkers = 1;
        var pod = new V1Pod
        {
            Metadata = new V1ObjectMeta { Labels = new Dictionary<string, string> { ["job-name"] = "another-worker" } },
            Status = new V1PodStatus { Phase = "Running" }
        };
        _core.ListNamespacedPodWithHttpMessagesAsync(
            Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(),
            Arg.Any<int?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<string>(),
            Arg.Any<int?>(), Arg.Any<bool?>(), Arg.Any<bool?>(), Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<string>>>(),
            Arg.Any<CancellationToken>())
            .Returns(new HttpOperationResponse<V1PodList> { Body = new V1PodList { Items = [pod] } });
    }

    async Task Because() => _outcome = await Start();

    [Fact] void should_refuse_the_launch_so_it_can_be_retried() => _outcome.ShouldEqual(WorkerLaunchOutcome.RefusedByCluster);
    [Fact] void should_not_create_a_job() => _createdJob.ShouldBeNull();
    [Fact] void should_not_create_a_secret() => _createdSecret.ShouldBeNull();
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s;
using NSubstitute;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_launching;

public class with_a_heavy_job_and_no_cap : given.a_launch
{
    void Establish() => _job = _job with { Size = WorkerSize.Heavy };
    async Task Because() => _outcome = await Start();

    [Fact] void should_start_without_a_cap() => _outcome.ShouldEqual(WorkerLaunchOutcome.Started);
    [Fact] void should_not_list_pods() => _core.ReceivedCalls()
        .Any(call => call.GetMethodInfo().Name == nameof(ICoreV1Operations.ListNamespacedPodWithHttpMessagesAsync)).ShouldBeFalse();
}

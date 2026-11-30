// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s.Models;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_launching;

public class while_a_worker_is_terminating : given.a_launch
{
    void Establish() => _currentJob = new V1Job
    {
        Metadata = new V1ObjectMeta { Name = DockerWorkerRuntime.NameFor(_job.Session), Uid = "terminating-uid", ResourceVersion = "terminating-version", DeletionTimestamp = DateTime.UtcNow },
        Status = new V1JobStatus()
    };

    async Task Because() => _outcome = await Start();

    [Fact] void should_retry_later() => _outcome.ShouldEqual(WorkerLaunchOutcome.StillGoingAway);
    [Fact] void should_leave_the_terminating_worker_alone() => (_deletion is null && SecretCreations == 0 && SecretDeletions == 0).ShouldBeTrue();
}

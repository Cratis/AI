// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s.Models;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_launching;

public class with_a_completed_previous_worker : given.a_launch
{
    void Establish() => _currentJob = new V1Job
    {
        Metadata = new V1ObjectMeta { Name = DockerWorkerRuntime.NameFor(_job.Session), Uid = "completed-uid", ResourceVersion = "completed-version" },
        Status = new V1JobStatus { Succeeded = 1 }
    };

    async Task Because() => _outcome = await Start();

    [Fact] void should_redispatch_successfully() => _outcome.ShouldEqual(WorkerLaunchOutcome.Started);
    [Fact] void should_not_reuse_the_previous_secret() => _createdSecret.Metadata.Name.ShouldNotEqual(_currentJob!.Metadata.Name);
    [Fact] void should_leave_owned_legacy_secrets_to_garbage_collection() => SecretDeletions.ShouldEqual(0);
}

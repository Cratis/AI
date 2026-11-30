// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_launching;

public class with_a_lost_activation_response : given.a_launch
{
    void Establish() => _afterActivate = () => throw new HttpRequestException();

    async Task Because() => _outcome = await Start();

    [Fact] void should_recognize_the_already_started_job() => _outcome.ShouldEqual(WorkerLaunchOutcome.Started);
    [Fact] void should_not_delete_any_resources_as_rollback() => (_deletion is null && SecretDeletions == 0).ShouldBeTrue();
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s.Models;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_launching;

public class with_a_stale_reservation : given.a_launch
{
    WorkerLaunchOutcome _initial;
    WorkerLaunchOutcome _whileFresh;

    async Task Because()
    {
        _beforeSecretCreation = _ => throw new HttpRequestException();
        _initial = await Start();
        _whileFresh = await Start();
        _currentJob!.Metadata.CreationTimestamp = DateTime.UnixEpoch;
        _currentJob.Metadata.ResourceVersion = "stale-reservation";
        _beforeSecretCreation = null;
        _outcome = await Start();
    }

    [Fact] void should_refuse_when_it_cannot_confirm_file_delivery() => _initial.ShouldEqual(WorkerLaunchOutcome.RefusedByCluster);
    [Fact] void should_not_take_over_a_fresh_reservation() => _whileFresh.ShouldEqual(WorkerLaunchOutcome.StillGoingAway);
    [Fact] void should_conditionally_replace_the_stale_reservation() => _deletion!.Preconditions.ResourceVersion.ShouldEqual("stale-reservation");
    [Fact] void should_start_again_after_the_stale_reservation() => _outcome.ShouldEqual(WorkerLaunchOutcome.Started);
}

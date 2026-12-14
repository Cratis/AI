// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_stopping_a_fenced_attempt;

public class and_the_job_is_unstamped : given.a_stamped_job
{
    void Establish() => _currentJob = JobWithAttempt(null);

    Task Because() => StopFenced();

    [Fact] void should_report_the_worker_removed() => _outcome.ShouldEqual(WorkerFencedStopOutcome.Removed);
    [Fact] void should_only_target_the_observed_worker() => _deletion!.Preconditions.Uid.ShouldEqual("observed-uid");
}

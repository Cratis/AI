// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_stopping_a_fenced_attempt;

public class and_the_job_carries_another_attempt : given.a_stamped_job
{
    void Establish() => _currentJob = JobWithAttempt(Guid.NewGuid());

    Task Because() => StopFenced();

    [Fact] void should_report_the_worker_held_by_another_attempt() => _outcome.ShouldEqual(WorkerFencedStopOutcome.HeldByAnotherAttempt);
    [Fact] void should_not_request_deletion() => _deletion.ShouldBeNull();
    [Fact] void should_leave_the_worker_running() => _currentJob.ShouldNotBeNull();
}

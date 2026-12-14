// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_stopping_a_fenced_attempt;

public class and_a_new_attempt_replaces_the_observed_job : given.a_stamped_job
{
    void Establish()
    {
        _currentJob = JobWithAttempt(_fenced);
        var replacement = JobWithAttempt(Guid.NewGuid(), "replacement-uid");
        _beforeDelete = () => _currentJob = replacement;
    }

    Task Because() => StopFenced();

    [Fact] void should_report_the_observed_worker_already_gone() => _outcome.ShouldEqual(WorkerFencedStopOutcome.AlreadyGone);
    [Fact] void should_leave_the_new_attempt_running() => _currentJob!.Metadata.Uid.ShouldEqual("replacement-uid");
    [Fact] void should_not_retry_deletion() => _batch.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IBatchV1Operations.DeleteNamespacedJobWithHttpMessagesAsync)).ShouldEqual(1);
}

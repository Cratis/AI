// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_stopping_a_fenced_attempt;

public class and_there_is_no_job : given.a_stamped_job
{
    Task Because() => StopFenced();

    [Fact] void should_report_the_worker_already_gone() => _outcome.ShouldEqual(WorkerFencedStopOutcome.AlreadyGone);
    [Fact] void should_not_request_deletion() => _deletion.ShouldBeNull();
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s.Models;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_launching;

public class with_late_cleanup_of_a_completed_worker : given.a_launch
{
    void Establish()
    {
        var name = DockerWorkerRuntime.NameFor(_job.Session);
        _currentJob = new V1Job { Metadata = new V1ObjectMeta { Name = name, Uid = "previous-uid", ResourceVersion = "previous-version" }, Status = new V1JobStatus { Succeeded = 1 } };
        _beforeDelete = () => _currentJob = new V1Job { Metadata = new V1ObjectMeta { Name = name, Uid = "replacement-uid", ResourceVersion = "replacement-version" }, Status = new V1JobStatus { Active = 1 } };
    }

    async Task Because() => _outcome = await Start();

    [Fact] void should_recognize_the_winning_worker() => _outcome.ShouldEqual(WorkerLaunchOutcome.AlreadyRunning);
    [Fact] void should_only_delete_the_observed_incarnation() => _deletion!.Preconditions.Uid.ShouldEqual("previous-uid");
    [Fact] void should_only_delete_the_observed_revision() => _deletion!.Preconditions.ResourceVersion.ShouldEqual("previous-version");
    [Fact] void should_keep_the_winning_worker() => _currentJob!.Metadata.Uid.ShouldEqual("replacement-uid");
    [Fact] void should_leave_the_winners_files_untouched() => (SecretDeletions + SecretCreations).ShouldEqual(0);
}

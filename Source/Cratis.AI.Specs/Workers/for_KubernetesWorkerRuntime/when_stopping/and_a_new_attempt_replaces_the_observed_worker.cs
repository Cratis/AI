// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s.Models;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_stopping;

public class and_a_new_attempt_replaces_the_observed_worker : given.a_launch
{
    void Establish()
    {
        var name = DockerWorkerRuntime.NameFor(_job.Session);
        _currentJob = new V1Job { Metadata = new V1ObjectMeta { Name = name, Uid = "observed-uid", ResourceVersion = "observed-version" } };
        _beforeDelete = () => _currentJob = new V1Job { Metadata = new V1ObjectMeta { Name = name, Uid = "replacement-uid", ResourceVersion = "replacement-version" } };
    }

    Task Because() => Runtime().Stop(_job.Session);

    [Fact] void should_leave_the_new_attempt_running() => _currentJob!.Metadata.Uid.ShouldEqual("replacement-uid");
    [Fact] void should_only_target_the_observed_worker() => _deletion!.Preconditions.Uid.ShouldEqual("observed-uid");
    [Fact] void should_never_remove_files_by_session_name() => SecretDeletions.ShouldEqual(0);
}

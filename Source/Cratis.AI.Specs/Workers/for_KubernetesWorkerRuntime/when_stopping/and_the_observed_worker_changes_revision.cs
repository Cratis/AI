// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s.Models;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_stopping;

public class and_the_observed_worker_changes_revision : given.a_launch
{
    void Establish()
    {
        var name = DockerWorkerRuntime.NameFor(_job.Session);
        _currentJob = new V1Job { Metadata = new V1ObjectMeta { Name = name, Uid = "worker-uid", ResourceVersion = "1" } };
        _beforeDelete = () => _currentJob!.Metadata.ResourceVersion = "2";
    }

    Task Because() => Runtime().Stop(_job.Session);

    [Fact] void should_delete_the_worker() => _currentJob.ShouldBeNull();
}

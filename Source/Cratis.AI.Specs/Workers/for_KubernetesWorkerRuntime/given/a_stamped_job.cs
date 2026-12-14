// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s.Models;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.given;

public class a_stamped_job : a_launch
{
    const string Stamp = "TEST_ATTEMPT";

    protected WorkerAttempt _fenced = Guid.NewGuid();
    protected new WorkerFencedStopOutcome _outcome;

    protected V1Job JobWithAttempt(WorkerAttempt? attempt, string uid = "observed-uid") => new()
    {
        Metadata = new V1ObjectMeta { Name = DockerWorkerRuntime.NameFor(_job.Session), Uid = uid },
        Spec = new V1JobSpec
        {
            Template = new V1PodTemplateSpec
            {
                Spec = new V1PodSpec
                {
                    Containers =
                    [
                        new V1Container
                        {
                            Name = "worker",
                            Env = attempt is null ? null : [new V1EnvVar { Name = Stamp, Value = attempt.Value.ToString("D") }]
                        }
                    ]
                }
            }
        }
    };

    protected async Task StopFenced() =>
        _outcome = await Runtime().StopFenced(_job.Session, new(Stamp, new HashSet<WorkerAttempt> { _fenced }), TestContext.Current.CancellationToken);
}

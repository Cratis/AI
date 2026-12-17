// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using k8s.Autorest;
using k8s.Models;
using NSubstitute;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_launching;

public class with_a_heavy_job_below_the_cap : given.a_launch
{
    string _labelSelector;

    void Establish()
    {
        _job = _job with { Size = WorkerSize.Heavy };
        _options.MaximumHeavyWorkers = 2;
        _core.ListNamespacedPodWithHttpMessagesAsync(
            Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(),
            Arg.Any<int?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<string>(),
            Arg.Any<int?>(), Arg.Any<bool?>(), Arg.Any<bool?>(), Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<string>>>(),
            Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _labelSelector = call.ArgAt<string>(4);
                return new HttpOperationResponse<V1PodList>
                {
                    Body = new V1PodList
                    {
                        Items =
                        [
                            Pod("another-worker", "Running"),
                            Pod("finished-worker", "Succeeded"),
                            Pod(DockerWorkerRuntime.NameFor(_job.Session), "Running")
                        ]
                    }
                };
            });
    }

    async Task Because() => _outcome = await Start();

    [Fact] void should_start_when_only_other_unfinished_workers_count() => _outcome.ShouldEqual(WorkerLaunchOutcome.Started);
    [Fact] void should_list_only_heavy_worker_pods() => _labelSelector.ShouldContain("cratis.ai/worker-size=heavy");

    static V1Pod Pod(string jobName, string phase) => new()
    {
        Metadata = new V1ObjectMeta { Labels = new Dictionary<string, string> { ["job-name"] = jobName } },
        Status = new V1PodStatus { Phase = phase }
    };
}

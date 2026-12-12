// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Usage;
using k8s.Models;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_building_the_job_specification;

/// <summary>
/// A worker that is not the standard size says so on its pod, so an operator can tell the sizes apart on the cluster.
/// </summary>
public class and_the_worker_is_light : Specification
{
    V1Job _light;
    V1Job _standard;

    void Because()
    {
        var session = AgentSessionId.New();
        _light = KubernetesWorkerRuntime.BuildJobSpecification(Worker(session, WorkerSize.Light), resources: new WorkerResources("100m", null, "256Mi"));
        _standard = KubernetesWorkerRuntime.BuildJobSpecification(Worker(session, WorkerSize.Standard), resources: new WorkerResources("500m", null, "2Gi"));
    }

    [Fact] void should_label_the_pod_with_the_size() => _light.Spec.Template.Metadata.Labels[KubernetesWorkerRuntime.WorkerSizeLabel].ShouldEqual("light");
    [Fact] void should_keep_the_network_policy_identity() => _light.Spec.Template.Metadata.Labels["cratis.io/agent-workload"].ShouldEqual("worker");
    [Fact] void should_declare_the_light_resources() => _light.Spec.Template.Spec.Containers.Single().Resources.Requests["memory"].ToString().ShouldEqual("256Mi");
    [Fact] void should_not_label_a_standard_pod() => _standard.Spec.Template.Metadata.Labels.ContainsKey(KubernetesWorkerRuntime.WorkerSizeLabel).ShouldBeFalse();

    static WorkerJob Worker(AgentSessionId session, WorkerSize size) =>
        new(session, "cratis/ai-agents-pi:latest", new Dictionary<string, string>(), new Dictionary<string, string>()) { Size = size };
}

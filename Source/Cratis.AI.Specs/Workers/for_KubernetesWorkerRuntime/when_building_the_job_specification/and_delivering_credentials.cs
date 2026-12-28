// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Usage;
using k8s;
using k8s.Models;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_building_the_job_specification;

/// <summary>
/// The agent runs as the worker's own user, so a credentials file the entrypoint cannot delete is one
/// the agent can read.
/// </summary>
public class and_delivering_credentials : Specification
{
    static readonly WorkerResources _resources = new(CpuRequest: "500m", MemoryRequest: "1Gi", MemoryLimit: "4Gi");

    V1PodSpec _pod;
    V1Container _worker;
    V1Container _delivery;
    V1Volume _secret;
    V1VolumeMount _workerMount;

    void Because()
    {
        var job = new WorkerJob(AgentSessionId.New(), "cratis/ai-agents-claude:latest", new Dictionary<string, string>(), new Dictionary<string, string>());
        _pod = KubernetesWorkerRuntime.BuildJobSpecification(job, resources: _resources, scratch: new WorkerScratch("scratch", "30Gi")).Spec.Template.Spec;
        _worker = _pod.Containers.Single();
        _delivery = _pod.InitContainers[^1];
        _secret = _pod.Volumes.Single(volume => volume.Secret is not null);
        _workerMount = _worker.VolumeMounts.Single(mount => mount.MountPath == WorkerSecrets.Directory);
    }

    [Fact] void should_not_mount_the_secret_in_the_worker() => _worker.VolumeMounts.ShouldNotContain(mount => mount.Name == _secret.Name);
    [Fact] void should_let_the_worker_delete_what_it_was_handed() => _workerMount.ReadOnlyProperty.ShouldNotEqual(true);
    [Fact] void should_keep_the_credentials_in_memory() => _pod.Volumes.Single(volume => volume.Name == _workerMount.Name).EmptyDir.Medium.ShouldEqual("Memory");
    [Fact] void should_bound_the_memory() => _pod.Volumes.Single(volume => volume.Name == _workerMount.Name).EmptyDir.SizeLimit.ToString().ShouldEqual("16Mi");
    [Fact] void should_deliver_after_every_other_preparation() => _delivery.Name.ShouldEqual(KubernetesWorkerSecretDelivery.InitContainerName);
    [Fact]
    void should_mount_the_secret_read_only_where_it_is_delivered_from() =>
        _delivery.VolumeMounts.Single(mount => mount.Name == _secret.Name).ReadOnlyProperty.ShouldEqual(true);
    [Fact]
    void should_deliver_to_where_the_worker_reads() =>
        _delivery.VolumeMounts.ShouldContain(mount => mount.Name == _workerMount.Name && mount.MountPath == WorkerSecrets.Directory);
    [Fact] void should_deliver_with_the_worker_image() => _delivery.Image.ShouldEqual(_worker.Image);
    [Fact] void should_deliver_without_privilege_escalation() => _delivery.SecurityContext.AllowPrivilegeEscalation.ShouldEqual(false);
    [Fact]
    void should_declare_the_workers_resources() =>
        KubernetesYaml.Serialize(_delivery.Resources).ShouldEqual(KubernetesYaml.Serialize(_worker.Resources));
}

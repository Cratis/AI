// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_launching;

public class and_there_is_no_previous_worker : given.a_launch
{
    async Task Because() => _outcome = await Start();

    [Fact] void should_launch_successfully() => _outcome.ShouldEqual(WorkerLaunchOutcome.Started);
    [Fact] void should_keep_the_session_job_name() => _createdJob.Metadata.Name.ShouldEqual(DockerWorkerRuntime.NameFor(_job.Session));
    [Fact] void should_hold_the_job_until_its_secret_exists() => (_wasSuspendedAtSecretCreation && _hadFilesAtActivation).ShouldBeTrue();
    [Fact] void should_use_the_job_uid_to_own_its_secret() => _createdSecret.Metadata.OwnerReferences.Single().Uid.ShouldEqual(_createdJob.Metadata.Uid);
    [Fact] void should_not_share_the_legacy_secret_name() => _createdSecret.Metadata.Name.ShouldNotEqual(_createdJob.Metadata.Name);
    [Fact] void should_leave_any_unowned_legacy_secret_untouched() => SecretDeletions.ShouldEqual(0);
}

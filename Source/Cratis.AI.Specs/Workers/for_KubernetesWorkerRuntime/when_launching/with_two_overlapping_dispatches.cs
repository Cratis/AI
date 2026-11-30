// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_launching;

public class with_two_overlapping_dispatches : given.a_launch
{
    WorkerLaunchOutcome _secondOutcome;
    string? _firstSecretName;

    async Task Because()
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var proceed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _beforeCreate = async requested =>
        {
            _beforeCreate = null;
            _firstSecretName = requested.Spec.Template.Spec.Volumes.Single(volume => volume.Secret is not null).Secret.SecretName;
            arrived.SetResult();
            await proceed.Task;
        };
        var first = Start();

        // Both connections reach Create without having seen any existing Job.
        await Task.WhenAny(first, arrived.Task);
        try
        {
            _secondOutcome = await Start();
        }
        finally
        {
            proceed.SetResult();
        }
        _outcome = await first;
    }

    [Fact] void should_start_one_worker() => _secondOutcome.ShouldEqual(WorkerLaunchOutcome.Started);
    [Fact] void should_recognize_the_winning_worker() => _outcome.ShouldEqual(WorkerLaunchOutcome.AlreadyRunning);
    [Fact] void should_isolate_the_secret_names() => _createdSecret.Metadata.Name.ShouldNotEqual(_firstSecretName);
    [Fact] void should_only_create_the_winning_secret() => SecretCreations.ShouldEqual(1);
    [Fact] void should_not_try_to_remove_the_winner() => (_deletion is null && SecretDeletions == 0).ShouldBeTrue();
}

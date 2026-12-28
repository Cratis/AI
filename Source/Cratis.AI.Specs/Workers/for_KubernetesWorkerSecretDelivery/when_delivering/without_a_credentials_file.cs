// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_KubernetesWorkerSecretDelivery.when_delivering;

public class without_a_credentials_file : given.a_mounted_secret
{
    int _exit;

    void Establish() => Mount(WorkerSecrets.ReadyFileName, string.Empty);

    void Because() => _exit = Deliver();

    [Fact] void should_not_let_the_worker_start() => _exit.ShouldNotEqual(0);
}

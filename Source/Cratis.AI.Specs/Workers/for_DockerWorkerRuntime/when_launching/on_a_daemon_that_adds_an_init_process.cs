// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Docker.DotNet.Models;
using NSubstitute;

namespace Cratis.AI.Workers.for_DockerWorkerRuntime.when_launching;

public class on_a_daemon_that_adds_an_init_process : given.a_launch
{
    Task Because() => Launch();

    [Fact] void should_keep_the_entrypoint_as_the_first_process() => _client.Containers.Received().CreateContainerAsync(Arg.Is<CreateContainerParameters>(spec => spec.HostConfig.Init == false), Arg.Any<CancellationToken>());
}

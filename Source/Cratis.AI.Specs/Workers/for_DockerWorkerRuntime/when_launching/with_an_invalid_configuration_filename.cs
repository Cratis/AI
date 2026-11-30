// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Docker.DotNet.Models;

namespace Cratis.AI.Workers.for_DockerWorkerRuntime.when_launching;

public class with_an_invalid_configuration_filename : given.a_launch
{
    void Establish() => _job = _job with { ConfigurationFiles = new Dictionary<string, string> { [WorkerSecrets.ReadyFileName] = "synthetic-content" } };
    Task Because() => Launch();
    [Fact] void should_refuse_launch() => _error.ShouldBeOfExactType<DockerWorkerLaunchFailed>();
    [Fact] void should_refuse_before_container_creation() => _client.Containers.DidNotReceive().CreateContainerAsync(Arg.Any<CreateContainerParameters>(), Arg.Any<CancellationToken>());
}

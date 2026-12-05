// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Usage;
using Docker.DotNet;
using Docker.DotNet.Models;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Workers.for_DockerWorkerRuntime;

public class when_checking_for_leftovers : Specification
{
    [Theory]
    [InlineData(HttpStatusCode.NotFound, false, WorkerPresence.Absent)]
    [InlineData(HttpStatusCode.OK, true, WorkerPresence.Running)]
    [InlineData(HttpStatusCode.OK, false, WorkerPresence.Exited)]
    [InlineData(HttpStatusCode.ServiceUnavailable, false, WorkerPresence.Unknown)]
    async Task should_distinguish_leftovers_from_a_missing_or_unreachable_container(HttpStatusCode inspect, bool running, WorkerPresence expected)
    {
        var containers = Substitute.For<IContainerOperations>();
        containers.InspectContainerAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(_ => inspect == HttpStatusCode.OK
            ? Task.FromResult(new ContainerInspectResponse { State = new State { Running = running } })
            : Task.FromException<ContainerInspectResponse>(new DockerApiException(inspect, "Fixture daemon response")));
        var runtime = Runtime(containers);

        (await runtime.GetPresence(AgentSessionId.New(), TestContext.Current.CancellationToken)).ShouldEqual(expected);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, WorkerPurgeOutcome.NothingToRemove)]
    [InlineData(HttpStatusCode.NoContent, WorkerPurgeOutcome.Removed)]
    [InlineData(HttpStatusCode.Forbidden, WorkerPurgeOutcome.Failed)]
    async Task should_report_whether_cleanup_removed_the_container(HttpStatusCode remove, WorkerPurgeOutcome expected)
    {
        var containers = Substitute.For<IContainerOperations>();
        containers.StopContainerAsync(Arg.Any<string>(), Arg.Any<ContainerStopParameters>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<bool>(new DockerApiException(HttpStatusCode.NotFound, "Fixture daemon response")));
        containers.RemoveContainerAsync(Arg.Any<string>(), Arg.Any<ContainerRemoveParameters>(), Arg.Any<CancellationToken>())
            .Returns(_ => remove == HttpStatusCode.NoContent
                ? Task.CompletedTask
                : Task.FromException(new DockerApiException(remove, "Fixture daemon response")));
        var runtime = Runtime(containers);

        (await runtime.PurgeWithOutcome(AgentSessionId.New(), TestContext.Current.CancellationToken)).ShouldEqual(expected);
    }

    [Fact]
    async Task should_propagate_cancellation_during_cleanup()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var containers = Substitute.For<IContainerOperations>();
        containers.RemoveContainerAsync(Arg.Any<string>(), Arg.Any<ContainerRemoveParameters>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await cancellation.CancelAsync();
                call.Arg<CancellationToken>().ThrowIfCancellationRequested();
            });
        var runtime = Runtime(containers);

        var exception = await Catch.Exception(() => runtime.PurgeWithOutcome(AgentSessionId.New(), cancellation.Token));

        exception.ShouldBeOfExactType<OperationCanceledException>();
    }

    static IWorkerRuntime Runtime(IContainerOperations containers)
    {
        var client = Substitute.For<IDockerClient>();
        client.Containers.Returns(containers);
        return new DockerWorkerRuntime(Options.Create(new WorkerRuntimeOptions()), Microsoft.Extensions.Logging.Abstractions.NullLogger<DockerWorkerRuntime>.Instance, clientFactory: () => client);
    }
}

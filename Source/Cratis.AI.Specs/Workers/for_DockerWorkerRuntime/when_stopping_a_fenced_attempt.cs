// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Usage;
using Docker.DotNet;
using Docker.DotNet.Models;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Workers.for_DockerWorkerRuntime;

public class when_stopping_a_fenced_attempt : Specification
{
    const string Stamp = "TEST_ATTEMPT";
    const string ObservedId = "observed-id";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    async Task should_remove_the_observed_container_by_id(bool stamped)
    {
        var session = AgentSessionId.New();
        WorkerAttempt attempt = Guid.NewGuid();
        var containers = ObservedContainer(session, stamped ? attempt : null);

        var outcome = await Runtime(containers).StopFenced(session, Fence(attempt), TestContext.Current.CancellationToken);

        outcome.ShouldEqual(WorkerFencedStopOutcome.Removed);
        Received.InOrder(() =>
        {
            _ = containers.StopContainerAsync(ObservedId, Arg.Is<ContainerStopParameters>(parameters => parameters.WaitBeforeKillSeconds == 30), Arg.Any<CancellationToken>());
            _ = containers.RemoveContainerAsync(ObservedId, Arg.Is<ContainerRemoveParameters>(parameters => parameters.Force == true), Arg.Any<CancellationToken>());
        });
        var name = DockerWorkerRuntime.NameFor(session);
        await containers.DidNotReceive().StopContainerAsync(name, Arg.Any<ContainerStopParameters>(), Arg.Any<CancellationToken>());
        await containers.DidNotReceive().RemoveContainerAsync(name, Arg.Any<ContainerRemoveParameters>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    async Task should_leave_a_container_of_another_attempt()
    {
        var session = AgentSessionId.New();
        var containers = ObservedContainer(session, Guid.NewGuid());

        var outcome = await Runtime(containers).StopFenced(session, Fence(Guid.NewGuid()), TestContext.Current.CancellationToken);

        outcome.ShouldEqual(WorkerFencedStopOutcome.HeldByAnotherAttempt);
        await containers.DidNotReceive().StopContainerAsync(Arg.Any<string>(), Arg.Any<ContainerStopParameters>(), Arg.Any<CancellationToken>());
        await containers.DidNotReceive().RemoveContainerAsync(Arg.Any<string>(), Arg.Any<ContainerRemoveParameters>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    async Task should_report_a_missing_container_as_gone(bool missing_on_inspect)
    {
        var session = AgentSessionId.New();
        var containers = ObservedContainer(session, null);
        var failure = new DockerApiException(HttpStatusCode.NotFound, "Fixture daemon response");
        if (missing_on_inspect)
        {
            containers.InspectContainerAsync(DockerWorkerRuntime.NameFor(session), Arg.Any<CancellationToken>())
                .Returns(Task.FromException<ContainerInspectResponse>(failure));
        }
        else
        {
            containers.RemoveContainerAsync(ObservedId, Arg.Any<ContainerRemoveParameters>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromException(failure));
        }

        (await Runtime(containers).StopFenced(session, Fence(Guid.NewGuid()), TestContext.Current.CancellationToken)).ShouldEqual(WorkerFencedStopOutcome.AlreadyGone);
    }

    [Fact]
    async Task should_report_a_refused_removal_as_failed()
    {
        var session = AgentSessionId.New();
        var containers = ObservedContainer(session, null);
        containers.RemoveContainerAsync(ObservedId, Arg.Any<ContainerRemoveParameters>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new DockerApiException(HttpStatusCode.Forbidden, "Fixture daemon response")));

        (await Runtime(containers).StopFenced(session, Fence(Guid.NewGuid()), TestContext.Current.CancellationToken)).ShouldEqual(WorkerFencedStopOutcome.Failed);
    }

    static WorkerAttemptFence Fence(WorkerAttempt attempt) => new(Stamp, new HashSet<WorkerAttempt> { attempt });

    static IContainerOperations ObservedContainer(AgentSessionId session, WorkerAttempt? stamp)
    {
        var containers = Substitute.For<IContainerOperations>();
        containers.InspectContainerAsync(DockerWorkerRuntime.NameFor(session), Arg.Any<CancellationToken>()).Returns(new ContainerInspectResponse
        {
            ID = ObservedId,
            Config = new() { Env = stamp is null ? [] : [$"{Stamp}={stamp.Value:D}"] }
        });
        return containers;
    }

    static IWorkerRuntime Runtime(IContainerOperations containers)
    {
        var client = Substitute.For<IDockerClient>();
        client.Containers.Returns(containers);
        return new DockerWorkerRuntime(Options.Create(new WorkerRuntimeOptions()), Microsoft.Extensions.Logging.Abstractions.NullLogger<DockerWorkerRuntime>.Instance, clientFactory: () => client);
    }
}

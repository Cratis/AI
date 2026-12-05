// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Usage;
using k8s;
using k8s.Autorest;
using k8s.Models;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime;

public class when_checking_for_leftovers : Specification
{
    [Theory]
    [InlineData(1, 0, 0, WorkerPresence.Running)]
    [InlineData(0, 0, 0, WorkerPresence.Running)]
    [InlineData(0, 1, 0, WorkerPresence.Exited)]
    [InlineData(0, 0, 1, WorkerPresence.Exited)]
    async Task should_distinguish_leftovers_from_a_running_job(int active, int succeeded, int failed, WorkerPresence expected)
    {
        var session = AgentSessionId.New();
        var runtime = Runtime(session, new V1JobStatus { Active = active, Succeeded = succeeded, Failed = failed });

        (await runtime.GetPresence(session, TestContext.Current.CancellationToken)).ShouldEqual(expected);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, WorkerPresence.Absent)]
    [InlineData(HttpStatusCode.ServiceUnavailable, WorkerPresence.Unknown)]
    async Task should_distinguish_a_missing_job_from_an_unreachable_cluster(HttpStatusCode read, WorkerPresence expected)
    {
        var session = AgentSessionId.New();
        var runtime = Runtime(session, new V1JobStatus(), new Responses(Read: read));

        (await runtime.GetPresence(session, TestContext.Current.CancellationToken)).ShouldEqual(expected);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, WorkerPurgeOutcome.NothingToRemove)]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.NotFound, HttpStatusCode.NotFound, WorkerPurgeOutcome.NothingToRemove)]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.NotFound, WorkerPurgeOutcome.Removed)]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.NotFound, HttpStatusCode.OK, WorkerPurgeOutcome.Removed)]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.OK, WorkerPurgeOutcome.Failed)]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.Forbidden, HttpStatusCode.OK, WorkerPurgeOutcome.Failed)]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.Forbidden, WorkerPurgeOutcome.Failed)]
    async Task should_report_whether_cleanup_removed_resources(HttpStatusCode read, HttpStatusCode deleteJob, HttpStatusCode deletePods, WorkerPurgeOutcome expected)
    {
        var session = AgentSessionId.New();
        var runtime = Runtime(session, new V1JobStatus { Succeeded = 1 }, new Responses(read, deleteJob, deletePods));

        (await runtime.PurgeWithOutcome(session, TestContext.Current.CancellationToken)).ShouldEqual(expected);
    }

    [Fact]
    async Task should_propagate_cancellation_during_cleanup()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var session = AgentSessionId.New();
        var runtime = Runtime(session, new V1JobStatus { Failed = 1 }, beforeDeletingPods: cancellation.CancelAsync);

        var exception = await Catch.Exception(() => runtime.PurgeWithOutcome(session, cancellation.Token));

        exception.ShouldBeOfExactType<OperationCanceledException>();
    }

    static IWorkerRuntime Runtime(
        AgentSessionId session,
        V1JobStatus status,
        Responses? responses = null,
        Func<Task>? beforeDeletingPods = null)
    {
        responses ??= new Responses();
        var read = responses.Read;
        var batch = Substitute.For<IBatchV1Operations>();
        var core = Substitute.For<ICoreV1Operations>();
        var job = new V1Job
        {
            Metadata = new V1ObjectMeta { Name = DockerWorkerRuntime.NameFor(session), Uid = "worker-uid" },
            Status = status
        };
        batch.ReadNamespacedJobWithHttpMessagesAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<string>>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Respond(read, job));
        batch.DeleteNamespacedJobWithHttpMessagesAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<V1DeleteOptions>(), Arg.Any<string>(), Arg.Any<int?>(), Arg.Any<bool?>(), Arg.Any<bool?>(), Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<string>>>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                if (responses.DeleteJob is HttpStatusCode.OK or HttpStatusCode.NotFound)
                {
                    read = HttpStatusCode.NotFound;
                }
                return Respond(responses.DeleteJob, new V1Status());
            });
        core.DeleteCollectionNamespacedPodWithHttpMessagesAsync(Arg.Any<string>(), Arg.Any<V1DeleteOptions>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int?>(), Arg.Any<bool?>(), Arg.Any<string>(), Arg.Any<int?>(), Arg.Any<bool?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool?>(), Arg.Any<string>(), Arg.Any<int?>(), Arg.Any<bool?>(), Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<string>>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                if (beforeDeletingPods is not null)
                {
                    await beforeDeletingPods();
                }
                call.Arg<CancellationToken>().ThrowIfCancellationRequested();
                return await Respond(responses.DeletePods, new V1Status());
            });
        var client = Substitute.For<IKubernetes>();
        client.BatchV1.Returns(batch);
        client.CoreV1.Returns(core);
        var factory = Substitute.For<IKubernetesClientFactory>();
        factory.Create().Returns(client);
        return new KubernetesWorkerRuntime(Options.Create(new WorkerRuntimeOptions()), Microsoft.Extensions.Logging.Abstractions.NullLogger<KubernetesWorkerRuntime>.Instance, factory);
    }

    static Task<HttpOperationResponse<T>> Respond<T>(HttpStatusCode status, T body) => status == HttpStatusCode.OK
        ? Task.FromResult(new HttpOperationResponse<T> { Body = body })
        : Task.FromException<HttpOperationResponse<T>>(new HttpOperationException("Fixture cluster response")
        {
            Response = new HttpResponseMessageWrapper(new HttpResponseMessage(status), string.Empty)
        });

    sealed record Responses(
        HttpStatusCode Read = HttpStatusCode.OK,
        HttpStatusCode DeleteJob = HttpStatusCode.OK,
        HttpStatusCode DeletePods = HttpStatusCode.OK);
}

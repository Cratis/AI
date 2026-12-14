// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Usage;

namespace Cratis.AI.Workers.for_IWorkerRuntime;

public class when_using_a_legacy_runtime : Specification
{
    [Theory]
    [InlineData(true, WorkerPresence.Running)]
    [InlineData(false, WorkerPresence.Exited)]
    [InlineData(null, WorkerPresence.Unknown)]
    async Task should_report_presence_without_claiming_absence(bool? alive, WorkerPresence expected)
    {
        IWorkerRuntime runtime = new LegacyRuntime(alive, () => Task.CompletedTask);

        (await runtime.GetPresence(AgentSessionId.New(), TestContext.Current.CancellationToken)).ShouldEqual(expected);
    }

    [Fact]
    async Task should_report_completed_cleanup_as_unconfirmed()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        IWorkerRuntime runtime = new LegacyRuntime(null, () => completion.Task);

        var cleanup = runtime.PurgeWithOutcome(AgentSessionId.New(), TestContext.Current.CancellationToken);
        cleanup.IsCompleted.ShouldBeFalse();
        completion.SetResult();

        (await cleanup).ShouldEqual(WorkerPurgeOutcome.Unconfirmed);
    }

    [Fact]
    async Task should_report_cleanup_errors_as_failure()
    {
        IWorkerRuntime runtime = new LegacyRuntime(null, () => Task.FromException(new HttpRequestException()));

        (await runtime.PurgeWithOutcome(AgentSessionId.New(), TestContext.Current.CancellationToken)).ShouldEqual(WorkerPurgeOutcome.Failed);
    }

    [Fact]
    async Task should_propagate_cancellation_even_when_legacy_cleanup_swallows_it()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        IWorkerRuntime runtime = new LegacyRuntime(null, cancellation.CancelAsync);

        var exception = await Catch.Exception(() => runtime.PurgeWithOutcome(AgentSessionId.New(), cancellation.Token));

        exception.ShouldBeOfExactType<OperationCanceledException>();
    }

    [Fact]
    async Task should_not_fence_without_support()
    {
        IWorkerRuntime runtime = new LegacyRuntime(null, () => throw new InvalidOperationException());
        var fence = new WorkerAttemptFence("TEST_ATTEMPT", new HashSet<WorkerAttempt> { Guid.NewGuid() });

        (await runtime.StopFenced(AgentSessionId.New(), fence, TestContext.Current.CancellationToken)).ShouldEqual(WorkerFencedStopOutcome.Unsupported);
    }

    sealed class LegacyRuntime(bool? alive, Func<Task> purge) : IWorkerRuntime
    {
        public Task<WorkerLaunchOutcome> Start(WorkerJob job, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool?> IsAlive(AgentSessionId session, CancellationToken cancellationToken = default) => Task.FromResult(alive);

        public Task<bool?> HasStarted(AgentSessionId session, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task Stop(AgentSessionId session, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task Purge(AgentSessionId session, CancellationToken cancellationToken = default) => purge();

        public IAsyncEnumerable<string> StreamLogs(AgentSessionId session, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task SendInput(AgentSessionId session, string text, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Usage;

namespace Cratis.AI.Workers;

/// <summary>
/// Defines the runtime that launches worker containers for agent sessions. Implementations bind to
/// the environment a consumer runs in: the local Docker daemon when running and testing locally,
/// Kubernetes in production. Ported from Direct's <c>Work.Workers.IWorkerRuntime</c> (plan Section
/// 5.6) - every doc comment here, including the incident dates, is preserved verbatim from Direct's
/// original as the plan instructs, with <c>WorkId</c> generalized to <see cref="AgentSessionId"/>.
/// </summary>
public interface IWorkerRuntime
{
    /// <summary>
    /// Launches a worker container for an agent session. The container runs to completion on its own
    /// and reports progress back through the callback URL in its environment.
    /// </summary>
    /// <param name="job">The worker job to launch.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> for the operation.</param>
    /// <returns>
    /// The <see cref="WorkerLaunchOutcome"/> - every anticipated outcome is a value here, not an
    /// exception, per <c>.cratis/ai/rules/csharp.md</c>'s "Exceptions" section. A thrown exception
    /// from this method means something genuinely unrecoverable happened - a bug, a violated
    /// invariant - not one of the ordinary "try again later" outcomes <see cref="WorkerLaunchOutcome"/>
    /// already names.
    /// </returns>
    Task<WorkerLaunchOutcome> Start(WorkerJob job, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the worker for an agent session is still alive.
    /// </summary>
    /// <remarks>
    /// A worker reports its own outcome, so work that is running has a container that intends to
    /// call back. When the container dies without reporting - an OOM kill, a node eviction, a crash
    /// - nothing ever arrives and the work sits running, holding a concurrency slot, until a duration
    /// sweep gives up on it hours later. Asking the runtime turns that from a guess based on elapsed
    /// time into an answer.
    /// <para>
    /// <see langword="null"/> means the runtime cannot tell - it could not be reached, or it has no
    /// record either way. That is deliberately distinct from <see langword="false"/>: "I do not
    /// know" must never be read as "it is dead", or a runtime hiccup would fail work that is
    /// perfectly healthy.
    /// </para>
    /// </remarks>
    /// <param name="session">The identity of the agent session whose worker to ask about.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> for the operation.</param>
    /// <returns><see langword="true"/> when alive, <see langword="false"/> when gone, <see langword="null"/> when unknown.</returns>
    Task<bool?> IsAlive(AgentSessionId session, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether an agent session has a running worker, leftovers, or no worker resources.
    /// </summary>
    /// <remarks>
    /// <see cref="WorkerPresence.Absent"/> means there is nothing to clean up.
    /// <see cref="WorkerPresence.Unknown"/> must never be treated as "dead". The default
    /// implementation cannot prove absence from <see cref="IsAlive"/> and reports
    /// <see cref="WorkerPresence.Exited"/> for a worker that is no longer alive.
    /// </remarks>
    /// <param name="session">The identity of the agent session whose worker to ask about.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> for the operation.</param>
    /// <returns>The observed <see cref="WorkerPresence"/>.</returns>
    async Task<WorkerPresence> GetPresence(AgentSessionId session, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var alive = await IsAlive(session, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return alive switch
        {
            true => WorkerPresence.Running,
            false => WorkerPresence.Exited,
            null => WorkerPresence.Unknown
        };
    }

    /// <summary>
    /// Whether the worker for an agent session has actually started running, as distinct from merely
    /// having been asked for.
    /// </summary>
    /// <remarks>
    /// A worker can be stuck between "launched" and "running" for a long time without dying - a
    /// container stuck in <c>ContainerCreating</c> behind a mount that never completes is not dead,
    /// it never started, and every other signal this runtime exposes reads the same for both. On
    /// 2026-09-02 an unreachable NFS export left six worker pods that way for up to 92 minutes, with
    /// nothing distinguishing them from pods about to start normally.
    /// <para>
    /// <see langword="false"/> means confirmed not started yet (still <c>Pending</c>).
    /// <see langword="true"/> means it has, or the runtime has no comparable "still creating" phase to
    /// report (a local Docker container, for instance). <see langword="null"/> means the runtime
    /// cannot tell - never treated as "not started", for the same reason <see cref="IsAlive"/>'s
    /// <see langword="null"/> is never treated as "dead".
    /// </para>
    /// </remarks>
    /// <param name="session">The identity of the agent session whose worker to ask about.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> for the operation.</param>
    /// <returns><see langword="true"/> when started, <see langword="false"/> when confirmed not yet, <see langword="null"/> when unknown.</returns>
    Task<bool?> HasStarted(AgentSessionId session, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops and removes the worker for an agent session. Best effort - a worker that already
    /// finished or was cleaned up is not an error.
    /// </summary>
    /// <remarks>Use <see cref="StopFenced"/> when only specific launch attempts may be stopped.</remarks>
    /// <param name="session">The identity of the agent session whose worker to stop.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> for the operation.</param>
    /// <returns>Awaitable task.</returns>
    Task Stop(AgentSessionId session, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops a session's observed worker if it is unstamped or belongs to an attempt in the fence.
    /// </summary>
    /// <remarks>
    /// Reads the workload holding the session's name once and leaves it alone if its stamp identifies
    /// an attempt outside <see cref="WorkerAttemptFence.Attempts"/>. Otherwise removes exactly the
    /// observed instance by immutable identity, with the same grace as <see cref="Stop"/>. Never
    /// retries against a replacement. Read errors other than "not found" propagate.
    /// The default implementation does nothing and returns <see cref="WorkerFencedStopOutcome.Unsupported"/>,
    /// so a runtime that cannot read stamps never breaks the fence.
    /// </remarks>
    /// <param name="session">The identity of the agent session whose worker to stop.</param>
    /// <param name="fence">The attempt stamp variable and set of attempts the caller can stop.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> for the operation.</param>
    /// <returns>The outcome of the fenced stop.</returns>
    Task<WorkerFencedStopOutcome> StopFenced(AgentSessionId session, WorkerAttemptFence fence, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(WorkerFencedStopOutcome.Unsupported);
    }

    /// <summary>
    /// Removes every trace of an agent session's worker, including one the runtime cannot shut down
    /// cleanly, so the name it holds is free for the next attempt.
    /// </summary>
    /// <remarks>
    /// <see cref="Stop"/> asks politely and accepts "not yet" - which is right while the worker is
    /// alive and might still push what it committed. This does not: it is for a worker that is not
    /// coming back, and whose leftovers are the only thing standing between the work and its next
    /// dispatch.
    /// <para>
    /// The distinction is not academic. A worker name is derived from the session id and a resumed
    /// session keeps its id, so leftovers block every re-dispatch. On 2026-09-01 a node stopped
    /// reporting with fourteen worker pods on it: Kubernetes cannot confirm a pod on an unreachable
    /// node is gone, the foreground deletion of each Job waited for exactly that confirmation, and
    /// every dispatch for hours answered <c>409 object is being deleted</c>. Nothing in the system
    /// could ever have cleared it - the work stayed queued until somebody deleted the pods by hand.
    /// </para>
    /// </remarks>
    /// <param name="session">The identity of the agent session whose worker to remove.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> for the operation.</param>
    /// <returns>Awaitable task.</returns>
    Task Purge(AgentSessionId session, CancellationToken cancellationToken = default);

    /// <summary>
    /// Purges the worker for an agent session and reports the cleanup outcome when known.
    /// </summary>
    /// <param name="session">The identity of the agent session whose worker to remove.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> for the operation.</param>
    /// <returns>
    /// The <see cref="WorkerPurgeOutcome"/>. The default implementation calls <see cref="Purge"/>
    /// and returns <see cref="WorkerPurgeOutcome.Unconfirmed"/> if it completes normally, or
    /// <see cref="WorkerPurgeOutcome.Failed"/> if it throws for any reason other than caller cancellation.
    /// </returns>
    async Task<WorkerPurgeOutcome> PurgeWithOutcome(AgentSessionId session, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await Purge(session, cancellationToken);
        }
        catch (Exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return WorkerPurgeOutcome.Failed;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return WorkerPurgeOutcome.Unconfirmed;
    }

    /// <summary>
    /// Streams the console output of the worker for an agent session, line by line, following the
    /// log while the worker runs.
    /// </summary>
    /// <param name="session">The identity of the agent session whose worker log to stream.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> that ends the stream.</param>
    /// <returns>An async stream of log lines.</returns>
    IAsyncEnumerable<string> StreamLogs(AgentSessionId session, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends a line of text to the worker's standard input - the entrypoint forwards it to the
    /// running harness session as a steering message.
    /// </summary>
    /// <param name="session">The identity of the agent session whose worker to steer.</param>
    /// <param name="text">The text to send.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> for the operation.</param>
    /// <returns>Awaitable task.</returns>
    Task SendInput(AgentSessionId session, string text, CancellationToken cancellationToken = default);
}

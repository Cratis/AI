// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_DockerWorkerRuntime.when_launching;

public class without_credentials_or_trust : given.a_launch
{
    void Establish() => _job = _job with { Trust = WorkerTrust.Untrusted, Secrets = new Dictionary<string, string>() };

    Task Because() => Launch();

    [Fact] void should_start() => _outcome.ShouldEqual(WorkerLaunchOutcome.Started);
    [Fact] void should_not_fail() => _error.ShouldBeNull();
}

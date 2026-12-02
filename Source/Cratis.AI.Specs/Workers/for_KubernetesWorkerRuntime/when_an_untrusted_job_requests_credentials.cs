// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Cratis.AI.Usage;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime;

public class when_an_untrusted_job_requests_credentials : Specification
{
    [Theory]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData(WorkerTrust.Untrusted, false)]
    [InlineData(WorkerTrust.Untrusted, true)]
    [InlineData((WorkerTrust)99, false)]
    [InlineData((WorkerTrust)99, true)]
    async Task should_refuse_before_preparing_the_workspace_or_contacting_the_cluster(WorkerTrust? trust, bool providerOnly)
    {
        var options = Substitute.For<IOptions<WorkerRuntimeOptions>>();
        var factory = Substitute.For<IKubernetesClientFactory>();
        var access = Substitute.For<IProviderMemberAccess>();
        var runtime = new KubernetesWorkerRuntime(options, NullLogger<KubernetesWorkerRuntime>.Instance, factory, access);
        var job = new WorkerJob(
            AgentSessionId.New(),
            "worker",
            new Dictionary<string, string>(),
            providerOnly ? new Dictionary<string, string>() : new Dictionary<string, string> { ["CUSTOM_CREDENTIAL"] = "synthetic-value" })
        {
            Provider = providerOnly ? AIProviderId.New() : null
        };
        if (trust is { } value)
        {
            job = job with { Trust = value };
        }

        (await runtime.Start(job, TestContext.Current.CancellationToken)).ShouldEqual(WorkerLaunchOutcome.UntrustedCredentialedWorkload);
        access.ReceivedCalls().ShouldBeEmpty();
        options.ReceivedCalls().ShouldBeEmpty();
        factory.DidNotReceive().Create();
    }
}

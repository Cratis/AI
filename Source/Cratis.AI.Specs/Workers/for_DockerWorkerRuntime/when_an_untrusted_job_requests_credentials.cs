// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Cratis.AI.Usage;
using Docker.DotNet;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Workers.for_DockerWorkerRuntime;

public class when_an_untrusted_job_requests_credentials : Specification
{
    [Theory]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData(WorkerTrust.Untrusted, false)]
    [InlineData(WorkerTrust.Untrusted, true)]
    [InlineData((WorkerTrust)99, false)]
    [InlineData((WorkerTrust)99, true)]
    async Task should_refuse_before_contacting_docker_or_preparing_the_cache(WorkerTrust? trust, bool providerOnly)
    {
        var cache = Directory.CreateTempSubdirectory();
        try
        {
            var options = new WorkerRuntimeOptions { DockerEndpoint = "not a URI", RepositoryCachePath = cache.FullName };
            var access = Substitute.For<IProviderMemberAccess>();
            var runtime = new DockerWorkerRuntime(Options.Create(options), NullLogger<DockerWorkerRuntime>.Instance, access);
            var client = Substitute.For<IDockerClient>();
            var job = new WorkerJob(
                AgentSessionId.New(),
                "worker",
                new Dictionary<string, string>(),
                providerOnly ? new Dictionary<string, string>() : new Dictionary<string, string> { ["CUSTOM_CREDENTIAL"] = "synthetic-value" })
            {
                Provider = providerOnly ? AIProviderId.New() : null,
                Cache = new("v1-" + new string('a', 64), [new("https://example.invalid/owner/repo.git", "owner/repo.git")])
            };
            if (trust is { } value)
            {
                job = job with { Trust = value };
            }

            var cancellationToken = TestContext.Current.CancellationToken;
            (await runtime.Start(job, cancellationToken)).ShouldEqual(WorkerLaunchOutcome.UntrustedCredentialedWorkload);
            (await runtime.Start(client, job, cancellationToken)).ShouldEqual(WorkerLaunchOutcome.UntrustedCredentialedWorkload);
            access.ReceivedCalls().ShouldBeEmpty();
            client.ReceivedCalls().ShouldBeEmpty();
            cache.EnumerateFileSystemInfos().ShouldBeEmpty();
        }
        finally
        {
            cache.Delete(true);
        }
    }
}

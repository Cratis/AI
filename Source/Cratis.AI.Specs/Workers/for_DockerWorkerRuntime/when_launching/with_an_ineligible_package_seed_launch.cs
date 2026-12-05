// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Docker.DotNet.Models;
using NSubstitute;

namespace Cratis.AI.Workers.for_DockerWorkerRuntime.when_launching;

public class with_an_ineligible_package_seed_launch : public_package_seed_launch
{
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("00000000000000000000000000000000")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF")]
    [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
    [InlineData(" 0123456789abcdef0123456789abcdef")]
    [InlineData("../../foreign-volume")]
    async Task should_not_look_up_an_unset_or_invalid_generation(string generation)
    {
        _options.DockerPublicPackageSeedGeneration = generation;

        await LaunchWithoutSeed();
    }

    [Theory]
    [InlineData("DIRECT_REPOSITORY_CHECKOUTS")]
    [InlineData("direct_repository_checkouts")]
    [InlineData(HostWorkspace.ModeVariable)]
    async Task should_not_look_up_a_seed_when_an_exclusion_key_is_present(string key)
    {
        _job = _job with { EnvironmentVariables = new Dictionary<string, string> { [key] = string.Empty } };

        await LaunchWithoutSeed();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    async Task should_not_look_up_a_seed_when_existing_binds_are_active(bool hostPrepared)
    {
        if (OperatingSystem.IsWindows()) return;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            if (hostPrepared)
            {
                var workspace = root.CreateSubdirectory("workspace");
                workspace.CreateSubdirectory(".git");
                _options.HostWorkspaceRoot = root.FullName;
                _job = _job with
                {
                    EnvironmentVariables = new Dictionary<string, string>
                    {
                        [HostWorkspace.ModeVariable] = HostWorkspace.ModeValue,
                        [HostWorkspace.HostPathVariable] = workspace.FullName
                    }
                };
            }
            else
            {
                var key = "v1-" + new string('a', 64);
                root.CreateSubdirectory($".agent-memory/{key}");
                _options.RepositoryCachePath = root.FullName;
                _job = _job with { Cache = new(key, []) };
            }

            await LaunchWithoutSeed(expectBinds: true);
        }
        finally
        {
            root.Delete(true);
        }
    }

    async Task LaunchWithoutSeed(bool expectBinds = false)
    {
        await Launch(TestContext.Current.CancellationToken);

        _error.ShouldBeNull();
        _outcome.ShouldEqual(WorkerLaunchOutcome.Started);
        _client.Volumes.ReceivedCalls().ShouldBeEmpty();
        await _client.Containers.Received(1).CreateContainerAsync(
            Arg.Is<CreateContainerParameters>(spec => spec.HostConfig.Mounts == null && (spec.HostConfig.Binds.Count > 0) == expectBinds),
            Arg.Any<CancellationToken>());
    }
}

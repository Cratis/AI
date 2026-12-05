// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Docker.DotNet.Models;
using NSubstitute;

namespace Cratis.AI.Workers.for_DockerWorkerRuntime.when_launching;

public class with_a_public_package_seed : public_package_seed_launch
{
    HostConfig _configuration;

    void Establish()
    {
        _options.DockerHardeningEnabled = true;
        _client.Images.CreateImageAsync(Arg.Any<ImagesCreateParameters>(), null, Arg.Any<IProgress<JSONMessage>>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _operations.Add("pull");
            return Task.CompletedTask;
        });
        _client.Volumes.InspectAsync(VolumeName, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _operations.Add("inspect");
            return Task.FromResult(EnrolledVolume());
        });
        _client.Containers.CreateContainerAsync(Arg.Any<CreateContainerParameters>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _operations.Add("create");
            _configuration = call.Arg<CreateContainerParameters>().HostConfig;
            return Task.FromResult(new CreateContainerResponse { ID = "worker" });
        });
    }

    Task Because() => Launch();

    [Fact] void should_inspect_after_pull_and_confirm_before_start_and_delivery() => _operations.ShouldEqual(["pull", "inspect", "create", "inspect", "start", "verify", "write", "write", "verify", "ready"]);
    [Fact] void should_report_started() => _outcome.ShouldEqual(WorkerLaunchOutcome.Started);
    [Fact] void should_not_add_any_binds() => _configuration.Binds.ShouldBeEmpty();
    [Fact] void should_preserve_secret_tmpfs_mounts() => _configuration.Tmpfs.Keys.ShouldContainOnly(WorkerSecrets.Directory, WorkerSecrets.DockerReadyDirectory);
    [Fact] void should_preserve_hardening() => (_configuration.Privileged, _configuration.CapDrop.Single(), _configuration.SecurityOpt.Single()).ShouldEqual((false, "ALL", "no-new-privileges:true"));

    [Fact]
    void should_attach_only_the_read_only_seed_at_the_fixed_target()
    {
        var mount = _configuration.Mounts.Single();
        (mount.Type, mount.Source, mount.Target, mount.ReadOnly == true, mount.VolumeOptions.NoCopy == true, mount.VolumeOptions.DriverConfig.Name)
            .ShouldEqual(("volume", VolumeName, "/run/cratis-package-seed", true, true, "local"));
    }

    [Fact]
    void should_not_send_enrollment_or_custom_mount_options()
    {
        var mount = _configuration.Mounts.Single();
        (mount.VolumeOptions.Labels, mount.VolumeOptions.DriverConfig.Options, mount.VolumeOptions.Subpath, mount.BindOptions)
            .ShouldEqual((null, null, null, null));
    }
}

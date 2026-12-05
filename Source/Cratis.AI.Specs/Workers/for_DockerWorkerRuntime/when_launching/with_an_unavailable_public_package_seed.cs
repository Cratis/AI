// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Text.Json;
using Docker.DotNet;
using Docker.DotNet.Models;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Cratis.AI.Workers.for_DockerWorkerRuntime.when_launching;

public class with_an_unavailable_public_package_seed : public_package_seed_launch
{
    const string UntrustedData = "unexpected-daemon-data";

    [Theory]
    [InlineData("missing")]
    [InlineData("api")]
    [InlineData("transport")]
    [InlineData("decode")]
    [InlineData("timeout")]
    [InlineData("unexpected")]
    [InlineData("unexpected-sync")]
    [InlineData("name")]
    [InlineData("driver")]
    [InlineData("scope")]
    [InlineData("cluster")]
    [InlineData("options")]
    [InlineData("label-key")]
    [InlineData("label-value")]
    async Task should_launch_without_the_seed_if_inspection_does_not_confirm_it(string failure)
    {
        _logger.IsEnabled(LogLevel.Warning).Returns(true);
        if (failure == "unexpected-sync")
        {
            _client.Volumes.InspectAsync(VolumeName, Arg.Any<CancellationToken>()).Returns<Task<VolumeResponse>>(_ => throw new NotSupportedException(UntrustedData));
        }
        else
        {
            _client.Volumes.InspectAsync(VolumeName, Arg.Any<CancellationToken>()).Returns(Unavailable(failure));
        }

        await Launch(TestContext.Current.CancellationToken);

        _error.ShouldBeNull();
        _outcome.ShouldEqual(WorkerLaunchOutcome.Started);
        var inspection = _client.Volumes.ReceivedCalls().Single();
        inspection.GetArguments()[0].ShouldEqual(VolumeName);
        await _client.Containers.Received(1).CreateContainerAsync(Arg.Is<CreateContainerParameters>(spec => spec.HostConfig.Mounts == null), Arg.Any<CancellationToken>());
        var warnings = _logger.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log) && call.GetArguments()[0] is LogLevel.Warning);
        string.Join(' ', warnings.Single().GetArguments().Select(argument => argument?.ToString())).ShouldNotContain(UntrustedData);
    }

    [Theory]
    [InlineData("unlabelled")]
    [InlineData("transport")]
    [InlineData("unexpected")]
    async Task should_remove_the_container_if_the_seed_cannot_be_confirmed_after_create(string failure)
    {
        _client.Volumes.InspectAsync(VolumeName, Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(EnrolledVolume()), _ => Unavailable(failure));

        await Launch(TestContext.Current.CancellationToken);

        await AssertAbortedAfterCreate();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    async Task should_honor_caller_cancellation_during_inspection(bool afterCreate)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var inspections = 0;
        _client.Volumes.InspectAsync(VolumeName, Arg.Any<CancellationToken>()).Returns(async call =>
        {
            if (++inspections == 1 && afterCreate) return EnrolledVolume();
            await cancellation.CancelAsync();
            return await Task.FromCanceled<VolumeResponse>(call.Arg<CancellationToken>());
        });

        await Launch(cancellation.Token);

        if (afterCreate)
        {
            await AssertAbortedAfterCreate();
        }
        else
        {
            _error.ShouldBeOfExactType<OperationCanceledException>();
            await _client.Containers.DidNotReceive().CreateContainerAsync(Arg.Any<CreateContainerParameters>(), Arg.Any<CancellationToken>());
        }
    }

    async Task AssertAbortedAfterCreate()
    {
        _error.ShouldBeOfExactType<DockerWorkerLaunchFailed>();
        _error.InnerException.ShouldBeNull();
        _error.Message.ShouldNotContain(UntrustedData);
        _operations.ShouldBeEmpty(); // No start or secret/readiness execs.
        await _client.Containers.Received(1).CreateContainerAsync(Arg.Any<CreateContainerParameters>(), Arg.Any<CancellationToken>());
        await _client.Containers.Received(1).RemoveContainerAsync("worker", Arg.Is<ContainerRemoveParameters>(parameters => parameters.Force == true), Arg.Is<CancellationToken>(token => !token.IsCancellationRequested));
        _client.Volumes.ReceivedCalls().Select(call => call.GetMethodInfo().Name).ShouldEqual(["InspectAsync", "InspectAsync"]);
    }

    static Task<VolumeResponse> Unavailable(string failure)
    {
        return failure switch
        {
            "missing" => Task.FromException<VolumeResponse>(new DockerApiException(HttpStatusCode.NotFound, UntrustedData)),
            "api" => Task.FromException<VolumeResponse>(new DockerApiException(HttpStatusCode.InternalServerError, UntrustedData)),
            "transport" => Task.FromException<VolumeResponse>(new HttpRequestException(UntrustedData)),
            "decode" => Task.FromException<VolumeResponse>(new JsonException(UntrustedData)),
            "timeout" => new TaskCompletionSource<VolumeResponse>().Task, // The daemon call never returns, even if cancelled.
            "unexpected" => Task.FromException<VolumeResponse>(new NotSupportedException(UntrustedData)),
            _ => Task.FromResult(InvalidMetadata(failure)),
        };
    }

    static VolumeResponse InvalidMetadata(string failure)
    {
        var volume = EnrolledVolume();
        switch (failure)
        {
            case "name": volume.Name = UntrustedData; break;
            case "driver": volume.Driver = UntrustedData; break;
            case "scope": volume.Scope = "global"; break;
            case "cluster": volume.ClusterVolume = new(); break;
            case "options": volume.Options = new Dictionary<string, string> { ["device"] = UntrustedData }; break;
            case "unlabelled": volume.Labels.Clear(); break;
            case "label-key": volume.Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [VolumeLabel.ToUpperInvariant()] = Generation }; break;
            case "label-value": volume.Labels[VolumeLabel] = UntrustedData; break;
            default: throw new ArgumentOutOfRangeException(nameof(failure));
        }
        return volume;
    }
}

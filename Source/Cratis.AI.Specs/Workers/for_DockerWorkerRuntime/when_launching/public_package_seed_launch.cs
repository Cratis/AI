// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Docker.DotNet.Models;

namespace Cratis.AI.Workers.for_DockerWorkerRuntime.when_launching;

public abstract class public_package_seed_launch : given.a_launch
{
    protected const string Generation = "0123456789abcdef0123456789abcdef";
    protected const string VolumeName = "cratis-ai-public-package-seed-" + Generation;
    protected const string VolumeLabel = "io.cratis.ai.public-package-seed.v1";

    protected static VolumeResponse EnrolledVolume() => new()
    {
        Name = VolumeName,
        Driver = "local",
        Scope = "local",
        Labels = new Dictionary<string, string> { [VolumeLabel] = Generation }
    };

    void Establish() => _options.DockerPublicPackageSeedGeneration = Generation;
}

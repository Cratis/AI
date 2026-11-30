// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Workers.for_KubernetesWorkerRuntime.when_launching;

public class with_an_invalid_configuration_filename : given.a_launch
{
    [Theory]
    [InlineData(WorkerSecrets.FileName)]
    [InlineData(WorkerPromptFile.FileName)]
    [InlineData(WorkerSecrets.ReadyFileName)]
    [InlineData(WorkerSecrets.PendingReadyFileName)]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("..data")]
    [InlineData("../other")]
    [InlineData("other/file")]
    [InlineData("/absolute")]
    [InlineData("non-ascii-é")]
    [InlineData("12345678901234567890123456789012345678901234567890123456789012345678901234567890123456789012345678901")]
    async Task should_refuse_before_contacting_the_cluster(string name)
    {
        _job = _job with { ConfigurationFiles = new Dictionary<string, string> { [name] = "synthetic-content" } };

        var error = await Catch.Exception(Start);

        error.ShouldBeOfExactType<ArgumentException>();
        error.ToString().ShouldNotContain("synthetic-content");
        _factory.DidNotReceive().Create();
    }
}

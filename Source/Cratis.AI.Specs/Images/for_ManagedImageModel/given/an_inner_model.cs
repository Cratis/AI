// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Abstractions;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers;
using Cratis.Arc.Authorization;
using Cratis.Arc.Http;
using Logging = Microsoft.Extensions.Logging.Abstractions;

namespace Cratis.AI.Images.for_ManagedImageModel.given;

public class an_inner_model : Specification
{
    protected static readonly LanguageModelPurpose _purpose = "Illustration";
    protected readonly AIProviderId _provider = AIProviderId.New();
    protected IImageModel _inner;
    protected ICommandPipeline _commands;
    protected List<TimeSpan> _waits;
    protected ManagedImageModel _model;

    void Establish()
    {
        _inner = Substitute.For<IImageModel>();
        _commands = Substitute.For<ICommandPipeline>();
        _waits = [];
        _model = new(
            _inner,
            _commands,
            Substitute.For<ISystemExecution>(),
            new HttpRequestContextAccessor(),
            Substitute.For<IAIAgents>(),
            Substitute.For<IAgentExecution>(),
            Logging.NullLogger<ManagedImageModel>.Instance,
            (wait, _) =>
            {
                _waits.Add(wait);
                return Task.CompletedTask;
            });
    }

    protected GeneratedImages Images(LanguageModelUsage? usage = null) =>
        new([new(new byte[] { 1 }, "image/png")], "gpt-image-1", _provider, usage);
}

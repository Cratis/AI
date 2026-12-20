// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Agents.Listing;
using Cratis.AI.Images;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers.Capacity;
using Cratis.AI.Providers.Pools;
using Cratis.AI.Providers.Pools.Listing;
using Cratis.Arc.Authorization;
using Cratis.Arc.Http;
using Cratis.Chronicle.ReadModels;
using Cratis.Monads;
using Cratis.Types;
using Microsoft.Extensions.Options;
using Logging = Microsoft.Extensions.Logging.Abstractions;

namespace Cratis.AI.Providers.for_ProviderAwareImageModel.given;

public class all_dependencies : Specification
{
    protected static readonly LanguageModelPurpose _purpose = "Illustration";
    protected IReadModels _readModels;
    protected ICommandPipeline _commandPipeline;
    protected IProviderMemberAccess _memberAccess;
    protected IAIProviderImageGenerationClient _openAI;
    protected IAIProviderImageGenerationClient _anthropic;
    protected ProviderAwareImageModel _model;

    void Establish()
    {
        var openAI = ImageClient(AIProviderType.OpenAI);
        var anthropic = ImageClient(AIProviderType.Anthropic);
        _openAI = (IAIProviderImageGenerationClient)openAI;
        _anthropic = (IAIProviderImageGenerationClient)anthropic;
        _openAI.Generate(Arg.Any<ImageGenerationRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
            (Result<GeneratedImages, ImageModelFailure>)new GeneratedImages([new(new byte[] { 1 }, "image/png")], call.Arg<ImageGenerationRequest>().Model, AIProviderId.NotSet, null));
        _readModels = Substitute.For<IReadModels>();
        _commandPipeline = Substitute.For<ICommandPipeline>();
        _memberAccess = Substitute.For<IProviderMemberAccess>();
        _memberAccess.IsAllowed(Arg.Any<AIProviderId>()).Returns(true);
        var failureMemory = Substitute.For<IRecentProviderFailures>();
        failureMemory.CountsSince(Arg.Any<TimeSpan>()).Returns(new Dictionary<AIProviderId, int>());
        var options = Options.Create(new AIProviderOptions());
        _model = new(
            new KnownInstancesOf<IAIProviderClient>([openAI, anthropic]),
            _readModels,
            failureMemory,
            new ProviderConcurrencyGate(options),
            _memberAccess,
            new UnknownAIProviderCapacities(TimeProvider.System),
            _commandPipeline,
            Substitute.For<ISystemExecution>(),
            new HttpRequestContextAccessor(),
            TimeProvider.System,
            options,
            Logging.NullLogger<ProviderAwareImageModel>.Instance);
    }

    protected void AgentUses(AIProviderId? provider = null, AIProviderPoolId? pool = null) =>
        _readModels.GetInstanceById<Agent>((EventSourceId)AgentId.For(_purpose))
            .Returns(new Agent(AgentId.For(_purpose), _purpose, "Illustrator", "Creates illustrations", ModelTier.Balanced, provider, pool));

    protected void ProviderOffers(AIProviderId id, AIProviderType vendor, params ModelName[] models) =>
        _readModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)id)
            .Returns(new ConfiguredAIProvider(id, vendor, "test-key") { AvailableModels = models });

    protected void PoolHas(AIProviderPoolId id, params AIProviderId[] providers) =>
        _readModels.GetInstanceById<AIProviderPool>((EventSourceId)id)
            .Returns(new AIProviderPool(id, "Image pool", providers.Select(provider => new AIProviderPoolMember(provider)).ToArray()));

    static IAIProviderClient ImageClient(AIProviderType type)
    {
        var client = Substitute.For<IAIProviderClient, IAIProviderImageGenerationClient>();
        client.Type.Returns(type);
        return client;
    }
}

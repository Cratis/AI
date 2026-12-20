// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Images;
using Cratis.AI.Providers;
using Cratis.AI.Providers.Capacity;
using Cratis.AI.Providers.UsageReporting;
using Cratis.AI.Usage.Daily;
using Cratis.Arc.Authorization;
using Cratis.Arc.Http;
using Cratis.Chronicle;
using Cratis.Chronicle.Auditing;
using Cratis.Chronicle.ReadModels;
using Cratis.DependencyInjection;
using Cratis.Types;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Configuration.for_CratisAIServiceCollectionExtensions;

public class when_resolving_an_image_model : Specification
{
    IServiceCollection _services;
    IImageModel _model;

    void Establish() => _services = new ServiceCollection()
        .AddLogging()
        .AddOptions()
        .AddSingleton<ICausationManager, CausationManager>()
        .AddSingleton(Substitute.For<IReadModels>())
        .AddSingleton(Substitute.For<IEventStore>())
        .AddSingleton(Substitute.For<IRecordedAgentSessions>())
        .AddSingleton<IInstancesOf<IAIProviderClient>>(new KnownInstancesOf<IAIProviderClient>([]))
        .AddSingleton(Substitute.For<IInstancesOf<ICanReportAIUsage>>())
        .AddSingleton(Substitute.For<IInstancesOf<ICanReportAIProviderCapacity>>())
        .AddSingleton(Substitute.For<ICommandPipeline>())
        .AddSingleton(Substitute.For<ISystemExecution>())
        .AddSingleton(Substitute.For<IHttpRequestContextAccessor>())
        .AddCratisAI(_ => { });

    void Because()
    {
        using var provider = _services.AddBindingsByConvention().BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        _model = scope.ServiceProvider.GetRequiredService<IImageModel>();
    }

    [Fact] void should_resolve_the_managed_image_model() => _model.ShouldBeOfExactType<ManagedImageModel>();
}

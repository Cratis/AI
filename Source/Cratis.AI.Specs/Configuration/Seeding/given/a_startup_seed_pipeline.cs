// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Cratis.Arc;
using Cratis.Arc.Authorization;
using Cratis.Arc.Http;
using Cratis.Arc.Validation;
using Cratis.Types;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cratis.AI.Configuration.Seeding.given;

public abstract class a_startup_seed_pipeline<TCommand> : Specification
    where TCommand : class
{
    protected readonly CommandScenario<TCommand> _scenario = new();
    protected ServiceProvider _services;

    protected ICommandPipeline StartupPipeline => _services.GetRequiredService<StartupSeedCommandPipeline>().Pipeline;

    void Establish()
    {
        var services = _scenario.Services;
        services.AddTransient<IAIAdministrators, DenyAIAdministrators>();
        services.AddArcAuthorizationPolicy<AIManagementAuthorization>(AIManagementPolicy.Name);
        services.AddSingleton(StartupSeedCommandPipeline.Create);
        services.AddCratisArcCore();
        services.RemoveAll<IDiscoverableValidators>();
        services.AddSingleton<IDiscoverableValidators>(new DiscoverableValidators(TypesServiceCollectionExtensions.CurrentTypeUniverse()));
        _services = services.BuildServiceProvider();
    }

    protected async Task<CommandResult> Execute(TCommand command, ICommandPipeline pipeline)
    {
        using var system = AIInternalExecution.Begin(
            _services.GetRequiredService<ISystemExecution>(),
            _services.GetRequiredService<IHttpRequestContextAccessor>());
        using var seeding = StartupSeedingScope.Begin();
        return await pipeline.Execute(command);
    }

    async Task Destroy()
    {
        await _services.DisposeAsync();
        await _scenario.DisposeAsync();
    }
}

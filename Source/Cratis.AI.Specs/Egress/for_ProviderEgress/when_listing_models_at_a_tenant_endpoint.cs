// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Egress.for_ProviderEgress.given;
using Cratis.AI.Providers;
using Cratis.AI.Providers.AvailableModels;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Egress.for_ProviderEgress;

public class when_listing_models_at_a_tenant_endpoint : a_guarded_provider
{
    ConfiguredAIProvider _azure;
    string[] _models;

    void Establish()
    {
        _azure = Provider with { Type = AIProviderType.AzureOpenAI };
        Store(_azure);
    }

    async Task Because()
    {
        await using var services = Services(respond: _ => new(HttpStatusCode.OK) { Content = Json("""{"data":[{"id":"fixture-model"}]}""") });
        var reader = (ModelCatalogReader)services.GetRequiredService<IModelCatalogReader>();
        var models = await reader.ReadFor($"{Origin}/openai/models", [new("api-key", "fixture-key")], _azure);
        _models = models.Select(model => model.Value).ToArray();
    }

    [Fact] void should_return_the_azure_models() => _models.Single().ShouldEqual("fixture-model");
    [Fact] void should_send_one_request() => TenantHits.ShouldEqual(1);
    [Fact] void should_mark_the_request_approved() => SawApproval.ShouldBeTrue();
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Conversations;
using Cratis.AI.Egress.for_ProviderEgress.given;
using Cratis.AI.Providers;
using Cratis.AI.Providers.AvailableModels;
using Cratis.AI.Providers.Capacity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Egress.for_ProviderEgress;

public class when_using_a_tenant_endpoint : a_guarded_provider
{
    [Fact]
    Task should_complete_through_the_guarded_sdk_transport() => Complete(redirect: false);

    [Fact]
    Task should_not_follow_a_redirect_in_the_sdk_transport() => Complete(redirect: true);

    [Fact]
    async Task should_list_azure_models_at_the_configured_origin()
    {
        var azure = Provider with { Type = AIProviderType.AzureOpenAI };
        Store(azure);
        await using var services = Services(respond: _ => Json("""{"data":[{"id":"fixture-model"}]}"""));
        var reader = (ModelCatalogReader)services.GetRequiredService<IModelCatalogReader>();

        var models = await reader.ReadFor($"{Origin}/openai/models", [new("api-key", "fixture-key")], azure);

        models.Select(model => model.Value).ShouldEqual(new[] { "fixture-model" });
        TenantHits.ShouldEqual(1);
        SawApproval.ShouldBeTrue();
    }

    [Fact]
    async Task should_read_zai_capacity_at_the_configured_origin()
    {
        var zai = Provider with { Type = AIProviderType.ZAI };
        Store(zai);
        await using var services = Services(respond: _ => Json("""{"data":{"limits":[{"type":"TOKENS_LIMIT","unit":3,"number":1,"percentage":20}]}}"""));

        var report = await services.GetRequiredService<ZAICodingPlanCapacity>().Report(zai, TestContext.Current.CancellationToken);

        report.Windows.Count.ShouldEqual(1);
        SeenUri!.GetLeftPart(UriPartial.Authority).ShouldEqual(Origin);
        TenantHits.ShouldEqual(1);
        SawApproval.ShouldBeTrue();
    }

    static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    static HttpResponseMessage Redirect()
    {
        var response = new HttpResponseMessage(HttpStatusCode.Redirect);
        response.Headers.Location = new Uri("http://169.254.169.254/");
        return response;
    }

    async Task Complete(bool redirect)
    {
        Store(Provider);
        await using var services = Services(respond: _ => redirect
            ? Redirect()
            : Json("""{"id":"fixture","object":"chat.completion","created":0,"model":"fixture","choices":[{"index":0,"message":{"role":"assistant","content":"ready"},"finish_reason":"stop"}]}"""));
        using var client = (await services.GetRequiredService<IProviderChatClientFactory>().Create(Provider, "fixture"))!;
        ChatResponse? result = null;

        var failure = await Catch.Exception(async () => result = await client.GetResponseAsync([new(ChatRole.User, "hello")], cancellationToken: TestContext.Current.CancellationToken));

        if (redirect)
        {
            failure.ShouldNotBeNull();
        }
        else
        {
            failure.ShouldBeNull();
            result!.Text.ShouldEqual("ready");
        }

        TenantHits.ShouldEqual(1);
        SeenUri.ShouldEqual(Target);
        SawApproval.ShouldBeTrue();
    }
}

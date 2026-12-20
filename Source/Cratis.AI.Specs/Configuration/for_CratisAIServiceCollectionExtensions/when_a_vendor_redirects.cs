// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Anthropic.Exceptions;
using Cratis.AI.Conversations;
using Cratis.AI.Images;
using Cratis.AI.Providers;
using Cratis.AI.Providers.AvailableModels;
using Cratis.AI.Providers.AzureOpenAI;
using Cratis.AI.Providers.Pools;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Logging = Microsoft.Extensions.Logging.Abstractions;

namespace Cratis.AI.Configuration.for_CratisAIServiceCollectionExtensions;

[Collection(typeof(VendorRedirectCollection))]
public class when_a_vendor_redirects : Specification
{
    [Theory]
    [InlineData("chat/completions")]
    [InlineData("images/generations")]
    [InlineData("models")]
    [InlineData("anthropic")]
    public async Task should_fail_without_contacting_the_other_origin(string operation)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var other = Listener();
        var otherRequests = 0;
        other.MapGet("/target", () =>
        {
            Interlocked.Increment(ref otherRequests);
            return Results.Ok();
        });
        await other.StartAsync(cancellationToken);

        await using var vendor = Listener();
        var vendorRequests = 0;
        IResult Redirect()
        {
            Interlocked.Increment(ref vendorRequests);
            return Results.Redirect($"{other.Urls.Single()}/target");
        }

        vendor.MapPost($"/openai/deployments/fixture-model/{operation}", Redirect);
        vendor.MapGet("/models", Redirect);
        vendor.MapPost("/v1/messages", Redirect);
        await vendor.StartAsync(cancellationToken);

        await using var services = new ServiceCollection().AddLogging().AddCratisAI(_ => { }).BuildServiceProvider();
        var client = new AzureOpenAIProviderClient(
            services.GetRequiredService<IHttpClientFactory>(),
            Substitute.For<IAIProviderQuotaTracker>(),
            Logging.NullLogger<AzureOpenAIProviderClient>.Instance);
        var provider = new ConfiguredAIProvider(Guid.NewGuid(), AIProviderType.AzureOpenAI, "fixture") { Endpoint = vendor.Urls.Single() };

        if (operation == "models")
        {
            var catalog = new ModelCatalogReader(services.GetRequiredService<IHttpClientFactory>(), Logging.NullLogger<ModelCatalogReader>.Instance);
            await Assert.ThrowsAsync<ModelCatalogUnavailable>(() => catalog.Read($"{vendor.Urls.Single()}/models", [new("api-key", "fixture")]));
        }
        else if (operation == "anthropic")
        {
            await CheckAnthropicResponse(services, vendor.Urls.Single(), cancellationToken);
        }
        else if (operation == "images/generations")
        {
            var result = await client.Generate(new("fixture", new ImageSize(1024, 1024), 1, provider, "fixture-model"), cancellationToken);
            result.TryGetError(out _).ShouldBeTrue();
        }
        else
        {
            var result = await client.Complete("fixture", provider, "fixture-model", Effort.Low, cancellationToken);
            result.Succeeded.ShouldBeFalse();
        }

        vendorRequests.ShouldEqual(1);
        otherRequests.ShouldEqual(0);
    }

    static async Task CheckAnthropicResponse(IServiceProvider services, string vendorUrl, CancellationToken cancellationToken)
    {
        const string baseUrl = "ANTHROPIC_BASE_URL";
        const string authToken = "ANTHROPIC_AUTH_TOKEN";
        var originalUrl = Environment.GetEnvironmentVariable(baseUrl);
        var originalAuthToken = Environment.GetEnvironmentVariable(authToken);
        try
        {
            Environment.SetEnvironmentVariable(baseUrl, vendorUrl);
            Environment.SetEnvironmentVariable(authToken, null);
            var provider = new ConfiguredAIProvider(Guid.NewGuid(), AIProviderType.Anthropic, "sk-ant-api-fixture");
            using var chat = await services.GetRequiredService<IProviderChatClientFactory>().Create(provider, "fixture-model");
            var failure = await Catch.Exception(() => chat!.GetResponseAsync(
                [new ChatMessage(ChatRole.User, "fixture")], new ChatOptions { ModelId = "fixture-model" }, cancellationToken));
            ((AnthropicApiException)failure!).StatusCode.ShouldEqual(HttpStatusCode.Found);
        }
        finally
        {
            Environment.SetEnvironmentVariable(baseUrl, originalUrl);
            Environment.SetEnvironmentVariable(authToken, originalAuthToken);
        }
    }

    static WebApplication Listener()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        return builder.Build();
    }
}

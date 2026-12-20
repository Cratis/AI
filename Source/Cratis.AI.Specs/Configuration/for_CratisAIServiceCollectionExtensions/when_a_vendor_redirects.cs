// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Agents;
using Cratis.AI.Images;
using Cratis.AI.Providers;
using Cratis.AI.Providers.AvailableModels;
using Cratis.AI.Providers.AzureOpenAI;
using Cratis.AI.Providers.Pools;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Logging = Microsoft.Extensions.Logging.Abstractions;

namespace Cratis.AI.Configuration.for_CratisAIServiceCollectionExtensions;

public class when_a_vendor_redirects : Specification
{
    [Theory]
    [InlineData("chat/completions")]
    [InlineData("images/generations")]
    [InlineData("models")]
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

    static WebApplication Listener()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        return builder.Build();
    }
}

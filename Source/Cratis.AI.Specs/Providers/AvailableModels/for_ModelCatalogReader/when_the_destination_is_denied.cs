// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Common;
using Cratis.AI.Configuration.for_OutboundHttpRegistration.given;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Providers.AvailableModels.for_ModelCatalogReader;

public class when_the_destination_is_denied : an_in_process_client
{
    Exception? _failure;
    IEnumerable<ModelName> _models = [];

    async Task Because()
    {
        await using var server = Listen(context => context.Response.WriteAsync("""{"data":[{"id":"fixture-model"}]}"""));
        await server.StartAsync();
        var port = new Uri(server.Urls.Single()).Port;
        var answer = IPAddress.Parse("127.0.0.2");
        var origin = $"http://127.0.0.1:{port}";
        await using var services = Services(origin, new(IPAddress.Loopback, port), () => [answer]);
        var reader = ActivatorUtilities.CreateInstance<ModelCatalogReader>(services);
        var url = $"{origin}/v1/models";
        _failure = await Catch.Exception(() => reader.Read(url, []));
        answer = IPAddress.Loopback;
        _models = await reader.Read(url, []);
    }

    [Fact] void should_report_an_unavailable_catalog() => _failure.ShouldBeOfExactType<ModelCatalogUnavailable>();
    [Fact] void should_connect_only_to_the_approved_destination() => Connected.Select(endpoint => endpoint.Address).SequenceEqual([IPAddress.Loopback]).ShouldBeTrue();
    [Fact] void should_read_the_catalog_through_exact_approval() => _models.Select(model => model.Value).SequenceEqual(["fixture-model"]).ShouldBeTrue();
}

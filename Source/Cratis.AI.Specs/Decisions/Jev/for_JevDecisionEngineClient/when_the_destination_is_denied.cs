// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Configuration.for_OutboundHttpRegistration.given;
using Cratis.AI.Decisions.Health;
using Cratis.Types;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Decisions.Jev.for_JevDecisionEngineClient;

public class when_the_destination_is_denied : an_in_process_client
{
    DecisionEngineProbe _refused = null!;
    DecisionEngineProbe _approved = null!;

    async Task Because()
    {
        await using var server = Listen(context => context.Response.WriteAsync("{}"));
        await server.StartAsync();
        var port = new Uri(server.Urls.Single()).Port;
        var permitted = false;
        var origin = $"http://127.0.0.1:{port}";
        await using var services = Services(origin, new(IPAddress.Loopback, port), () => [permitted ? IPAddress.Loopback : IPAddress.Parse("127.0.0.2")]);
        var client = ActivatorUtilities.CreateInstance<JevDecisionEngineClient>(services);
        var connection = new DecisionEngineConnection(DecisionEngineType.Jev, origin, "fixture-key", JevDefaults.Model);
        var resolver = Substitute.For<IDecisionEngineResolver>();
        resolver.Resolve(Arg.Any<CancellationToken>()).Returns(connection);
        var clients = Substitute.For<IInstancesOf<IDecisionEngineClient>>();
        clients.GetEnumerator().Returns(_ => ((IEnumerable<IDecisionEngineClient>)[client]).GetEnumerator());
        _refused = await Check(resolver, clients);
        permitted = true;
        _approved = await Check(resolver, clients);
    }

    [Fact] void should_report_the_engine_as_unreachable() => _refused.IsReachable.ShouldBeFalse();
    [Fact] void should_connect_only_to_the_approved_destination() => Connected.Select(endpoint => endpoint.Address).SequenceEqual([IPAddress.Loopback]).ShouldBeTrue();
    [Fact] void should_report_the_exactly_approved_engine_as_reachable() => _approved.IsReachable.ShouldBeTrue();

    static Task<DecisionEngineProbe> Check(IDecisionEngineResolver resolver, IInstancesOf<IDecisionEngineClient> clients) =>
        new DecisionEngineHealth(resolver, clients, new(), Options.Create(new DecisionOptions()), TimeProvider.System).Current();
}

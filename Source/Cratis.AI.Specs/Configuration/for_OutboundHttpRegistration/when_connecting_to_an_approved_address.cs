// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Net;
using Cratis.AI.Configuration.for_OutboundHttpRegistration.given;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Configuration.for_OutboundHttpRegistration;

public class when_connecting_to_an_approved_address : an_outbound_host
{
    const string CanonicalHost = "xn--bcher-kva.invalid";
    const int Port = 8087;
    readonly ConcurrentQueue<bool> _receivedCookies = new();
    readonly ConcurrentQueue<string> _requestTargets = new();
    readonly IWebProxy _proxy = Substitute.For<IWebProxy>();
    Exception? _denied;
    Exception? _afterClose;
    HttpStatusCode _redirectStatus;
    string[] _responses = [];

    async Task Because()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var server = builder.Build();
        server.Run(async context =>
        {
            _receivedCookies.Enqueue(context.Request.Headers.ContainsKey("Cookie"));
            _requestTargets.Enqueue($"{context.Request.Host}{context.Request.Path}{context.Request.QueryString}");
            context.Response.Headers.SetCookie = "discovery=session; Path=/";
            if (context.Request.Path == "/redirect")
            {
                context.Response.Redirect("/unexpected");
                return;
            }

            if (context.Request.Path == "/close")
            {
                context.Response.Headers.Connection = "close";
            }

            await context.Response.WriteAsync("listed");
        });
        await server.StartAsync();

        var next = 0;
        var local = new IPEndPoint(IPAddress.Loopback, new Uri(server.Urls.Single()).Port);
        var handler = Handler(
            ConfigurationFor($"http://bücher.invalid:{Port}", "93.184.216.0/24"),
            _ => Task.FromResult<IPAddress[]>(next++ == 0 ? [PublicAddress.MapToIPv6()] : [IPAddress.Loopback]),
            (_, cancellationToken) => ConnectLocally(local, cancellationToken));
        ((SocketsHttpHandler)handler.InnerHandler!).Proxy = _proxy;

        using var client = new HttpClient(handler);
        using var upgrade = new HttpRequestMessage(HttpMethod.Get, $"http://{CanonicalHost}:{Port}/first?q=1")
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrHigher
        };
        using var first = await client.SendAsync(upgrade);
        _denied = await Catch.Exception(() => client.GetAsync($"http://different.invalid:{Port}/"));
        using var redirect = await client.GetAsync($"http://{CanonicalHost}:{Port}/redirect");
        _redirectStatus = redirect.StatusCode;
        _responses = [await first.Content.ReadAsStringAsync(), await client.GetStringAsync($"http://{CanonicalHost}:{Port}/close")];
        _afterClose = await Catch.Exception(() => client.GetAsync($"http://{CanonicalHost}:{Port}/again"));
    }

    [Fact] void should_send_base_paths_at_the_canonical_origin() => _requestTargets.SequenceEqual(
        [$"{CanonicalHost}:{Port}/first?q=1", $"{CanonicalHost}:{Port}/redirect", $"{CanonicalHost}:{Port}/close"]).ShouldBeTrue();
    [Fact] void should_return_the_model_responses() => _responses.SequenceEqual(["listed", "listed"]).ShouldBeTrue();
    [Fact] void should_connect_to_the_checked_address_and_port_only_once() => Connected.ShouldContainOnly([new IPEndPoint(PublicAddress, Port)]);
    [Fact] void should_refuse_a_second_origin_even_when_the_pool_is_warm() => _denied.ShouldBeOfExactType<HttpRequestException>();
    [Fact] void should_recheck_dns_after_the_approved_connection_closes() => Resolved.SequenceEqual([CanonicalHost, CanonicalHost]).ShouldBeTrue();
    [Fact] void should_refuse_a_disallowed_second_resolution() => _afterClose.ShouldBeOfExactType<HttpRequestException>();
    [Fact] void should_not_follow_the_redirect() => _redirectStatus.ShouldEqual(HttpStatusCode.Found);
    [Fact] void should_not_reuse_cookies() => _receivedCookies.SequenceEqual([false, false, false]).ShouldBeTrue();
    [Fact]
    void should_not_use_a_proxy_to_choose_the_destination()
    {
        _proxy.DidNotReceive().IsBypassed(Arg.Any<Uri>());
        _proxy.DidNotReceive().GetProxy(Arg.Any<Uri>());
    }
}

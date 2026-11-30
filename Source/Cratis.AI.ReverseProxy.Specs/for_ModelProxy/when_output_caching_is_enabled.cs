// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Cratis.AI.ReverseProxy.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_output_caching_is_enabled : given.an_in_memory_proxy
{
    const string ListingPath = "/ai/v1/models";
    const string CachedPath = "/cacheable";
    int _cacheableRequests;
    HttpContext _first;
    HttpContext _denied;
    HttpContext _second;
    HttpContext _pinned;
    HttpContext _pinnedUnauthorized;
    HttpContext _pinnedForbidden;
    string?[] _firstModels;
    string?[] _secondModels;

    void Establish()
    {
        _endpoints.Set(_endpoint with { Id = "second", Models = [new("other")] });
        _access.IsCaller(Arg.Any<HttpContext>()).Returns(call => call.Arg<HttpContext>().Request.Headers["x-caller"].Count > 0 &&
            call.Arg<HttpContext>().Request.Headers["x-caller"] != "denied");
        _access.Allows(Arg.Any<HttpContext>(), Arg.Any<ModelEndpoint>()).Returns(call =>
            call.Arg<HttpContext>().Request.Headers["x-caller"] == call.Arg<ModelEndpoint>().Id);
        _transport.Send(Arg.Any<ModelEndpoint>(), Arg.Any<HttpRequestMessage>(), Arg.Any<CancellationToken>())
            .Returns(_ => new HttpResponseMessage(HttpStatusCode.OK) { Headers = { CacheControl = new() { Public = true } } });
        BuildProxy(outputCache: true, map: endpoints => endpoints.MapGet(CachedPath, () => Results.Ok(++_cacheableRequests)));
    }

    async Task Because()
    {
        await Send(HttpMethods.Get, CachedPath);
        await Send(HttpMethods.Get, CachedPath);
        _first = await Send(HttpMethods.Get, ListingPath, configure: request => request.Headers["x-caller"] = _endpoint.Id);
        _denied = await Send(HttpMethods.Get, ListingPath, configure: request => request.Headers["x-caller"] = "denied");
        _second = await Send(HttpMethods.Get, ListingPath, configure: request => request.Headers["x-caller"] = "second");
        _firstModels = await Models(_first);
        _secondModels = await Models(_second);

        var pinnedPath = $"/ai/endpoints/{_endpoint.Id}/v1/models";
        _pinned = await Send(HttpMethods.Get, pinnedPath, configure: request => request.Headers["x-caller"] = _endpoint.Id);
        _pinnedUnauthorized = await Send(HttpMethods.Get, pinnedPath, configure: request => request.Headers["x-caller"] = "denied");
        _pinnedForbidden = await Send(HttpMethods.Get, pinnedPath, configure: request => request.Headers["x-caller"] = "second");
    }

    [Fact] void should_still_cache_non_listing_routes() => _cacheableRequests.ShouldEqual(1);
    [Fact] void should_list_only_the_first_callers_models() => _firstModels.ShouldContainOnly(["llama3"]);
    [Fact] void should_not_reuse_the_first_response_for_an_unauthorized_caller() => _denied.Response.StatusCode.ShouldEqual(StatusCodes.Status401Unauthorized);
    [Fact] void should_list_only_the_second_callers_models() => _secondModels.ShouldContainOnly(["other"]);
    [Fact] void should_forbid_caching_both_success_and_denial() => new[] { _first, _denied, _second }.All(ForbidsCaching).ShouldBeTrue();
    [Fact] void should_serve_the_pinned_listing_to_the_allowed_caller() => _pinned.Response.StatusCode.ShouldEqual(StatusCodes.Status200OK);
    [Fact] void should_require_authentication_for_the_pinned_listing() => _pinnedUnauthorized.Response.StatusCode.ShouldEqual(StatusCodes.Status401Unauthorized);
    [Fact] void should_require_permission_for_the_pinned_listing() => _pinnedForbidden.Response.StatusCode.ShouldEqual(StatusCodes.Status403Forbidden);
    [Fact] void should_forbid_caching_all_pinned_listing_responses() => new[] { _pinned, _pinnedUnauthorized, _pinnedForbidden }.All(ForbidsCaching).ShouldBeTrue();

    static bool ForbidsCaching(HttpContext context) =>
        CacheControlHeaderValue.TryParse(context.Response.Headers.CacheControl, out var cacheControl) &&
        cacheControl is { Private: true, NoStore: true, Public: false };

    static async Task<string?[]> Models(HttpContext context)
    {
        using var json = JsonDocument.Parse(await ReadResponse(context));
        return [.. json.RootElement.GetProperty("data").EnumerateArray().Select(model => model.GetProperty("id").GetString())];
    }
}

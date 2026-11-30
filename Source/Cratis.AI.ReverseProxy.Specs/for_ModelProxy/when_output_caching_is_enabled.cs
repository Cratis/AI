// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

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
    string?[] _firstModels;
    string?[] _secondModels;

    void Establish()
    {
        _endpoints.Set(_endpoint with { Id = "second", Models = [new("other")] });
        _access.IsCaller(Arg.Any<HttpContext>()).Returns(call => call.Arg<HttpContext>().Request.Headers["x-caller"].Count > 0 &&
            call.Arg<HttpContext>().Request.Headers["x-caller"] != "denied");
        _access.Allows(Arg.Any<HttpContext>(), Arg.Any<ModelEndpoint>()).Returns(call =>
            call.Arg<HttpContext>().Request.Headers["x-caller"] == call.Arg<ModelEndpoint>().Id);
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
    }

    [Fact] void should_still_cache_non_listing_routes() => _cacheableRequests.ShouldEqual(1);
    [Fact] void should_list_only_the_first_callers_models() => _firstModels.ShouldContainOnly(["llama3"]);
    [Fact] void should_not_reuse_the_first_response_for_an_unauthorized_caller() => _denied.Response.StatusCode.ShouldEqual(StatusCodes.Status401Unauthorized);
    [Fact] void should_list_only_the_second_callers_models() => _secondModels.ShouldContainOnly(["other"]);
    [Fact] void should_forbid_caching_both_success_and_denial() => new[] { _first, _denied, _second }.All(ForbidsCaching).ShouldBeTrue();

    static bool ForbidsCaching(HttpContext context) =>
        CacheControlHeaderValue.TryParse(context.Response.Headers.CacheControl, out var cacheControl) && cacheControl.Private && cacheControl.NoStore;

    static async Task<string?[]> Models(HttpContext context)
    {
        using var json = JsonDocument.Parse(await ReadResponse(context));
        return [.. json.RootElement.GetProperty("data").EnumerateArray().Select(model => model.GetProperty("id").GetString())];
    }
}

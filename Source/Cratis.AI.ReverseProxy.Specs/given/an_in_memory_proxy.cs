// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.ReverseProxy.Endpoints;
using Cratis.AI.ReverseProxy.Protocols;
using Cratis.AI.ReverseProxy.Routing;
using Cratis.AI.ReverseProxy.Transport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.ReverseProxy.given;

public class an_in_memory_proxy : Specification
{
    protected ModelEndpoints _endpoints;
    protected IModelAccess _access;
    protected IModelTransport _transport;
    protected ModelEndpoint _endpoint;
    WebApplication _app;
    RequestDelegate _pipeline;

    void Establish()
    {
        _endpoints = new();
        _endpoint = new("unrouted", "Workstation", "http://backend.invalid", AIProtocol.OpenAI, [new("llama3")]);
        _endpoints.Set(_endpoint);
        _access = Substitute.For<IModelAccess>();
        _access.IsCaller(Arg.Any<HttpContext>()).Returns(true);
        _access.Allows(Arg.Any<HttpContext>(), Arg.Any<ModelEndpoint>()).Returns(true);
        _transport = Substitute.For<IModelTransport>();
        _transport.Send(Arg.Any<ModelEndpoint>(), Arg.Any<HttpRequestMessage>(), Arg.Any<CancellationToken>())
            .Returns(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK));
    }

    async Task Destroy()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }

        _endpoints.Dispose();
    }

    protected void BuildProxy(
        Action<ModelProxyOptions>? configure = null,
        bool outputCache = false,
        Action<IEndpointRouteBuilder>? map = null,
        Action<IServiceCollection>? configureServices = null,
        Action<IServiceCollection>? registerProxy = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        if (registerProxy is null)
        {
            builder.Services.AddCratisAIReverseProxy(configure);
            builder.Services.AddSingleton(_transport);
        }
        else
        {
            registerProxy(builder.Services);
        }

        builder.Services.AddSingleton<IModelEndpoints>(_endpoints);
        builder.Services.AddSingleton(_access);
        configureServices?.Invoke(builder.Services);
        if (outputCache)
        {
            builder.Services.AddOutputCache(options => options.AddBasePolicy(policy => policy.Cache()));
        }

        _app = builder.Build();
        _app.UseRouting();
        if (outputCache)
        {
            _app.UseOutputCache();
        }

        var pipeline = (IApplicationBuilder)_app;
        pipeline.UseEndpoints(endpoints =>
        {
            endpoints.MapCratisAIReverseProxy();
            map?.Invoke(endpoints);
        });
        _pipeline = pipeline.Build();
    }

    protected async Task<HttpContext> Send(string method, string path, Stream? body = null, Action<HttpRequest>? configure = null)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Scheme = "http";
        context.Request.Host = new("proxy.invalid");
        context.Request.Protocol = "HTTP/1.1";
        context.Request.Method = method;
        context.Request.Path = path;
        if (body is not null)
        {
            context.Request.Body = body;
            context.Request.ContentType = "application/json";
            context.Features.Set<IHttpRequestBodyDetectionFeature>(new RequestWithBody());
        }

        configure?.Invoke(context.Request);
        context.Response.Body = new MemoryStream();
        await _pipeline(context);
        return context;
    }

    protected static async Task<string> ReadResponse(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        return await reader.ReadToEndAsync();
    }

    sealed class RequestWithBody : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }
}

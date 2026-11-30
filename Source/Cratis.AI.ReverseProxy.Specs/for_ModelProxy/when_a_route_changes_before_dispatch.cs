// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.ReverseProxy.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Yarp.ReverseProxy.Transforms;
using Yarp.ReverseProxy.Transforms.Builder;

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_a_route_changes_before_dispatch : given.an_in_memory_proxy
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task should_require_the_authorized_generation(bool remove)
    {
        BuildProxy(configureServices: services => services.AddSingleton<ITransformProvider>(new ChangeBeforeDispatch(() => ChangeRoute(remove))));

        await using var body = new MemoryStream("""{"model":"llama3"}"""u8.ToArray());

        var response = await Send(HttpMethods.Post, "/ai/v1/chat/completions", body);

        response.Response.StatusCode.ShouldEqual(StatusCodes.Status502BadGateway);
        await _access.Received(1).Allows(Arg.Any<HttpContext>(), Arg.Is<ModelEndpoint>(endpoint => endpoint.BaseUrl == _endpoint.BaseUrl));
        await _transport.DidNotReceiveWithAnyArgs().Send(default!, default!, TestContext.Current.CancellationToken);
    }

    void ChangeRoute(bool remove)
    {
        if (remove)
        {
            _endpoints.Remove(_endpoint.Id);
        }
        else
        {
            _endpoints.Set(_endpoint with { BaseUrl = "http://other-backend.invalid" });
        }
    }

    sealed class ChangeBeforeDispatch(Action change) : ITransformProvider
    {
        public void ValidateRoute(TransformRouteValidationContext context) { }

        public void ValidateCluster(TransformClusterValidationContext context) { }

        public void Apply(TransformBuilderContext context) => context.AddRequestTransform(_ =>
        {
            change();
            return ValueTask.CompletedTask;
        });
    }
}

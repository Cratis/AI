// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_OpenAIImagesProtocol.when_generating;

public class and_the_vendor_refuses_the_prompt : given.an_image_endpoint
{
    ImageModelFailure _failure;

    async Task Because()
    {
        var result = await Generate(HttpStatusCode.BadRequest, """{"error":{"code":"content_policy_violation"}}""");
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_return_a_refusal() => _failure.Kind.ShouldEqual(ImageModelFailureKind.Refused);
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_OpenAIImagesProtocol.when_generating;

public class and_the_vendor_answers_with_a_url : given.an_image_endpoint
{
    ImageModelFailure _failure;

    async Task Because()
    {
        var result = await Generate(HttpStatusCode.OK, """{"data":[{"url":"https://vendor.example/image.png"}]}""");
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_fail_instead_of_returning_a_url() => _failure.Kind.ShouldEqual(ImageModelFailureKind.Failed);
    [Fact] void should_not_fetch_the_image() => _requests.ShouldEqual(1);
}

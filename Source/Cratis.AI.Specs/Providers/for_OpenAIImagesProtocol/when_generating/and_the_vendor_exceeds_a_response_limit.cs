// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_OpenAIImagesProtocol.when_generating;

public class and_the_vendor_exceeds_a_response_limit : given.an_image_endpoint
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task should_fail_when_the_body_is_too_large(bool withContentLength)
    {
        using var content = new OversizedBody();
        if (withContentLength) content.Headers.ContentLength = OpenAIImagesProtocol.MaxResponseBytes + ImageResponse.Length;

        var result = await Generate(HttpStatusCode.OK, content);

        Assert.True(result.TryGetError(out var failure));
        failure.Kind.ShouldEqual(ImageModelFailureKind.Failed);
    }

    [Fact]
    public async Task should_fail_when_more_images_are_returned_than_requested()
    {
        var result = await Generate(HttpStatusCode.OK, """{"data":[{"b64_json":"iVBORw0KGgo="},{"b64_json":"iVBORw0KGgo="}]}""");

        Assert.True(result.TryGetError(out var failure));
        failure.Kind.ShouldEqual(ImageModelFailureKind.Failed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public async Task should_fail_when_an_image_decodes_to_more_than_the_limit(int extraEncodedCharacters)
    {
        const string pngPrefix = "iVBORw0KGgoA";
        const int encodedLimit = (OpenAIImagesProtocol.MaxDecodedImageBytes + 2) / 3 * 4;
        var encoded = pngPrefix + new string('A', encodedLimit - pngPrefix.Length + extraEncodedCharacters);
        var result = await Generate(HttpStatusCode.OK, $$"""{"data":[{"b64_json":"{{encoded}}"}]}""");

        Assert.True(result.TryGetError(out var failure));
        failure.Kind.ShouldEqual(ImageModelFailureKind.Failed);
    }

    sealed class OversizedBody : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            var block = new byte[64 * 1024];
            Array.Fill(block, (byte)' ');
            for (var written = 0; written < OpenAIImagesProtocol.MaxResponseBytes; written += block.Length)
            {
                await stream.WriteAsync(block, cancellationToken);
            }

            await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(ImageResponse), cancellationToken);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}

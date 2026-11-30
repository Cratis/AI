// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Microsoft.AspNetCore.Http;

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_a_request_reaches_the_model_lookup_limit : given.an_in_memory_proxy
{
    const string Json = """{"model":"llama3"}""";

    void Establish() => BuildProxy(options => options.MaxRequestBodyBytes = Json.Length);

    [Theory]
    [InlineData(false, false, false, StatusCodes.Status200OK)]
    [InlineData(true, false, false, StatusCodes.Status200OK)]
    [InlineData(false, false, true, StatusCodes.Status413PayloadTooLarge)]
    [InlineData(true, false, true, StatusCodes.Status413PayloadTooLarge)]
    [InlineData(false, true, true, StatusCodes.Status413PayloadTooLarge)]
    public async Task should_apply_the_same_limit_to_declared_and_streamed_lengths(bool seekable, bool declareLength, bool addByte, int status)
    {
        var bytes = Encoding.UTF8.GetBytes(addByte ? Json + " " : Json);
        await using var body = seekable ? new MemoryStream(bytes) : new NonSeekableBody(bytes);

        var response = await Send(HttpMethods.Post, "/ai/v1/chat/completions", body, request => request.ContentLength = declareLength ? bytes.Length : null);

        response.Response.StatusCode.ShouldEqual(status);
        if (status == StatusCodes.Status413PayloadTooLarge)
        {
            await _transport.DidNotReceiveWithAnyArgs().Send(default!, default!, TestContext.Current.CancellationToken);
        }
    }

    sealed class NonSeekableBody(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }
}

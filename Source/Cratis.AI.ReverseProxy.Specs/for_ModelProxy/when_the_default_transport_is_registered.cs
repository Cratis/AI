// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Text;
using Cratis.AI.ReverseProxy.Endpoints;
using Cratis.AI.ReverseProxy.Protocols;
using Cratis.AI.ReverseProxy.Transport;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.ReverseProxy.for_ModelProxy;

public class when_the_default_transport_is_registered : Specification
{
    static readonly ModelEndpoint _endpoint = new("test", "Test", "http://backend.invalid/mount", AIProtocol.Anthropic, []);
    readonly List<BackendConnection> _connections = [];
    HttpStatusCode _firstStatus;
    int _firstRequestCount;
    IModelTransport _override;
    IModelTransport _selectedOverride;

    async Task Because()
    {
        using var unrelatedClient = new HttpClient(new RejectingHandler());
        var services = new ServiceCollection().AddSingleton(unrelatedClient).AddCratisAIReverseProxy();
        await using (var provider = services.BuildServiceProvider())
        {
            var transport = Assert.IsType<DirectModelTransport>(provider.GetRequiredService<IModelTransport>());
            var handler = transport.Handler ?? throw new InvalidOperationException("Expected a default handler.");
            handler.UseProxy = false;
            handler.ConnectCallback = (_, _) => ValueTask.FromResult<Stream>(Connect());

            _firstStatus = await Send(transport);
            _firstRequestCount = _connections.Count;
            await Send(transport);
        }

        _override = Substitute.For<IModelTransport>();
        var overrides = new ServiceCollection().AddSingleton(_override).AddCratisAIReverseProxy();
        await using var withOverride = overrides.BuildServiceProvider();
        _selectedOverride = withOverride.GetRequiredService<IModelTransport>();
    }

    [Fact] void should_return_the_redirect_without_following_it() => (_firstStatus, _firstRequestCount).ShouldEqual((HttpStatusCode.Found, 1));
    [Fact] void should_not_store_a_backend_cookie() => Assert.DoesNotContain("Cookie:", _connections[1].Request, StringComparison.OrdinalIgnoreCase);
    [Fact] void should_preserve_an_explicit_transport_override() => Assert.Same(_override, _selectedOverride);

    BackendConnection Connect()
    {
        var response = _connections.Count == 0
            ? "HTTP/1.1 302 Found\r\nLocation: /other\r\nSet-Cookie: example=1; Path=/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"
            : "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
        var connection = new BackendConnection(response);
        _connections.Add(connection);
        return connection;
    }

    static async Task<HttpStatusCode> Send(IModelTransport transport)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "http://test.models.proxy/v1/models");
        using var response = await transport.Send(_endpoint, request, CancellationToken.None);
        return response.StatusCode;
    }

    sealed class RejectingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The unrelated client must not receive the proxy's requests.");
    }

    sealed class BackendConnection(string response) : Stream
    {
        readonly MemoryStream _response = new(Encoding.ASCII.GetBytes(response));
        readonly MemoryStream _request = new();

        public string Request => Encoding.ASCII.GetString(_request.ToArray());
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => _response.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => _request.Write(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => _response.ReadAsync(buffer, cancellationToken);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => _request.WriteAsync(buffer, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _response.Dispose();
                _request.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

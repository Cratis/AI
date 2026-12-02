// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cratis.AI.Configuration.for_OutboundHttpRegistration.given;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Configuration.for_OutboundHttpRegistration;

public class when_a_tls_certificate_is_untrusted : an_outbound_host
{
    const string Host = "models.invalid";
    readonly TaskCompletionSource<string?> _sni = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Exception? _failure;
    string? _authority;
    int _httpRequests;

    async Task Because()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={Host}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var extension = new SubjectAlternativeNameBuilder();
        extension.AddDnsName(Host);
        request.CertificateExtensions.Add(extension.Build());
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(1));

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0, endpoint => endpoint.UseHttps(https =>
        {
            https.ServerCertificateSelector = (_, host) =>
            {
                _sni.TrySetResult(host);
                return certificate;
            };
        })));
        await using var server = builder.Build();
        server.Run(context =>
        {
            Interlocked.Increment(ref _httpRequests);
            return context.Response.WriteAsync("unexpected request");
        });
        await server.StartAsync();

        var local = new IPEndPoint(IPAddress.Loopback, new Uri(server.Urls.Single()).Port);
        using var client = new HttpClient(Handler(
            ConfigurationFor($"https://{Host}:443/"),
            _ => Task.FromResult<IPAddress[]>([PublicAddress]),
            (_, cancellationToken) => ConnectLocally(local, cancellationToken)));
        _failure = await Catch.Exception(() => client.GetAsync($"https://{Host}/v1/models"));
        _authority = await _sni.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact] void should_use_the_origin_host_as_the_tls_authority() => _authority.ShouldEqual(Host);
    [Fact] void should_reject_the_certificate() => ((_failure as HttpRequestException)?.HttpRequestError).ShouldEqual(HttpRequestError.SecureConnectionError);
    [Fact] void should_not_send_http_over_the_untrusted_connection() => _httpRequests.ShouldEqual(0);
}

// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests.Transport;

// HTTPS speaking HTTP/1.1 only, which carries gRPC-Web and rejects native gRPC like the standard
// deployment edge; cleartext HTTP/2 like the server's dedicated native gRPC listener; and
// cleartext HTTP/1.1 for explicit gRPC-Web without TLS.
public sealed class InProcessGrpcServerFixture : IAsyncLifetime
{
    private readonly X509Certificate2 _certificate = CreateLoopbackCertificate();
    private WebApplication? _app;
    private ListenOptions? _grpcWeb;
    private ListenOptions? _native;
    private ListenOptions? _cleartextGrpcWeb;

    public FailingGrpcEndpoint Failing { get; } = new();

    public Uri GrpcWebOnlyAddress => AddressOf(_grpcWeb, Uri.UriSchemeHttps);

    public Uri NativeAddress => AddressOf(_native, Uri.UriSchemeHttp);

    public Uri CleartextGrpcWebOnlyAddress => AddressOf(_cleartextGrpcWeb, Uri.UriSchemeHttp);

    public ConcurrentQueue<Proto.ApplyEditsRequest> ReceivedEdits { get; } = new();

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.Listen(IPAddress.Loopback, 0, listen =>
            {
                _grpcWeb = listen;
                listen.Protocols = HttpProtocols.Http1;
                listen.UseHttps(_certificate);
            });
            kestrel.Listen(IPAddress.Loopback, 0, listen =>
            {
                _native = listen;
                listen.Protocols = HttpProtocols.Http2;
            });
            kestrel.Listen(IPAddress.Loopback, 0, listen =>
            {
                _cleartextGrpcWeb = listen;
                listen.Protocols = HttpProtocols.Http1;
            });
        });
        builder.Services.AddGrpc();
        builder.Services.AddSingleton(ReceivedEdits);

        _app = builder.Build();
        _app.Use(Failing.InvokeAsync);
        _app.UseGrpcWeb(new GrpcWebOptions { DefaultEnabled = true });
        _app.MapGrpcService<FakeFeatureService>();
        await _app.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }

        _certificate.Dispose();
    }

    public HttpMessageHandler CreateHandlerTrustingTestCertificate()
    {
        var thumbprint = _certificate.GetCertHashString();
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            SslOptions =
            {
                RemoteCertificateValidationCallback = (_, presented, _, _) =>
                    presented is not null && presented.GetCertHashString() == thumbprint,
            },
        };
    }

    private static Uri AddressOf(ListenOptions? listener, string scheme) => listener?.IPEndPoint is { Port: > 0 } bound
        ? new Uri($"{scheme}://{bound}")
        : throw new InvalidOperationException("The server has a port only after it has started.");

    private static X509Certificate2 CreateLoopbackCertificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
        var subjectAlternativeNames = new SubjectAlternativeNameBuilder();
        subjectAlternativeNames.AddIpAddress(IPAddress.Loopback);
        subjectAlternativeNames.AddDnsName("localhost");
        request.CertificateExtensions.Add(subjectAlternativeNames.Build());
        var now = DateTimeOffset.UtcNow;
        using var ephemeral = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pfx), password: null);
    }
}

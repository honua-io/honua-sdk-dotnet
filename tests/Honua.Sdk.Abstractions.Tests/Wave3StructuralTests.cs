// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.Abstractions.Tests;

public sealed class Wave3StructuralTests
{
    [Fact]
    public void HonuaException_WithoutReceipt_ReturnsSharedEmptyProtocolMetadata()
    {
        var first = new HonuaConfigurationException("boom");
        var second = new HonuaConfigurationException("boom-2");

        Assert.Same(HonuaProtocolMetadata.Empty, first.ProtocolMetadata);
        Assert.Same(HonuaProtocolMetadata.Empty, second.ProtocolMetadata);
        Assert.Empty(HonuaProtocolMetadata.Empty.Initial);
        Assert.Empty(HonuaProtocolMetadata.Empty.Trailing);
    }

    [Fact]
    public void HonuaFailureReceipt_DefaultProtocolMetadata_UsesSharedEmptyInstance()
    {
        var receipt = HonuaFailureReceiptFactory.FromTransportFailure();
        Assert.Same(HonuaProtocolMetadata.Empty, receipt.ProtocolMetadata);
    }

    [Fact]
    public async Task HonuaAuthHandler_DirectInstantiation_AppliesApiKeyHeader()
    {
        var options = new TestAuthenticatedOptions
        {
            BaseAddress = new Uri("https://honua.example.com"),
            ApiKey = "direct-key",
        };
        string? capturedKey = null;
        using var handler = new HonuaAuthHandler<TestAuthenticatedOptions>(
            options,
            "test-service",
            uri => HonuaClientOptionsValidation.ValidateBaseAddress(uri, "test"))
        {
            InnerHandler = new CaptureHandler(req =>
            {
                req.Headers.TryGetValues("X-API-Key", out var values);
                capturedKey = values?.SingleOrDefault();
                return new HttpResponseMessage(HttpStatusCode.OK);
            }),
        };
        using var client = new HttpClient(handler) { BaseAddress = options.BaseAddress };

        using var response = await client.GetAsync("/ping");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("direct-key", capturedKey);
    }

    private sealed class TestAuthenticatedOptions : HonuaClientOptionsBase, IHonuaAuthenticationOptions
    {
        public string? ApiKey { get; set; }
        public Func<CancellationToken, Task<string?>>? ApiKeyProvider { get; set; }
        public string? BearerToken { get; set; }
        public Func<CancellationToken, Task<string?>>? BearerTokenProvider { get; set; }
        public IHonuaAccessTokenProvider? AccessTokenProvider { get; set; }
        public IReadOnlyList<string> AuthenticationScopes { get; set; } = [];
        public string? AuthenticationAudience { get; set; }
        public HonuaAuthenticationDiagnosticHandler? AuthenticationDiagnostics { get; set; }
    }

    private sealed class CaptureHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}

// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.Catalogs.StacTests.Fixtures;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Catalogs.StacTests;

public sealed class HonuaStacAuthHandlerTests
{
    [Fact]
    public async Task AuthHandler_UsesCredentialProvidersPerRequest()
    {
        var apiKeyCalls = 0;
        var bearerTokenCalls = 0;
        var capturedCredentials = new List<(string? ApiKey, string? Authorization)>();

        var options = Options.Create(new HonuaStacClientOptions
        {
            BaseAddress = new Uri("https://localhost:5001"),
            ApiKeyProvider = _ => Task.FromResult<string?>($"stac-key-{++apiKeyCalls}"),
            BearerTokenProvider = _ => Task.FromResult<string?>($"stac-token-{++bearerTokenCalls}")
        });

        var innerHandler = new MockHttpHandler(req =>
        {
            req.Headers.TryGetValues("X-API-Key", out var apiValues);
            capturedCredentials.Add((apiValues?.SingleOrDefault(), req.Headers.Authorization?.ToString()));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        });

        var authHandler = new Honua.Sdk.Abstractions.Authentication.HonuaAuthHandler<HonuaStacClientOptions>(options.Value, "stac", HonuaStacClientOptions.ValidateBaseAddress)
        {
            InnerHandler = innerHandler
        };

        using var httpClient = new HttpClient(authHandler)
        {
            BaseAddress = new Uri("https://localhost:5001")
        };

        await httpClient.GetAsync("/stac");
        await httpClient.GetAsync("/stac");

        Assert.Collection(
            capturedCredentials,
            first =>
            {
                Assert.Equal("stac-key-1", first.ApiKey);
                Assert.Equal("Bearer stac-token-1", first.Authorization);
            },
            second =>
            {
                Assert.Equal("stac-key-2", second.ApiKey);
                Assert.Equal("Bearer stac-token-2", second.Authorization);
            });
    }
}

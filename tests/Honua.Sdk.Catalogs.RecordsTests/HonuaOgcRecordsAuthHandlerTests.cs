// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Catalogs.Records;
using Honua.Sdk.Catalogs.RecordsTests.Fixtures;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Catalogs.RecordsTests;

public sealed class HonuaOgcRecordsAuthHandlerTests
{
    [Fact]
    public async Task AuthHandler_UsesCredentialProvidersPerRequest()
    {
        var apiKeyCalls = 0;
        var bearerTokenCalls = 0;
        var capturedCredentials = new List<(string? ApiKey, string? Authorization)>();

        var options = Options.Create(new HonuaOgcRecordsClientOptions
        {
            BaseAddress = new Uri("https://localhost:5001"),
            ApiKeyProvider = _ => Task.FromResult<string?>($"records-key-{++apiKeyCalls}"),
            BearerTokenProvider = _ => Task.FromResult<string?>($"records-token-{++bearerTokenCalls}")
        });

        var innerHandler = new MockHttpHandler(req =>
        {
            req.Headers.TryGetValues("X-API-Key", out var apiValues);
            capturedCredentials.Add((apiValues?.SingleOrDefault(), req.Headers.Authorization?.ToString()));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        });

        var authHandler = new Honua.Sdk.Abstractions.Authentication.HonuaAuthHandler<HonuaOgcRecordsClientOptions>(options.Value, "ogc-records", HonuaOgcRecordsClientOptions.ValidateBaseAddress)
        {
            InnerHandler = innerHandler
        };

        using var httpClient = new HttpClient(authHandler)
        {
            BaseAddress = new Uri("https://localhost:5001")
        };

        await httpClient.GetAsync("/ogc/records");
        await httpClient.GetAsync("/ogc/records");

        Assert.Collection(
            capturedCredentials,
            first =>
            {
                Assert.Equal("records-key-1", first.ApiKey);
                Assert.Equal("Bearer records-token-1", first.Authorization);
            },
            second =>
            {
                Assert.Equal("records-key-2", second.ApiKey);
                Assert.Equal("Bearer records-token-2", second.Authorization);
            });
    }
}

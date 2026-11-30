// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Portal.Exceptions;
using Honua.Sdk.GeoServices.Portal.Models;
using Honua.Sdk.GeoServices.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.GeoServices.Tests.Portal;

public sealed class HonuaPortalFeatureServiceTests
{
    [Fact]
    public async Task OpenFeatureServiceAsync_ResolvesFeatureServerAndPropagatesPortalToken()
    {
        var featureRequests = new List<(Uri Uri, string? Authorization)>();

        using var portalHandler = new MockHttpHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath.EndsWith("/generateToken", StringComparison.Ordinal))
            {
                return Task.FromResult(HonuaPortalClientTests.JsonResponse(
                    $$"""{"token":"portal-secret-token","expires":{{HonuaPortalClientTests.SampleExpiresMs}},"ssl":true}"""));
            }

            if (req.RequestUri.AbsolutePath.EndsWith("/content/items/svc-org-feature", StringComparison.Ordinal))
            {
                Assert.Equal("Bearer portal-secret-token", req.Headers.Authorization?.ToString());
                return Task.FromResult(HonuaPortalClientTests.JsonResponse("""
                    {
                      "id": "svc-org-feature",
                      "owner": "honua",
                      "created": 1700000000000,
                      "modified": 1700000000000,
                      "type": "Feature Service",
                      "title": "Portal Org",
                      "url": "https://honua.example/gis/rest/services/Utilities/portal_org/FeatureServer/0",
                      "access": "org"
                    }
                    """));
            }

            return Task.FromResult(HonuaPortalClientTests.JsonResponse(
                """{"error":{"code":404,"message":"Not found"}}""",
                HttpStatusCode.NotFound));
        });

        Func<HttpMessageHandler> featureHandlerFactory = () => new MockHttpHandler(req =>
        {
            featureRequests.Add((req.RequestUri!, req.Headers.Authorization?.ToString()));
            if (req.RequestUri!.AbsolutePath.EndsWith("/query", StringComparison.Ordinal))
            {
                return Task.FromResult(HonuaPortalClientTests.JsonResponse(
                    """{"objectIdFieldName":"objectid","features":[{"attributes":{"objectid":1,"name":"org-alpha"}}]}"""));
            }

            return Task.FromResult(HonuaPortalClientTests.JsonResponse("""{"layers":[{"id":0,"name":"Portal Org Points"}]}"""));
        });

        using var portalHttp = new HttpClient(portalHandler) { BaseAddress = new Uri("https://honua.example/gis") };
        var portalClient = new HonuaPortalClient(portalHttp, new HonuaPortalClientOptions
        {
            BaseAddress = new Uri("https://honua.example/gis/sharing/rest"),
            PrimaryHttpMessageHandlerFactory = featureHandlerFactory,
        });

        await portalClient.GenerateTokenAsync(new PortalGenerateTokenRequest
        {
            Username = "alice",
            Password = "secret",
        });

        using var handle = await portalClient.OpenFeatureServiceAsync("svc-org-feature");
        Assert.Equal("Utilities/portal_org", handle.ServiceId);
        Assert.Equal(0, handle.LayerId);
        Assert.Equal(new Uri("https://honua.example/gis/"), handle.BaseAddress);

        var serviceInfo = await handle.FeatureServerClient.GetServiceInfoAsync(handle.ServiceId);
        var query = await handle.FeatureServerClient.QueryAsync(
            handle.ServiceId,
            handle.LayerId!.Value,
            new FeatureServerQueryParams { Where = "1=1" });

        Assert.Single(serviceInfo.Layers!);
        Assert.Single(query.Features!);
        Assert.Equal(2, featureRequests.Count);
        Assert.All(featureRequests, request => Assert.Equal("Bearer portal-secret-token", request.Authorization));
        Assert.Equal(
            "https://honua.example/gis/rest/services/Utilities/portal_org/FeatureServer?f=json",
            featureRequests[0].Uri.AbsoluteUri);
        Assert.Contains(
            "https://honua.example/gis/rest/services/Utilities/portal_org/FeatureServer/0/query?",
            featureRequests[1].Uri.AbsoluteUri,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenFeatureService_RejectsCrossOriginAndNonFeatureServiceUrls()
    {
        using var http = new HttpClient(new MockHttpHandler(_ => Task.FromResult(HonuaPortalClientTests.JsonResponse("{}"))))
        {
            BaseAddress = new Uri("https://honua.example"),
        };
        var client = new HonuaPortalClient(http);
        client.SetToken("sensitive-token");

        var crossOriginItem = new PortalSharingItem
        {
            Id = "svc-evil",
            Type = "Feature Service",
            Url = "https://attacker.example/rest/services/stolen/FeatureServer",
        };
        var crossOriginEx = Assert.Throws<HonuaPortalException>(() => client.OpenFeatureService(crossOriginItem));
        Assert.Contains("cross-origin", crossOriginEx.Message, StringComparison.OrdinalIgnoreCase);

        var mapServiceItem = new PortalSharingItem
        {
            Id = "svc-map",
            Type = "Map Service",
            Url = "https://honua.example/rest/services/basemap/MapServer",
        };
        Assert.Throws<HonuaPortalException>(() => client.OpenFeatureService(mapServiceItem));

        var missingUrlItem = new PortalSharingItem
        {
            Id = "svc-empty",
            Type = "Feature Service",
            Url = null,
        };
        Assert.Throws<HonuaPortalException>(() => client.OpenFeatureService(missingUrlItem));

        string? publicAuth = "sentinel";
        var anonClient = new HonuaPortalClient(http, new HonuaPortalClientOptions
        {
            BaseAddress = new Uri("https://honua.example"),
            PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(req =>
            {
                publicAuth = req.Headers.Authorization?.ToString();
                return Task.FromResult(HonuaPortalClientTests.JsonResponse("""{"layers":[{"id":0,"name":"Public"}]}"""));
            }),
        });
        using var publicHandle = anonClient.OpenFeatureService(new PortalSharingItem
        {
            Id = "svc-pub",
            Type = "Feature Service",
            Url = "/rest/services/portal_public/FeatureServer",
        });
        await publicHandle.FeatureServerClient.GetServiceInfoAsync(publicHandle.ServiceId);
        Assert.Null(publicAuth);
    }

    [Fact]
    public async Task OpenFeatureService_SupportsOverrideTokenAndFallbackApiKey()
    {
        var seenHeaders = new List<(string? Auth, string? ApiKey)>();
        using var http = new HttpClient(new MockHttpHandler(_ => Task.FromResult(HonuaPortalClientTests.JsonResponse("{}"))))
        {
            BaseAddress = new Uri("https://honua.example"),
        };
        var client = new HonuaPortalClient(http, new HonuaPortalClientOptions
        {
            BaseAddress = new Uri("https://honua.example"),
            ApiKey = "fallback-key",
            PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(req =>
            {
                var apiKey = req.Headers.TryGetValues("X-API-Key", out var values) ? values.FirstOrDefault() : null;
                seenHeaders.Add((req.Headers.Authorization?.ToString(), apiKey));
                return Task.FromResult(HonuaPortalClientTests.JsonResponse("""{"layers":[{"id":0,"name":"L0"}]}"""));
            }),
        });

        var item = new PortalSharingItem
        {
            Id = "svc-1",
            Type = "Feature Service",
            Url = "https://honua.example/rest/services/svc_one/FeatureServer",
        };

        using (var fallbackHandle = client.OpenFeatureService(item))
        {
            await fallbackHandle.FeatureServerClient.GetServiceInfoAsync(fallbackHandle.ServiceId);
        }

        using (var overrideHandle = client.OpenFeatureService(item, new PortalFeatureServiceOpenOptions { Token = "override-tok", LayerId = 7 }))
        {
            Assert.Equal(7, overrideHandle.LayerId);
            await overrideHandle.FeatureServerClient.GetServiceInfoAsync(overrideHandle.ServiceId);
        }

        Assert.Equal([(null, "fallback-key"), ("Bearer override-tok", null)], seenHeaders);
    }

    [Fact]
    public async Task AddHonuaPortal_RegistersClientValidatesOptionsAndDoesNotRetryGenerateToken()
    {
        Assert.Throws<HonuaConfigurationException>(() =>
        {
            var services = new ServiceCollection();
            services.AddHonuaPortal(_ => { });
        });

        Assert.Throws<HonuaConfigurationException>(() =>
        {
            var services = new ServiceCollection();
            services.AddHonuaPortal(o =>
            {
                o.BaseAddress = new Uri("http://portal.example.com");
                o.Token = "plaintext-secret";
            });
        });

        var infoAttempts = 0;
        var tokenAttempts = 0;
        var services = new ServiceCollection();
        services.AddHonuaPortal(o =>
        {
            o.BaseAddress = new Uri("https://honua.example/sharing/rest");
            o.EnableRetry = true;
            o.MaxRetryAttempts = 2;
            o.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(req =>
            {
                if (req.RequestUri!.AbsolutePath.EndsWith("/info", StringComparison.Ordinal))
                {
                    infoAttempts++;
                    if (infoAttempts == 1)
                    {
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                    }

                    return Task.FromResult(HonuaPortalClientTests.JsonResponse(
                        """{"owningSystemUrl":"https://honua.example","authInfo":{"isTokenBasedSecurity":true}}"""));
                }

                tokenAttempts++;
                return Task.FromResult(HonuaPortalClientTests.JsonResponse(
                    """{"error":{"code":503,"message":"Unavailable"}}""",
                    HttpStatusCode.ServiceUnavailable));
            });
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaPortalClient>();

        var info = await client.GetInfoAsync();
        Assert.Equal("https://honua.example", info.OwningSystemUrl);
        Assert.Equal(2, infoAttempts);

        await Assert.ThrowsAsync<HonuaPortalException>(() => client.GenerateTokenAsync(
            new PortalGenerateTokenRequest { Username = "alice", Password = "secret" }));
        Assert.Equal(1, tokenAttempts);
    }
}

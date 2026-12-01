// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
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
        using var portalHandler = CreatePortalAndItemHandler();
        using var portalHttp = new HttpClient(portalHandler) { BaseAddress = new Uri("https://honua.example/gis") };
        var portalClient = new HonuaPortalClient(portalHttp, new HonuaPortalClientOptions
        {
            BaseAddress = new Uri("https://honua.example/gis/sharing/rest"),
            PrimaryHttpMessageHandlerFactory = () => CreateFeatureServerRecordingHandler(featureRequests),
        });

        await portalClient.GenerateTokenAsync(new PortalGenerateTokenRequest { Username = "alice", Password = "secret" });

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
        Assert.Equal("https://honua.example/gis/rest/services/Utilities/portal_org/FeatureServer?f=json", featureRequests[0].Uri.AbsoluteUri);
        Assert.Contains("https://honua.example/gis/rest/services/Utilities/portal_org/FeatureServer/0/query?", featureRequests[1].Uri.AbsoluteUri, StringComparison.Ordinal);
    }

    private static MockHttpHandler CreatePortalAndItemHandler() => new(req =>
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
                {"id":"svc-org-feature","owner":"honua","created":1700000000000,"modified":1700000000000,"type":"Feature Service","title":"Portal Org","url":"https://honua.example/gis/rest/services/Utilities/portal_org/FeatureServer/0","access":"org"}
                """));
        }

        return Task.FromResult(HonuaPortalClientTests.JsonResponse(
            """{"error":{"code":404,"message":"Not found"}}""",
            HttpStatusCode.NotFound));
    });

    private static MockHttpHandler CreateFeatureServerRecordingHandler(List<(Uri Uri, string? Authorization)> recorded) => new(req =>
    {
        recorded.Add((req.RequestUri!, req.Headers.Authorization?.ToString()));
        var payload = req.RequestUri!.AbsolutePath.EndsWith("/query", StringComparison.Ordinal)
            ? """{"objectIdFieldName":"objectid","features":[{"attributes":{"objectid":1,"name":"org-alpha"}}]}"""
            : """{"layers":[{"id":0,"name":"Portal Org Points"}]}""";
        return Task.FromResult(HonuaPortalClientTests.JsonResponse(payload));
    });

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

    [Fact]
    public async Task OpenFeatureService_ViaDI_UsesHttpMessageHandlerFactoryAndAsSourceQueriesFeatures()
    {
        var handlerCreations = 0;
        var seenAuthorizations = new List<string?>();
        var services = new ServiceCollection();
        services.AddHonuaPortal(o =>
        {
            o.BaseAddress = new Uri("https://honua.example/gis/sharing/rest");
            o.EnableRetry = false;
            o.PrimaryHttpMessageHandlerFactory = () =>
            {
                Interlocked.Increment(ref handlerCreations);
                return CreatePooledFeatureServerMockHandler(seenAuthorizations);
            };
        });

        using var provider = services.BuildServiceProvider();
        var portal = provider.GetRequiredService<IHonuaPortalClient>();
        portal.SetToken("di-portal-token");

        var item = new PortalSharingItem
        {
            Id = "svc-parcels",
            Type = "Feature Service",
            Url = "https://honua.example/gis/rest/services/Parcels/FeatureServer/0",
        };

        using (var firstHandle = portal.OpenFeatureService(item))
        {
            var source = firstHandle.AsSource();
            Assert.Equal("Parcels/0", source.Descriptor.Id);
            Assert.Equal(FeatureProtocolIds.GeoServicesFeatureService, source.Descriptor.CanonicalProtocol);

            var result = await source.QueryAsync(new SourceQuery { Where = "1=1" });
            Assert.Single(result.Features);
            Assert.Equal("parcel-a", result.Features[0].Attributes["name"].GetString());
            Assert.Equal(3, firstHandle.AsSource(3).Descriptor.Locator.LayerId);
        }

        for (var i = 0; i < 2; i++)
        {
            using var nextHandle = portal.OpenFeatureService(item);
            var result = await nextHandle.AsSource(0).QueryAsync(new SourceQuery { Where = "1=1" });
            Assert.Single(result.Features);
        }

        Assert.Equal(["Bearer di-portal-token", "Bearer di-portal-token", "Bearer di-portal-token"], seenAuthorizations);
        Assert.Equal(2, handlerCreations);
    }

    private static MockHttpHandler CreatePooledFeatureServerMockHandler(List<string?> seenAuthorizations) => new(req =>
    {
        if (req.RequestUri!.AbsolutePath.EndsWith("/query", StringComparison.Ordinal))
        {
            seenAuthorizations.Add(req.Headers.Authorization?.ToString());
            return Task.FromResult(HonuaPortalClientTests.JsonResponse(
                """{"objectIdFieldName":"objectid","features":[{"attributes":{"objectid":42,"name":"parcel-a"}}]}"""));
        }

        return Task.FromResult(HonuaPortalClientTests.JsonResponse("""{"layers":[{"id":0,"name":"Parcels"}]}"""));
    });

    [Fact]
    public void PortalFeatureServiceHandle_AsSource_ValidatesLayerIdAndDisposal()
    {
        using var http = new HttpClient(new MockHttpHandler(_ => Task.FromResult(HonuaPortalClientTests.JsonResponse("{}"))))
        {
            BaseAddress = new Uri("https://honua.example"),
        };
        var client = new HonuaPortalClient(http);
        var rootItem = new PortalSharingItem
        {
            Id = "svc-root",
            Type = "Feature Service",
            Url = "https://honua.example/rest/services/Parcels/FeatureServer",
        };

        using var handle = client.OpenFeatureService(rootItem);
        Assert.Throws<InvalidOperationException>(() => handle.AsSource());
        Assert.Throws<ArgumentOutOfRangeException>(() => handle.AsSource(-1));

        var source = handle.AsSource(0);
        Assert.Equal("Parcels/0", source.Descriptor.Id);

        handle.Dispose();
        Assert.Throws<ObjectDisposedException>(() => handle.AsSource(0));
    }

    [Fact]
    public void AddHonuaPortal_ClientLifetimeMatchesScopedTokenStoreUnderScopeValidation()
    {
        var services = new ServiceCollection();
        services.AddHonuaPortal(o =>
        {
            o.BaseAddress = new Uri("https://honua.example/sharing/rest");
            o.EnableRetry = false;
            o.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(_ => Task.FromResult(HonuaPortalClientTests.JsonResponse("{}")));
        });

        Assert.All(
            services.Where(d => d.ServiceType == typeof(IHonuaPortalClient) || d.ServiceType == typeof(HonuaPortalClient)),
            d => Assert.Equal(ServiceLifetime.Scoped, d.Lifetime));

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();
        var first = scope.ServiceProvider.GetRequiredService<IHonuaPortalClient>();
        var second = scope.ServiceProvider.GetRequiredService<IHonuaPortalClient>();

        Assert.Same(first, second);
        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IHonuaPortalClient>());
    }

    [Fact]
    public void AddHonuaPortal_SharesTokenWithinScopeAndIsolatesAcrossScopes()
    {
        var services = new ServiceCollection();
        services.AddHonuaPortal(o =>
        {
            o.BaseAddress = new Uri("https://honua.example/sharing/rest");
            o.EnableRetry = false;
            o.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(_ => Task.FromResult(HonuaPortalClientTests.JsonResponse("{}")));
        });

        using var provider = services.BuildServiceProvider();
        using var scopeA = provider.CreateScope();
        using var scopeB = provider.CreateScope();

        var portalA1 = scopeA.ServiceProvider.GetRequiredService<IHonuaPortalClient>();
        portalA1.SetToken("scope-a-token");

        var portalA2 = scopeA.ServiceProvider.GetRequiredService<IHonuaPortalClient>();
        var portalB = scopeB.ServiceProvider.GetRequiredService<IHonuaPortalClient>();

        Assert.Equal("scope-a-token", portalA2.CurrentToken);
        Assert.Null(portalB.CurrentToken);
    }

    [Fact]
    public async Task AddHonuaPortal_FeatureServerPrimaryHandler_AppliesGeoServicesRetryResilience()
    {
        var attempts = 0;
        var services = new ServiceCollection();
        services.AddHonuaPortal(o =>
        {
            o.BaseAddress = new Uri("https://honua.example/gis/sharing/rest");
            o.EnableRetry = true;
            o.MaxRetryAttempts = 2;
            o.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(req => HandleRetryQueryRequest(req, ref attempts));
        });

        using var provider = services.BuildServiceProvider();
        var portal = provider.GetRequiredService<IHonuaPortalClient>();
        portal.SetToken("retry-token");

        var item = new PortalSharingItem
        {
            Id = "svc-retry",
            Type = "Feature Service",
            Url = "https://honua.example/gis/rest/services/Parcels/FeatureServer/0",
        };
        using var handle = portal.OpenFeatureService(item);
        var result = await handle.AsSource().QueryAsync(new SourceQuery { Where = "1=1" });

        Assert.Single(result.Features);
        Assert.Equal(2, attempts);
    }

    private static Task<HttpResponseMessage> HandleRetryQueryRequest(HttpRequestMessage req, ref int attempts)
    {
        if (!req.RequestUri!.AbsolutePath.EndsWith("/query", StringComparison.Ordinal))
        {
            return Task.FromResult(HonuaPortalClientTests.JsonResponse("""{"layers":[{"id":0,"name":"L0"}]}"""));
        }

        if (Interlocked.Increment(ref attempts) == 1)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }

        return Task.FromResult(HonuaPortalClientTests.JsonResponse(
            """{"objectIdFieldName":"objectid","features":[{"attributes":{"objectid":1,"name":"ok"}}]}"""));
    }

    [Fact]
    public void OpenFeatureService_RejectsPrimaryHandlerWithAllowAutoRedirectEnabled()
    {
        var item = new PortalSharingItem
        {
            Id = "svc-redir",
            Type = "Feature Service",
            Url = "https://honua.example/rest/services/Parcels/FeatureServer/0",
        };

        using var http = new HttpClient(new MockHttpHandler(_ => Task.FromResult(HonuaPortalClientTests.JsonResponse("{}"))))
        {
            BaseAddress = new Uri("https://honua.example"),
        };
        var client = new HonuaPortalClient(http);

        Assert.Throws<InvalidOperationException>(() =>
            client.OpenFeatureService(item, new PortalFeatureServiceOpenOptions
            {
                PrimaryHttpMessageHandlerFactory = () => new SocketsHttpHandler { AllowAutoRedirect = true },
            }));

        var services = new ServiceCollection();
        services.AddHonuaPortal(o =>
        {
            o.BaseAddress = new Uri("https://honua.example/sharing/rest");
            o.EnableRetry = false;
            o.PrimaryHttpMessageHandlerFactory = () => new SocketsHttpHandler { AllowAutoRedirect = true };
        });

        using var provider = services.BuildServiceProvider();
        var diClient = provider.GetRequiredService<IHonuaPortalClient>();
        Assert.Throws<InvalidOperationException>(() => diClient.OpenFeatureService(item));
    }
}

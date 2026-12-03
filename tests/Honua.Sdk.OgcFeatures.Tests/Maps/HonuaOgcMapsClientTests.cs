// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.Maps;
using Honua.Sdk.OgcFeatures.Maps.Extensions;
using Honua.Sdk.OgcFeatures.Maps.Models;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.OgcFeatures.Tests.Maps;

public sealed class HonuaOgcMapsClientTests
{
    [Fact]
    public async Task LandingAndConformance_DeserializeTypedDocuments()
    {
        var paths = new List<string>();
        using var handler = new MockHttpHandler(req =>
        {
            paths.Add(req.RequestUri!.PathAndQuery);
            var json = req.RequestUri.AbsolutePath.EndsWith("/conformance", StringComparison.Ordinal)
                ? """{"conformsTo":["http://www.opengis.net/spec/ogcapi-maps-1/1.0/conf/core","http://www.opengis.net/spec/ogcapi-maps-1/1.0/conf/png"]}"""
                : """{"title":"Honua Maps","description":"OGC API Maps","links":[{"href":"/ogc/maps/map","rel":"http://www.opengis.net/def/rel/ogc/1.0/map","type":"image/png"}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaOgcMapsClient(http);

        var landing = await client.GetLandingPageAsync();
        var conformance = await client.GetConformanceAsync();

        Assert.Equal("Honua Maps", landing.Title);
        Assert.Single(landing.Links);
        Assert.Equal(2, conformance.ConformsTo.Count);
        Assert.Equal(["/ogc/maps?f=json", "/ogc/maps/conformance?f=json"], paths);
    }

    [Fact]
    public async Task GetMapAsync_SerializesDatasetQueryParametersAndHeaders()
    {
        (string PathAndQuery, string? Accept) captured = default;
        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
        using var handler = new MockHttpHandler(req =>
        {
            captured = (req.RequestUri!.PathAndQuery, req.Headers.Accept.ToString());
            var content = new ByteArrayContent(pngBytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var datasetMap = await new HonuaOgcMapsClient(http).GetMapAsync(new OgcMapRequest
        {
            Collections = ["parcels", "roads"],
            Bbox = "-122.5,37.7,-122.3,37.8",
            BboxCrs = "http://www.opengis.net/def/crs/OGC/1.3/CRS84",
            Crs = "http://www.opengis.net/def/crs/EPSG/0/3857",
            Width = 512,
            Height = 256,
            Transparent = true,
            Format = "image/png",
            DateTime = "2026-01-01T00:00:00Z",
            ExtraParameters = new Dictionary<string, string> { ["dpi"] = "96" },
        });

        Assert.Equal(pngBytes, datasetMap.Data);
        Assert.Equal("image/png", datasetMap.ContentType);
        Assert.Equal(512, datasetMap.Width);
        Assert.Equal(256, datasetMap.Height);
        Assert.StartsWith("/ogc/maps/map?", captured.PathAndQuery, StringComparison.Ordinal);
        Assert.Contains("f=png", captured.PathAndQuery, StringComparison.Ordinal);
        Assert.Contains("collections=parcels%2Croads", captured.PathAndQuery, StringComparison.Ordinal);
        Assert.Contains("width=512", captured.PathAndQuery, StringComparison.Ordinal);
        Assert.Contains("height=256", captured.PathAndQuery, StringComparison.Ordinal);
        Assert.Contains("transparent=true", captured.PathAndQuery, StringComparison.Ordinal);
        Assert.Contains("dpi=96", captured.PathAndQuery, StringComparison.Ordinal);
        Assert.Equal("image/png", captured.Accept);
    }

    [Fact]
    public async Task GetCollectionMapAsync_SerializesStylePathAndShortFormat()
    {
        (string PathAndQuery, string? Accept) captured = default;
        var jpgBytes = new byte[] { 0xFF, 0xD8, 0xFF };
        using var handler = new MockHttpHandler(req =>
        {
            captured = (req.RequestUri!.PathAndQuery, req.Headers.Accept.ToString());
            var content = new ByteArrayContent(jpgBytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var map = await new HonuaOgcMapsClient(http).GetCollectionMapAsync("parcels", new OgcMapRequest
        {
            StyleId = "night",
            Bbox = "-122.5,37.7,-122.3,37.8",
            Width = 256,
            Height = 256,
            Format = "jpeg",
        });

        Assert.Equal(jpgBytes, map.Data);
        Assert.StartsWith("/ogc/maps/collections/parcels/styles/night/map?", captured.PathAndQuery, StringComparison.Ordinal);
        Assert.Contains("f=jpeg", captured.PathAndQuery, StringComparison.Ordinal);
        Assert.Equal("image/jpeg", captured.Accept);
    }

    [Fact]
    public async Task ErrorPayloadBoundsAndValidation_ThrowExpectedExceptions()
    {
        using var errorHandler = new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{"title":"Bad Request","detail":"Invalid bbox coordinates"}""", Encoding.UTF8, "application/problem+json"),
        }));
        using var errorHttp = new HttpClient(errorHandler) { BaseAddress = new Uri("https://honua.test") };
        var errorClient = new HonuaOgcMapsClient(errorHttp);

        var ex = await Assert.ThrowsAsync<HonuaOgcMapsException>(() => errorClient.GetMapAsync());
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.Contains("Invalid bbox coordinates", ex.Message, StringComparison.Ordinal);
        Assert.Equal(HonuaFailureKind.Validation, ex.FailureReceipt?.Kind);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => errorClient.GetMapAsync(new OgcMapRequest { Width = 0 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => errorClient.GetMapAsync(new OgcMapRequest { Height = -5 }));
        await Assert.ThrowsAsync<ArgumentException>(() => errorClient.GetCollectionMapAsync("  "));

        using var bigHandler = new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(new byte[256]),
        }));
        using var bigHttp = new HttpClient(bigHandler) { BaseAddress = new Uri("https://honua.test") };
        var boundedClient = new HonuaOgcMapsClient(bigHttp, new HonuaOgcMapsClientOptions { MaxImageBytes = 64 });
        await Assert.ThrowsAsync<HonuaOgcMapsException>(() => boundedClient.GetMapAsync());
    }

    [Fact]
    public void DiRegistration_SupportsActionUriAndConfigurationSection()
    {
        var services = new ServiceCollection();
        services.AddHonuaOgcMaps(new Uri("https://honua.test"), o => o.ApiKey = "test-key");
        using var provider = services.BuildServiceProvider();
        Assert.IsType<HonuaOgcMapsClient>(provider.GetRequiredService<IHonuaOgcMapsClient>());

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Maps:BaseAddress"] = "https://honua.test",
                ["Maps:BasePath"] = "/custom/maps",
                ["Maps:MaxImageBytes"] = "8192",
                ["Maps:MaxMetadataBytes"] = "2048",
            })
            .Build();
        var configServices = new ServiceCollection();
        configServices.AddHonuaOgcMaps(config.GetSection("Maps"));
        using var configProvider = configServices.BuildServiceProvider();
        Assert.IsType<HonuaOgcMapsClient>(configProvider.GetRequiredService<IHonuaOgcMapsClient>());
        var bound = configProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<HonuaOgcMapsClientOptions>>().Value;
        Assert.Equal("/custom/maps", bound.BasePath);
        Assert.Equal(8192L, bound.MaxImageBytes);
        Assert.Equal(2048L, bound.MaxMetadataBytes);

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaOgcMaps(o =>
        {
            o.BaseAddress = new Uri("https://honua.test");
            o.MaxImageBytes = 0;
        }));

        var malformed = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Maps:BaseAddress"] = "https://honua.test",
                ["Maps:MaxImageBytes"] = "99999999999999999999",
            })
            .Build();
        Assert.Throws<HonuaConfigurationException>(() => new ServiceCollection().AddHonuaOgcMaps(malformed.GetSection("Maps")));
    }
}

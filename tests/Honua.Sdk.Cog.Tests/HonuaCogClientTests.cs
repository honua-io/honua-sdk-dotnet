// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Extensions;
using Honua.Sdk.Cog.Models;
using Honua.Sdk.Coverages.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class HonuaCogClientTests
{
    [Fact]
    public async Task GetTileAsync_Success_BuildsManagedRouteAndReturnsPayloadWithETag()
    {
        Uri? capturedUri = null;
        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
        using var handler = new DelegateHandler(req =>
        {
            capturedUri = req.RequestUri;
            var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(pngBytes) };
            resp.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            resp.Headers.ETag = EntityTagHeaderValue.Parse("W/\"abc123\"");
            return resp;
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example.com") };
        var client = CreateClient(http);

        var tile = await client.GetTileAsync(
            42,
            new CogTileRequest { Z = 10, X = 164, Y = 395, OutputFormat = "png", RequestAsyncPromotion = true });

        Assert.Equal("https://honua.example.com/api/v1/cloud-rasters/42/tiles/WebMercatorQuad/10/164/395.png?async=true", capturedUri?.AbsoluteUri);
        Assert.Equal(pngBytes, tile.Content.ToArray());
        Assert.Equal("image/png", tile.ContentType);
        Assert.Equal("W/\"abc123\"", tile.ETag);
        Assert.Equal(42, tile.CloudRasterId);
    }

    [Fact]
    public async Task GetTileAsync_Http501_ThrowsHonuaCogUnsupportedCapabilityExceptionWithPromotion()
    {
        const string problemJson = """
        {
          "type": "https://honua.io/problems/cog-unsupported-capability",
          "title": "Not Implemented",
          "status": 501,
          "detail": "Managed COG direct tile serving requires EPSG:3857 (found EPSG:4326).",
          "code": "COG_UNSUPPORTED_CRS",
          "disposition": "UnsupportedCrs",
          "promotion": {
            "processId": "raster.resample",
            "submitUrl": "/ogc/processes/processes/raster.resample/execution",
            "guidance": "Promote this raster to an asynchronous GDAL geoprocessing job."
          }
        }
        """;
        using var handler = new DelegateHandler(_ => ProblemResponse(HttpStatusCode.NotImplemented, problemJson));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example.com") };
        var client = CreateClient(http);

        var ex = await Assert.ThrowsAsync<HonuaCogUnsupportedCapabilityException>(() =>
            client.GetTileAsync(7, new CogTileRequest { Z = 4, X = 3, Y = 5 }));

        Assert.Equal(HttpStatusCode.NotImplemented, ex.StatusCode);
        Assert.Equal("COG_UNSUPPORTED_CRS", ex.ErrorCode);
        Assert.Equal(CogSupportDisposition.UnsupportedCrs, ex.Disposition);
        Assert.NotNull(ex.Promotion);
        Assert.Equal("raster.resample", ex.Promotion!.ProcessId);
        Assert.Equal("/ogc/processes/processes/raster.resample/execution", ex.Promotion.SubmitUrl);
        Assert.NotNull(ex.FailureReceipt);
    }

    [Fact]
    public async Task GetTileAsync_Http413_ThrowsHonuaCogBudgetExceptionAssignableToHonuaRasterBudgetException()
    {
        const string problemJson = """
        {
          "type": "https://honua.io/problems/raster-budget-exceeded",
          "title": "Payload Too Large",
          "status": 413,
          "detail": "Decoded bytes exceeded synchronous limit.",
          "code": "RASTER_BUDGET_EXCEEDED",
          "surface": "cog",
          "operation": "cog.tile",
          "dimension": "decoded_bytes",
          "requested": 134217728,
          "limit": 67108864,
          "retryable": false,
          "promotion": {
            "processId": "raster.resample",
            "submitUrl": "/ogc/processes/processes/raster.resample/execution",
            "guidance": "Submit to raster.resample for durable processing."
          }
        }
        """;
        using var handler = new DelegateHandler(_ => ProblemResponse(HttpStatusCode.RequestEntityTooLarge, problemJson));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example.com") };
        var client = CreateClient(http);

        var budgetEx = await Assert.ThrowsAnyAsync<HonuaRasterBudgetException>(() =>
            client.GetTileAsync(7, new CogTileRequest { Z = 4, X = 3, Y = 5 }));

        var cogBudget = Assert.IsType<HonuaCogBudgetException>(budgetEx);
        Assert.Equal("RASTER_BUDGET_EXCEEDED", cogBudget.Code);
        Assert.Equal("cog", cogBudget.Surface);
        Assert.Equal("decoded_bytes", cogBudget.Dimension);
        Assert.Equal(134_217_728, cogBudget.Requested);
        Assert.Equal(67_108_864, cogBudget.Limit);
        Assert.Equal("raster.resample", cogBudget.Promotion?.ProcessId);
        Assert.Equal("/ogc/processes/processes/raster.resample/execution", cogBudget.Promotion?.SubmitUrl);
        Assert.NotNull(cogBudget.FailureReceipt);
        Assert.False(cogBudget.Retryable);
    }

    [Fact]
    public async Task GetTileAsync_Http429_PopulatesRetryAfterAndThrottledReceipt()
    {
        const string problemJson = """
        {
          "type": "https://honua.io/problems/raster-concurrency-exceeded",
          "title": "Too Many Requests",
          "status": 429,
          "detail": "Raster concurrency limit reached.",
          "code": "RASTER_CONCURRENCY_EXCEEDED",
          "surface": "cog",
          "operation": "cog.tile",
          "retryable": true,
          "retryAfterSeconds": 15
        }
        """;
        using var handler = new DelegateHandler(_ =>
        {
            var resp = ProblemResponse(HttpStatusCode.TooManyRequests, problemJson);
            resp.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(15));
            return resp;
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example.com") };
        var client = CreateClient(http);

        var ex = await Assert.ThrowsAsync<HonuaCogBudgetException>(() =>
            client.GetTileAsync(7, new CogTileRequest { Z = 2, X = 1, Y = 1 }));

        Assert.Equal(HttpStatusCode.TooManyRequests, ex.StatusCode);
        Assert.Equal(15, ex.RetryAfterSeconds);
        Assert.True(ex.Retryable);
        Assert.Equal(HonuaFailureKind.Throttled, ex.FailureKind);
        Assert.Equal(TimeSpan.FromSeconds(15), ex.RetryAfter);
    }

    [Fact]
    public async Task GetTileAsync_Http429WithoutRetryAfterHeader_PreservesJsonRetryAfterOnReceipt()
    {
        const string problemJson = """
        {
          "code": "RASTER_CONCURRENCY_EXCEEDED",
          "surface": "cog",
          "retryAfterSeconds": 9
        }
        """;
        using var handler = new DelegateHandler(_ => ProblemResponse(HttpStatusCode.TooManyRequests, problemJson));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example.com") };
        var client = CreateClient(http);

        var ex = await Assert.ThrowsAsync<HonuaCogBudgetException>(() =>
            client.GetTileAsync(7, new CogTileRequest { Z = 2, X = 1, Y = 1 }));

        Assert.Equal(9, ex.RetryAfterSeconds);
        Assert.Equal(TimeSpan.FromSeconds(9), ex.RetryAfter);
        Assert.Equal(TimeSpan.FromSeconds(9), ex.FailureReceipt?.RetryAfter);
    }

    [Fact]
    public async Task GetTileAsync_Http429WithHttpDateRetryAfter_PopulatesRetryAfterSeconds()
    {
        const string problemJson = """
        {
          "code": "RASTER_CONCURRENCY_EXCEEDED",
          "surface": "cog"
        }
        """;
        var retryAt = DateTimeOffset.UtcNow.AddSeconds(45);
        using var handler = new DelegateHandler(_ =>
        {
            var resp = ProblemResponse(HttpStatusCode.TooManyRequests, problemJson);
            resp.Headers.RetryAfter = new RetryConditionHeaderValue(retryAt);
            return resp;
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example.com") };
        var client = CreateClient(http);

        var ex = await Assert.ThrowsAsync<HonuaCogBudgetException>(() =>
            client.GetTileAsync(7, new CogTileRequest { Z = 2, X = 1, Y = 1 }));

        Assert.NotNull(ex.RetryAfterSeconds);
        Assert.InRange(ex.RetryAfterSeconds!.Value, 30, 50);
    }

    [Fact]
    public async Task GetTileAsync_Http429WithPastHttpDateRetryAfter_ClampsToZero()
    {
        const string problemJson = """
        {
          "code": "RASTER_CONCURRENCY_EXCEEDED",
          "surface": "cog"
        }
        """;
        using var handler = new DelegateHandler(_ =>
        {
            var resp = ProblemResponse(HttpStatusCode.TooManyRequests, problemJson);
            resp.Headers.RetryAfter = new RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddMinutes(-5));
            return resp;
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example.com") };
        var client = CreateClient(http);

        var ex = await Assert.ThrowsAsync<HonuaCogBudgetException>(() =>
            client.GetTileAsync(7, new CogTileRequest { Z = 2, X = 1, Y = 1 }));

        Assert.Equal(0, ex.RetryAfterSeconds);
    }

    [Fact]
    public async Task GetTileAsync_UnsupportedTileMatrixSet_FailsFastWithPromotionHint()
    {
        using var handler = new DelegateHandler(_ => throw new InvalidOperationException("Should not call server."));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example.com") };
        var client = CreateClient(http);

        var ex = await Assert.ThrowsAsync<HonuaCogUnsupportedCapabilityException>(() =>
            client.GetTileAsync(1, new CogTileRequest { TileMatrixSet = "WorldCRS84Quad", Z = 1, X = 0, Y = 0 }));

        Assert.Equal(CogSupportDisposition.UnsupportedTileMatrixSet, ex.Disposition);
        Assert.Equal("raster.resample", ex.Promotion?.ProcessId);
    }

    [Fact]
    public void SupportMatrix_EvaluatesSupportedAndRejectedSources()
    {
        var supportedMeta = new CogMetadata
        {
            Width = 256,
            Height = 256,
            TileWidth = 256,
            TileHeight = 256,
            BandCount = 3,
            BitsPerSample = 8,
            SampleFormat = 1,
            PixelType = "uint8",
            Compression = "DEFLATE",
            Predictor = 2,
            PhotometricInterpretation = 2,
            PlanarConfiguration = 1,
            Srid = 3857,
            Overviews = [new CogOverviewLevel { Index = 0, Width = 256, Height = 256, TileWidth = 256, TileHeight = 256, TileOffsets = [0], TileByteCounts = [100] }],
        };

        Assert.True(CogSupportMatrix.Evaluate(supportedMeta, CogTileOutputFormat.Png).IsSupported);

        var nonMercator = CogSupportMatrix.Evaluate(supportedMeta with { Srid = 4326 }, CogTileOutputFormat.Png);
        Assert.False(nonMercator.IsSupported);
        Assert.Equal(CogSupportDisposition.UnsupportedCrs, nonMercator.Disposition);
        Assert.Equal("raster.resample", nonMercator.PromotionProcessId);

        var jpegTranscode = CogSupportMatrix.Evaluate(
            supportedMeta with { Compression = "JPEG", Predictor = 1 },
            CogTileOutputFormat.Png);
        Assert.False(jpegTranscode.IsSupported);
        Assert.Equal("COG_JPEG_TRANSCODE_UNSUPPORTED", jpegTranscode.Code);
        Assert.True(CogSupportMatrix.Evaluate(supportedMeta with { Compression = "JPEG", Predictor = 1 }, CogTileOutputFormat.Jpeg).IsSupported);
    }

    [Fact]
    public async Task RasterDataAdapter_ReadsMetadataAndWindowUsingRangeRequests()
    {
        var cogBytes = SyntheticCogBuilder.Build(new SyntheticCogSpec { Compression = 8 });
        using var rangeHandler = new RangeCogHttpHandler(cogBytes);
        using var http = new HttpClient(rangeHandler) { BaseAddress = new Uri("https://honua.example.com") };
        var client = CreateClient(http);
        var source = new SpatialDataSource { DatasetId = "https://assets.example.com/dem.tif" };

        var meta = await client.GetRasterMetadataAsync(new RasterMetadataRequest { Source = source });
        Assert.Equal(8, meta.Width);
        Assert.Equal(8, meta.Height);
        Assert.Equal("EPSG:3857", meta.SpatialReference);
        Assert.Single(meta.Bands);

        using var window = await client.ReadWindowAsync(new RasterWindowReadRequest
        {
            Source = source,
            Extent = new FeatureBoundingBox { MinX = 100, MinY = 120, MaxX = 180, MaxY = 200 },
            Width = 4,
            Height = 4,
        });
        Assert.Equal(16, window.ContentLength);
        Assert.All(rangeHandler.ObservedRanges, r => Assert.NotNull(r));

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            client.GetCoverageStatisticsAsync(new RasterCoverageStatisticsRequest { Source = source }));
    }

    [Theory]
    [InlineData(RasterWindowFormat.GeoTiff)]
    [InlineData(RasterWindowFormat.Png)]
    [InlineData(RasterWindowFormat.Jpeg)]
    public async Task RasterDataAdapter_ExplicitEncodedFormat_ThrowsNotSupportedException(RasterWindowFormat format)
    {
        using var handler = new DelegateHandler(_ => throw new InvalidOperationException("Should not issue Range requests."));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example.com") };
        var client = CreateClient(http);
        var source = new SpatialDataSource { DatasetId = "https://assets.example.com/dem.tif" };

        await Assert.ThrowsAsync<NotSupportedException>(() => client.ReadWindowAsync(new RasterWindowReadRequest
        {
            Source = source,
            Extent = new FeatureBoundingBox { MinX = 100, MinY = 120, MaxX = 180, MaxY = 200 },
            Width = 4,
            Height = 4,
            Format = format,
        }));
    }

    [Fact]
    public void AddHonuaCog_RegistersCogAndRasterDataInterfaces()
    {
        var services = new ServiceCollection();
        services.AddHonuaCog(o =>
        {
            o.BaseAddress = new Uri("https://honua.example.com");
            o.ApiKey = "test-key";
        });

        using var provider = services.BuildServiceProvider();
        var cog = provider.GetRequiredService<IHonuaCogClient>();
        var raster = provider.GetRequiredService<IHonuaRasterDataClient>();

        Assert.Equal("cog", cog.ProviderName);
        Assert.Equal("cog", raster.ProviderName);
        Assert.True(cog.RasterCapabilities.SupportsWindowReads);
    }

    private static HonuaCogClient CreateClient(HttpClient http)
    {
        var options = Options.Create(new HonuaCogClientOptions { BaseAddress = new Uri("https://honua.example.com") });
        return new HonuaCogClient(http, options);
    }

    private static HttpResponseMessage ProblemResponse(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/problem+json") };

    private sealed class DelegateHandler(Func<HttpRequestMessage, HttpResponseMessage> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(send(request));
    }
}

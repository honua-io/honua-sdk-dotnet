// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Xunit;

namespace Honua.Sdk.Coverages.Tests;

public sealed class HonuaOgcCoveragesRasterDataTests
{
    [Fact]
    public async Task GetRasterMetadataAsync_PopulatesMetadataFromCollectionAndSchema()
    {
        var (client, _) = CreateRasterClient();
        IHonuaRasterDataClient raster = client;

        Assert.Equal("honua.ogc.coverages", raster.ProviderName);
        Assert.True(raster.RasterCapabilities.SupportsMetadata);
        Assert.True(raster.RasterCapabilities.SupportsWindowReads);
        Assert.False(raster.RasterCapabilities.SupportsCoverageStatistics);

        var metadata = await raster.GetRasterMetadataAsync(new RasterMetadataRequest
        {
            Source = new SpatialDataSource { CollectionId = "dem-1" },
        });

        Assert.Equal("dem-1", metadata.DatasetId);
        Assert.Equal(1800, metadata.Width);
        Assert.Equal(1200, metadata.Height);
        Assert.Equal(10.0, metadata.CellSizeX);
        Assert.Equal(10.0, metadata.CellSizeY);
        Assert.Equal(RasterPixelType.SinglePrecision, metadata.PixelType);
        Assert.Single(metadata.Bands);
        Assert.Equal(1, metadata.Bands[0].BandIndex);
        Assert.Equal(-9999.0, metadata.Bands[0].NoDataValue);
    }

    [Fact]
    public async Task ReadWindowAsync_StreamsCoverageWithOneBasedBandsAndRejectsUnsupportedOptions()
    {
        var (client, handler) = CreateRasterClient();
        IHonuaRasterDataClient raster = client;

        await using var window = await raster.ReadWindowAsync(new RasterWindowReadRequest
        {
            Source = new SpatialDataSource { CollectionId = "dem-1" },
            Extent = new FeatureBoundingBox { MinX = -122.5, MinY = 37.7, MaxX = -122.3, MaxY = 37.8, Crs = "EPSG:4326" },
            Width = 256,
            Height = 256,
            Format = RasterWindowFormat.GeoTiff,
            BandIndexes = [1, 2],
        });

        Assert.Equal("image/tiff", window.ContentType);
        Assert.Contains("properties=band_1%2Cband_2", handler.Requests[^1].RequestUri!.Query, StringComparison.Ordinal);

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            raster.GetCoverageStatisticsAsync(new RasterCoverageStatisticsRequest()));
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            raster.ReadWindowAsync(new RasterWindowReadRequest
            {
                Source = new SpatialDataSource { CollectionId = "dem-1" },
                Extent = new FeatureBoundingBox { MinX = 0, MinY = 0, MaxX = 1, MaxY = 1 },
                Width = 64,
                Height = 64,
                Format = RasterWindowFormat.Jpeg,
            }));
    }

    [Fact]
    public async Task RasterDataClient_MetadataFallsBackWhenSchemaReturns404()
    {
        var (client, _) = HonuaOgcCoveragesClientTests.CreateClient(req =>
            req.RequestUri!.AbsolutePath.EndsWith("/schema", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : RecordingHttpMessageHandler.JsonResponse(HonuaOgcCoveragesClientTests.SampleCollectionJson));

        var metadata = await client.GetRasterMetadataAsync(new RasterMetadataRequest
        {
            Source = new SpatialDataSource { DatasetId = "dem-1" },
            IncludeBands = true,
        });

        Assert.Single(metadata.Bands);
        Assert.Equal("band_1", metadata.Bands[0].Name);
        Assert.Equal(RasterPixelType.SinglePrecision, metadata.Bands[0].PixelType);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.GetRasterMetadataAsync(new RasterMetadataRequest { Source = new SpatialDataSource() }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.ReadWindowAsync(new RasterWindowReadRequest
            {
                Source = new SpatialDataSource { CollectionId = "dem-1" },
                Extent = new FeatureBoundingBox { MinX = 0, MinY = 0, MaxX = 1, MaxY = 1 },
                Width = 0,
                Height = 10,
            }));
    }

    private static (HonuaOgcCoveragesClient Client, RecordingHttpMessageHandler Handler) CreateRasterClient()
    {
        var tiffBytes = RecordingHttpMessageHandler.MinimalGeoTiffBytes();
        return HonuaOgcCoveragesClientTests.CreateClient(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path.EndsWith("/schema", StringComparison.Ordinal))
            {
                return RecordingHttpMessageHandler.JsonResponse(HonuaOgcCoveragesClientTests.SampleSchemaJson);
            }

            if (path.EndsWith("/coverage", StringComparison.Ordinal))
            {
                return RecordingHttpMessageHandler.BinaryResponse(tiffBytes, "image/tiff");
            }

            return RecordingHttpMessageHandler.JsonResponse(HonuaOgcCoveragesClientTests.SampleCollectionJson);
        });
    }
}

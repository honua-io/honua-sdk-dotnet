// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Cog.Models;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.Cog.Internal;

internal static class CogRasterRequestMapper
{
    private static readonly HonuaCoordinateTransformer Transformer = new();

    internal static void RejectUnsupportedOptions(RasterWindowReadRequest request)
    {
        if (request.Format != RasterWindowFormat.ProviderDefault)
        {
            throw new NotSupportedException(
                $"COG Range sessions return raw decoded samples ({RasterWindowFormat.ProviderDefault}); " +
                $"format '{request.Format}' is not supported by ReadWindowAsync. " +
                "Use GetTileAsync for server-encoded PNG/JPEG/WebP tiles or promote to raster.resample.");
        }

        if (request.ResamplingMethod is not (
            RasterResamplingMethod.ProviderDefault or RasterResamplingMethod.Nearest or RasterResamplingMethod.Bilinear))
        {
            throw new NotSupportedException(
                $"COG window reads support nearest and bilinear resampling, not '{request.ResamplingMethod}'.");
        }

        if (request.Selector is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) })
        {
            throw new NotSupportedException("COG window reads do not support Selector: a COG holds a single raster.");
        }

        if (request.AdditionalParameters is { Count: > 0 })
        {
            throw new NotSupportedException("COG window reads do not support AdditionalParameters: no server interprets them.");
        }
    }

    internal static CogWindowSampling ToSampling(RasterWindowReadRequest request, CogMetadata metadata) => new()
    {
        OneBasedBands = SelectBands(request.BandIndexes, metadata.BandCount),
        NoData = ParseNoData(request.NoData, metadata.PixelType),
        Interpolate = request.ResamplingMethod == RasterResamplingMethod.Bilinear,
        ToRasterCrs = CreateTransformToRasterCrs(request, metadata),
    };

    private static IReadOnlyList<int>? SelectBands(IReadOnlyList<int>? bandIndexes, int bandCount)
    {
        if (bandIndexes is not { Count: > 0 })
        {
            return null;
        }

        foreach (var band in bandIndexes)
        {
            if (band < 1 || band > bandCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(bandIndexes), band, $"The raster has bands 1 to {bandCount}.");
            }
        }

        return bandIndexes;
    }

    private static double? ParseNoData(string? noData, string pixelType)
        => string.IsNullOrWhiteSpace(noData)
            ? null
            : CogSampleType.For(pixelType).ParseNoData(noData)
                ?? throw new NotSupportedException(
                    $"COG window reads support one NoData value that fits the pixel type {pixelType}, not '{noData}'.");

    private static Func<double, double, (double X, double Y)>? CreateTransformToRasterCrs(
        RasterWindowReadRequest request,
        CogMetadata metadata)
    {
        var rasterCrs = metadata.Srid is { } srid ? HonuaSpatialReference.FromWkid(srid) : null;
        var extentCrs = ParseCrs(request.Extent.Crs) ?? rasterCrs;
        if (ParseCrs(request.OutputSpatialReference) is { } outputCrs && !outputCrs.IsEquivalentTo(extentCrs))
        {
            throw new NotSupportedException(
                $"COG window reads return pixels in the CRS of the extent. Give the extent in {outputCrs} to read pixels in that CRS.");
        }

        if (extentCrs is null || extentCrs.IsEquivalentTo(rasterCrs))
        {
            return null;
        }

        if (rasterCrs is null)
        {
            throw new NotSupportedException(
                $"The raster does not name its CRS by code, so an extent in {extentCrs} cannot be converted. " +
                "Give the extent in the coordinates of the raster and leave its Crs empty.");
        }

        return CreateTransform(extentCrs, rasterCrs);
    }

    private static HonuaSpatialReference? ParseCrs(string? crs)
        => string.IsNullOrWhiteSpace(crs) ? null : HonuaSpatialReference.Parse(crs);

    private static Func<double, double, (double X, double Y)> CreateTransform(
        HonuaSpatialReference source,
        HonuaSpatialReference target)
    {
        try
        {
            return Transformer.CreateMathTransform(source, target).Transform;
        }
        catch (InvalidOperationException error)
        {
            throw new NotSupportedException($"An extent in {source} cannot be converted to the raster CRS {target}.", error);
        }
    }
}

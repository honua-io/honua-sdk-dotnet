// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Coverages.Internal;
using Honua.Sdk.Coverages.Models;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.Coverages;

public sealed partial class HonuaOgcCoveragesClient
{
    /// <summary>Gets provider-neutral raster dataset metadata for an OGC coverage collection.</summary>
    public async Task<RasterDatasetMetadata> GetRasterMetadataAsync(
        RasterMetadataRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var collectionId = RequireCollectionId(request.Source);

        var collection = await GetCollectionAsync(collectionId, cancellationToken).ConfigureAwait(false);
        var schema = request.IncludeBands
            ? await TryGetSchemaAsync(collectionId, cancellationToken).ConfigureAwait(false)
            : null;
        var bands = request.IncludeBands ? BuildBandMetadata(collection, schema) : [];

        return new RasterDatasetMetadata
        {
            Source = request.Source,
            DatasetId = collection.Id,
            Name = collection.Title ?? collection.Id,
            Description = collection.Description,
            SpatialReference = collection.StorageCrs
                ?? collection.Extent?.Spatial?.Crs
                ?? (collection.Crs is { Count: > 0 } ? collection.Crs[0] : null),
            Extent = ToBoundingBox(collection.Extent?.Spatial, collection.StorageCrs),
            CellSizeX = ResolveCellSize(collection, axisIndex: 0),
            CellSizeY = ResolveCellSize(collection, axisIndex: 1),
            Width = collection.Grid?.Width,
            Height = collection.Grid?.Height,
            PixelType = bands.Count > 0 ? bands[0].PixelType : RasterPixelType.Unknown,
            Bands = bands,
            Capabilities = ["Metadata", "Coverage", "Subsetting", "Scaling"],
        };
    }

    /// <summary>Throws <see cref="NotSupportedException"/> because OGC API Coverages has no statistics endpoint.</summary>
    public Task<RasterCoverageStatisticsResponse> GetCoverageStatisticsAsync(
        RasterCoverageStatisticsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        throw new NotSupportedException(UnsupportedStatisticsReason);
    }

    /// <summary>Reads a windowed subset of a raster coverage into a streaming result.</summary>
    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "Stream ownership is transferred from OgcCoverageResponse to the returned RasterWindowReadResult.")]
    public async Task<RasterWindowReadResult> ReadWindowAsync(
        RasterWindowReadRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Width <= 0 || request.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "Raster window size must be positive on both axes.");
        }

        CoverageQueryHelpers.RejectNoDataAndSelector(request, "OGC API Coverages");
        if (request.ResamplingMethod != RasterResamplingMethod.ProviderDefault)
        {
            throw new NotSupportedException(
                $"OGC API Coverages window reads do not support {nameof(request.ResamplingMethod)} '{request.ResamplingMethod}': the server chooses the method.");
        }

        var collectionId = RequireCollectionId(request.Source);
        var box = request.Extent.ToOgcOrder();
        var coverageRequest = new OgcCoverageRequest
        {
            Format = MapFormat(request.Format),
            Bbox = box.Coordinates,
            BboxCrs = box.Crs,
            Crs = CrsRequestText.ToOgcUriOfEitherOrder(request.OutputSpatialReference),
            ScaleWidth = request.Width,
            ScaleHeight = request.Height,
            Properties = request.BandIndexes is { Count: > 0 }
                ? CoverageQueryHelpers.FormatBandNames(request.BandIndexes, "band_")
                : null,
            AdditionalParameters = request.AdditionalParameters,
        };

        var coverage = await GetCoverageAsync(collectionId, coverageRequest, cancellationToken).ConfigureAwait(false);
        return new RasterWindowReadResult(
            coverage.Content,
            request.Source,
            request.Extent,
            request.Width,
            request.Height,
            coverage.ContentType,
            coverage.ContentLength);
    }

    private async Task<OgcCoverageSchema?> TryGetSchemaAsync(string collectionId, CancellationToken cancellationToken)
    {
        try
        {
            return await GetSchemaAsync(collectionId, cancellationToken).ConfigureAwait(false);
        }
        catch (HonuaHttpException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NotImplemented)
        {
            return null;
        }
    }

    private static List<RasterBandMetadata> BuildBandMetadata(
        OgcCoverageCollection collection,
        OgcCoverageSchema? schema)
    {
        if (schema?.Properties is { Count: > 0 } schemaProps)
        {
            return schemaProps
                .OrderBy(static pair => pair.Value.PropertySequence)
                .Select((pair, idx) => new RasterBandMetadata
                {
                    BandIndex = pair.Value.PropertySequence > 0 ? pair.Value.PropertySequence : idx + 1,
                    Name = pair.Key,
                    Description = pair.Value.Description ?? pair.Value.Title,
                    PixelType = CoverageQueryHelpers.ParsePixelType(pair.Value.PixelType),
                    DataType = pair.Value.PixelType ?? pair.Value.Type,
                    NoDataValue = pair.Value.NoDataValue,
                    Minimum = pair.Value.Minimum,
                    Maximum = pair.Value.Maximum,
                })
                .ToList();
        }

        if (collection.RangeType?.Fields is { Count: > 0 } rangeFields)
        {
            return rangeFields
                .Select((field, idx) => new RasterBandMetadata
                {
                    BandIndex = idx + 1,
                    Name = field.Name,
                    PixelType = CoverageQueryHelpers.ParsePixelType(field.Definition),
                    DataType = field.Definition,
                })
                .ToList();
        }

        if (collection.DefaultFields is { Count: > 0 } defaultFields)
        {
            return defaultFields
                .Select((name, idx) => new RasterBandMetadata { BandIndex = idx + 1, Name = name })
                .ToList();
        }

        return [];
    }

    private static double? ResolveCellSize(OgcCoverageCollection collection, int axisIndex)
    {
        if (collection.Grid?.Resolution is { Count: > 0 } gridRes && axisIndex < gridRes.Count)
        {
            return Math.Abs(gridRes[axisIndex]);
        }

        if (collection.DomainSet?.GeneralGrid is not { Axes: { Count: >= 2 } axes } grid)
        {
            return null;
        }

        var isNorthFirst = CrsName.TryParse(grid.SrsName, out var crs) && crs.IsNorthFirst;
        var size = Math.Abs(axes[isNorthFirst ? 1 - axisIndex : axisIndex].Resolution);
        return size > 0 ? size : null;
    }

    private static FeatureBoundingBox? ToBoundingBox(OgcCoverageSpatialExtent? spatial, string? storageCrs)
    {
        var bbox = spatial?.StorageCrsBbox is { Count: > 0 } storage
            ? storage[0]
            : spatial?.Bbox is { Count: > 0 } boxes
                ? boxes[0]
                : null;
        if (bbox is null || bbox.Count is not (4 or 6))
        {
            return null;
        }

        var is3D = bbox.Count == 6;
        var crs = spatial?.StorageCrsBbox is { Count: > 0 }
            ? storageCrs ?? spatial.Crs
            : spatial?.Crs ?? CrsName.Crs84Uri;

        return new FeatureBoundingBox
        {
            MinX = bbox[0],
            MinY = bbox[1],
            MaxX = is3D ? bbox[3] : bbox[2],
            MaxY = is3D ? bbox[4] : bbox[3],
            Crs = crs,
        }.FromOgcOrder();
    }

    private static OgcCoverageFormat? MapFormat(RasterWindowFormat format) => format switch
    {
        RasterWindowFormat.GeoTiff => OgcCoverageFormat.GeoTiff,
        RasterWindowFormat.Png => OgcCoverageFormat.Png,
        RasterWindowFormat.Jpeg => throw new NotSupportedException(
            "OGC API Coverages supports GeoTIFF and PNG outputs; JPEG is not supported."),
        _ => OgcCoverageFormat.GeoTiff,
    };

    private static string RequireCollectionId(SpatialDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var id = source.CollectionId
            ?? source.DatasetId
            ?? source.RasterId
            ?? source.ServiceId
            ?? source.LayerId?.ToString(CultureInfo.InvariantCulture);

        return string.IsNullOrWhiteSpace(id)
            ? throw new InvalidOperationException(
                "Raster source must provide a CollectionId (or DatasetId / RasterId / ServiceId / LayerId) to address an OGC coverage collection.")
            : id;
    }
}

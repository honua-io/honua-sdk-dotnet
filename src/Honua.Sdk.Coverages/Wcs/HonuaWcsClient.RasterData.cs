// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Coverages.Internal;
using Honua.Sdk.Coverages.Wcs.Models;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.Coverages.Wcs;

public sealed partial class HonuaWcsClient
{
    /// <summary>Gets provider-neutral raster dataset metadata via WCS <c>DescribeCoverage</c>.</summary>
    public async Task<RasterDatasetMetadata> GetRasterMetadataAsync(
        RasterMetadataRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (serviceId, coverageId) = ResolveSourceIdentifiers(request.Source);
        var description = await DescribeCoverageAsync(coverageId, serviceId, cancellationToken).ConfigureAwait(false);

        var bands = request.IncludeBands ? BuildBands(description) : [];
        var (cellSizeX, cellSizeY) = ExtractCellSizes(description);

        return new RasterDatasetMetadata
        {
            Source = request.Source,
            DatasetId = description.CoverageId,
            Name = description.CoverageId,
            SpatialReference = description.BoundedBy?.Crs,
            Extent = description.BoundedBy is { } box
                ? new FeatureBoundingBox
                {
                    MinX = box.MinX,
                    MinY = box.MinY,
                    MaxX = box.MaxX,
                    MaxY = box.MaxY,
                    Crs = box.Crs,
                }.FromOgcOrder()
                : null,
            CellSizeX = cellSizeX,
            CellSizeY = cellSizeY,
            Width = description.Width,
            Height = description.Height,
            PixelType = bands.Count > 0 ? bands[0].PixelType : RasterPixelType.Unknown,
            Bands = bands,
            Capabilities = ["GetCapabilities", "DescribeCoverage", "GetCoverage"],
        };
    }

    /// <summary>Throws <see cref="NotSupportedException"/> because WCS 2.0 has no statistics operation.</summary>
    public Task<RasterCoverageStatisticsResponse> GetCoverageStatisticsAsync(
        RasterCoverageStatisticsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        throw new NotSupportedException(UnsupportedStatisticsReason);
    }

    /// <summary>Reads a windowed subset of a WCS coverage into a streaming result.</summary>
    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "Stream ownership is transferred from WcsCoverageResponse to the returned RasterWindowReadResult.")]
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

        CoverageQueryHelpers.RejectNoDataAndSelector(request, "WCS");
        var (serviceId, coverageId) = ResolveSourceIdentifiers(request.Source);
        var box = request.Extent.ToOgcOrder();
        var wcsRequest = new WcsGetCoverageRequest
        {
            ServiceId = serviceId,
            CoverageId = coverageId,
            Format = MapFormat(request.Format),
            Bbox = box.Coordinates,
            BboxCrs = box.Crs,
            OutputCrs = CrsRequestText.ToOgcUriOfEitherOrder(request.OutputSpatialReference),
            ScaleWidth = request.Width,
            ScaleHeight = request.Height,
            RangeSubset = request.BandIndexes is { Count: > 0 }
                ? CoverageQueryHelpers.FormatBandNames(request.BandIndexes, "band")
                : null,
            Interpolation = MapInterpolation(request.ResamplingMethod),
            AdditionalParameters = request.AdditionalParameters,
        };

        var coverage = await GetCoverageAsync(wcsRequest, cancellationToken).ConfigureAwait(false);
        return new RasterWindowReadResult(
            coverage.Content,
            request.Source,
            request.Extent,
            request.Width,
            request.Height,
            coverage.ContentType,
            coverage.ContentLength);
    }

    private (string? ServiceId, string CoverageId) ResolveSourceIdentifiers(SpatialDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var serviceId = source.ServiceId ?? _options.DefaultServiceId;
        var coverageId = source.DatasetId
            ?? source.RasterId
            ?? source.CollectionId
            ?? source.LayerId?.ToString(CultureInfo.InvariantCulture);

        if (string.IsNullOrWhiteSpace(coverageId))
        {
            throw new InvalidOperationException(
                "Raster source must provide a DatasetId, RasterId, CollectionId, or LayerId to address a WCS coverage.");
        }

        return (serviceId, coverageId);
    }

    private static List<RasterBandMetadata> BuildBands(WcsCoverageDescription description)
        => description.RangeFields
            .Select((field, idx) =>
            {
                var pixelTypeToken = ExtractPixelTypeToken(field.Description);
                return new RasterBandMetadata
                {
                    BandIndex = idx + 1,
                    Name = field.Name,
                    Description = field.Description ?? field.Label,
                    Unit = field.UnitOfMeasure,
                    NoDataValue = field.NoDataValue,
                    DataType = pixelTypeToken,
                    PixelType = CoverageQueryHelpers.ParsePixelType(pixelTypeToken),
                };
            })
            .ToList();

    private static string? ExtractPixelTypeToken(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        const string prefix = "Pixel type:";
        var idx = description.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        return idx >= 0 ? description[(idx + prefix.Length)..].Trim() : null;
    }

    private static (double? CellSizeX, double? CellSizeY) ExtractCellSizes(WcsCoverageDescription description)
    {
        if (description.OffsetVectors is not [{ Count: >= 2 }, { Count: >= 2 }, ..])
        {
            return (null, null);
        }

        return (Length(description.OffsetVectors[description.ColumnAxis]), Length(description.OffsetVectors[1 - description.ColumnAxis]));

        static double Length(IReadOnlyList<double> vector) => Math.Sqrt((vector[0] * vector[0]) + (vector[1] * vector[1]));
    }

    private static string MapFormat(RasterWindowFormat format) => format switch
    {
        RasterWindowFormat.GeoTiff => "image/tiff",
        RasterWindowFormat.Png => "image/png",
        RasterWindowFormat.Jpeg => "image/jpeg",
        _ => "image/tiff",
    };

    private static string? MapInterpolation(RasterResamplingMethod method) => method switch
    {
        RasterResamplingMethod.Nearest => "http://www.opengis.net/def/interpolation/OGC/1/nearest",
        RasterResamplingMethod.Bilinear => "http://www.opengis.net/def/interpolation/OGC/1/linear",
        RasterResamplingMethod.Cubic => "http://www.opengis.net/def/interpolation/OGC/1/cubic",
        RasterResamplingMethod.ProviderDefault => null,
        _ => throw new NotSupportedException($"WCS window reads do not support {nameof(RasterWindowReadRequest.ResamplingMethod)} '{method}'."),
    };
}

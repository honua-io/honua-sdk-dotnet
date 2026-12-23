// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Internal;
using Honua.Sdk.Cog.Models;
using Honua.Sdk.Geometry;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Cog;

/// <summary>AOT-safe client for Honua managed COG tile serving and provider-neutral direct COG window reads.</summary>
public sealed class HonuaCogClient : IHonuaCogClient
{
    private const int MaxZoomLevel = 30;
    private readonly HttpClient _httpClient;
    private readonly HonuaCogClientOptions _options;

    /// <summary>Initializes a new <see cref="HonuaCogClient"/> from DI-managed <see cref="HttpClient"/> and options.</summary>
    public HonuaCogClient(HttpClient httpClient, IOptions<HonuaCogClientOptions> options)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        HonuaCogClientOptions.Validate(_options);
    }

    /// <summary>Stable raster provider identifier for diagnostics and DI selection.</summary>
    public string ProviderName => "cog";

    /// <summary>Capabilities advertised by the COG raster provider.</summary>
    public RasterDataCapabilities RasterCapabilities { get; } = new()
    {
        SupportsMetadata = true,
        SupportsBandMetadata = true,
        SupportsCoverageStatistics = false,
        SupportsHistograms = false,
        SupportsMosaicRules = false,
        SupportsTimeSlices = false,
        SupportsNoDataMasks = false,
        SupportsWindowReads = true,
        NativeSurface = "cloud-cog",
    };

    /// <summary>Fetches a managed COG tile from <c>GET /api/v1/cloud-rasters/{id}/tiles/{tms}/{z}/{x}/{y}.{format}</c>.</summary>
    public async Task<CogTileResponse> GetTileAsync(
        long cloudRasterId,
        CogTileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var relativePath = BuildTileRequestUri(cloudRasterId, request, _options.CloudRastersApiPath);
        using var message = new HttpRequestMessage(HttpMethod.Get, relativePath);
        using var response = await SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await CogErrorParser.CreateHttpExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var content = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var contentType = response.Content.Headers.ContentType?.MediaType ?? MapMediaType(request.OutputFormat);
        return new CogTileResponse
        {
            Content = content,
            ContentType = contentType,
            ETag = response.Headers.ETag?.ToString(),
            CloudRasterId = cloudRasterId,
            TileMatrixSet = request.TileMatrixSet,
            Z = request.Z,
            X = request.X,
            Y = request.Y,
        };
    }

    /// <summary>Opens a bounded direct HTTP Range session against an HTTP(S) COG URL.</summary>
    public HonuaCogSession OpenSession(Uri cogUri, HonuaCogSessionOptions? options = null)
    {
        var effective = options ?? new HonuaCogSessionOptions { Limits = _options.TransferLimits };
        return HonuaCogSession.Open(cogUri, effective);
    }

    /// <summary>Opens a session bound to a Honua-managed cloud raster for direct tile requests.</summary>
    public HonuaCogSession OpenCloudRasterSession(long cloudRasterId, HonuaCogSessionOptions? options = null)
    {
        var effective = options ?? new HonuaCogSessionOptions { Limits = _options.TransferLimits };
        return HonuaCogSession.FromCloudRaster(this, cloudRasterId, effective);
    }

    /// <summary>Evaluates parsed COG metadata against Honua's managed direct-serve support matrix.</summary>
    public CogSupportEvaluation CheckSupport(CogMetadata metadata, CogTileOutputFormat format = CogTileOutputFormat.Png)
        => CogSupportMatrix.Evaluate(metadata, format);

    /// <summary>Inspects a COG URL via bounded HTTP Range requests and maps it to provider-neutral raster metadata.</summary>
    public async Task<RasterDatasetMetadata> GetRasterMetadataAsync(
        RasterMetadataRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var cogUri = ResolveCogUri(request.Source);
        using var session = OpenRangeSessionForAdapter(cogUri);
        var metadata = await session.InspectAsync(cancellationToken).ConfigureAwait(false);
        return MapRasterMetadata(request, metadata);
    }

    /// <summary>Throws <see cref="NotSupportedException"/> because direct COG serving does not expose server-side statistics.</summary>
    public Task<RasterCoverageStatisticsResponse> GetCoverageStatisticsAsync(
        RasterCoverageStatisticsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        throw new NotSupportedException("Cloud-Optimized GeoTIFF sessions do not expose server-side raster statistics.");
    }

    /// <summary>Reads a bounded raster window via direct HTTP Range requests and returns a raw sample stream.</summary>
    public async Task<RasterWindowReadResult> ReadWindowAsync(
        RasterWindowReadRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Format != RasterWindowFormat.ProviderDefault)
        {
            throw new NotSupportedException(
                $"COG Range sessions return raw decoded samples ({RasterWindowFormat.ProviderDefault}); " +
                $"format '{request.Format}' is not supported by ReadWindowAsync. " +
                "Use GetTileAsync for server-encoded PNG/JPEG/WebP tiles or promote to raster.resample.");
        }

        var cogUri = ResolveCogUri(request.Source);
        using var session = OpenRangeSessionForAdapter(cogUri);
        var window = await session.ReadWindowAsync(
            new CogWindowRequest
            {
                Bounds = new CogBounds
                {
                    MinX = request.Extent.MinX,
                    MinY = request.Extent.MinY,
                    MaxX = request.Extent.MaxX,
                    MaxY = request.Extent.MaxY,
                },
                Width = request.Width,
                Height = request.Height,
            },
            cancellationToken).ConfigureAwait(false);

        var stream = new MemoryStream(window.RawSamples.ToArray(), writable: false);
        return new RasterWindowReadResult(
            stream,
            request.Source,
            request.Extent,
            window.Width,
            window.Height,
            "application/octet-stream",
            window.RawSamples.Length);
    }

    internal static Uri BuildTileRequestUri(long cloudRasterId, CogTileRequest request, string basePath)
    {
        if (cloudRasterId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cloudRasterId), cloudRasterId, "Cloud raster identifier must be positive.");
        }

        var format = NormalizeTileFormat(request.OutputFormat);
        if (format is null)
        {
            throw new ArgumentException(
                $"Unsupported COG tile format '{request.OutputFormat}'. Supported formats: png, jpg, webp.",
                nameof(request));
        }

        var tmsEvaluation = CogSupportMatrix.EvaluateTileMatrixSet(request.TileMatrixSet);
        if (!tmsEvaluation.IsSupported)
        {
            throw CreateUnsupportedTmsException(tmsEvaluation);
        }

        ValidateTileCoordinates(request);
        var normalizedBase = string.IsNullOrWhiteSpace(basePath) ? "api/v1/cloud-rasters" : basePath.Trim('/');
        var tmsSegment = Uri.EscapeDataString(request.TileMatrixSet.Trim());
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"{normalizedBase}/{cloudRasterId}/tiles/{tmsSegment}/{request.Z}/{request.X}/{request.Y}.{format}");
        AppendQueryParameters(sb, request);
        return new Uri(sb.ToString(), UriKind.Relative);
    }

    private static HonuaCogUnsupportedCapabilityException CreateUnsupportedTmsException(CogSupportEvaluation evaluation)
        => new(
            evaluation.Code,
            evaluation.Reason,
            new HonuaCogUnsupportedDetails
            {
                Disposition = evaluation.Disposition,
                Promotion = new CogPromotionHint
                {
                    ProcessId = CogSupportMatrix.DefaultPromotionProcessId,
                    SubmitUrl = CogPromotionHint.BuildExecutionUrl(CogSupportMatrix.DefaultPromotionProcessId),
                    Guidance = "Promote this raster to an asynchronous GDAL geoprocessing job to warp into WebMercatorQuad.",
                },
            });

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        try
        {
            return await _httpClient.SendAsync(message, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new HonuaTransportException("COG tile request failed.", ex, (int?)ex.StatusCode);
        }
    }

    private HonuaCogSession OpenRangeSessionForAdapter(Uri cogUri)
        => HonuaCogSession.Open(cogUri, new HonuaCogSessionOptions
        {
            HttpClient = _httpClient,
            Limits = _options.TransferLimits,
        });

    private static void ValidateTileCoordinates(CogTileRequest request)
    {
        if (request.Z is < 0 or > MaxZoomLevel || request.X < 0 || request.Y < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Tile coordinates (Z, X, Y) are out of range.");
        }

        var maxIndex = (1L << request.Z) - 1L;
        if (request.X > maxIndex || request.Y > maxIndex)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                $"Tile coordinates ({request.X}, {request.Y}) exceed zoom {request.Z} bounds.");
        }
    }

    private static void AppendQueryParameters(StringBuilder sb, CogTileRequest request)
    {
        var hasQuery = false;
        if (request.RequestAsyncPromotion)
        {
            sb.Append("?async=true");
            hasQuery = true;
        }

        if (request.AdditionalParameters is null)
        {
            return;
        }

        foreach (var (key, value) in request.AdditionalParameters)
        {
            if (string.IsNullOrWhiteSpace(key) || value is null)
            {
                continue;
            }

            sb.Append(hasQuery ? '&' : '?');
            sb.Append(Uri.EscapeDataString(key));
            sb.Append('=');
            sb.Append(Uri.EscapeDataString(value));
            hasQuery = true;
        }
    }

    private static Uri ResolveCogUri(SpatialDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var raw = source.DatasetId ?? source.RasterId ?? source.CollectionId ?? source.ServiceId;
        if (!string.IsNullOrWhiteSpace(raw) && Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri))
        {
            return uri;
        }

        throw new InvalidOperationException(
            "COG raster adapter requires an absolute HTTP(S) COG URL in SpatialDataSource.DatasetId or RasterId.");
    }

    private static RasterDatasetMetadata MapRasterMetadata(RasterMetadataRequest request, CogMetadata metadata)
    {
        var pixelType = ParsePixelType(metadata.PixelType);
        var bands = request.IncludeBands
            ? Enumerable.Range(1, metadata.BandCount)
                .Select(i => new RasterBandMetadata
                {
                    BandIndex = i,
                    Name = $"band_{i}",
                    PixelType = pixelType,
                    DataType = metadata.PixelType,
                    NoDataValue = double.TryParse(metadata.NoData, NumberStyles.Float, CultureInfo.InvariantCulture, out var nd) ? nd : null,
                })
                .ToArray()
            : [];

        return new RasterDatasetMetadata
        {
            Source = request.Source,
            DatasetId = request.Source.DatasetId ?? request.Source.RasterId ?? "cog",
            SpatialReference = HonuaSpatialReference.LabelFor(metadata.Srid),
            Extent = metadata.Bounds is { } b
                ? new FeatureBoundingBox
                {
                    MinX = b.MinX,
                    MinY = b.MinY,
                    MaxX = b.MaxX,
                    MaxY = b.MaxY,
                    Crs = HonuaSpatialReference.LabelFor(metadata.Srid),
                }
                : null,
            CellSizeX = metadata.GeoTransform is { } gx ? Math.Abs(gx.PixelWidth) : null,
            CellSizeY = metadata.GeoTransform is { } gy ? Math.Abs(gy.PixelHeight) : null,
            Width = metadata.Width,
            Height = metadata.Height,
            PixelType = pixelType,
            Bands = bands,
            Capabilities = ["Metadata", "WindowRead", "DirectRange"],
        };
    }

    private static RasterPixelType ParsePixelType(string pixelType) => pixelType switch
    {
        "uint8" => RasterPixelType.UnsignedByte,
        "int8" => RasterPixelType.SignedByte,
        "uint16" => RasterPixelType.UnsignedShort,
        "int16" => RasterPixelType.SignedShort,
        "uint32" => RasterPixelType.UnsignedInteger,
        "int32" => RasterPixelType.SignedInteger,
        "float32" => RasterPixelType.SinglePrecision,
        "float64" => RasterPixelType.DoublePrecision,
        _ => RasterPixelType.Unknown,
    };

    private static string? NormalizeTileFormat(string? format) => format?.Trim().ToUpperInvariant() switch
    {
        "PNG" => "png",
        "JPG" => "jpg",
        "JPEG" => "jpeg",
        "WEBP" => "webp",
        _ => null,
    };

    private static string MapMediaType(string format) => format.Trim().ToUpperInvariant() switch
    {
        "JPG" or "JPEG" => "image/jpeg",
        "WEBP" => "image/webp",
        _ => "image/png",
    };
}
